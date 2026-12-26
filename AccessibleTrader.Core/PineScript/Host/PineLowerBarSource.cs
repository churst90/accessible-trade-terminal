using System.Globalization;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// The chart symbol's bars at timeframes below the chart's, for request.security_lower_tf and
/// request.security at a lower timeframe (<see cref="PineRuntimeOptions.LowerBars"/>), and at daily and
/// longer timeframes above it, for request.security's periods before the chart's first bar
/// (<see cref="PineRuntimeOptions.HigherBars"/>). Bars come from
/// <see cref="IMultiTimeframeDataService"/>: the first ask starts a fetch in the background and the
/// script gets na and empty arrays meanwhile; when the bars arrive the chart is calculated again
/// (<see cref="IndicatorUpdatedEvent"/>). After that each ask reads the cache, and a fetch is started
/// again once the cache's time for that timeframe has passed, so live bars follow the venue with that
/// much delay. One fetch reaches back <see cref="BarCount"/> bars, usually less far than the chart.
/// <para>
/// Another symbol's bars (<see cref="PineRuntimeOptions.SymbolBars"/>, item 1, 2026-12-26) come the same
/// way once <see cref="PineSymbolResolver"/> has found a connected venue that lists it. Looking is done in
/// the background too, and the chart is calculated again when the answer comes. A venue found is kept
/// for the session; a symbol no venue lists is looked for again after <see cref="NotListedRetry"/>, in
/// case a venue has been connected since.
/// </para>
/// </summary>
public sealed class PineLowerBarSource
{
    /// <summary>How many lower-timeframe bars are fetched.</summary>
    public const int BarCount = 5_000;
    // Published when bars arrive, to calculate the chart again.
    public const string RecalculateSeriesId = "__pine_lower_bars__";

    private sealed class Entry
    {
        public Task? Fetch;
        // The latest fetch, kept after it ends, for Idle.
        public Task Latest = Task.CompletedTask;
        public DateTimeOffset AskedUtc = DateTimeOffset.MinValue;
        public bool Arrived;
        public IReadOnlyList<Ohlcv>? Source;
        public IReadOnlyList<PineBar> Bars = Array.Empty<PineBar>();
    }

    /// <summary>How long a symbol no venue lists stays not listed before it is looked for again.</summary>
    public static readonly TimeSpan NotListedRetry = TimeSpan.FromMinutes(5);
    // How soon a look that failed (not one that found nothing) is tried again.
    private static readonly TimeSpan FailedRetry = TimeSpan.FromSeconds(15);

    private sealed class Lookup
    {
        public Task? Running;
        public Task Latest = Task.CompletedTask;
        public PineSymbolMatch? Match;
        public DateTimeOffset AskedUtc = DateTimeOffset.MinValue;
        public DateTimeOffset AnsweredUtc;
    }

    private readonly IMultiTimeframeDataService _data;
    private readonly IEventBus? _eventBus;
    private readonly TimeProvider _time;
    private readonly PineSymbolResolver? _resolver;
    private readonly object _sync = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Lookup> _lookups = new(StringComparer.Ordinal);

    public PineLowerBarSource(IMultiTimeframeDataService data, IEventBus? eventBus = null, TimeProvider? time = null,
        IPineVenueCatalog? venues = null)
    {
        _data = data;
        _eventBus = eventBus;
        _time = time ?? TimeProvider.System;
        _resolver = venues is null ? null : new PineSymbolResolver(venues);
    }

    /// <summary>The lookup for one chart: the venue, market and symbol it shows.</summary>
    public Func<string, IReadOnlyList<PineBar>?> For(string market, string provider, string symbol) =>
        timeframe => Bars(market, provider, symbol, timeframe);

    /// <summary>
    /// The bars at a Pine timeframe ("1", "5", "60", "1D"), oldest first, or null while the first fetch
    /// is under way. A timeframe the terminal has no name for gives no bars.
    /// </summary>
    public IReadOnlyList<PineBar>? Bars(string market, string provider, string symbol, string timeframe)
    {
        if (TerminalTimeframe(timeframe) is not { } tf) return Array.Empty<PineBar>();
        string key = provider + "|" + market + "|" + symbol + "|" + tf;
        lock (_sync)
        {
            if (!_entries.TryGetValue(key, out var entry))
            {
                entry = new Entry();
                _entries[key] = entry;
            }
            var now = _time.GetUtcNow();
            if (entry.Fetch is null && now - entry.AskedUtc >= Refresh(tf))
            {
                entry.AskedUtc = now;
                // A service that answers at once has ended the fetch already; it is not running.
                var fetch = FetchAsync(entry, market, provider, symbol, tf);
                entry.Latest = fetch;
                entry.Fetch = fetch.IsCompleted ? null : fetch;
            }
            if (!entry.Arrived) return null;
            var source = _data.GetCachedBars(provider, symbol, tf);
            if (source.Count > 0 && !ReferenceEquals(source, entry.Source))
            {
                entry.Source = source;
                entry.Bars = source.Select(ToPineBar).ToList();
            }
            return entry.Bars;
        }
    }

    /// <summary>
    /// The lookup of other symbols for one chart, on <paramref name="provider"/> in
    /// <paramref name="market"/>; null when no venues were given to look on.
    /// </summary>
    public Func<string, string, PineSymbolAnswer>? SymbolsFor(string market, string provider) =>
        _resolver is null ? null : (symbol, timeframe) => Symbol(market, provider, symbol, timeframe);

