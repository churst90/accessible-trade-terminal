using System.Diagnostics;
using System.Reflection;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// The hosted site's shared bar cache (2026-12-26): one copy of each chart for every visitor,
    /// one request for visitors asking at once, one budget for a server-wide key, and copies that
    /// never live long enough to freeze a live chart.
    /// </summary>
    public class SharedBarCacheTests
    {
        private static readonly DateTime T0 = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);
        // A broken cache can leave a visitor waiting on a fetch nobody will finish: fail, not hang.
        private static readonly TimeSpan Hang = TimeSpan.FromSeconds(10);

        private sealed class Clock
        {
            public DateTime Now = T0;
            public DateTime Read() => Now;
        }

        private static (List<Ohlcv>, List<(long Timestamp, double Volume)>) Bars(int n, double close = 100)
        {
            var bars = Enumerable.Range(0, n)
                .Select(i => new Ohlcv(T0.AddDays(i - n), close, close + 1, close - 1, close, 10))
                .ToList();
            return (bars, new List<(long, double)>());
        }

        /// <summary>A fetch that counts its calls and answers <paramref name="n"/> bars.</summary>
        private sealed class Fetcher
        {
            public int Calls;
            public int N = 3;
            public Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)> Fetch(CancellationToken _)
            {
                Interlocked.Increment(ref Calls);
                return Task.FromResult<(List<Ohlcv>, List<(long, double)>)>(Bars(N));
            }
        }

        private static SharedBarCache Cache(Clock? clock = null, bool streams = true,
            IReadOnlyDictionary<string, RateLimiter>? budgets = null, int max = SharedBarCache.DefaultMaxEntries,
            Func<string, bool>? shares = null)
            => new(shares ?? (_ => true), _ => streams, budgets, (clock ?? new Clock()).Read, max);

        private static MarketDataRequest Live(string symbol = "BTC/USD", string tf = "1d") => new("Crypto", symbol, tf, 200);

        [Fact]
        public async Task A_second_visitor_gets_the_kept_copy_without_a_fetch()
        {
            var cache = Cache();
            var f = new Fetcher();

            var first = await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);
            var second = await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);

            Assert.Equal(1, f.Calls);
            Assert.Equal(first.Ohlcv, second.Ohlcv);
            Assert.Equal(1, cache.Counts.Hits);
        }

        [Fact]
        public async Task Each_visitor_gets_their_own_lists()
        {
            var cache = Cache();
            var f = new Fetcher();

            var first = await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);
            first.Ohlcv.Clear();
            first.Ohlcv.Add(new Ohlcv(T0, 1, 1, 1, 1, 1));
            var second = await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);

            Assert.Equal(3, second.Ohlcv.Count);
            Assert.All(second.Ohlcv, b => Assert.Equal(100, b.Close));
        }

        [Fact]
        public async Task Visitors_asking_at_the_same_moment_share_one_fetch()
        {
            var cache = Cache();
            var gate = new TaskCompletionSource();
            int calls = 0;
            async Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)> Slow(CancellationToken _)
            {
                Interlocked.Increment(ref calls);
                await gate.Task;
                return Bars(5);
            }

            var waiting = Enumerable.Range(0, 6).Select(_ => cache.GetOrFetchAsync("Bitstamp", Live(), Slow)).ToList();
            await Task.Delay(50);
            gate.SetResult();
            var results = await Task.WhenAll(waiting).WaitAsync(Hang);

            Assert.Equal(1, calls);
            Assert.All(results, r => Assert.Equal(5, r.Ohlcv.Count));
            Assert.Equal(5, cache.Counts.Joins);
        }

        [Fact]
        public async Task The_first_visitor_leaving_does_not_cancel_the_fetch_the_others_wait_on()
        {
            var cache = Cache();
            var gate = new TaskCompletionSource();
            async Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)> Slow(CancellationToken ct)
            {
                await gate.Task.WaitAsync(ct);
                return Bars(4);
            }

            using var leaves = new CancellationTokenSource();
            var first = cache.GetOrFetchAsync("Bitstamp", Live(), Slow, leaves.Token);
            var second = cache.GetOrFetchAsync("Bitstamp", Live(), Slow);
            leaves.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
            gate.SetResult();

            Assert.Equal(4, (await second.WaitAsync(Hang)).Ohlcv.Count);
        }

        [Fact]
        public async Task Every_field_that_changes_the_answer_is_its_own_copy()
        {
            var cache = Cache();
            var f = new Fetcher();
            var requests = new[]
            {
                ("Bitstamp", new MarketDataRequest("Crypto", "BTC/USD", "1d", 200)),
                ("Kraken",   new MarketDataRequest("Crypto", "BTC/USD", "1d", 200)),
                ("Bitstamp", new MarketDataRequest("Crypto|Futures", "BTC/USD", "1d", 200)),
                ("Bitstamp", new MarketDataRequest("Crypto", "ETH/USD", "1d", 200)),
                ("Bitstamp", new MarketDataRequest("Crypto", "BTC/USD", "1h", 200)),
                ("Bitstamp", new MarketDataRequest("Crypto", "BTC/USD", "1d", 500)),
                ("Bitstamp", new MarketDataRequest("Crypto", "BTC/USD", "1d", 200, Since: 1_000)),
                ("Bitstamp", new MarketDataRequest("Crypto", "BTC/USD", "1d", 200, Until: 1_000)),
            };
            foreach (var (p, r) in requests) await cache.GetOrFetchAsync(p, r, f.Fetch);

            Assert.Equal(requests.Length, f.Calls);
        }

        [Fact]
        public async Task A_copy_runs_out_and_the_next_visitor_fetches()
        {
            var clock = new Clock();
            var cache = Cache(clock);
            var f = new Fetcher();

            await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);
            clock.Now += TimeSpan.FromSeconds(29);
            await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);
            Assert.Equal(1, f.Calls);

            clock.Now += TimeSpan.FromSeconds(2);
            await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);
            Assert.Equal(2, f.Calls);
        }

        [Theory]
        // Streaming providers: a quarter bar, 5 to 30 seconds.
        [InlineData("1m", true, 15)]
        [InlineData("1h", true, 30)]
        [InlineData("1d", true, 30)]
        // History-only providers: a quarter bar, 30 seconds to 5 minutes.
        [InlineData("1m", false, 30)]
        [InlineData("15m", false, 225)]
        [InlineData("1d", false, 300)]
        public void A_live_chart_copy_lives_a_quarter_bar_clamped_short(string tf, bool streams, int seconds)
        {
            Assert.Equal(TimeSpan.FromSeconds(seconds),
                SharedBarCache.FreshFor(new MarketDataRequest("Crypto", "BTC/USD", tf, 200), streams, T0));
        }

        [Fact]
        public void A_window_that_ended_more_than_a_bar_ago_is_kept_an_hour_and_one_still_open_is_not()
        {
            long nowMs = new DateTimeOffset(T0).ToUnixTimeMilliseconds();
            long hourMs = 3_600_000;

            var closed = new MarketDataRequest("Crypto", "BTC/USD", "1h", 200, Until: nowMs - 2 * hourMs);
            var open = new MarketDataRequest("Crypto", "BTC/USD", "1h", 200, Until: nowMs - hourMs / 2);

            Assert.Equal(SharedBarCache.ClosedWindowLife, SharedBarCache.FreshFor(closed, true, T0));
            Assert.Equal(TimeSpan.FromSeconds(30), SharedBarCache.FreshFor(open, true, T0));
        }

        [Fact]
        public async Task A_provider_that_is_not_shared_is_fetched_every_time()
        {
            var cache = Cache(shares: p => p != "My Data");
            var f = new Fetcher();

            await cache.GetOrFetchAsync("My Data", Live(), f.Fetch);
            await cache.GetOrFetchAsync("My Data", Live(), f.Fetch);

            Assert.Equal(2, f.Calls);
            Assert.Equal(0, cache.Counts.Entries);
        }

        [Fact]
        public async Task An_empty_answer_is_not_kept()
        {
            var cache = Cache();
            var f = new Fetcher { N = 0 };

            await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);
            f.N = 3;
            var second = await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);

            Assert.Equal(2, f.Calls);
            Assert.Equal(3, second.Ohlcv.Count);
        }

        [Fact]
        public async Task A_failure_reaches_the_visitor_and_the_next_one_fetches_again()
        {
            var cache = Cache();
            int calls = 0;
            Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)> Fails(CancellationToken _)
            {
                Interlocked.Increment(ref calls);
                throw new HttpRequestException("down");
            }

            await Assert.ThrowsAsync<HttpRequestException>(() => cache.GetOrFetchAsync("Bitstamp", Live(), Fails));
            await Assert.ThrowsAsync<HttpRequestException>(() => cache.GetOrFetchAsync("Bitstamp", Live(), Fails));

            Assert.Equal(2, calls);
        }

        [Fact]
        public async Task A_budgeted_provider_waits_its_turn_across_every_visitor()
        {
            // One request per 400 ms for the whole process. Two DIFFERENT charts (no sharing to
            // hide behind): the second fetch may not start until the window has passed.
            var budgets = new Dictionary<string, RateLimiter>
            {
                ["Twelve Data"] = new(1, TimeSpan.FromMilliseconds(400)),
            };
            var cache = Cache(budgets: budgets);
            var started = new List<long>();
            var sw = Stopwatch.StartNew();
            Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)> Fetch(CancellationToken _)
            {
                lock (started) started.Add(sw.ElapsedMilliseconds);
                return Task.FromResult<(List<Ohlcv>, List<(long, double)>)>(Bars(2));
            }

            await Task.WhenAll(
                cache.GetOrFetchAsync("twelve data", new MarketDataRequest("Stock", "AAPL", "1d", 200), Fetch),
                cache.GetOrFetchAsync("Twelve Data", new MarketDataRequest("Stock", "MSFT", "1d", 200), Fetch));

            Assert.Equal(2, started.Count);
            started.Sort();
            Assert.True(started[1] - started[0] >= 350, $"second fetch started {started[1] - started[0]} ms after the first");
        }

        [Fact]
        public async Task A_refresh_fetches_again_while_visitors_keep_the_fresh_copy()
        {
            var cache = Cache();
            var f = new Fetcher();
            await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);

            var gate = new TaskCompletionSource();
            async Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)> SlowNew(CancellationToken _)
            {
                await gate.Task;
                return Bars(7, close: 200);
            }

            Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)> refresh;
            using (SharedBarCache.Refreshing())
                refresh = cache.GetOrFetchAsync("Bitstamp", Live(), SlowNew);

            // Meanwhile a visitor is served the copy that is still fresh, not made to wait.
            var during = await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch).WaitAsync(Hang);
            Assert.Equal(3, during.Ohlcv.Count);

            gate.SetResult();
            await refresh.WaitAsync(Hang);
            var after = await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);
            Assert.Equal(7, after.Ohlcv.Count);
            Assert.Equal(1, f.Calls);
        }

        [Fact]
        public async Task Warming_picks_recent_live_charts_near_running_out_most_asked_first()
        {
            var clock = new Clock();
            var cache = Cache(clock);
            var f = new Fetcher();

            for (int i = 0; i < 3; i++) await cache.GetOrFetchAsync("Bitstamp", Live("BTC/USD"), f.Fetch);
            await cache.GetOrFetchAsync("Bitstamp", Live("ETH/USD"), f.Fetch);
            // A window that is still open is kept as briefly as a live chart, but the warmer
            // only refreshes the live edge: a window is fetched again by whoever asks for it.
            long nowMs = new DateTimeOffset(T0).ToUnixTimeMilliseconds();
            await cache.GetOrFetchAsync("Bitstamp", new MarketDataRequest("Crypto", "BTC/USD", "1d", 200, Until: nowMs), f.Fetch);
            await cache.GetOrFetchAsync("Bitstamp", new MarketDataRequest("Crypto", "BTC/USD", "1d", 200, Since: nowMs - 86_400_000L * 50), f.Fetch);

            // Fresh for 30 s: nothing due with a 20 s lead.
            Assert.Empty(cache.DueForWarming(TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(30), 10));

            clock.Now += TimeSpan.FromSeconds(15);
            var due = cache.DueForWarming(TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(30), 10);
            Assert.Equal(new[] { "BTC/USD", "ETH/USD" }, due.Select(d => d.Request.Symbol));

            // Nobody has asked for half an hour: not warmed.
            clock.Now += TimeSpan.FromMinutes(31);
            Assert.Empty(cache.DueForWarming(TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(30), 10));
        }

        [Fact]
        public async Task The_warmers_own_refreshes_do_not_count_as_visitors_asking()
        {
            var clock = new Clock();
            var cache = Cache(clock);
            var f = new Fetcher();
            await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);

            // Refreshed every 20 s for 40 minutes, with no visitor.
            for (int i = 0; i < 120; i++)
            {
                clock.Now += TimeSpan.FromSeconds(20);
                using (SharedBarCache.Refreshing())
                    await cache.GetOrFetchAsync("Bitstamp", Live(), f.Fetch);
            }

            // Inside the warming lead, so only "nobody asked for 40 minutes" keeps it off the list.
            clock.Now += TimeSpan.FromSeconds(15);
            Assert.Empty(cache.DueForWarming(TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(30), 10));
        }

        [Fact]
        public async Task Over_the_cap_the_copy_asked_for_longest_ago_goes()
        {
            var clock = new Clock();
            var cache = Cache(clock, max: 3);
            var f = new Fetcher();

            foreach (var s in new[] { "A", "B", "C" })
            {
                await cache.GetOrFetchAsync("Bitstamp", Live(s), f.Fetch);
                clock.Now += TimeSpan.FromSeconds(1);
            }
            await cache.GetOrFetchAsync("Bitstamp", Live("A"), f.Fetch); // A is now the most recent
            clock.Now += TimeSpan.FromSeconds(1);
            await cache.GetOrFetchAsync("Bitstamp", Live("D"), f.Fetch); // over the cap: B goes
            Assert.True(cache.Counts.Entries <= 3);

            int before = f.Calls;
            await cache.GetOrFetchAsync("Bitstamp", Live("A"), f.Fetch);
            Assert.Equal(before, f.Calls);
            await cache.GetOrFetchAsync("Bitstamp", Live("B"), f.Fetch);
            Assert.Equal(before + 1, f.Calls);
        }

        // ── Through DataService ──────────────────────────────────────────────────────────

        private static (DataService Service, IMarketDataProvider Provider) DataServiceWith(SharedBarCache? shared, string name = "Bitstamp")
        {
            var provider = Substitute.For<IMarketDataProvider>();
            provider.Name.Returns(name);
            provider.FetchOhlcvAsync(Arg.Any<MarketDataRequest>(), Arg.Any<CancellationToken>())
                .Returns(_ => Task.FromResult<(List<Ohlcv>, List<(long Timestamp, double Volume)>)>(Bars(3)));

            var service = new DataService(
                Substitute.For<IPluginLoaderService>(),
                NullLogger<DataService>.Instance,
                Substitute.For<ICacheService>(),
                Substitute.For<IApiKeyService>(),
                new CredentialInUseRegistry(),
                shared);
            typeof(DataService).GetField("_isInitialized", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(service, true);
            ((List<IMarketDataProvider>)typeof(DataService).GetField("_providers", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(service)!).Add(provider);
            return (service, provider);
        }

        [Fact]
        public async Task Two_visitors_DataServices_share_one_provider_fetch_on_the_hosted_head()
        {
            var shared = Cache();
            var (a, providerA) = DataServiceWith(shared);
            var (b, providerB) = DataServiceWith(shared);

            await a.FetchOhlcvAsync("Bitstamp", Live());
            var fromB = await b.FetchOhlcvAsync("Bitstamp", Live());

            Assert.Equal(3, fromB.Ohlcv.Count);
            await providerA.Received(1).FetchOhlcvAsync(Arg.Any<MarketDataRequest>(), Arg.Any<CancellationToken>());
            await providerB.DidNotReceive().FetchOhlcvAsync(Arg.Any<MarketDataRequest>(), Arg.Any<CancellationToken>());
        }

        [Fact]
        public async Task Without_a_shared_cache_every_fetch_goes_to_the_provider_as_before()
        {
            var (service, provider) = DataServiceWith(null);

            await service.FetchOhlcvAsync("Bitstamp", Live());
            await service.FetchOhlcvAsync("Bitstamp", Live());

            await provider.Received(2).FetchOhlcvAsync(Arg.Any<MarketDataRequest>(), Arg.Any<CancellationToken>());
        }
        [Fact]
        public async Task The_warmer_refreshes_what_is_due_and_spends_at_most_two_budgeted_fetches_a_minute()
        {
            var clock = new Clock();
            var shared = Cache(clock, streams: false);
            var (data, provider) = DataServiceWith(shared, "Twelve Data");
            foreach (var s in new[] { "AAPL", "MSFT", "NVDA", "AMZN" })
                await data.FetchOhlcvAsync("Twelve Data", new MarketDataRequest("Stock", s, "1d", 200));
            await provider.Received(4).FetchOhlcvAsync(Arg.Any<MarketDataRequest>(), Arg.Any<CancellationToken>());

            var warmer = new AccessibleTrader.WebHost.Services.HostedBarWarmer(shared, null!,
                new HashSet<string>(new[] { "Twelve Data" }, StringComparer.OrdinalIgnoreCase),
                NullLogger<AccessibleTrader.WebHost.Services.HostedBarWarmer>.Instance, clock.Read);

            // Fresh for 5 minutes: nothing to do yet.
            Assert.Equal(0, await warmer.WarmOnceAsync(data, CancellationToken.None));

            clock.Now += TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(10);
            Assert.Equal(AccessibleTrader.WebHost.Services.HostedBarWarmer.BudgetedWarmsPerMinute,
                await warmer.WarmOnceAsync(data, CancellationToken.None));
            await provider.Received(6).FetchOhlcvAsync(Arg.Any<MarketDataRequest>(), Arg.Any<CancellationToken>());

            // Same minute: the budget is spent, the other two wait.
            Assert.Equal(0, await warmer.WarmOnceAsync(data, CancellationToken.None));

            clock.Now += TimeSpan.FromMinutes(1);
            Assert.Equal(2, await warmer.WarmOnceAsync(data, CancellationToken.None));
            await provider.Received(8).FetchOhlcvAsync(Arg.Any<MarketDataRequest>(), Arg.Any<CancellationToken>());
        }
    }
}
