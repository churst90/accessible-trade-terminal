using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Core.Strategies.BuiltIn;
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
    /// Step 3 of docs/STRATEGY_DESIGN.md: a limit fills on touch and pays commission only, a stop
    /// entry waits and then fills like a market order, same-side signals follow the stated rule,
    /// the two run-level gates, gap B changing Kelly sizing, and the live refusal of a pyramiding
    /// strategy. Each test names the property it pins.
    /// </summary>
    public class StrategyStep3Tests
    {
        private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

        private static List<Ohlcv> FlatBars(int n) =>
            Enumerable.Range(0, n).Select(i => new Ohlcv(T0.AddHours(i), 100, 101, 99, 100, 10)).ToList();

        private static BacktestConfig NoCosts(SameSideSignal sameSide = SameSideSignal.CloseAndReopen,
            int wait = 0, int perDay = 0) =>
            new(StartingCapital: 10000, CommissionRate: 0, SlippagePercent: 0, WarmupBars: 0,
                ReplayProfiles: false, WaitBarsAfterLoss: wait, MaxTradesPerDay: perDay, SameSideSignal: sameSide);

        /// <summary>Gives the signals it was scripted with, by the index of the bar they are returned on.</summary>
        private sealed class Scripted : ITradingStrategy
        {
            private readonly IReadOnlyDictionary<int, StrategySignal> _at;
            private int _bars;
            public Scripted(IReadOnlyDictionary<int, StrategySignal> at) { _at = at; }
            public string Id => "scripted";
            public string Name => "Scripted";
            public string Description => "step 3 test";
            public StrategyComplexityLevel Complexity => StrategyComplexityLevel.Simple;
            public IReadOnlyList<StrategyParameter> Parameters => Array.Empty<StrategyParameter>();
            public void Initialize(IReadOnlyList<Ohlcv> history, WorkspaceState state, IDictionary<string, object> p) { }
            public StrategySignal? OnBar(Ohlcv newBar, IReadOnlyList<Ohlcv> history, WorkspaceState state)
                => _at.TryGetValue(_bars++, out var s) ? s : null;
            public void OnOrderFilled(OrderUpdate fill) { }
            public void OnStop() { }
            public StrategyMetrics GetMetrics() => new(0, 0, 0, 0, 0, 0);
        }

        private static StrategySignal Market(OrderSide side, double? stop = null, string why = "go") =>
            new(side, OrderType.Market, 1.0, null, stop, null, why, 0.9);

        private static StrategySignal Limit(OrderSide side, double limit) =>
            new(side, OrderType.Limit, 1.0, limit, null, null, "limit", 0.9);

        private static Task<BacktestResult> Run(StrategySignal signal, int bar, List<Ohlcv> bars, BacktestConfig config) =>
            new StrategyBacktester().RunAsync(new Scripted(new Dictionary<int, StrategySignal> { [bar] = signal }),
                bars, config);

        // ── A limit fills on touch ───────────────────────────────────────────

        [Fact]
        public async Task A_limit_buy_the_low_only_touches_fills_at_the_limit()
        {
            var result = await Run(Limit(OrderSide.Buy, 99.0), 3, FlatBars(20), NoCosts());   // low is exactly 99

            Assert.Single(result.Trades);
            Assert.Equal(99.0, result.Trades[0].EntryPrice, 9);
        }

        [Fact]
        public async Task A_limit_buy_one_tick_below_the_low_does_not_fill()
        {
            var result = await Run(Limit(OrderSide.Buy, 98.99), 3, FlatBars(20), NoCosts());

            Assert.Empty(result.Trades);
        }

        [Fact]
        public async Task A_limit_sell_the_high_only_touches_fills_at_the_limit()
        {
            var result = await Run(Limit(OrderSide.Sell, 101.0), 3, FlatBars(20), NoCosts());   // high is exactly 101

            Assert.Single(result.Trades);
            Assert.Equal(101.0, result.Trades[0].EntryPrice, 9);
        }

        [Fact]
        public async Task A_bar_that_gaps_through_a_limit_buy_fills_at_the_better_open()
        {
            var bars = FlatBars(20);
            bars[4] = new Ohlcv(T0.AddHours(4), 95, 96, 94, 95, 10);   // opens below the limit of 98

            var result = await Run(Limit(OrderSide.Buy, 98.0), 3, bars, NoCosts());

            Assert.Equal(95.0, result.Trades[0].EntryPrice, 9);
        }

        // ── A limit fill pays commission only ────────────────────────────────

        [Fact]
        public async Task A_limit_fill_pays_no_slippage_and_no_spread()
        {
            var costly = new BacktestConfig(StartingCapital: 10000, CommissionRate: 0, SlippagePercent: 0.01,
                WarmupBars: 0, ReplayProfiles: false, SpreadPercent: 0.02);

            var limit = await Run(Limit(OrderSide.Buy, 99.5), 3, FlatBars(20), costly);
            var market = await Run(Market(OrderSide.Buy), 3, FlatBars(20), costly);

            Assert.Equal(99.5, limit.Trades[0].EntryPrice, 9);                // not 99.5 plus 2 percent
            Assert.True(market.Trades[0].EntryPrice > 101.9,                  // a market entry does pay it
                $"A market entry should pay slippage and half the spread, got {market.Trades[0].EntryPrice}.");
        }

        [Fact]
        public void A_limit_fill_pays_commission_on_the_price_it_filled_at()
        {
            var props = new StrategyProperties(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 2.0,
                CommissionRate: 0.01, SlippagePercent: 0.01, SpreadPercent: 0.02);

            var fills = Drive(props, FlatBars(12), (i, ctx) =>
            {
                if (i == 3) ctx.Entry(new EntryOrder("e", OrderSide.Buy, 2.0, 99.5, null));
            });

            var entry = Assert.Single(fills, f => f.IsEntry);
            Assert.Equal(99.5, entry.Price, 9);
            Assert.Equal(99.5 * 2.0 * 0.01, entry.Commission, 9);
        }

        // ── A resting stop entry ─────────────────────────────────────────────

        [Fact]
        public void A_stop_buy_waits_for_the_high_to_reach_it_then_fills_as_a_market_order()
        {
            var props = new StrategyProperties(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1.0,
                SlippagePercent: 0.01);

            var fills = Drive(props, FlatBars(12), (i, ctx) =>
            {
                if (i == 3) ctx.Entry(new EntryOrder("e", OrderSide.Buy, 1.0, null, 100.5));   // high is 101
            });

            var entry = Assert.Single(fills, f => f.IsEntry);
            Assert.Equal(100.5 * 1.01, entry.Price, 9);   // the stop price, plus slippage like any market order
            Assert.Equal(T0.AddHours(4), entry.Time);      // the first bar after it was given
        }

        [Fact]
        public void A_stop_buy_above_every_high_never_fills()
        {
            var props = new StrategyProperties(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1.0);

            var fills = Drive(props, FlatBars(12), (i, ctx) =>
            {
                if (i == 3) ctx.Entry(new EntryOrder("e", OrderSide.Buy, 1.0, null, 101.01));
            });

            Assert.Empty(fills);
        }

        [Fact]
        public void A_stop_buy_on_a_bar_that_opens_through_it_fills_at_the_open()
        {
            var props = new StrategyProperties(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1.0);
            var bars = FlatBars(12);
            bars[4] = new Ohlcv(T0.AddHours(4), 103, 104, 102, 103, 10);

            var fills = Drive(props, bars, (i, ctx) =>
            {
                if (i == 3) ctx.Entry(new EntryOrder("e", OrderSide.Buy, 1.0, null, 101.5));
            });

            Assert.Equal(103.0, Assert.Single(fills, f => f.IsEntry).Price, 9);
        }

        // ── Same-side signal ─────────────────────────────────────────────────

        private static List<Ohlcv> RisingBars(int n) =>
            Enumerable.Range(0, n).Select(i => new Ohlcv(T0.AddHours(i), 100 + i, 101 + i, 99 + i, 100.5 + i, 10)).ToList();

        private static Task<BacktestResult> TwoBuys(SameSideSignal rule) =>
            new StrategyBacktester().RunAsync(
                new Scripted(new Dictionary<int, StrategySignal>
                {
                    [3] = Market(OrderSide.Buy), [8] = Market(OrderSide.Buy),
                }), RisingBars(20), NoCosts(rule));

        [Fact]
        public async Task A_same_side_signal_closes_and_reopens_when_the_rule_says_so()
        {
            var result = await TwoBuys(SameSideSignal.CloseAndReopen);

            Assert.Equal(2, result.Trades.Count);
            Assert.Equal(SameSideSignal.CloseAndReopen, result.SameSideSignalUsed);
        }

        [Fact]
        public async Task A_same_side_signal_adds_nothing_when_the_rule_is_rearm_only()
        {
            var result = await TwoBuys(SameSideSignal.RearmOnly);

            Assert.Single(result.Trades);   // the one position rides to the end of the data
            Assert.Equal("End of data", result.Trades[0].ExitReason);
            Assert.Equal(SameSideSignal.RearmOnly, result.SameSideSignalUsed);
        }

        // ── The two gates ────────────────────────────────────────────────────

        /// <summary>Falls one point a bar, so any long entry with a close stop is stopped out at a loss.</summary>
        private static List<Ohlcv> FallingBars(int n) =>
            Enumerable.Range(0, n).Select(i =>
            {
                double o = 300 - i;
                return new Ohlcv(T0.AddHours(i), o, o + 0.5, o - 1.5, o - 1, 10);
            }).ToList();

        private static Scripted EveryFourthBarLong(int bars, bool withStop)
        {
            var at = new Dictionary<int, StrategySignal>();
            var data = FallingBars(bars);
            for (int i = 3; i < bars; i += 4)
                at[i] = Market(OrderSide.Buy, withStop ? data[i].Close - 1 : null);
            return new Scripted(at);
        }

        [Fact]
        public async Task The_wait_after_a_loss_gate_skips_entries_for_that_many_bars()
        {
            var open = await new StrategyBacktester().RunAsync(EveryFourthBarLong(60, true), FallingBars(60), NoCosts());
            var gated = await new StrategyBacktester().RunAsync(EveryFourthBarLong(60, true), FallingBars(60), NoCosts(wait: 10));

            Assert.True(open.Trades.Count >= 8, $"The ungated run should trade often, it made {open.Trades.Count}.");
            Assert.True(gated.Trades.Count < open.Trades.Count,
                $"Waiting 10 bars after a loss should take fewer trades than {open.Trades.Count}, took {gated.Trades.Count}.");
            Assert.Contains(gated.Notes!, n => n.Contains("waiting 10 bars after a loss"));
        }

        [Fact]
        public async Task The_max_trades_a_day_gate_stops_new_entries_for_the_rest_of_the_day()
        {
            // Hourly bars, a long signal every fourth bar for two days: six entries a day without the gate.
            var open = await new StrategyBacktester().RunAsync(EveryFourthBarLong(48, true), FallingBars(48), NoCosts());
            var gated = await new StrategyBacktester().RunAsync(EveryFourthBarLong(48, true), FallingBars(48), NoCosts(perDay: 2));

            Assert.Contains(open.Trades.GroupBy(t => t.EntryTime.Date), g => g.Count() > 2);
            foreach (var day in gated.Trades.GroupBy(t => t.EntryTime.Date))
                Assert.True(day.Count() <= 2, $"{day.Key:yyyy-MM-dd} took {day.Count()} entries with a limit of 2.");
            Assert.Contains(gated.Notes!, n => n.Contains("trades already made today"));
        }

        // ── Gap B changes Kelly sizing ───────────────────────────────────────

        private sealed class SignalEveryFifthBar : BaseStrategy
        {
            public override string Id => "kelly-demo";
            public override string Name => "Kelly demo";
            public override string Description => "alternating market signals with a stated reference price";
            public override StrategyComplexityLevel Complexity => StrategyComplexityLevel.Simple;
            public override IReadOnlyList<StrategyParameter> Parameters => Array.Empty<StrategyParameter>();
            private int _n;
            protected override StrategySignal? ComputeSignal(Ohlcv newBar, IReadOnlyList<Ohlcv> history, WorkspaceState state)
            {
                if (_n++ % 5 != 4) return null;
                var side = (_n / 5) % 2 == 0 ? OrderSide.Buy : OrderSide.Sell;
                // No quantity: the sizer decides. The price is the reference Kelly sizes against.
                return new StrategySignal(side, OrderType.Market, null, newBar.Close, null, null, "alt", 0.9);
            }
        }

        /// <summary>The same strategy, but told nothing about its fills: how every strategy behaved before gap B was fixed.</summary>
        private sealed class DeafToFills : ITradingStrategy
        {
            private readonly ITradingStrategy _inner;
            public DeafToFills(ITradingStrategy inner) { _inner = inner; }
            public string Id => _inner.Id;
            public string Name => _inner.Name;
            public string Description => _inner.Description;
            public StrategyComplexityLevel Complexity => _inner.Complexity;
            public IReadOnlyList<StrategyParameter> Parameters => _inner.Parameters;
            public void Initialize(IReadOnlyList<Ohlcv> h, WorkspaceState s, IDictionary<string, object> p) => _inner.Initialize(h, s, p);
            public StrategySignal? OnBar(Ohlcv b, IReadOnlyList<Ohlcv> h, WorkspaceState s) => _inner.OnBar(b, h, s);
            public void OnOrderFilled(OrderUpdate fill) { }
            public void OnStop() => _inner.OnStop();
            public StrategyMetrics GetMetrics() => _inner.GetMetrics();
        }

        private static List<Ohlcv> WavyBars(int n) =>
            Enumerable.Range(0, n).Select(i =>
            {
                double mid = 100 + 6 * Math.Sin(i / 3.0) + i * 0.02;
                return new Ohlcv(T0.AddHours(i), mid, mid + 1, mid - 1, mid + 0.4 * Math.Cos(i), 10);
            }).ToList();

        [Fact]
        public async Task Telling_a_strategy_about_its_fills_changes_what_the_Kelly_sizer_stakes()
        {
            var config = new BacktestConfig(StartingCapital: 10000, CommissionRate: 0, SlippagePercent: 0,
                WarmupBars: 0, ReplayProfiles: false, PositionSizer: new KellyPositionSizer());

            var told = await new StrategyBacktester().RunAsync(new SignalEveryFifthBar(), WavyBars(400), config);
            var deaf = await new StrategyBacktester().RunAsync(new DeafToFills(new SignalEveryFifthBar()), WavyBars(400), config);

            var toldSizes = told.Trades.Select(t => t.Quantity).ToList();
            var deafSizes = deaf.Trades.Select(t => t.Quantity).ToList();

            Assert.True(toldSizes.Count > 15, $"Too few trades to size from: {toldSizes.Count}.");
            // Before ten signals both sit on the 1 percent fallback.
            Assert.Equal(deafSizes.Take(3), toldSizes.Take(3));
            // Later, only the strategy that learned its fills has a win rate and average win and loss for Kelly.
            Assert.NotEqual(deafSizes, toldSizes);
        }

        // ── Live: a strategy that adds up to more than one entry is not run in Auto mode ──

        private sealed class Pyramiding : ITradingStrategy, IRunnableStrategy
        {
            private readonly int _limit;
            public Pyramiding(int limit) { _limit = limit; }
            public string Id => "pyramiding";
            public string Name => "Pyramider";
            public string Description => "adds";
            public StrategyComplexityLevel Complexity => StrategyComplexityLevel.Simple;
            public IReadOnlyList<StrategyParameter> Parameters => Array.Empty<StrategyParameter>();
            public void Initialize(IReadOnlyList<Ohlcv> h, WorkspaceState s, IDictionary<string, object> p) { }
            public StrategySignal? OnBar(Ohlcv b, IReadOnlyList<Ohlcv> h, WorkspaceState s) => null;
            public void OnOrderFilled(OrderUpdate fill) { }
            public void OnStop() { }
            public StrategyMetrics GetMetrics() => new(0, 0, 0, 0, 0, 0);
            public StrategyProperties Properties => new(PyramidingLimit: _limit);
            public void OnBar(IStrategyContext context, StrategyMarket market) { }
            public void OnFill(IStrategyContext context, FillInfo fill) { }
        }

        private static (StrategyEngine Engine, List<FeedbackRequestEvent> Heard) LiveEngine()
        {
            var bus = new EventBus();
            var heard = new List<FeedbackRequestEvent>();
            bus.Subscribe<FeedbackRequestEvent>(heard.Add);
            var store = Substitute.For<IWorkspaceStore>();
            store.State.Returns(WorkspaceState.Initial);
            var engine = new StrategyEngine(bus, Substitute.For<IOrderExecutionService>(), Substitute.For<IAppLogger>(),
                NullLogger<StrategyEngine>.Instance, Substitute.For<IDataManager>(), store,
                Substitute.For<IStrategyIndicatorCache>());
            return (engine, heard);
        }

        [Fact]
        public void Live_refuses_Auto_for_a_pyramiding_limit_above_one_and_says_the_number()
        {
            var (engine, heard) = LiveEngine();

            engine.AddStrategy(new Pyramiding(3), null, StrategyExecutionMode.Auto);

            Assert.Equal(StrategyExecutionMode.Suggestion, engine.ActiveStrategies.Single().ExecutionMode);
            var said = Assert.Single(heard);
            Assert.Contains("adds up to 3 entries", said.Message);
            Assert.Contains("Suggestion mode still works", said.Message);
        }

        [Fact]
        public void Live_refuses_a_later_switch_to_Auto_for_a_pyramiding_strategy()
        {
            var (engine, heard) = LiveEngine();
            var id = engine.AddStrategy(new Pyramiding(2), null, StrategyExecutionMode.Suggestion);

            engine.SetExecutionMode(id, StrategyExecutionMode.Auto);

            Assert.Equal(StrategyExecutionMode.Suggestion, engine.ActiveStrategies.Single().ExecutionMode);
            Assert.Contains("adds up to 2 entries", Assert.Single(heard).Message);
        }

        [Fact]
        public void Live_runs_a_strategy_with_a_limit_of_one_in_Auto_mode_as_before()
        {
            var (engine, heard) = LiveEngine();

            engine.AddStrategy(new Pyramiding(1), null, StrategyExecutionMode.Auto);

            Assert.Equal(StrategyExecutionMode.Auto, engine.ActiveStrategies.Single().ExecutionMode);
            Assert.Empty(heard);
        }

        // ── The fill rules the runner kept from the old loop ─────────────────

        private static StrategyProperties Fixed1(double slippage = 0.0) =>
            new(Capital: 10000, SizeMode: SizeMode.FixedQuantity, SizeValue: 1.0, SlippagePercent: slippage);

        [Fact]
        public void A_ladder_closes_exact_fractions_of_the_initial_quantity()
        {
            double third = 1.0 / 3.0;
            var fills = Drive(Fixed1(), FlatBars(12), (i, ctx) =>
            {
                if (i != 3) return;
                ctx.Entry(new EntryOrder("e", OrderSide.Buy, 1.0, null, null));
                ctx.Exit(new ExitOrder("t1", "e", 100.2, null, null, third));
                ctx.Exit(new ExitOrder("t2", "e", 100.4, null, null, third));
                ctx.Exit(new ExitOrder("t3", "e", 100.6, null, null, third));
            });

            var rungs = fills.Where(f => !f.IsEntry).ToList();
            Assert.Equal(3, rungs.Count);
            foreach (var rung in rungs) Assert.Equal(third, rung.Quantity, 12);
        }

        [Fact]
        public void When_one_bar_reaches_both_the_stop_and_a_target_the_stop_wins_the_whole_position()
        {
            var fills = Drive(Fixed1(), FlatBars(12), (i, ctx) =>
            {
                if (i != 3) return;
                ctx.Entry(new EntryOrder("e", OrderSide.Buy, 1.0, null, null));
                ctx.Exit(new ExitOrder("stop", "e", null, 99.5, null));
                ctx.Exit(new ExitOrder("tp", "e", 100.5, null, null, 0.5));   // the bar's range is 99 to 101: both reached
            });

            var exit = Assert.Single(fills, f => !f.IsEntry);
            Assert.True(exit.StopFill, "The stop should be the exit.");
            Assert.Equal(1.0, exit.Quantity, 12);
        }

        [Fact]
        public void A_market_entry_can_be_stopped_out_on_the_bar_it_filled_on()
        {
            var fills = Drive(Fixed1(), FlatBars(12), (i, ctx) =>
            {
                if (i != 3) return;
                ctx.Entry(new EntryOrder("e", OrderSide.Buy, 1.0, null, null));
                ctx.Exit(new ExitOrder("stop", "e", null, 99.5, null));
            });

            var exit = Assert.Single(fills, f => !f.IsEntry);
            Assert.Equal(T0.AddHours(4), exit.Time);   // the fill bar itself, not the one after
        }

        [Fact]
        public void An_exit_pays_slippage_against_the_trader()
        {
            var fills = Drive(Fixed1(slippage: 0.01), FlatBars(12), (i, ctx) =>
            {
                if (i != 3) return;
                ctx.Entry(new EntryOrder("e", OrderSide.Buy, 1.0, null, null));
                ctx.Exit(new ExitOrder("stop", "e", null, 99.5, null));
            });

            var exit = Assert.Single(fills, f => !f.IsEntry);
            Assert.Equal(99.5 * 0.99, exit.Price, 9);
        }

        [Fact]
        public void Holding_a_position_costs_the_carry_for_the_interval()
        {
            static double Pnl(CarryTerms carry)
            {
                var props = Fixed1();
                var bars = FlatBars(12);
                var strategy = new ScriptedRunnable(props, (i, ctx) =>
                {
                    if (i == 3) ctx.Entry(new EntryOrder("e", OrderSide.Buy, 1.0, null, null));
                });
                var broker = new SimulatedBroker(props, carry, new TerminalFillModel(), bars);
                var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
                for (int i = 0; i < bars.Count - 1; i++)
                    runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, 0));
                runner.Finish(bars[^1]);
                return strategy.Fills.Single(f => !f.IsEntry).RealizedPnl!.Value;
            }

            double free = Pnl(new CarryTerms(0, 1, 0));
            double charged = Pnl(new CarryTerms(0.001, 1, 0));

            Assert.True(charged < free - 0.1, $"Funding should cost something: {charged} against {free}.");
        }

        // ── A small driver for the runner itself ─────────────────────────────

        private sealed class ScriptedRunnable : IRunnableStrategy
        {
            private readonly Action<int, IStrategyContext> _onBar;
            public readonly List<FillInfo> Fills = new();
            public ScriptedRunnable(StrategyProperties props, Action<int, IStrategyContext> onBar)
            { Properties = props; _onBar = onBar; }
            public StrategyProperties Properties { get; }
            public void OnBar(IStrategyContext context, StrategyMarket market) => _onBar(market.Index, context);
            public void OnFill(IStrategyContext context, FillInfo fill) => Fills.Add(fill);
        }

        private static List<FillInfo> Drive(StrategyProperties props, List<Ohlcv> bars, Action<int, IStrategyContext> onBar)
        {
            var strategy = new ScriptedRunnable(props, onBar);
            var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), new TerminalFillModel(), bars);
            var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
            for (int i = 0; i < bars.Count - 1; i++)
                runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, 0));
            runner.Finish(bars[^1]);
            return strategy.Fills;
        }
    }
}
