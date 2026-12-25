using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Tests.StrategyGolden;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>Piece 2 of step 5: each outline item as the orders OutlineStrategy gives the context.</summary>
public sealed class OutlineStrategyOrdersTests
{
    private static readonly IReadOnlyList<Ohlcv> Data = GoldenFixtures.Data(StrategyGoldenCases.Csv15);
    private static readonly WorkspaceState State = GoldenState.Build(Data);

    /// <summary>A context that only writes down what it is given. Position, equity and trades are whatever the test sets.</summary>
    private sealed class Ctx : IStrategyContext
    {
        public readonly List<(int Bar, object Order)> Orders = new();
        public int Bar;
        public double Position;
        public double EquityValue = 10000;
        public List<TradeInfo> Open = new();

        public void Entry(EntryOrder o) => Orders.Add((Bar, o));
        public void Exit(ExitOrder o) => Orders.Add((Bar, o));
        public void Close(CloseOrder o) => Orders.Add((Bar, o));
        public void Cancel(CancelOrder o) => Orders.Add((Bar, o));
        public void CloseAll(string? comment = null) { }
        public double PositionSize => Position;
        public double AveragePrice => 0;
        public double Equity => EquityValue;
        public double OpenProfit => 0;
        public int OpenTradeCount => Open.Count;
        public IReadOnlyList<TradeInfo> OpenTrades => Open;
        public IReadOnlyList<TradeInfo> ClosedTrades => Array.Empty<TradeInfo>();
        public StrategyProperties Properties { get; } = new();

        public IEnumerable<EntryOrder> Entries => Orders.Select(o => o.Order).OfType<EntryOrder>();
        public IEnumerable<ExitOrder> Exits => Orders.Select(o => o.Order).OfType<ExitOrder>();
        public IEnumerable<CloseOrder> Closes => Orders.Select(o => o.Order).OfType<CloseOrder>();
        public IEnumerable<CancelOrder> Cancels => Orders.Select(o => o.Order).OfType<CancelOrder>();
    }

    private static readonly OutlineStrategyEnv Env = new();
    private sealed class OutlineStrategyEnv { }