    /// <summary>
    /// Another symbol's bars at a Pine timeframe: Pending while the venue is looked for or the first
    /// fetch is under way, NotListed with the reason when no connected venue lists it.
    /// </summary>
    public PineSymbolAnswer Symbol(string market, string provider, string requested, string timeframe)
    {
        if (Match(market, provider, requested) is not { } match) return PineSymbolAnswer.Pending;
        if (!match.Found)
            return new PineSymbolAnswer(PineSymbolStatus.NotListed, Message: PineSymbolResolver.NotListedReason(match, provider));
        var bars = Bars(match.Market!, match.Venue!, match.VenueSymbol!, timeframe);
        return bars is null
            ? PineSymbolAnswer.Pending
            : new PineSymbolAnswer(PineSymbolStatus.Found, bars, InfoFor(match), match.Venue, VenueSymbol: match.VenueSymbol);
    }

    // The venue for a symbol, or null while the first look is under way.
    private PineSymbolMatch? Match(string market, string provider, string requested)
    {
        if (_resolver is null) return null;
        string text = requested.Trim();
        string key = provider + "|" + market + "|" + text;
        lock (_sync)
        {
            if (!_lookups.TryGetValue(key, out var lookup))
            {
                lookup = new Lookup();
                _lookups[key] = lookup;
            }
            var now = _time.GetUtcNow();
            bool stale = lookup.Match is null
                ? now - lookup.AskedUtc >= FailedRetry
                : !lookup.Match.Found && now - lookup.AnsweredUtc >= NotListedRetry;
            if (lookup.Running is null && stale)
            {
                lookup.AskedUtc = now;
                var look = LookAsync(lookup, text, provider, market);
                lookup.Latest = look;
                lookup.Running = look.IsCompleted ? null : look;
            }
            return lookup.Match;
        }
    }

    private async Task LookAsync(Lookup lookup, string requested, string provider, string market)
    {
        PineSymbolMatch? match = null;
        try
        {
            match = await _resolver!.ResolveAsync(requested, provider, market).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A look that failed is tried again later; the script keeps na until then.
        }
        bool changed;
        lock (_sync)
        {
            lookup.Running = null;
            changed = match is not null && (lookup.Match is null || lookup.Match.Found != match.Found ||
                                            lookup.Match.Venue != match.Venue);
            if (match is not null)
            {
                lookup.Match = match;
                lookup.AnsweredUtc = _time.GetUtcNow();
            }
        }
        if (changed) _eventBus?.Publish(new IndicatorUpdatedEvent(RecalculateSeriesId));
    }

    // syminfo on another symbol: its name as the script wrote it, its pair, and its market's kind.
    internal static PineSymbolInfo InfoFor(PineSymbolMatch match)
    {
        var (prefix, _, _) = PineSymbolResolver.Parse(match.Requested);
        string requested = match.Requested.Trim();
        int colon = requested.IndexOf(':');
        string ticker = colon >= 0 ? requested[(colon + 1)..].Trim() : requested;
        string bare = ticker.EndsWith(".P", StringComparison.OrdinalIgnoreCase) ? ticker[..^2] : ticker;
        var pair = SymbolAssets.Split(bare);
        if (!pair.Recognised) pair = SymbolAssets.Split(match.VenueSymbol);
        string? type = MarketKey.Category(match.Market ?? "") switch
        {
            "Crypto" => "crypto",
            "Stock" => "stock",
            "Forex" => "forex",
            _ => null,
        };
        return new PineSymbolInfo
        {
            TickerId = requested,
            Prefix = prefix,
            Ticker = ticker,
            Currency = pair.Recognised ? pair.Quote : null,
            BaseCurrency = pair.Recognised ? pair.Base : null,
            Type = type,
        };
    }

    /// <summary>Ends when every fetch and look started so far has ended and been taken in.</summary>
    internal Task Idle()
    {
        lock (_sync)
            return Task.WhenAll(_entries.Values.Select(e => e.Latest).Concat(_lookups.Values.Select(l => l.Latest)).ToList());
    }

    private async Task FetchAsync(Entry entry, string market, string provider, string symbol, string tf)
    {
        bool first;
        try
        {
            await _data.GetBarsAsync(market, provider, symbol, tf, BarCount).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The service gives what it has on a failure; anything else leaves the script with no bars.
        }
        finally
        {
            lock (_sync)
            {
                first = !entry.Arrived;
                entry.Arrived = true;
                entry.Fetch = null;
            }
        }
        if (first) _eventBus?.Publish(new IndicatorUpdatedEvent(RecalculateSeriesId));
    }

    // How often a timeframe's bars are fetched again: about once a bar, at least every 15 seconds.
    private static TimeSpan Refresh(string tf)
    {
        long ms = TimeframeUtility.ToMilliseconds(tf);
        return TimeSpan.FromMilliseconds(Math.Clamp(ms, 15_000, 300_000));
    }

    /// <summary>A Pine timeframe in the terminal's spelling: "5" is "5m", "60" "1h", "1D" "1d", "1W" "1w".</summary>
    internal static string? TerminalTimeframe(string pine)
    {
        var spec = PineSessions.ParseTimeframe(pine);
        if (spec.IsTicks || spec.Seconds <= 0) return null;
        long seconds = spec.Seconds;
        string Text(long n, string unit) => n.ToString(CultureInfo.InvariantCulture) + unit;
        if (spec.IsIntraday)
        {
            if (seconds % 3600 == 0) return Text(seconds / 3600, "h");
            if (seconds % 60 == 0) return Text(seconds / 60, "m");
            return Text(seconds, "s");
        }
        int n = Math.Max(1, spec.Multiplier);
        if (spec.IsDaily) return Text(n, "d");
        if (spec.IsWeekly) return Text(n, "w");
        return Text(n, "M");
    }

    private static PineBar ToPineBar(Ohlcv bar)
    {
        long time = new DateTimeOffset(DateTime.SpecifyKind(bar.Date, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
        return new PineBar(time, bar.Open, bar.High, bar.Low, bar.Close, bar.Volume);
    }
}
