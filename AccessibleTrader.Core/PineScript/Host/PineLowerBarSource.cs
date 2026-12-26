using System.Globalization;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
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

    private readonly IMultiTimeframeDataService _data;
    private readonly IEventBus? _eventBus;
    private readonly TimeProvider _time;
    private readonly object _sync = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public PineLowerBarSource(IMultiTimeframeDataService data, IEventBus? eventBus = null, TimeProvider? time = null)
    {
        _data = data;
        _eventBus = eventBus;
        _time = time ?? TimeProvider.System;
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
                entry.Fetch = entry.Latest = FetchAsync(entry, market, provider, symbol, tf);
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

    /// <summary>Ends when every fetch started so far has ended and been taken in.</summary>
    internal Task Idle()
    {
        lock (_sync) return Task.WhenAll(_entries.Values.Select(e => e.Latest).ToList());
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
