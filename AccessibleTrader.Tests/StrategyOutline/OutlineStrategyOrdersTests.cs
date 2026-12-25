using AccessibleTrader.Sdk.Enums;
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
        public void SetRiskLimit(RiskLimit limit) { }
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
        bool allowReverse = true, SameSideSignal sameSide = SameSideSignal.CloseAndReopen,
        IReadOnlyList<Ohlcv>? data = null, WorkspaceState? state = null)
    {
        data ??= Data;
        state ??= State;
        var strategy = Make(outline);
        strategy.UseRunSettings(allowReverse, sameSide);
        strategy.Initialize(Array.Empty<Ohlcv>(), state, new Dictionary<string, object>());
        var ctx = new Ctx();
        for (int i = 0; i < bars; i++)
        {
            ctx.Bar = i;
            before?.Invoke(i, ctx, strategy);
            var history = new PrefixHistory(data, i + 1);
            strategy.OnBar(ctx, new StrategyMarket(data[i], history, state, i));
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

    private static StrategyOutline TwoEntries()
    {
        var outline = Base();
        var first = outline.Entries[0];
        var down = new OutlineCondition("Down", ConditionKind.AllOf,
            new[] { OutlineTestSupport.SignalMember(GoldenStrategy.Leaf("dn", "GOLDEN_OSC.value", LeafOperator.CrossesBelow, 50)) });
        return outline with
        {
            Conditions = outline.Conditions.Append(down).ToList(),
            Entries = new[]
            {
                first,
                new OutlineEntry(2, "Short", OrderSide.Sell, "Down", first.Exits)
            }
        };
    }

    [Fact]
    public void Several_entries_each_give_their_own_orders_under_their_own_ids()
    {
        var (ctx, _) = Drive(TwoEntries(), 30);
        Assert.Contains(ctx.Entries, e => e.Id == "1" && e.Side == OrderSide.Buy);
        Assert.Contains(ctx.Entries, e => e.Id == "2" && e.Side == OrderSide.Sell);
        Assert.Contains(ctx.Exits, x => x.Id == "2-stop" && x.FromEntry == "2");
    }

    [Fact]
    public void An_opposite_entry_follows_the_runs_reverse_on_signal_setting()
    {
        void Hold(int i, Ctx c, OutlineStrategy _)
        {
            c.Position = 1;
            c.Open = new() { Open("1", OrderSide.Buy, 5) };
        }
        var (without, noteStrategy) = Drive(TwoEntries(), 36, Hold, allowReverse: false);
        Assert.DoesNotContain(without.Entries, e => e.Id == "2");
        Assert.Contains(noteStrategy.RunNotes, n => n.Contains("Entry 2 was skipped") && n.Contains("reversing on a signal is off"));

        // On is the default: the broker's own reversal closes the long and opens the short.
        var (with, withStrategy) = Drive(TwoEntries(), 36, Hold);
        Assert.Contains(with.Entries, e => e.Id == "2" && e.Side == OrderSide.Sell);
        Assert.DoesNotContain(withStrategy.RunNotes, n => n.Contains("Entry 2 was skipped"));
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

    // ----- The market's own clock (14.10 item 18) -----------------------------------------------

    /// <summary>The golden bars with new times: bar <see cref="FirstSignal"/> (the first signal) starts at signalBarUtc, 15 minutes apart.</summary>
    private static IReadOnlyList<Ohlcv> OnClock(DateTime signalBarUtc)
    {
        var start = DateTime.SpecifyKind(signalBarUtc, DateTimeKind.Utc).AddMinutes(-15 * FirstSignal);
        return Data.Select((b, i) => b with { Date = start.AddMinutes(15 * i) }).ToArray();
    }

    private static WorkspaceState In(MarketType market) => State with { SelectedMarketType = market };

    private static bool Enters(StrategyOutline outline, DateTime signalBarUtc, MarketType market) =>
        Drive(outline, FirstSignal + 1, data: OnClock(signalBarUtc), state: In(market)).Ctx.Entries.Any();

    private static StrategyOutline NineThirtyToFour() =>
        Base(null, new OutlineLimit(OutlineLimitKind.TradingHours, 9 * 60 + 30, EndValue: 16 * 60));

    private static DateTime Utc(int y, int mo, int d, int h, int mi) => new(y, mo, d, h, mi, 0, DateTimeKind.Utc);

    private static bool NewYorkKnown => AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern != TimeZoneInfo.Utc;

    [Fact]
    public void A_stock_run_reads_the_hours_on_new_york_time_across_the_spring_change()
    {
        if (!NewYorkKnown) return;
        var o = NineThirtyToFour();
        // Friday 12 March 2027 is still winter time (UTC-5), Monday 15 March is summer time (UTC-4).
        Assert.False(Enters(o, Utc(2027, 3, 12, 14, 15), MarketType.Stock));   // 09:15 in New York
        Assert.True(Enters(o, Utc(2027, 3, 12, 14, 30), MarketType.Stock));    // 09:30
        Assert.False(Enters(o, Utc(2027, 3, 12, 13, 30), MarketType.Stock));   // 08:30 New York (the UTC clock would say 13:30, inside)
        Assert.False(Enters(o, Utc(2027, 3, 15, 13, 15), MarketType.Stock));   // 09:15
        Assert.True(Enters(o, Utc(2027, 3, 15, 13, 30), MarketType.Stock));    // 09:30
        Assert.True(Enters(o, Utc(2027, 3, 15, 19, 45), MarketType.Stock));    // 15:45
        Assert.False(Enters(o, Utc(2027, 3, 15, 20, 0), MarketType.Stock));    // 16:00 is out
        Assert.True(Enters(o, Utc(2027, 3, 12, 20, 45), MarketType.Stock));    // 15:45 winter time
        Assert.False(Enters(o, Utc(2027, 3, 12, 21, 0), MarketType.Stock));    // 16:00 winter time
    }

    [Fact]
    public void A_stock_run_reads_the_hours_on_new_york_time_across_the_autumn_change()
    {
        if (!NewYorkKnown) return;
        var o = NineThirtyToFour();
        // Friday 5 November 2027 is summer time (UTC-4), Monday 8 November is winter time (UTC-5).
        Assert.True(Enters(o, Utc(2027, 11, 5, 13, 30), MarketType.Stock));    // 09:30
        Assert.False(Enters(o, Utc(2027, 11, 5, 13, 15), MarketType.Stock));   // 09:15
        Assert.False(Enters(o, Utc(2027, 11, 8, 13, 30), MarketType.Stock));   // 08:30
        Assert.True(Enters(o, Utc(2027, 11, 8, 14, 30), MarketType.Stock));    // 09:30
        Assert.False(Enters(o, Utc(2027, 11, 8, 21, 0), MarketType.Stock));    // 16:00
        Assert.True(Enters(o, Utc(2027, 11, 8, 20, 45), MarketType.Stock));    // 15:45
    }

    [Theory]
    [InlineData(MarketType.Index)]
    [InlineData(MarketType.Options)]
    [InlineData(MarketType.Futures)]
    [InlineData(MarketType.Bonds)]
    public void The_other_exchange_markets_use_new_york_time_too(MarketType market)
    {
        if (!NewYorkKnown) return;
        Assert.False(Enters(NineThirtyToFour(), Utc(2027, 3, 12, 13, 30), market));
        Assert.True(Enters(NineThirtyToFour(), Utc(2027, 3, 12, 14, 30), market));
    }

    [Theory]
    [InlineData(MarketType.Crypto)]
    [InlineData(MarketType.Forex)]
    public void A_crypto_or_forex_run_reads_the_hours_on_UTC_in_summer_and_winter(MarketType market)
    {
        var o = NineThirtyToFour();
        foreach (var day in new[] { (2027, 3, 12), (2027, 3, 15), (2027, 11, 5), (2027, 11, 8) })
        {
            Assert.False(Enters(o, Utc(day.Item1, day.Item2, day.Item3, 9, 15), market));
            Assert.True(Enters(o, Utc(day.Item1, day.Item2, day.Item3, 9, 30), market));
            Assert.True(Enters(o, Utc(day.Item1, day.Item2, day.Item3, 13, 30), market));
            Assert.False(Enters(o, Utc(day.Item1, day.Item2, day.Item3, 16, 0), market));
        }
    }

    [Fact]
    public void Hours_past_midnight_work_on_new_york_time()
    {
        if (!NewYorkKnown) return;
        var o = Base(null, new OutlineLimit(OutlineLimitKind.TradingHours, 20 * 60, EndValue: 2 * 60));   // 20:00 to 02:00
        Assert.True(Enters(o, Utc(2027, 3, 16, 1, 30), MarketType.Stock));     // 21:30 summer time, 15 March
        Assert.True(Enters(o, Utc(2027, 3, 15, 5, 30), MarketType.Stock));     // 01:30 summer time
        Assert.False(Enters(o, Utc(2027, 3, 15, 18, 0), MarketType.Stock));    // 14:00
        Assert.True(Enters(o, Utc(2027, 3, 13, 2, 30), MarketType.Stock));     // 21:30 winter time, 12 March
    }

    [Fact]
    public void A_host_can_name_the_clock_itself()
    {
        if (!NewYorkKnown) return;
        var data = OnClock(Utc(2027, 3, 12, 13, 30));
        var outline = NineThirtyToFour();
        // A crypto chart state, but the host says New York.
        var (ctx, _) = Drive(outline, FirstSignal + 1, (i, c, s) => { if (i == 0) s.UseClock(AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern); },
            data: data, state: In(MarketType.Crypto));
        // Initialize ran before UseClock, so the clock the host named is the one that reads the bars.
        Assert.Empty(ctx.Entries);
    }

    [Fact]
    public void The_clock_is_the_markets_and_UTC_when_nothing_says()
    {
        var crypto = Make(Base());
        crypto.Initialize(Array.Empty<Ohlcv>(), In(MarketType.Crypto), new Dictionary<string, object>());
        Assert.Equal(TimeZoneInfo.Utc, crypto.Clock);
        if (!NewYorkKnown) return;
        var stock = Make(Base());
        stock.Initialize(Array.Empty<Ohlcv>(), In(MarketType.Stock), new Dictionary<string, object>());
        Assert.Equal(AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern, stock.Clock);
    }

    [Fact]
    public void Clearing_the_hosts_clock_goes_back_to_the_markets()
    {
        if (!NewYorkKnown) return;
        var crypto = Make(Base());
        crypto.Initialize(Array.Empty<Ohlcv>(), In(MarketType.Crypto), new Dictionary<string, object>());
        crypto.UseClock(AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern);
        Assert.Equal(AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern, crypto.Clock);
        crypto.UseClock(null);
        Assert.Equal(TimeZoneInfo.Utc, crypto.Clock);
    }

    private static FillInfo EnteredAt(DateTime t) => new("e", "1", OrderSide.Buy, 1, 100, t, true, "", 0);

    private static bool EntersWithOneTradeToday(DateTime fillUtc, DateTime signalBarUtc, MarketType market) =>
        Drive(Base(null, new OutlineLimit(OutlineLimitKind.MaxTradesPerDay, 1)), FirstSignal + 1,
            (i, c, s) => { if (i == 3) s.OnFill(c, EnteredAt(fillUtc)); },
            data: OnClock(signalBarUtc), state: In(market)).Ctx.Entries.Any();

    [Fact]
    public void Trades_a_day_counts_the_new_york_day_for_a_stock_run()
    {
        if (!NewYorkKnown) return;
        // Winter: 18:30 and 20:30 on 8 November are one New York day, though the UTC day turns between them.
        Assert.False(EntersWithOneTradeToday(Utc(2027, 11, 8, 23, 30), Utc(2027, 11, 9, 1, 30), MarketType.Stock));
        // 23:30 on 8 November and 00:30 on 9 November are two New York days inside one UTC day.
        Assert.True(EntersWithOneTradeToday(Utc(2027, 11, 9, 4, 30), Utc(2027, 11, 9, 5, 30), MarketType.Stock));
        // Summer time began on 14 March: 22:30 EST on the 13th and 04:30 EDT on the 14th are two days.
        Assert.True(EntersWithOneTradeToday(Utc(2027, 3, 14, 3, 30), Utc(2027, 3, 14, 8, 30), MarketType.Stock));
        // Summer: 20:30 EDT and 23:30 EDT on 15 March are one day (UTC turns between them).
        Assert.False(EntersWithOneTradeToday(Utc(2027, 3, 16, 0, 30), Utc(2027, 3, 16, 3, 30), MarketType.Stock));
        // The day after summer time began, midnight is at 04:00 UTC: 03:30 UTC and 04:30 UTC on the 15th are two days.
        Assert.True(EntersWithOneTradeToday(Utc(2027, 3, 15, 3, 0), Utc(2027, 3, 15, 4, 30), MarketType.Stock));
    }

    [Fact]
    public void Trades_a_day_counts_the_UTC_day_for_a_crypto_run()
    {
        Assert.True(EntersWithOneTradeToday(Utc(2027, 11, 8, 23, 30), Utc(2027, 11, 9, 1, 30), MarketType.Crypto));
        Assert.False(EntersWithOneTradeToday(Utc(2027, 11, 9, 4, 30), Utc(2027, 11, 9, 5, 30), MarketType.Crypto));
        Assert.False(EntersWithOneTradeToday(Utc(2027, 3, 15, 3, 0), Utc(2027, 3, 15, 4, 30), MarketType.Crypto));
    }

    /// <summary>Equity 10000 on the first three bars, 9000 from the fourth on; limit 5 percent.</summary>
    private static bool EntersAfterTenPercentFallOnBar3(DateTime signalBarUtc, MarketType market) =>
        Drive(Base(null, new OutlineLimit(OutlineLimitKind.MaxDailyLoss, 5)), FirstSignal + 1,
            (i, c, _) => c.EquityValue = i < 3 ? 10000 : 9000,
            data: OnClock(signalBarUtc), state: In(market)).Ctx.Entries.Any();

    [Fact]
    public void The_daily_loss_day_turns_at_new_york_midnight_for_a_stock_run()
    {
        if (!NewYorkKnown) return;
        // Bars run 04:15 to 05:45 UTC on 9 November: New York midnight (05:00 UTC in winter) falls at bar 3,
        // so the day starts at 9000 and nothing was lost today.
        Assert.True(EntersAfterTenPercentFallOnBar3(Utc(2027, 11, 9, 5, 45), MarketType.Stock));
        // Summer time: midnight is at 04:00 UTC on 15 March, bar 3 of 03:15..04:45.
        Assert.True(EntersAfterTenPercentFallOnBar3(Utc(2027, 3, 15, 4, 45), MarketType.Stock));
        // The same bars on a fixed winter offset would still be on the old day at the signal: bars 0 to 2 are 03:15 to 03:45 UTC
        // and the day turns at 04:00 UTC, so a signal at 04:45 UTC is on the new day. Here midnight is later than the signal.
        Assert.False(EntersAfterTenPercentFallOnBar3(Utc(2027, 3, 15, 3, 45), MarketType.Stock));
    }

    [Fact]
    public void The_daily_loss_day_turns_at_UTC_midnight_for_a_crypto_run()
    {
        // The same bars: all one UTC day, so the day started at 10000 and 10 percent is lost.
        Assert.False(EntersAfterTenPercentFallOnBar3(Utc(2027, 11, 9, 5, 45), MarketType.Crypto));
        Assert.False(EntersAfterTenPercentFallOnBar3(Utc(2027, 3, 15, 4, 45), MarketType.Crypto));
        // UTC midnight falls at bar 3 (23:15..00:45 around 16 March 00:00): the new day starts at 9000.
        Assert.True(EntersAfterTenPercentFallOnBar3(Utc(2027, 3, 16, 0, 45), MarketType.Crypto));
    }

    // ----- Entries with no stop run (14.10 item 16) ----------------------------------------------

    private static StrategyOutline TargetOnly(double percent = 1.0) => Base(e => e with
    {
        Exits = new[] { new OutlineExit(OutlineExitKind.Targets, Rungs: new[] { new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: percent, ClosePortion: 1.0) }) }
    });

    [Fact]
    public void A_target_only_entry_runs_and_gives_a_target_and_no_stop()
    {
        var (ctx, strategy) = Drive(TargetOnly(), FirstSignal + 1);
        var entry = Assert.Single(ctx.Entries);
        Assert.Equal(2, entry.Quantity);
        Assert.Equal(new[] { "1-tp1" }, ctx.Exits.Select(x => x.Id).ToArray());
        Assert.Equal(Data[FirstSignal].Close * 1.01, Assert.Single(ctx.Exits).ProfitPrice!.Value, 6);
        Assert.Null(ctx.Exits.Single().LossPrice);
        Assert.DoesNotContain(strategy.RunNotes, n => n.Contains("not run") || n.Contains("not was run"));
    }

    [Fact]
    public async Task A_target_only_entry_closes_at_its_target_through_the_backtester()
    {
        var result = await new StrategyBacktester().RunAsync(Make(TargetOnly()), Data, new BacktestConfig(WarmupBars: 0, ReplayProfiles: false), State);
        Assert.NotEmpty(result.Trades);
        var hit = result.Trades.Where(t => t.ExitReason.StartsWith("TP rung hit")).ToList();
        Assert.NotEmpty(hit);
        Assert.All(hit, t => Assert.True(t.ExitPrice > t.EntryPrice && t.PnL > 0));
        Assert.All(result.Trades, t => Assert.Null(t.StopPrice));
    }

    [Fact]
    public void An_exit_after_bars_only_entry_runs_with_no_exit_orders_and_closes_after_its_bars()
    {
        var outline = Base(e => e with { Exits = new[] { new OutlineExit(OutlineExitKind.ExitAfterBars, Bars: 3) } });
        var (ctx, _) = Drive(outline, FirstSignal + 1);
        Assert.Single(ctx.Entries);
        Assert.Empty(ctx.Exits);

        var (later, _) = Drive(outline, 20, (i, c, _) =>
        {
            if (i >= 8) { c.Position = 1; c.Open = new() { Open("1", OrderSide.Buy, 7) }; }
        });
        var close = later.Orders.First(o => o.Order is CloseOrder { Id: "1-bars" });
        Assert.Equal(10, close.Bar);
    }

    [Fact]
    public async Task An_exit_after_bars_only_entry_closes_every_trade_after_that_many_bars_in_a_backtest()
    {
        var outline = Base(e => e with { Exits = new[] { new OutlineExit(OutlineExitKind.ExitAfterBars, Bars: 3) } });
        var result = await new StrategyBacktester().RunAsync(Make(outline), Data, new BacktestConfig(WarmupBars: 0, ReplayProfiles: false), State);
        Assert.NotEmpty(result.Trades);
        Assert.All(result.Trades.Where(t => t.ExitTime != null && t.ExitReason.Contains("3 bars")), t =>
            Assert.Equal(4 * 15, (t.ExitTime!.Value - t.EntryTime).TotalMinutes, 6));
        Assert.Contains(result.Trades, t => t.ExitReason.Contains("3 bars"));
    }

    [Fact]
    public void A_stop_only_entry_with_no_targets_runs()
    {
        var outline = Base(e => e with { Exits = new[] { e.Exits.First(x => x.Kind == OutlineExitKind.Stop) } });
        var (ctx, _) = Drive(outline, FirstSignal + 1);
        Assert.Single(ctx.Entries);
        Assert.Equal(new[] { "1-stop" }, ctx.Exits.Select(x => x.Id).ToArray());
    }

    [Fact]
    public void The_minimum_reward_to_risk_does_not_refuse_an_entry_with_no_stop()
    {
        var outline = Base(e => e with
        {
            Exits = new[] { new OutlineExit(OutlineExitKind.Targets, Rungs: new[] { new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: 1.0, ClosePortion: 1.0) }) }
        }, new OutlineLimit(OutlineLimitKind.MinRewardRisk, 50));
        var (ctx, strategy) = Drive(outline, FirstSignal + 1);
        Assert.Single(ctx.Entries);
        Assert.DoesNotContain(strategy.RunNotes, n => n.Contains("reward to risk"));
    }

    [Fact]
    public void A_risk_sized_entry_with_no_stop_gives_nothing_and_does_not_throw()
    {
        var outline = Base(e => e with
        {
            Size = new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.01),
            Exits = new[] { new OutlineExit(OutlineExitKind.ExitAfterBars, Bars: 3) }
        });
        var (ctx, strategy) = Drive(outline, FirstSignal + 1);
        Assert.Empty(ctx.Entries);
        Assert.Contains(strategy.RunNotes, n => n.Contains("the size came to zero"));
    }

    [Fact]
    public void The_resolver_works_out_a_plan_with_no_stop_and_invents_none()
    {
        var plan = new RiskPlan(new StopSource(StopSourceKind.PercentOfPrice),
            new[] { new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: 2.0, ClosePortion: 1.0) },
            new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 3), new EntryTrigger(), 5.0, StopAdjustOnTp1.None, 10000);
        var history = new PrefixHistory(Data, FirstSignal + 1);
        var resolver = new RiskPlanResolver(null);

        var noStop = resolver.ResolveOpen(plan, OrderSide.Buy, history, State, null, hasStop: false, hasTargets: true, out _);
        Assert.NotNull(noStop);
        Assert.True(double.IsNaN(noStop!.StopPrice));
        Assert.Equal(3, noStop.Quantity);
        Assert.Equal(Data[FirstSignal].Close * 1.02, Assert.Single(noStop.TpPrices), 6);   // the 5 to 1 gate does not apply

        var neither = resolver.ResolveOpen(plan, OrderSide.Buy, history, State, null, hasStop: false, hasTargets: false, out _);
        Assert.NotNull(neither);
        Assert.Empty(neither!.TpPrices);

        var risky = plan with { Sizing = new PositionSizing(SizingMode.FixedRiskCash, RiskCash: 100) };
        Assert.Equal(0, resolver.ResolveOpen(risky, OrderSide.Buy, history, State, null, hasStop: false, hasTargets: true, out _)!.Quantity);

        var multiple = plan with { TpLadder = new[] { new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 2.0, ClosePortion: 1.0) } };
        Assert.Null(resolver.ResolveOpen(multiple, OrderSide.Buy, history, State, null, hasStop: false, hasTargets: true, out _));

        // With both, it is exactly the plain resolve.
        var plain = resolver.Resolve(plan with { Stop = new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 1.0), MinRewardRiskRatio = 0.1 }, OrderSide.Buy, history, State, null, out _);
        var open = resolver.ResolveOpen(plan with { Stop = new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 1.0), MinRewardRiskRatio = 0.1 }, OrderSide.Buy, history, State, null, true, true, out _);
        Assert.Equal(plain!.StopPrice, open!.StopPrice);
        Assert.Equal(plain.RewardRiskRatio, open.RewardRiskRatio);
    }

    [Fact]
    public void The_old_spec_refuses_an_entry_with_no_stop_and_says_so()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new OutlineMigrator().ToSpec(TargetOnly()));
        Assert.Contains("needs a stop", ex.Message);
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
