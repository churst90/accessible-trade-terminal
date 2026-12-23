using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Logging;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Sdk.Trading;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Two gaps found by reading the code while designing the one-strategy-system redesign
    /// (docs/STRATEGY_DESIGN.md). Each test asserts the CORRECT behaviour, was run red for the
    /// reason named on it, and is skipped so the suite stays green. The fix (step 3 and 4 of the
    /// design) removes the Skip.
    /// </summary>
    public class StrategyDesignGapTests
    {
        private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>Flat market: open 100, high 101, low 99, close 100. Price never goes near 90.</summary>
        private static List<Ohlcv> FlatBars(int n) =>
            Enumerable.Range(0, n).Select(i => new Ohlcv(T0.AddHours(i), 100, 101, 99, 100, 10)).ToList();

        /// <summary>Gives one signal on bar <c>signalBar</c>, records every fill it is told about.</summary>
        private sealed class OneShot : ITradingStrategy
        {
            private readonly int _signalBar;
            private readonly StrategySignal _signal;
            private int _bars;
            public readonly List<OrderUpdate> Fills = new();

            public OneShot(int signalBar, StrategySignal signal) { _signalBar = signalBar; _signal = signal; }

            public string Id => "one-shot";
            public string Name => "One shot";
            public string Description => "gap test";
            public StrategyComplexityLevel Complexity => StrategyComplexityLevel.Simple;
            public IReadOnlyList<StrategyParameter> Parameters => Array.Empty<StrategyParameter>();
            public void Initialize(IReadOnlyList<Ohlcv> history, WorkspaceState state, IDictionary<string, object> p) { }
            public StrategySignal? OnBar(Ohlcv newBar, IReadOnlyList<Ohlcv> history, WorkspaceState state)
                => _bars++ == _signalBar ? _signal : null;
            public void OnOrderFilled(OrderUpdate fill) => Fills.Add(fill);
            public void OnStop() { }
            public StrategyMetrics GetMetrics() => new(0, 0, 0, 0, 0, 0);
        }

        private static StrategySignal LimitBuy(double limit) =>
            new(OrderSide.Buy, OrderType.Limit, 1.0, limit, null, null, "limit buy", 0.9);

        private static BacktestConfig NoCosts() =>
            new(StartingCapital: 10000, CommissionRate: 0, SlippagePercent: 0, WarmupBars: 0, ReplayProfiles: false);

        // ── Gap A ────────────────────────────────────────────────────────────

        [Fact(Skip = "Gap A: fixed in step 3 of docs/STRATEGY_DESIGN.md")]
        public async Task A_limit_buy_below_a_market_that_never_reaches_it_is_never_filled()
        {
            // Limit 90 while every bar trades 99 to 101. Live, this is a resting order that never
            // fills. The backtester ignores OrderType and LimitPrice and fills it at the next open.
            var strategy = new OneShot(3, LimitBuy(90));

            var result = await new StrategyBacktester().RunAsync(strategy, FlatBars(20), NoCosts());

            Assert.True(result.Trades.Count == 0,
                $"A limit buy at 90 in a market that only trades 99 to 101 must not fill, "
                + $"but the backtest booked {result.Trades.Count} trade(s), first entry at "
                + $"{result.Trades.FirstOrDefault()?.EntryPrice}.");
        }

        [Fact(Skip = "Gap A: fixed in step 3 of docs/STRATEGY_DESIGN.md")]
        public async Task A_limit_buy_the_market_reaches_fills_at_the_limit_not_at_the_open()
        {
            // Limit 99.5. The next bar opens at 100 and trades down to 99, so it reaches the
            // limit. A resting limit buy fills at the limit (100 opened above it), never at 100.
            var strategy = new OneShot(3, LimitBuy(99.5));

            var result = await new StrategyBacktester().RunAsync(strategy, FlatBars(20), NoCosts());

            Assert.NotEmpty(result.Trades);
            Assert.Equal(99.5, result.Trades[0].EntryPrice, 6);
        }

        // ── Gap B ────────────────────────────────────────────────────────────

        [Fact(Skip = "Gap B: fixed in step 3 of docs/STRATEGY_DESIGN.md")]
        public async Task B_a_strategy_run_by_the_backtester_is_told_about_its_fill()
        {
            var market = new StrategySignal(OrderSide.Buy, OrderType.Market, 1.0, null, null, null, "buy", 0.9);
            var strategy = new OneShot(3, market);

            var result = await new StrategyBacktester().RunAsync(strategy, FlatBars(20), NoCosts());

            Assert.NotEmpty(result.Trades);   // it did trade
            Assert.True(strategy.Fills.Count > 0,
                $"The backtest filled {result.Trades.Count} trade(s) but OnOrderFilled was called "
                + $"{strategy.Fills.Count} time(s).");
        }

        [Fact(Skip = "Gap B: fixed in step 3 of docs/STRATEGY_DESIGN.md")]
        public async Task B_a_strategy_run_live_by_the_engine_is_told_about_its_fill()
        {
            var bus = new EventBus();
            var orders = Substitute.For<IOrderExecutionService>();
            orders.PlaceOrderAsync(Arg.Any<string>(), Arg.Any<TradeSignal>())
                  .Returns(Task.FromResult(OrderPlacement.Parse("order-1")));
            var store = Substitute.For<IWorkspaceStore>();
            store.State.Returns(WorkspaceState.Initial);
            var chart = new ChartIdentity("Spot", "TestProvider", "BTC/USD", "1h");

            var engine = new StrategyEngine(bus, orders, Substitute.For<IAppLogger>(),
                NullLogger<StrategyEngine>.Instance, Substitute.For<IDataManager>(), store,
                Substitute.For<IStrategyIndicatorCache>());

            var market = new StrategySignal(OrderSide.Buy, OrderType.Market, 1.0, null, null, null, "buy", 0.9);
            var strategy = new OneShot(int.MaxValue, market);
            engine.AddStrategy(strategy, null, StrategyExecutionMode.Auto, bindChart: chart);
            var active = engine.ActiveStrategies.Single();

            // The order is placed through the real execute path.
            var task = (Task)typeof(StrategyEngine)
                .GetMethod("ExecuteSignalAsync", System.Reflection.BindingFlags.NonPublic
                                               | System.Reflection.BindingFlags.Instance)!
                .Invoke(engine, new object[] { active, market, WorkspaceState.Initial with { Identity = chart } })!;
            await task;
            await orders.Received(1).PlaceOrderAsync("TestProvider", Arg.Any<TradeSignal>());

            // The venue reports the fill, the way every provider does.
            bus.Publish(new OrderFilledEvent(
                new OrderUpdate("order-1", "BTC/USD", OrderSide.Buy, 1.0, 100.0, 0.0,
                    OrderStatus.Filled, false, false, DateTime.UtcNow), "TestProvider"));

            Assert.True(strategy.Fills.Count > 0,
                $"The engine placed the order and the venue reported it filled, but the strategy's "
                + $"OnOrderFilled was called {strategy.Fills.Count} time(s).");
        }
    }
}
