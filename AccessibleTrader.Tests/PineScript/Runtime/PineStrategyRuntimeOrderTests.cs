using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineStrategyRuntimeOrderTests
{
    internal sealed class RecordingContext : IStrategyContext
    {
        public readonly List<object> Calls = new();
        public EntryOrder? LastEntry => Calls.OfType<EntryOrder>().LastOrDefault();
        public ExitOrder? LastExit => Calls.OfType<ExitOrder>().LastOrDefault();
        public CloseOrder? LastClose => Calls.OfType<CloseOrder>().LastOrDefault();
        public List<string> Cancelled => Calls.OfType<CancelOrder>().Select(c => c.Id).ToList();
        public double PositionSize { get; set; }
        public double AveragePrice { get; set; }
        public double Equity { get; set; } = 10000;
        public double OpenProfit { get; set; }
        public int OpenTradeCount => OpenTrades.Count;
        public List<TradeInfo> OpenTradesList { get; } = new();
        public List<TradeInfo> ClosedTradesList { get; } = new();
        public IReadOnlyList<TradeInfo> OpenTrades => OpenTradesList;
        public IReadOnlyList<TradeInfo> ClosedTrades => ClosedTradesList;
        public StrategyProperties Properties { get; set; } = new(Capital: 10000);
        public void Entry(EntryOrder order) => Calls.Add(order);
        public void Exit(ExitOrder order) => Calls.Add(order);
        public void Close(CloseOrder order) => Calls.Add(order);
        public void Cancel(CancelOrder order) => Calls.Add(order);
        public void CloseAll(string? comment = null) => Calls.Add(new CloseAllCall(comment));
        public void SetRiskLimit(RiskLimit limit) => Calls.Add(limit);
        public sealed record CloseAllCall(string? Comment);
    }

    internal static PineRunner RunScript(string body, RecordingContext? context = null,
        double mintick = 0.01, int bars = 1, bool attach = true)
    {
        string source = "//@version=5\nstrategy(\"T\")\n" + body;
        var bound = PineCompiler.Check(source);
        Assert.True(bound.Diagnostics.Count == 0,
            string.Join(" | ", bound.Diagnostics.Select(d => $"line {d.Span.Line}: {d.Code} {d.Message}")));
        var runner = PineRunner.Create(bound, new PineRuntimeOptions { MinTick = mintick });
        Assert.Empty(runner.Unsupported);
        context ??= new RecordingContext();
        if (attach) runner.AttachStrategyContext(context);
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(bars));
        return runner;
    }

    [Fact]
    public void Entry_maps_every_argument()
    {
        var ctx = new RecordingContext();
        RunScript("""
            strategy.entry("Long", strategy.long, qty=3, limit=99.5, stop=98.5, oca_name="g", oca_type=strategy.oca.reduce, comment="go")
            """, ctx);

        var entry = Assert.Single(ctx.Calls.OfType<EntryOrder>());
        Assert.Equal("Long", entry.Id);
        Assert.Equal(OrderSide.Buy, entry.Side);
        Assert.Equal(3, entry.Quantity);
        Assert.Equal(99.5, entry.Limit);
        Assert.Equal(98.5, entry.Stop);
        Assert.Equal("g", entry.OcaGroup);
        Assert.Equal(OcaType.Reduce, entry.OcaType);
        Assert.Equal("go", entry.Comment);
        Assert.Equal(OrderKind.StopLimit, entry.Kind);
    }

    [Fact]
    public void Entry_short_and_defaults_are_mapped()
    {
        var ctx = new RecordingContext();
        RunScript("strategy.entry(\"Short\", strategy.short)", ctx);

        var entry = Assert.Single(ctx.Calls.OfType<EntryOrder>());
        Assert.Equal(OrderSide.Sell, entry.Side);
        Assert.Null(entry.Quantity);
        Assert.Null(entry.Limit);
        Assert.Null(entry.Stop);
        Assert.Null(entry.OcaGroup);
        Assert.Null(entry.Comment);
        Assert.Equal(OrderKind.Market, entry.Kind);
    }

    [Fact]
    public void Entry_na_limit_and_stop_are_absent()
    {
        var ctx = new RecordingContext();
        RunScript("float qty = na\nstrategy.entry(\"E\", strategy.long, qty=qty, limit=na, stop=na)", ctx);

        var entry = Assert.Single(ctx.Calls.OfType<EntryOrder>());
        Assert.Null(entry.Quantity);
        Assert.Null(entry.Limit);
        Assert.Null(entry.Stop);
    }

    [Fact]
    public void Entry_oca_none_makes_no_group()
    {
        var ctx = new RecordingContext();
        RunScript("strategy.entry(\"E\", strategy.long, oca_name=\"g\", oca_type=strategy.oca.none)", ctx);

        Assert.Null(Assert.Single(ctx.Calls.OfType<EntryOrder>()).OcaGroup);
    }

    [Fact]
    public void Entry_when_false_does_nothing()
    {
        var ctx = new RecordingContext();
        RunScript("strategy.entry(\"E\", strategy.long, when=false)", ctx);

        Assert.Empty(ctx.Calls);
    }

    [Fact]
    public void Exit_maps_prices_distances_trail_and_size()
    {
        var ctx = new RecordingContext();
        RunScript("""
            strategy.exit("X", from_entry="E", qty=2, qty_percent=40, profit=10, limit=110.5, loss=5, stop=95.5, trail_price=101, trail_points=20, trail_offset=7, oca_name="og", comment="out")
            """, ctx);

        var exit = Assert.Single(ctx.Calls.OfType<ExitOrder>());
        Assert.Equal("X", exit.Id);
        Assert.Equal("E", exit.FromEntry);
        Assert.Equal(2, exit.Quantity);
        Assert.Equal(0.4, exit.Portion, 12);
        Assert.Equal(0.10, exit.ProfitDistance!.Value, 12);
        Assert.Equal(110.5, exit.ProfitPrice);
        Assert.Equal(0.05, exit.LossDistance!.Value, 12);
        Assert.Equal(95.5, exit.LossPrice);
        Assert.Equal(101, exit.Trail!.ActivationPrice);
        Assert.Equal(0.20, exit.Trail.ActivationDistance!.Value, 12);
        Assert.Equal(0.07, exit.Trail.OffsetPrice!.Value, 12);
        Assert.Equal("og", exit.OcaGroup);
        Assert.Equal("out", exit.Comment);
        Assert.Equal(StopAdjustOnTp1.None, exit.AfterFirstTarget);
    }

    [Fact]
    public void Exit_defaults_use_full_portion_and_empty_from_entry()
    {
        var ctx = new RecordingContext();
        RunScript("strategy.exit(\"X\", stop=95)", ctx);

        var exit = Assert.Single(ctx.Calls.OfType<ExitOrder>());
        Assert.Equal("", exit.FromEntry);
        Assert.Equal(1.0, exit.Portion, 12);
        Assert.Null(exit.Quantity);
        Assert.Equal(95, exit.LossPrice);
        Assert.Null(exit.ProfitPrice);
    }

    [Fact]
    public void Exit_with_no_level_does_nothing()
    {
        var ctx = new RecordingContext();
        RunScript("strategy.exit(\"X\", from_entry=\"E\", qty=2)", ctx);
        Assert.Empty(ctx.Calls);
    }

    [Fact]
    public void Exit_tick_argument_without_mintick_is_a_runtime_sentence()
    {
        var runner = RunScript("strategy.exit(\"X\", profit=10)", mintick: double.NaN);
        Assert.NotNull(runner.Error);
        Assert.Contains("profit", runner.Error!.Message);
        Assert.Contains("tick size is not known", runner.Error.Message);
    }

    [Fact]
    public void Close_maps_defaults_and_explicit_values()
    {
        var ctx = new RecordingContext();
        RunScript("""
            strategy.close("Long")
            strategy.close("Short", comment="bye", qty=2, qty_percent=25)
            """, ctx);

        var closes = ctx.Calls.OfType<CloseOrder>().ToList();
        Assert.Equal(2, closes.Count);
        Assert.Equal("close Long", closes[0].Id);
        Assert.Equal(1.0, closes[0].Portion, 12);
        Assert.Null(closes[0].Quantity);
        Assert.Equal("Close entry(s) order Long", closes[0].Reason);
        Assert.Equal("Long", closes[0].FromEntry);
        Assert.Equal("close Short", closes[1].Id);
        Assert.Equal(0.25, closes[1].Portion, 12);
        Assert.Equal(2, closes[1].Quantity);
        Assert.Equal("bye", closes[1].Reason);
        Assert.Equal("Short", closes[1].FromEntry);
    }

    [Fact]
    public void Close_all_maps_comment()
    {
        var ctx = new RecordingContext();
        RunScript("strategy.close_all()\nstrategy.close_all(\"done\")", ctx);
        var calls = ctx.Calls.OfType<RecordingContext.CloseAllCall>().ToList();
        Assert.Equal(2, calls.Count);
        // TradingView's own name for the exit when the script gives none (probe p4).
        Assert.Equal("Close position order", calls[0].Comment);
        Assert.Equal("done", calls[1].Comment);
    }

    [Fact]
    public void Close_and_close_all_immediately_true_are_runtime_refusals()
    {
        var r1 = RunScript("strategy.close(\"L\", immediately=true)");
        Assert.NotNull(r1.Error);
        Assert.Contains("immediately", r1.Error!.Message);
        Assert.Contains("not available yet", r1.Error.Message);
        var r2 = RunScript("strategy.close_all(immediately=true)");
        Assert.NotNull(r2.Error);
        Assert.Contains("immediately", r2.Error!.Message);
    }

    [Fact]
    public void Cancel_and_cancel_all_map_ids_in_order()
    {
        var ctx = new RecordingContext();
        RunScript("""
            strategy.entry("A", strategy.long)
            strategy.entry("B", strategy.long)
            strategy.exit("X", from_entry="A", stop=95)
            strategy.cancel("B")
            strategy.cancel_all()
            """, ctx);

        Assert.Equal(new[] { "B", "A", "B", "X" }, ctx.Cancelled);
    }

    [Fact]
    public void When_false_on_cancel_close_and_exit_does_nothing()
    {
        var ctx = new RecordingContext();
        RunScript("""
            strategy.exit("X", from_entry="E", stop=95, when=false)
            strategy.close("E", when=false)
            strategy.close_all(when=false)
            strategy.cancel("E", when=false)
            strategy.cancel_all(when=false)
            """, ctx);
        Assert.Empty(ctx.Calls);
    }

    [Fact]
    public void A_strategy_call_without_a_context_is_a_sentence_not_a_crash()
    {
        var runner = RunScript("strategy.entry(\"E\", strategy.long)", attach: false);
        Assert.NotNull(runner.Error);
        Assert.Contains("can only be used in a strategy script", runner.Error!.Message);
    }
}
