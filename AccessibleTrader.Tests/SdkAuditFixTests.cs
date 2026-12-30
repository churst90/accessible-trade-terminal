using System.Reflection;
using System.Runtime.CompilerServices;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Services;
using AccessibleTrader.Sdk.Strategies;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests
{
    // The SDK audit of 2026-12-29 (an independent review ahead of 2.22) demonstrated each of the
    // defects below with a failing probe. These are the guards that stay.

    /// <summary>
    /// <b>Two appends to the same older buffer give two separate answers.</b> Append writes in
    /// place into the shared array, and both appends used to write the same slot, so the second
    /// changed the first result under whoever held it.
    /// </summary>
    public class TimeSeriesBufferForkTests
    {
        [Fact]
        public void Appending_twice_to_one_older_buffer_leaves_the_first_answer_alone()
        {
            var older = new TimeSeriesBuffer<int>(1, 2);
            var first = older.Append(3);
            var second = older.Append(4);

            Assert.Equal(new[] { 1, 2, 3 }, first.ToArray());
            Assert.Equal(new[] { 1, 2, 4 }, second.ToArray());
            Assert.Equal(new[] { 1, 2 }, older.ToArray());
        }

        [Fact]
        public void A_straight_run_of_appends_still_reads_back_in_order()
        {
            var b = TimeSeriesBuffer<int>.Empty;
            for (int i = 0; i < 3000; i++) b = b.Append(i);   // crosses two growth steps

            Assert.Equal(3000, b.Count);
            Assert.Equal(Enumerable.Range(0, 3000), b.ToArray());
        }

        [Fact]
        public async Task Appends_racing_on_one_older_buffer_each_keep_their_own_item()
        {
            for (int round = 0; round < 200; round++)
            {
                var older = new TimeSeriesBuffer<int>(1, 2);
                var results = await Task.WhenAll(Enumerable.Range(0, 8)
                    .Select(n => Task.Run(() => (n, buffer: older.Append(100 + n)))));

                foreach (var (n, buffer) in results)
                    Assert.Equal(new[] { 1, 2, 100 + n }, buffer.ToArray());
            }
        }
    }

    /// <summary>
    /// <b>A number handed to the timestamp reader is read the same in any language setting.</b>
    /// Under de-DE a boxed 1622505600.5 became the text "1622505600,5", which neither branch
    /// could read, so the bar was dated Invalid.
    /// </summary>
    [UseCulture("de-DE")]
    public class TimestampParserUnderDeDeTests
    {
        [Fact]
        public void A_fractional_unix_second_given_as_a_double_is_read()
            => Assert.Equal(new DateTime(2021, 6, 1, 0, 0, 0, 500, DateTimeKind.Utc),
                            TimestampParser.Parse(1622505600.5));

        [Fact]
        public void A_fractional_unix_second_given_as_a_decimal_is_read()
            => Assert.Equal(new DateTime(2021, 6, 1, 0, 0, 0, 500, DateTimeKind.Utc),
                            TimestampParser.Parse(1622505600.5m));

        [Fact]
        public void Whole_seconds_and_milliseconds_still_read()
        {
            Assert.Equal(new DateTime(2021, 6, 1, 0, 0, 0, DateTimeKind.Utc), TimestampParser.Parse(1622505600L));
            Assert.Equal(new DateTime(2021, 6, 1, 0, 0, 0, DateTimeKind.Utc), TimestampParser.Parse(1622505600000L));
        }

        [Fact]
        public void The_canary_this_class_really_runs_under_de_DE()
            => Assert.Equal("1,5", 1.5.ToString());
    }

    /// <summary>
    /// <b>The retry helper does not repeat an error that comes out the same every time.</b>
    /// A plugin bug used to be tried four times with backoff before the user heard it.
    /// </summary>
    public class RateLimiterDeterministicErrorTests
    {
        private static RateLimiter Unthrottled() => new(1000, TimeSpan.FromMilliseconds(1));

        public static TheoryData<Exception> SameEveryTime => new()
        {
            new ArgumentException("bad symbol"),
            new ArgumentNullException("symbol"),
            new NotSupportedException("no such order type"),
            new NotImplementedException(),
            new NullReferenceException(),
            new InvalidCastException(),
            new FormatException("unreadable key"),
            new KeyNotFoundException("no market"),
            new IndexOutOfRangeException(),
            new ObjectDisposedException("client"),
            new UnauthorizedAccessException("key refused"),
        };

        [Theory]
        [MemberData(nameof(SameEveryTime))]
        public async Task An_error_that_cannot_change_is_tried_once(Exception thrown)
        {
            int attempts = 0;
            await Record.ExceptionAsync(() => Unthrottled().ExecuteAsync<int>(() =>
            {
                attempts++;
                throw thrown;
            }, maxRetries: 1));

            Assert.Equal(1, attempts);
        }

        /// <summary>Kept retried ON PURPOSE: plugins throw it for venue refusals that clear by
        /// waiting (Kraken's rate limit and "busy" arrive as an HTTP 200 error array).</summary>
        [Fact]
        public async Task A_venue_refusal_thrown_as_invalid_operation_is_still_retried()
        {
            int attempts = 0;
            await Record.ExceptionAsync(() => Unthrottled().ExecuteAsync<int>(() =>
            {
                attempts++;
                throw new InvalidOperationException("Kraken refused balances: EAPI:Rate limit exceeded");
            }, maxRetries: 1));

            Assert.Equal(2, attempts);
        }
    }

    /// <summary>
    /// <b>"401" or "403" in an error's text means a refused key only where it reads as a status.</b>
    /// A quantity, price or order number containing those digits used to tell the user to check
    /// their key's permissions.
    /// </summary>
    public class ProviderResultStatusTextTests
    {
        [Theory]
        [InlineData("HTTP 500: position size 403 exceeds the venue limit")]
        [InlineData("Order 14013 was rejected: price out of range")]
        [InlineData("Price 401.5 is below the minimum")]
        [InlineData("Quantity 0.403 is below the lot size")]
        [InlineData("HTTP 401.5 is not a status")]
        [InlineData("code 403,000 units over the limit")]
        public void A_number_that_is_not_a_status_is_an_ordinary_failure(string message)
            => Assert.Equal(ResultKind.Failed,
                            ProviderResult.FromException<int>(new Exception(message), "Positions").Kind);

        [Theory]
        [InlineData("401 {\"msg\":\"bad key\"}")]                // Binance-style: status first
        [InlineData("Kalshi answered HTTP 401: nope")]
        [InlineData("Hyperliquid answered info with a non-JSON body (HTTP 403).")]
        [InlineData("HTTP/1.1 403")]
        [InlineData("status code: 403")]
        [InlineData("{\"code\":401,\"message\":\"x\"}")]
        [InlineData("refused (401)")]
        public void A_status_401_or_403_in_the_text_is_a_refusal(string message)
            => Assert.Equal(ResultKind.NotPermitted,
                            ProviderResult.FromException<int>(new Exception(message), "Positions").Kind);
    }

    /// <summary>
    /// <b>The heartbeat turns off the way the comment now says: with a negative interval.</b>
    /// Zero is the omitted value, so it means the 30 second default; the comment used to claim
    /// zero turned it off. Our own Binance and Tradier code already pass InfiniteTimeSpan.
    /// </summary>
    public class ReconnectingWebSocketHeartbeatSwitchTests
    {
        // ConnectAsync starts the heartbeat loop only when this interval is above zero; the loop
        // itself needs a live server, so the stored interval is what is checked.
        private static TimeSpan Interval(ReconnectingWebSocket ws) =>
            (TimeSpan)typeof(ReconnectingWebSocket)
                .GetField("_heartbeatInterval", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(ws)!;

        [Fact]
        public void Infinite_turns_the_heartbeat_off()
        {
            using var ws = new ReconnectingWebSocket("ws://127.0.0.1:9/", heartbeatInterval: Timeout.InfiniteTimeSpan);
            Assert.False(Interval(ws) > TimeSpan.Zero);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Omitted_or_zero_means_the_30_second_default(bool passZero)
        {
            using var ws = passZero
                ? new ReconnectingWebSocket("ws://127.0.0.1:9/", heartbeatInterval: TimeSpan.Zero)
                : new ReconnectingWebSocket("ws://127.0.0.1:9/");
            Assert.Equal(TimeSpan.FromSeconds(30), Interval(ws));
        }
    }

    /// <summary>
    /// <b>Unloading plugins lets them go, and the next load reads the folder again.</b> The
    /// loader's type cache kept every unloaded plugin assembly alive and would have handed the
    /// old types back.
    /// </summary>
    public class PluginLoaderUnloadTests
    {
        [Fact]
        public void UnloadAll_lets_the_plugin_assembly_be_collected()
        {
            var dir = FixtureFolder();
            var loader = new PluginLoaderService(
                NullLogger<PluginLoaderService>.Instance, new PluginTrustPolicy { RequireTrusted = false });

            var weak = LoadAndWatch(loader, dir);
            loader.UnloadAll();
            for (int i = 0; i < 10 && weak.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.False(weak.IsAlive, "UnloadAll left the plugin assembly alive.");
        }

        [Fact]
        public void A_load_after_UnloadAll_reads_the_plugin_again()
        {
            var dir = FixtureFolder();
            var loader = new PluginLoaderService(
                NullLogger<PluginLoaderService>.Instance, new PluginTrustPolicy { RequireTrusted = false });

            var before = loader.LoadPlugins<IStrategyPlugin>(dir, StrategyPluginRegistry.StrategyPluginSearchPattern)
                               .Single().GetType().Assembly;
            loader.UnloadAll();
            var after = loader.LoadPlugins<IStrategyPlugin>(dir, StrategyPluginRegistry.StrategyPluginSearchPattern)
                              .Single().GetType().Assembly;

            Assert.NotSame(before, after);
        }

        private static string FixtureFolder()
        {
            var dir = TestTemp.NewDir("unload-");
            const string name = "AccessibleTrader.Plugins.Strategy.Fixture.dll";
            File.Copy(Path.Combine(AppContext.BaseDirectory, name), Path.Combine(dir, name));
            return dir;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference LoadAndWatch(PluginLoaderService loader, string dir)
        {
            var plugin = loader.LoadPlugins<IStrategyPlugin>(dir, StrategyPluginRegistry.StrategyPluginSearchPattern).Single();
            return new WeakReference(plugin.GetType().Assembly);
        }
    }
}
