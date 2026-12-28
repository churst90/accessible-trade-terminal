using System.Collections.Concurrent;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Services;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// One copy of each chart's bars for every visitor of the hosted site.
    ///
    /// <para>
    /// ── Why ────────────────────────────────────────────────────────────────────
    /// On the hosted head every browser circuit builds its own <see cref="DataService"/> and so
    /// its own provider objects, each with its own rate limiter. Twenty visitors opening the
    /// default BTC chart sent twenty identical requests to Bitstamp, and the server's single
    /// Twelve Data key (8 requests a minute, 800 a day on its plan) was "limited" to 8 a minute
    /// PER VISITOR: forty visitors could ask for 320 a minute against a key that answers 8. Only
    /// fully closed history was shared (<c>OhlcvStore</c>); the live-edge window every chart opens
    /// with always went to the provider.
    /// </para>
    ///
    /// <para>
    /// ── What it does ───────────────────────────────────────────────────────────
    /// <list type="bullet">
    /// <item>A fetch is kept for the next visitor who asks for the same thing (provider, market,
    /// symbol, timeframe, limit, since, until: every field that changes the answer).</item>
    /// <item>Visitors who ask while that fetch is still running wait for it instead of sending
    /// their own.</item>
    /// <item>A provider with a server-wide quota (Twelve Data) gets ONE budget for the whole
    /// process; a request over it waits its turn instead of being refused.</item>
    /// <item>It remembers what is asked for, so <c>HostedBarWarmer</c> can keep the most-viewed
    /// charts fresh before anyone waits for them.</item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// ── How long a copy is good for ────────────────────────────────────────────
    /// A live chart's newest bar changes on every trade, and a frozen last price is worse than a
    /// slow chart because nothing about it looks wrong (the reason the analytics cache in
    /// <see cref="DataService"/> refuses tradeable markets). So a live-edge copy lives a quarter
    /// of a bar, clamped short: 5 to 30 seconds where the provider streams (its live feed then
    /// moves the newest bar on from there, exactly as it does after a fresh fetch), 30 seconds to
    /// 5 minutes where it does not. A window that ended more than a bar ago cannot change and is
    /// kept an hour.
    /// </para>
    ///
    /// <para>
    /// Hosted only. The desktop has one user, nobody to share with, and its own key. Nothing
    /// per-user may pass through here: the predicate the host supplies leaves out "My Data", and
    /// the hosted head holds no user credentials, so every answer is the same for everyone.
    /// </para>
    /// </summary>
    public sealed class SharedBarCache
    {
        public const int DefaultMaxEntries = 400;

        /// <summary>A shared fetch is not tied to the first visitor's cancellation (the others
        /// are waiting on it), so it gets its own ceiling instead.</summary>
        public static readonly TimeSpan FetchTimeout = TimeSpan.FromMinutes(2);

        public static readonly TimeSpan ClosedWindowLife = TimeSpan.FromHours(1);

        private static readonly AsyncLocal<bool> RefreshScope = new();

        private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);
        private readonly Func<string, bool> _shares;
        private readonly Func<string, bool> _streams;
        private readonly IReadOnlyDictionary<string, RateLimiter> _budgets;
        private readonly Func<DateTime> _utcNow;
        private readonly int _maxEntries;
        private readonly ILogger? _logger;

        private long _hits, _joins, _fetches;

        /// <param name="shares">Whether a provider's answers are the same for every visitor and
        /// may be shared. False sends the request straight through.</param>
        /// <param name="streams">Whether a provider has a live feed that moves the newest bar on
        /// after the fetch. Decides how short a live-edge copy lives.</param>
        /// <param name="budgets">Server-wide request budgets by provider name (case-insensitive).
        /// Every fetch this cache sends for that provider waits on it.</param>
        public SharedBarCache(
            Func<string, bool> shares,
            Func<string, bool> streams,
            IReadOnlyDictionary<string, RateLimiter>? budgets = null,
            Func<DateTime>? utcNow = null,
            int maxEntries = DefaultMaxEntries,
            ILogger? logger = null)
        {
            _shares = shares;
            _streams = streams;
            _budgets = budgets is null
                ? new Dictionary<string, RateLimiter>()
                : new Dictionary<string, RateLimiter>(budgets, StringComparer.OrdinalIgnoreCase);
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _maxEntries = Math.Max(1, maxEntries);
            _logger = logger;
        }

        /// <summary>The server-wide budget for <paramref name="provider"/>, if it has one (tests: the stocks pages share it).</summary>
        internal RateLimiter? BudgetFor(string provider) => _budgets.GetValueOrDefault(provider);

        /// <summary>Answers served from a kept copy, answers that joined a fetch already
        /// running, and fetches actually sent. For the warmer's periodic log line.</summary>
        public (long Hits, long Joins, long Fetches, int Entries) Counts =>
            (Interlocked.Read(ref _hits), Interlocked.Read(ref _joins), Interlocked.Read(ref _fetches), _entries.Count);

        /// <summary>
        /// Inside this scope a request is fetched again even when its copy is still fresh (the
        /// warmer's refresh). Visitors who ask meanwhile still get the fresh copy, or join the
        /// refresh if there is none. An <see cref="AsyncLocal{T}"/> so the warmer can go through
        /// <see cref="IDataService.FetchOhlcvAsync"/> like everyone else, with no extra API on it.
        /// </summary>
        public static IDisposable Refreshing()
        {
            RefreshScope.Value = true;
            return new RefreshReset();
        }

        private sealed class RefreshReset : IDisposable
        {
            public void Dispose() => RefreshScope.Value = false;
        }

        public static string Key(string provider, MarketDataRequest r) =>
            string.Join('\u001f', provider.ToUpperInvariant(), r.Market, r.Symbol, r.Timeframe,
                r.Limit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                r.Since?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "",
                r.Until?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "");

        /// <summary>How long a copy of <paramref name="request"/>'s answer stays good. See the
        /// class summary.</summary>
        public static TimeSpan FreshFor(MarketDataRequest request, bool streams, DateTime utcNow)
        {
            long barMs = TimeframeUtility.ToMilliseconds(request.Timeframe);
            var bar = barMs > 0 ? TimeSpan.FromMilliseconds(barMs) : TimeSpan.FromMinutes(1);

            if (request.Until is long until)
            {
                long nowMs = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
                if (until < nowMs - (long)bar.TotalMilliseconds) return ClosedWindowLife;
            }

            var quarter = bar / 4;
            return streams
                ? Clamp(quarter, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30))
                : Clamp(quarter, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));
        }

        private static TimeSpan Clamp(TimeSpan v, TimeSpan lo, TimeSpan hi) => v < lo ? lo : v > hi ? hi : v;

        public async Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)> GetOrFetchAsync(
            string provider,
            MarketDataRequest request,
            Func<CancellationToken, Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)>> fetch,
            CancellationToken ct = default)
        {
            if (!_shares(provider)) return await fetch(ct).ConfigureAwait(false);

            var entry = _entries.GetOrAdd(Key(provider, request), _ => new Entry(provider, request));
            Task<(List<Ohlcv>, List<(long, double)>)> task;
            lock (entry)
            {
                var now = _utcNow();
                bool refreshing = RefreshScope.Value;
                // Only a visitor's ask counts. Were the warmer's own refreshes counted, a chart
                // one person opened once would be "recently asked for" forever and fetched
                // every few seconds for nobody.
                if (!refreshing)
                {
                    entry.LastAskedUtc = now;
                    entry.Asks++;
                }
                if (!refreshing && entry.Value is { } kept && now < entry.FreshUntilUtc)
                {
                    Interlocked.Increment(ref _hits);
                    return Copy(kept);
                }
                if (entry.InFlight is { } running)
                {
                    Interlocked.Increment(ref _joins);
                    task = running;
                }
                else
                {
                    Interlocked.Increment(ref _fetches);
                    // Task.Run, never inline: a fetch that completed synchronously would clear
                    // InFlight in its finally BEFORE this assignment, leaving a finished task
                    // parked there as "running" forever.
                    task = entry.InFlight = Task.Run(() => RunFetchAsync(entry, fetch));
                }
            }
            Trim();
            return Copy(await task.WaitAsync(ct).ConfigureAwait(false));
        }

        private async Task<(List<Ohlcv>, List<(long, double)>)> RunFetchAsync(
            Entry entry,
            Func<CancellationToken, Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)>> fetch)
        {
            try
            {
                using var timeout = new CancellationTokenSource(FetchTimeout);
                if (_budgets.TryGetValue(entry.Provider, out var budget))
                    await budget.WaitAsync(timeout.Token).ConfigureAwait(false);

                var fetched = await fetch(timeout.Token).ConfigureAwait(false);
                // An empty answer is not kept: it is far more often a hiccup than a fact, and
                // keeping it would show every visitor an empty chart until it went stale.
                if (fetched.Ohlcv is { Count: > 0 })
                {
                    lock (entry)
                    {
                        var now = _utcNow();
                        entry.Value = (fetched.Ohlcv, fetched.Volume);
                        entry.FreshUntilUtc = now + FreshFor(entry.Request, _streams(entry.Provider), now);
                    }
                }
                return (fetched.Ohlcv, fetched.Volume);
            }
            finally
            {
                lock (entry) entry.InFlight = null;
            }
        }

        /// <summary>
        /// Live-edge requests (no since, no until) that were asked for within
        /// <paramref name="askedWithin"/> and whose copy runs out within <paramref name="lead"/>,
        /// most-asked first. What the warmer refreshes.
        /// </summary>
        public IReadOnlyList<(string Provider, MarketDataRequest Request)> DueForWarming(
            TimeSpan lead, TimeSpan askedWithin, int max)
        {
            var now = _utcNow();
            var due = new List<(int Asks, string Provider, MarketDataRequest Request)>();
            foreach (var entry in _entries.Values)
            {
                lock (entry)
                {
                    if (entry.Request.Since is not null || entry.Request.Until is not null) continue;
                    if (entry.InFlight is not null) continue;
                    if (now - entry.LastAskedUtc > askedWithin) continue;
                    if (entry.Value is not null && entry.FreshUntilUtc - now > lead) continue;
                    due.Add((entry.Asks, entry.Provider, entry.Request));
                }
            }
            return due.OrderByDescending(d => d.Asks).Take(max).Select(d => (d.Provider, d.Request)).ToList();
        }

        /// <summary>Over the cap, drop the copies asked for longest ago until 90% full. A
        /// running fetch is never dropped: its waiters still need the entry it fills.</summary>
        private void Trim()
        {
            if (_entries.Count <= _maxEntries) return;
            var target = (int)(_maxEntries * 0.9);
            var oldestFirst = _entries
                .Select(kv => (kv.Key, kv.Value.LastAskedUtc, Busy: kv.Value.InFlight is not null))
                .Where(e => !e.Busy)
                .OrderBy(e => e.LastAskedUtc)
                .ToList();
            foreach (var e in oldestFirst)
            {
                if (_entries.Count <= target) break;
                _entries.TryRemove(e.Key, out _);
            }
            _logger?.LogDebug("Shared bars trimmed to {Count} entries.", _entries.Count);
        }

        /// <summary>Every caller gets its own lists: callers append, resample and trim what they
        /// are given, and one visitor's edits must never reach the next visitor's chart.</summary>
        private static (List<Ohlcv>, List<(long, double)>) Copy((List<Ohlcv> Ohlcv, List<(long, double)> Volume) v) =>
            (new List<Ohlcv>(v.Ohlcv), new List<(long, double)>(v.Volume));

        private sealed class Entry
        {
            public Entry(string provider, MarketDataRequest request) { Provider = provider; Request = request; }
            public string Provider { get; }
            public MarketDataRequest Request { get; }
            public (List<Ohlcv> Ohlcv, List<(long, double)> Volume)? Value;
            public DateTime FreshUntilUtc;
            public Task<(List<Ohlcv>, List<(long, double)>)>? InFlight;
            public DateTime LastAskedUtc;
            public int Asks;
        }
    }
}
