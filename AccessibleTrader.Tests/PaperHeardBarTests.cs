using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// The paper account saves when each bar stream's newest bar opened, so the website's away
    /// monitor picks up after a server restart where the account left off
    /// (<see cref="PaperTradingProvider.LastBarDate"/>). Before 2.22 a rebuilt account had heard
    /// nothing, the monitor fed the newest bar only, and a dip in the bar before it never
    /// reached a resting stop.
    /// </summary>
    public sealed class PaperHeardBarTests : IDisposable
    {
        private const string Btc = "BTC/USD";
        private const string Stream = "Kraken|1h";
        private static readonly DateTime T0 = new(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);
        private readonly string _tempDir;

        public PaperHeardBarTests()
        {
            _tempDir = TestTemp.NewPath("atc-heard-");
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }

        private PaperTradingProvider Make()
        {
            var paths = Substitute.For<IPlatformPathService>();
            paths.AppDataDirectory.Returns(_tempDir);
            return new PaperTradingProvider(new MockWorkspaceStore(), paths, NullLogger<PaperTradingProvider>.Instance);
        }

        private static Ohlcv Bar(DateTime at) => new(at, 50, 50, 50, 50, 1);

        [Fact]
        public async Task The_last_heard_bar_survives_a_rebuild_and_a_newer_one_replaces_it()
        {
            var account = Make();
            account.ProcessBar(Btc, Bar(T0), Stream);
            // Placing an order saves, and with it the bar the order was stamped against.
            await account.PlaceOrderAsync(new TradeSignal(Btc, OrderSide.Buy, 1, OrderType.Limit, Price: 40));
            account.DisposeAccount();

            var rebuilt = Make();
            Assert.Equal(T0, rebuilt.LastBarDate(Btc, Stream));
            Assert.Null(rebuilt.LastBarDate(Btc, "Kraken|4h"));

            // A bar heard after the rebuild wins, and the next save keeps it.
            rebuilt.ProcessBar(Btc, Bar(T0.AddHours(1)), Stream);
            Assert.Equal(T0.AddHours(1), rebuilt.LastBarDate(Btc, Stream));
            await rebuilt.PlaceOrderAsync(new TradeSignal(Btc, OrderSide.Buy, 1, OrderType.Limit, Price: 39));
            rebuilt.DisposeAccount();
            Assert.Equal(T0.AddHours(1), Make().LastBarDate(Btc, Stream));
        }

        [Fact]
        public async Task A_reset_forgets_the_saved_bar()
        {
            var account = Make();
            account.ProcessBar(Btc, Bar(T0), Stream);
            await account.PlaceOrderAsync(new TradeSignal(Btc, OrderSide.Buy, 1, OrderType.Limit, Price: 40));
            account.DisposeAccount();

            var rebuilt = Make();
            rebuilt.ResetAccount();
            Assert.Null(rebuilt.LastBarDate(Btc, Stream));
            rebuilt.DisposeAccount();
            Assert.Null(Make().LastBarDate(Btc, Stream));
        }
    }
}