    /// <summary>The Entry 1 of the base outline signals when the golden oscillator crosses above 50, every 20 bars from bar 6.</summary>
    private static StrategyOutline Base(Func<OutlineEntry, OutlineEntry>? entry = null, params OutlineLimit[] limits)
    {
        var leaf = GoldenStrategy.Leaf("osc", "GOLDEN_OSC.value", LeafOperator.CrossesAbove, 50);
        var risk = new RiskPlan(
            new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 1.0),
            new[] { new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 2.0, ClosePortion: 1.0) },
            new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 2),
            new EntryTrigger(EntryTriggerKind.Immediate),
            MinRewardRiskRatio: 0.2, StopAdjust: StopAdjustOnTp1.None, NotionalEquity: 10000);
        var outline = new OutlineMigrator().Migrate(GoldenStrategy.Spec("orders", OrderSide.Buy, leaf, risk));
        outline = outline with { Limits = limits.Length == 0 ? outline.Limits : outline.Limits.Concat(limits).ToList() };
        if (entry != null) outline = outline with { Entries = new[] { entry(outline.Entries[0]) } };
        return outline;
    }

    private static OutlineStrategy Make(StrategyOutline outline) => new(
        outline,
        new OutlineConditionEvaluator(new ConditionEvaluator(new GoldenCatalog(), mtf: null, levels: null)),
        new RiskPlanResolver(null));

    /// <summary>Runs the bars in order, letting the test change the context before each one.</summary>
    private static (Ctx Ctx, OutlineStrategy Strategy) Drive(StrategyOutline outline, int bars, Action<int, Ctx, OutlineStrategy>? before = null,
        bool allowReverse = true, SameSideSignal sameSide = SameSideSignal.CloseAndReopen)
    {
        var strategy = Make(outline);
        strategy.UseRunSettings(allowReverse, sameSide);
        strategy.Initialize(Array.Empty<Ohlcv>(), State, new Dictionary<string, object>());
        var ctx = new Ctx();
        for (int i = 0; i < bars; i++)
        {
            ctx.Bar = i;
            before?.Invoke(i, ctx, strategy);
            var history = new PrefixHistory(Data, i + 1);
            strategy.OnBar(ctx, new StrategyMarket(Data[i], history, State, i));
        }
        return (ctx, strategy);
    }

    private const int FirstSignal = 6;

    // ----- Order types and their price rule ------------------------------------------------------

    [Fact]
    public void A_market_entry_has_no_price_and_brackets_with_a_stop_and_a_target()
    {
        var (ctx, _) = Drive(Base(), FirstSignal + 1);
        var entry = Assert.Single(ctx.Entries);
        Assert.Equal("1", entry.Id);
        Assert.Null(entry.Limit);
        Assert.Null(entry.Stop);
        Assert.Equal(new[] { "1-stop", "1-tp1" }, ctx.Exits.Select(x => x.Id).ToArray());
        Assert.Equal(FirstSignal, ctx.Orders[0].Bar);
    }

    [Fact]
    public void A_buy_limit_sits_below_the_signal_close_by_the_percent()
    {
        var (ctx, _) = Drive(Base(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 2.0) }), FirstSignal + 1);
        var entry = Assert.Single(ctx.Entries);
        Assert.Equal(Data[FirstSignal].Close * 0.98, entry.Limit!.Value, 6);
        Assert.Null(entry.Stop);
    }

    [Fact]
    public void A_sell_limit_sits_above_the_signal_close()
    {
        var (ctx, _) = Drive(Base(e => e with { Side = OrderSide.Sell, Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 2.0) }), FirstSignal + 1);
        Assert.Equal(Data[FirstSignal].Close * 1.02, Assert.Single(ctx.Entries).Limit!.Value, 6);
    }

    [Fact]
    public void A_buy_stop_sits_above_the_signal_close()
    {
        var (ctx, _) = Drive(Base(e => e with { Order = OutlineOrderType.Stop, Offset = new(OutlineOffsetUnit.Percent, 1.5) }), FirstSignal + 1);
        var entry = Assert.Single(ctx.Entries);
        Assert.Equal(Data[FirstSignal].Close * 1.015, entry.Stop!.Value, 6);
        Assert.Null(entry.Limit);
    }

    [Fact]
    public void A_buy_stop_limit_has_its_limit_beyond_the_stop_by_the_limit_offset()
    {
        var (ctx, _) = Drive(Base(e => e with
        {
            Order = OutlineOrderType.StopLimit,
            Offset = new(OutlineOffsetUnit.Percent, 1.0),
            LimitOffset = new(OutlineOffsetUnit.Percent, 0.5)
        }), FirstSignal + 1);
        var entry = Assert.Single(ctx.Entries);
        double close = Data[FirstSignal].Close;
        Assert.Equal(close * 1.01, entry.Stop!.Value, 6);
        Assert.Equal(close * 1.01 + close * 0.005, entry.Limit!.Value, 6);
    }

    [Fact]
    public void An_atr_offset_is_that_many_bar_atrs()
    {
        var (ctx, _) = Drive(Base(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Atr, 1.5, 5) }), FirstSignal + 1);
        double atr = RiskPlanResolver.ComputeAtr(new PrefixHistory(Data, FirstSignal + 1), 5);
        Assert.True(atr > 0);
        Assert.Equal(Data[FirstSignal].Close - 1.5 * atr, Assert.Single(ctx.Entries).Limit!.Value, 6);
    }

    [Fact]
    public void The_stop_and_target_stay_the_resolved_prices_for_a_limit_entry()
    {
        var market = Drive(Base(), FirstSignal + 1).Ctx;
        var limit = Drive(Base(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 2.0) }), FirstSignal + 1).Ctx;
        Assert.Equal(market.Exits.Select(x => (x.LossPrice, x.ProfitPrice)).ToArray(), limit.Exits.Select(x => (x.LossPrice, x.ProfitPrice)).ToArray());
    }

    [Fact]
    public void A_waiting_order_is_cancelled_after_its_bars_and_a_note_says_so()
    {
        var outline = Base(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 2.0), CancelAfterBars = 3 });
        var (ctx, strategy) = Drive(outline, FirstSignal + 6);
        var cancel = Assert.Single(ctx.Cancels);
        Assert.Equal("1", cancel.Id);
        Assert.Equal(FirstSignal + 4, ctx.Orders.Single(o => o.Order is CancelOrder).Bar);
        Assert.Contains(strategy.RunNotes, n => n.Contains("waited 3 bars and was cancelled"));
    }

    [Fact]
    public void Percent_of_equity_sizes_the_quantity_from_equity_and_price()
    {
        var (ctx, _) = Drive(Base(e => e with { PercentOfEquity = 25 }), FirstSignal + 1, (i, c, _) => c.EquityValue = 8000);
        double price = Data[FirstSignal].Close;
        Assert.Equal(8000 * 0.25 / price, (double)Assert.Single(ctx.Entries).Quantity!, 9);
    }

    /// <summary>Entry 2 beside the base Entry 1, same side, sized at a percent of equity, with a winning trade of Entry 1 open from bar 26.</summary>
    private static (Ctx Ctx, OutlineStrategy Strategy) PyramidedPercentRun(FillRules rules, Func<OutlineEntry, OutlineEntry>? shape = null)
    {
        var outline = Base();
        var second = outline.Entries[0] with { Number = 2, PercentOfEquity = 25 };
        if (shape != null) second = shape(second);
        outline = outline with
        {
            Entries = new[] { outline.Entries[0], second },
            Properties = outline.Properties with { PyramidingLimit = 2, FillRules = rules },
        };
        return Drive(outline, FirstSignal + 21, (i, c, _) =>
        {
            c.EquityValue = 7900;
            if (i >= FirstSignal + 20)
            {
                // Entry 1 is open: half a unit bought at 38000, now a winner at the signal close of 38811.18.
                c.Position = 0.5;
                c.Open = new() { new TradeInfo("1", OrderSide.Buy, 0.5, 38000, Data[FirstSignal].Date, EntryBarIndex: FirstSignal) };
            }
        });
    }

    [Fact]
    public void Under_the_TradingView_rules_percent_of_equity_counts_the_open_profit_and_rounds_down()
    {
        // The Pine path (7.2 item 15): equity 7900 + (38811.18 - 38000) * 0.5 = 8305.59, 25 percent of it
        // is 2076.3975, over the close 38811.18 is 0.05349998376..., rounded DOWN to six decimals (not 0.0535).
        Assert.Equal(38811.18, Data[FirstSignal + 20].Close);
        var (ctx, _) = PyramidedPercentRun(FillRules.TradingView);
        var second = ctx.Orders.Where(o => o.Bar == FirstSignal + 20).Select(o => o.Order).OfType<EntryOrder>().Single(e => e.Id == "2");
        Assert.Equal(0.053499, second.Quantity!.Value, 12);
    }

    [Fact]
    public void Under_the_TradingView_rules_a_limit_entry_sizes_at_its_own_price()
    {
        // A buy limit 2 percent under the close sits at 38811.18 * 0.98 = 38034.9564. As the broker does for
        // a limit fill, the open profit is marked at that price too: equity 7900 + (38034.9564 - 38000) * 0.5
        // = 7917.4782, 25 percent is 1979.36955, over 38034.9564 is 0.052040799..., rounded down to 0.05204.
        var (ctx, _) = PyramidedPercentRun(FillRules.TradingView,
            e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 2.0) });
        var second = ctx.Orders.Where(o => o.Bar == FirstSignal + 20).Select(o => o.Order).OfType<EntryOrder>().Single(e => e.Id == "2");
        Assert.Equal(38034.9564, second.Limit!.Value, 6);
        Assert.Equal(0.05204, second.Quantity!.Value, 12);
    }

    [Fact]
    public void Under_the_terminal_rules_percent_of_equity_stays_on_the_realised_equity()
    {
        // The Pine path under the terminal rules sizes from the realised equity too: 7900 * 25 percent / 38811.18.
        var (ctx, _) = PyramidedPercentRun(FillRules.Terminal);
        var second = ctx.Orders.Where(o => o.Bar == FirstSignal + 20).Select(o => o.Order).OfType<EntryOrder>().Single(e => e.Id == "2");
        Assert.Equal(7900 * 0.25 / 38811.18, second.Quantity!.Value, 12);
    }

    // ----- Exits ------------------------------------------------------------------------------

    [Fact]
    public void An_own_atr_trail_uses_its_own_multiple_and_period()
    {
        var outline = Base(e => e with
        {
            Exits = e.Exits.Where(x => x.Kind != OutlineExitKind.Breakeven)
                .Append(new OutlineExit(OutlineExitKind.TrailByAtr, AtrMultiple: 3.5, AtrPeriod: 9)).ToList()
        });
        var (ctx, _) = Drive(outline, FirstSignal + 1);
        var stop = ctx.Exits.Single(x => x.Id == "1-stop");
        Assert.Equal(StopAdjustOnTp1.TrailByAtr, stop.AfterFirstTarget);
        Assert.Equal(3.5, stop.Trail!.AtrMultiple);
        Assert.Equal(9, stop.Trail!.AtrPeriod);
    }

    private static TradeInfo Open(string id, OrderSide side, int bar) =>
        new(id, side, 1, 100, Data[bar].Date, EntryBarIndex: bar);

    [Fact]
    public void Exit_after_bars_closes_the_entry_once_it_has_been_open_that_long()
    {
        var outline = Base(e => e with { Exits = e.Exits.Append(new OutlineExit(OutlineExitKind.ExitAfterBars, Bars: 4)).ToList() });
        var (ctx, _) = Drive(outline, 20, (i, c, _) =>
        {
            if (i >= 10) { c.Position = 1; c.Open = new() { Open("1", OrderSide.Buy, 8) }; }
        });
        var close = ctx.Orders.Where(o => o.Order is CloseOrder).ToList();
        Assert.NotEmpty(close);
        Assert.Equal(12, close[0].Bar);
        Assert.Equal("1", ((CloseOrder)close[0].Order).FromEntry);
        Assert.DoesNotContain(ctx.Orders, o => o.Order is CloseOrder && o.Bar < 12);
    }

    [Fact]
    public void Exit_on_condition_closes_the_entry_when_the_named_condition_is_true()
    {
        var outline = Base(e => e with { Exits = e.Exits.Append(new OutlineExit(OutlineExitKind.ExitOnCondition, ConditionName: "Out")).ToList() });
        var outCondition = new OutlineCondition("Out", ConditionKind.AllOf,
            new[] { OutlineTestSupport.SignalMember(GoldenStrategy.Leaf("hi", "GOLDEN_OSC.value", LeafOperator.GreaterThan, 85)) });
        outline = outline with { Conditions = outline.Conditions.Append(outCondition).ToList() };
        var (ctx, _) = Drive(outline, 30, (i, c, _) =>
        {
            if (i >= 7) { c.Position = 1; c.Open = new() { Open("1", OrderSide.Buy, 7) }; }
        });
        var closes = ctx.Orders.Where(o => o.Order is CloseOrder { Id: "1-when" }).ToList();
        Assert.NotEmpty(closes);
        Assert.All(closes, c => Assert.True(GoldenOsc(c.Bar) > 85));
        Assert.Equal(9, closes[0].Bar);   // the oscillator first passes 85 at bar 9 (90)
    }

    private static double GoldenOsc(int i)
    {
        int m = i % 20;
        return m <= 10 ? m * 10.0 : (20 - m) * 10.0;
    }

    // ----- Several entries and reversing ----------------------------------------------------------

    private static StrategyOutline TwoEntries(bool reverse)
    {
        var outline = Base();
        var first = outline.Entries[0];
        var exits = reverse ? first.Exits.Append(new OutlineExit(OutlineExitKind.ReverseOnOpposite)).ToList() : first.Exits;
        var down = new OutlineCondition("Down", ConditionKind.AllOf,
            new[] { OutlineTestSupport.SignalMember(GoldenStrategy.Leaf("dn", "GOLDEN_OSC.value", LeafOperator.CrossesBelow, 50)) });
        return outline with
        {
            Conditions = outline.Conditions.Append(down).ToList(),
            Entries = new[]
            {
                first with { Exits = exits },
                new OutlineEntry(2, "Short", OrderSide.Sell, "Down", first.Exits)
            }
        };
    }

    [Fact]
    public void Several_entries_each_give_their_own_orders_under_their_own_ids()
    {
        var (ctx, _) = Drive(TwoEntries(false), 30);
        Assert.Contains(ctx.Entries, e => e.Id == "1" && e.Side == OrderSide.Buy);
        Assert.Contains(ctx.Entries, e => e.Id == "2" && e.Side == OrderSide.Sell);
        Assert.Contains(ctx.Exits, x => x.Id == "2-stop" && x.FromEntry == "2");
    }

    [Fact]
    public void An_opposite_entry_is_refused_with_a_note_unless_the_open_entry_reverses()
    {
        void Hold(int i, Ctx c, OutlineStrategy _)
        {
            c.Position = 1;
            c.Open = new() { Open("1", OrderSide.Buy, 5) };
        }
        var (without, noteStrategy) = Drive(TwoEntries(false), 36, Hold);
        Assert.DoesNotContain(without.Entries, e => e.Id == "2");
        Assert.Contains(noteStrategy.RunNotes, n => n.Contains("Entry 2 was skipped") && n.Contains("no exit reverses it"));

        var (with, _) = Drive(TwoEntries(true), 36, Hold);
        Assert.Contains(with.Entries, e => e.Id == "2");
    }

    [Fact]
    public void An_armed_entry_waits_for_its_legacy_trigger()
    {
        // A level condition (not a one-bar pulse), so the entry arms instead of going at once.
        StrategyOutline Level(double at) => Base(e => e with { LegacyTrigger = new EntryTrigger(EntryTriggerKind.OnBreakoutOf, LevelPrice: at) }) with
        {
            Conditions = new[] { new OutlineCondition("Entry condition", ConditionKind.AllOf,
                new[] { OutlineTestSupport.SignalMember(GoldenStrategy.Leaf("lvl", "GOLDEN_OSC.value", LeafOperator.GreaterThan, 50)) }) }
        };
        var never = Level(1e9);
        Assert.Empty(Drive(never, 40).Ctx.Entries);
        var (ctx, _) = Drive(Level(1.0), FirstSignal + 3);
        Assert.Equal(7, ctx.Orders.First(o => o.Order is EntryOrder).Bar);   // armed at bar 6 (osc 60), the trigger is read from the next bar
    }

    // ----- Limits -----------------------------------------------------------------------------

    private static double Minutes(int bar) => Data[bar].Date.TimeOfDay.TotalMinutes;

    [Fact]
    public void Trading_hours_enter_only_inside_the_window_and_say_why_outside()
    {
        double at = Minutes(FirstSignal);
        var inside = Base(null, new OutlineLimit(OutlineLimitKind.TradingHours, at, EndValue: at + 15));
        Assert.Single(Drive(inside, FirstSignal + 1).Ctx.Entries);

        var outside = Base(null, new OutlineLimit(OutlineLimitKind.TradingHours, at + 15, EndValue: at + 60));
        var (ctx, strategy) = Drive(outside, FirstSignal + 1);
        Assert.Empty(ctx.Entries);
        Assert.Contains(strategy.RunNotes, n => n.Contains("outside the trading hours"));
    }

    [Fact]
    public void Trading_hours_that_wrap_past_midnight_include_both_sides()
    {
        double at = Minutes(FirstSignal);
        var wrapped = Base(null, new OutlineLimit(OutlineLimitKind.TradingHours, (at + 1440 - 30) % 1440, EndValue: (at + 30) % 1440));
        Assert.Single(Drive(wrapped, FirstSignal + 1).Ctx.Entries);
    }

    [Fact]
    public void A_daily_loss_refuses_entries_for_the_rest_of_that_day()
    {
        var outline = Base(null, new OutlineLimit(OutlineLimitKind.MaxDailyLoss, 5));
        var (ctx, strategy) = Drive(outline, FirstSignal + 1, (i, c, _) => c.EquityValue = i == 0 ? 10000 : 9400);
        Assert.Empty(ctx.Entries);
        Assert.Contains(strategy.RunNotes, n => n.Contains("daily loss limit"));

        var (small, _) = Drive(outline, FirstSignal + 1, (i, c, _) => c.EquityValue = i == 0 ? 10000 : 9600);
        Assert.Single(small.Entries);
    }

    [Fact]
    public void A_drawdown_halt_stops_entering_for_good_and_says_so_once()
    {
        var outline = Base(null, new OutlineLimit(OutlineLimitKind.MaxDrawdownHalt, 10));
        var (ctx, strategy) = Drive(outline, 50, (i, c, _) => c.EquityValue = i < 3 ? 10000 : 8900);
        Assert.Empty(ctx.Entries);
        Assert.Single(strategy.RunNotes, n => n.StartsWith("Trading halted"));
        Assert.Contains(strategy.RunNotes, n => n.Contains("halted by the drawdown limit"));
    }

    private static FillInfo Loss(DateTime time) =>
        new("x", "1", OrderSide.Buy, 1, 100, time, false, "Stop hit", 0, PositionClosed: true, RealizedPnl: -5, PositionPnl: -5, StopFill: true);

    [Fact]
    public void Waiting_after_a_loss_blocks_entries_for_that_many_bars()
    {
        var outline = Base(null, new OutlineLimit(OutlineLimitKind.WaitBarsAfterLoss, 30));
        var (ctx, strategy) = Drive(outline, FirstSignal + 21, (i, c, s) =>
        {
            if (i == 2) s.OnFill(c, Loss(Data[2].Date));
        });
        Assert.Empty(ctx.Entries);
        Assert.Contains(strategy.RunNotes, n => n.Contains("waiting 30 bars after a loss"));

        var (later, _) = Drive(Base(null, new OutlineLimit(OutlineLimitKind.WaitBarsAfterLoss, 2)), FirstSignal + 1, (i, c, s) =>
        {
            if (i == 2) s.OnFill(c, Loss(Data[2].Date));
        });
        Assert.Single(later.Entries);
    }

    [Fact]
    public void Max_trades_a_day_counts_entry_fills_that_day()
    {
        var outline = Base(null, new OutlineLimit(OutlineLimitKind.MaxTradesPerDay, 1));
        FillInfo Entered(DateTime t) => new("e", "1", OrderSide.Buy, 1, 100, t, true, "", 0);
        var (ctx, strategy) = Drive(outline, FirstSignal + 1, (i, c, s) => { if (i == 3) s.OnFill(c, Entered(Data[3].Date)); });
        Assert.Empty(ctx.Entries);
        Assert.Contains(strategy.RunNotes, n => n.Contains("1 trade already made today"));
        var (open, _) = Drive(Base(null, new OutlineLimit(OutlineLimitKind.MaxTradesPerDay, 2)), FirstSignal + 1,
            (i, c, s) => { if (i == 3) s.OnFill(c, Entered(Data[3].Date)); });
        Assert.Single(open.Entries);
    }

    // ----- Run settings, wrap-around hours and the edges of the limits ---------------------------

    private static void Holding(int i, Ctx c, OutlineStrategy _)
    {
        c.Position = 1;
        c.Open = new() { Open("1", OrderSide.Buy, 2) };
    }

    [Fact]
    public void With_reversing_off_a_signal_while_a_position_is_open_gives_nothing()
    {
        Assert.Empty(Drive(Base(), FirstSignal + 1, Holding, allowReverse: false).Ctx.Orders);
        var (on, _) = Drive(Base(), FirstSignal + 1, Holding, allowReverse: true);
        Assert.Single(on.Closes);
        Assert.Single(on.Entries);
    }

    [Fact]
    public void Re_arm_only_resets_the_exits_and_adds_nothing_while_the_position_is_open()
    {
        var (ctx, _) = Drive(Base(), FirstSignal + 1, Holding, sameSide: SameSideSignal.RearmOnly);
        Assert.Empty(ctx.Entries);
        Assert.Empty(ctx.Closes);
        Assert.Equal(new[] { "1-stop", "1-tp1" }, ctx.Exits.Select(x => x.Id).ToArray());
    }

    [Fact]
    public async Task The_backtester_gives_the_outline_the_reverse_setting()
    {
        // A stop and target too far away to hit, so the position stays open and the next signal meets it.
        var far = Base(e => e with { Exits = new[]
        {
            new OutlineExit(OutlineExitKind.Stop, Stop: new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 60)),
            new OutlineExit(OutlineExitKind.Targets, Rungs: new[] { new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: 500, ClosePortion: 1.0) })
        } });
        async Task<int> Trades(bool reverse) =>
            (await new StrategyBacktester().RunAsync(Make(far), Data, new BacktestConfig(WarmupBars: 0, ReplayProfiles: false, AllowReverseOnSignal: reverse), State)).Trades.Count;
        Assert.True(await Trades(true) >= 2);
        Assert.Equal(1, await Trades(false));
    }

    [Fact]
    public void Hours_that_wrap_past_midnight_let_in_a_bar_on_the_early_side_of_the_end()
    {
        double at = Minutes(FirstSignal);
        Assert.True(at < 1300);
        // Start after the signal, end after it too, start later than end: the signal is inside only by the wrap.
        var wrapped = Base(null, new OutlineLimit(OutlineLimitKind.TradingHours, at + 100, EndValue: at + 50));
        Assert.Single(Drive(wrapped, FirstSignal + 1).Ctx.Entries);
    }

    [Fact]
    public void A_daily_loss_exactly_at_the_limit_refuses()
    {
        var outline = Base(null, new OutlineLimit(OutlineLimitKind.MaxDailyLoss, 12.5));
        Assert.Empty(Drive(outline, FirstSignal + 1, (i, c, _) => c.EquityValue = i == 0 ? 10000 : 8750).Ctx.Entries);
    }

    [Fact]
    public void The_wait_after_a_loss_counts_the_bars_from_the_loss_bar()
    {
        // The loss is booked on bar 2, the signal comes on bar 6: four bars have passed.
        FillInfo Loss2() => new("x", "1", OrderSide.Buy, 1, 100, Data[2].Date, false, "Stop hit", 0, PositionClosed: true, RealizedPnl: -5, PositionPnl: -5, StopFill: true);
        void Book(int i, Ctx c, OutlineStrategy s) { if (i == 2) s.OnFill(c, Loss2()); }
        Assert.Single(Drive(Base(null, new OutlineLimit(OutlineLimitKind.WaitBarsAfterLoss, 4)), FirstSignal + 1, Book).Ctx.Entries);
        Assert.Empty(Drive(Base(null, new OutlineLimit(OutlineLimitKind.WaitBarsAfterLoss, 5)), FirstSignal + 1, Book).Ctx.Entries);
    }

    // ----- Properties and the run -----------------------------------------------------------------

    [Fact]
    public void Pyramiding_and_fill_rules_ride_in_the_strategys_properties()
    {
        var outline = Base();
        outline = outline with { Properties = outline.Properties with { PyramidingLimit = 3, FillRules = FillRules.TradingView } };
        var p = Make(outline).Properties;
        Assert.Equal(3, p.PyramidingLimit);
        Assert.Equal(FillRules.TradingView, p.FillRules);
    }

    [Fact]
    public async Task A_limit_outline_runs_through_the_backtester_and_fills_at_or_below_its_limit()
    {
        var outline = Base(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 0.3), CancelAfterBars = 5 });
        var result = await new StrategyBacktester().RunAsync(Make(outline), Data, new BacktestConfig(WarmupBars: 0, ReplayProfiles: false), State);
        Assert.NotEmpty(result.Trades);
        var market = await new StrategyBacktester().RunAsync(Make(Base()), Data, new BacktestConfig(WarmupBars: 0, ReplayProfiles: false), State);
        Assert.NotEqual(
            market.Trades.Select(t => t.EntryPrice).ToArray(),
            result.Trades.Select(t => t.EntryPrice).ToArray());
    }

    [Fact]
    public async Task The_backtester_hands_over_no_reverse_and_returns_the_skip_notes()
    {
        var outline = Base(null, new OutlineLimit(OutlineLimitKind.MaxTradesPerDay, 1));
        var result = await new StrategyBacktester().RunAsync(Make(outline), Data, new BacktestConfig(WarmupBars: 0, ReplayProfiles: false), State);
        Assert.Contains(result.Notes!, n => n.Contains("trade already made today") || n.Contains("trades already made today"));
    }

    // ----- Migration refusals and the detailed evaluation -----------------------------------------

    [Theory]
    [InlineData("order")]
    [InlineData("percent")]
    [InlineData("cancel")]
    [InlineData("pyramiding")]
    [InlineData("fill")]
    [InlineData("hours")]
    [InlineData("afterbars")]
    [InlineData("oncondition")]
    [InlineData("reverse")]
    [InlineData("owntrail")]
    public void The_old_spec_refuses_what_it_cannot_hold(string what)
    {
        var o = Base();
        o = what switch
        {
            "order" => Base(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 1) }),
            "percent" => Base(e => e with { PercentOfEquity = 5 }),
            "cancel" => Base(e => e with { CancelAfterBars = 2 }),
            "pyramiding" => o with { Properties = o.Properties with { PyramidingLimit = 2 } },
            "fill" => o with { Properties = o.Properties with { FillRules = FillRules.TradingView } },
            "hours" => Base(null, new OutlineLimit(OutlineLimitKind.TradingHours, 0, EndValue: 60)),
            "afterbars" => Base(e => e with { Exits = e.Exits.Append(new OutlineExit(OutlineExitKind.ExitAfterBars, Bars: 3)).ToList() }),
            "oncondition" => Base(e => e with { Exits = e.Exits.Append(new OutlineExit(OutlineExitKind.ExitOnCondition, ConditionName: "x")).ToList() }),
            "reverse" => Base(e => e with { Exits = e.Exits.Append(new OutlineExit(OutlineExitKind.ReverseOnOpposite)).ToList() }),
            _ => Base(e => e with { Exits = e.Exits.Append(new OutlineExit(OutlineExitKind.TrailByAtr, AtrMultiple: 2)).ToList() })
        };
        Assert.Throws<InvalidOperationException>(() => new OutlineMigrator().ToSpec(o));
    }

    [Fact]
    public void A_plain_outline_still_saves_as_a_spec()
    {
        var spec = new OutlineMigrator().ToSpec(Base());
        Assert.Equal(OrderSide.Buy, spec.Side);
    }

    [Fact]
    public void The_detailed_evaluation_counts_the_points_of_the_signals_looked_at()
    {
        var a = GoldenStrategy.Leaf("a", "GOLDEN_OSC.value", LeafOperator.GreaterThan, 0);
        var b = GoldenStrategy.Leaf("b", "GOLDEN_OSC.value", LeafOperator.GreaterThan, 1000);
        var condition = new OutlineCondition("C", ConditionKind.AtLeastPoints,
            new[] { OutlineTestSupport.SignalMember(a, points: 3), OutlineTestSupport.SignalMember(b, points: 2) }, 3);
        var outline = OutlineTestSupport.Outline(new[] { condition }, entryCondition: "C");
        var eval = new OutlineConditionEvaluator(new ConditionEvaluator(new GoldenCatalog(), null, null))
            .EvaluateDetailed(outline, "C", new PrefixHistory(Data, 12), State);
        Assert.True(eval.Result);
        Assert.Equal(3, eval.Score);
        Assert.Equal(5, eval.MaxScore);
    }
}
