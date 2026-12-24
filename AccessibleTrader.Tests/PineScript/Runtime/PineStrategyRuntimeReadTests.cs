using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;
using static AccessibleTrader.Tests.PineStrategyRuntimeOrderTests;

namespace AccessibleTrader.Tests;

public class PineStrategyRuntimeReadTests
{
    private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

    private static double[] Plot(PineRunner runner, string title) =>
        runner.Plots.First(p => p.Title == title).Values.ToArray();

    private static double Last(PineRunner runner, string title) => Plot(runner, title)[^1];

    [Fact]
    public void Position_variables_read_the_context()
    {
        var ctx = new RecordingContext
        {
            PositionSize = -2.5,
            AveragePrice = 101.25,
        };
        ctx.OpenTradesList.Add(new TradeInfo("Short", OrderSide.Sell, 2.5, 101.25, T0));
        var runner = RunScript("""
            plot(strategy.position_size, "size")
            plot(strategy.position_avg_price, "avg")
            plot(strategy.position_entry_name == "Short" ? 1 : 0, "name")
            """, ctx);

        Assert.Equal(-2.5, Last(runner, "size"));
        Assert.Equal(101.25, Last(runner, "avg"));
        Assert.Equal(1, Last(runner, "name"));
    }

    [Fact]
    public void Average_price_is_na_when_flat_and_entry_name_is_empty()
    {
        var runner = RunScript("""
            plot(strategy.position_avg_price, "avg")
            plot(strategy.position_entry_name == "" ? 1 : 0, "name")
            """, new RecordingContext());
        Assert.True(double.IsNaN(Last(runner, "avg")));
        Assert.Equal(1, Last(runner, "name"));
    }

    [Fact]
    public void Equity_netprofit_and_openprofit_are_mapped()
    {
        var ctx = new RecordingContext { Equity = 10500, OpenProfit = 200 };
        ctx.Properties = new StrategyProperties(Capital: 10000);
        var runner = RunScript("""
            plot(strategy.equity, "equity")
            plot(strategy.netprofit, "net")
            plot(strategy.openprofit, "open")
            plot(strategy.initial_capital, "capital")
            """, ctx);

        Assert.Equal(10700, Last(runner, "equity"));
        Assert.Equal(500, Last(runner, "net"));
        Assert.Equal(200, Last(runner, "open"));
        Assert.Equal(10000, Last(runner, "capital"));
    }

    [Fact]
    public void Trade_counts_and_gross_totals_come_from_closed_trades()
    {
        var ctx = new RecordingContext();
        ctx.ClosedTradesList.Add(new TradeInfo("a", OrderSide.Buy, 1, 100, T0, 110, T0, 10));
        ctx.ClosedTradesList.Add(new TradeInfo("b", OrderSide.Buy, 1, 100, T0, 90, T0, -5));
        ctx.ClosedTradesList.Add(new TradeInfo("c", OrderSide.Buy, 1, 100, T0, 100, T0, 0));
        var runner = RunScript("""
            plot(strategy.opentrades, "open")
            plot(strategy.closedtrades, "closed")
            plot(strategy.wintrades, "win")
            plot(strategy.losstrades, "loss")
            plot(strategy.eventrades, "even")
            plot(strategy.grossprofit, "gp")
            plot(strategy.grossloss, "gl")
            """, ctx);

        Assert.Equal(0, Last(runner, "open"));
        Assert.Equal(3, Last(runner, "closed"));
        Assert.Equal(1, Last(runner, "win"));
        Assert.Equal(1, Last(runner, "loss"));
        Assert.Equal(1, Last(runner, "even"));
        Assert.Equal(10, Last(runner, "gp"));
        Assert.Equal(5, Last(runner, "gl"));
    }

    [Fact]
    public void Closed_trade_functions_return_each_field()
    {
        var ctx = new RecordingContext();
        ctx.ClosedTradesList.Add(new TradeInfo(
            "Long", OrderSide.Buy, 2, 100, T0, 110, T0.AddHours(1), 20,
            Commission: 1.5, EntryBarIndex: 3, ExitBarIndex: 4,
            ExitId: "TP", EntryComment: "in", ExitComment: "out"));
        ctx.ClosedTradesList.Add(new TradeInfo("Short", OrderSide.Sell, 3, 120, T0, 110, T0.AddHours(2), 30));
        var runner = RunScript("""
            plot(strategy.closedtrades.entry_id(0) == "Long" ? 1 : 0, "id")
            plot(strategy.closedtrades.entry_price(0), "ep")
            plot(strategy.closedtrades.entry_time(0), "et")
            plot(strategy.closedtrades.entry_bar_index(0), "eb")
            plot(strategy.closedtrades.entry_comment(0) == "in" ? 1 : 0, "ec")
            plot(strategy.closedtrades.exit_id(0) == "TP" ? 1 : 0, "xi")
            plot(strategy.closedtrades.exit_price(0), "xp")
            plot(strategy.closedtrades.exit_time(0), "xt")
            plot(strategy.closedtrades.exit_bar_index(0), "xb")
            plot(strategy.closedtrades.exit_comment(0) == "out" ? 1 : 0, "xc")
            plot(strategy.closedtrades.profit(0), "pr")
            plot(strategy.closedtrades.size(0), "sz")
            plot(strategy.closedtrades.size(1), "sz2")
            plot(strategy.closedtrades.commission(0), "cm")
            """, ctx);

        Assert.Equal(1, Last(runner, "id"));
        Assert.Equal(100, Last(runner, "ep"));
        Assert.Equal(new DateTimeOffset(T0).ToUnixTimeMilliseconds(), Last(runner, "et"));
        Assert.Equal(3, Last(runner, "eb"));
        Assert.Equal(1, Last(runner, "ec"));
        Assert.Equal(1, Last(runner, "xi"));
        Assert.Equal(110, Last(runner, "xp"));
        Assert.Equal(new DateTimeOffset(T0.AddHours(1)).ToUnixTimeMilliseconds(), Last(runner, "xt"));
        Assert.Equal(4, Last(runner, "xb"));
        Assert.Equal(1, Last(runner, "xc"));
        Assert.Equal(20, Last(runner, "pr"));
        Assert.Equal(2, Last(runner, "sz"));
        Assert.Equal(-3, Last(runner, "sz2"));
        Assert.Equal(1.5, Last(runner, "cm"));
    }

    [Fact]
    public void Open_trade_functions_return_each_field_and_signed_size()
    {
        var ctx = new RecordingContext { PositionSize = -3 };
        ctx.OpenTradesList.Add(new TradeInfo("Short", OrderSide.Sell, 3, 110, T0, Commission: 2,
            EntryBarIndex: 5, EntryComment: "short"));
        var runner = RunScript("""
            plot(strategy.opentrades.size(0), "sz")
            plot(strategy.opentrades.entry_id(0) == "Short" ? 1 : 0, "id")
            plot(strategy.opentrades.entry_price(0), "ep")
            plot(strategy.opentrades.entry_bar_index(0), "eb")
            plot(strategy.opentrades.entry_comment(0) == "short" ? 1 : 0, "ec")
            plot(strategy.opentrades.commission(0), "cm")
            """, ctx);

        Assert.Equal(-3, Last(runner, "sz"));
        Assert.Equal(1, Last(runner, "id"));
        Assert.Equal(110, Last(runner, "ep"));
        Assert.Equal(5, Last(runner, "eb"));
        Assert.Equal(1, Last(runner, "ec"));
        Assert.Equal(2, Last(runner, "cm"));
    }

    [Fact]
    public void Out_of_range_trade_index_returns_na()
    {
        var ctx = new RecordingContext();
        ctx.ClosedTradesList.Add(new TradeInfo("a", OrderSide.Buy, 1, 100, T0, 110, T0, 10));
        var runner = RunScript("""
            plot(strategy.closedtrades.entry_price(5), "price")
            plot(strategy.closedtrades.size(-1), "neg")
            plot(strategy.closedtrades.entry_id(9) == na ? 1 : 0, "str")
            plot(strategy.closedtrades.profit(9), "profit")
            """, ctx);

        Assert.True(double.IsNaN(Last(runner, "price")));
        Assert.True(double.IsNaN(Last(runner, "neg")));
        Assert.Equal(1, Last(runner, "str"));
        Assert.True(double.IsNaN(Last(runner, "profit")));
    }

    [Fact]
    public void Max_drawdown_and_runup_are_tracked_from_equity_at_each_bar()
    {
        var ctx = new RecordingContext();
        string source = "//@version=5\nstrategy(\"T\")\nplot(strategy.max_drawdown, \"dd\")\nplot(strategy.max_runup, \"ru\")\n";
        var bound = PineCompiler.Check(source);
        var runner = PineRunner.Create(bound, new PineRuntimeOptions { MinTick = 0.01 });
        runner.AttachStrategyContext(ctx);
        var bars = PineRuntimeTestSupport.MakeBars(3);

        ctx.Equity = 10000;
        runner.RunHistory(new[] { bars[0] });
        ctx.Equity = 9000;
        runner.CloseBar(bars[1]);
        ctx.Equity = 12000;
        runner.CloseBar(bars[2]);

        var dd = Plot(runner, "dd");
        var ru = Plot(runner, "ru");
        Assert.Equal(0, dd[0]);
        Assert.Equal(1000, dd[1]);
        Assert.Equal(1000, dd[2]);
        Assert.Equal(0, ru[0]);
        Assert.Equal(0, ru[1]);
        Assert.Equal(3000, ru[2]);
    }

    [Fact]
    public void Strategy_constants_are_available()
    {
        var ctx = new RecordingContext();
        var runner = RunScript("""
            plot(strategy.long == strategy.long ? 1 : 0, "l")
            plot(strategy.cash == "cash" ? 1 : 0, "c")
            plot(strategy.oca.reduce == "reduce" ? 1 : 0, "o")
            """, ctx);
        Assert.Equal(1, Last(runner, "l"));
        Assert.Equal(1, Last(runner, "c"));
        Assert.Equal(1, Last(runner, "o"));
    }

    [Fact]
    public void Open_trade_profit_is_signed_by_side_from_the_bar_close()
    {
        // One bar: close 100 (MakeBars). Long 2 from 90 with 1 commission: (100 - 90) * 2 - 1 = 19.
        // Short 3 from 110 with 2 commission: (110 - 100) * 3 - 2 = 28.
        var ctx = new RecordingContext();
        ctx.OpenTradesList.Add(new TradeInfo("L", OrderSide.Buy, 2, 90, T0, Commission: 1));
        ctx.OpenTradesList.Add(new TradeInfo("S", OrderSide.Sell, 3, 110, T0, Commission: 2));
        var runner = RunScript("""
            plot(strategy.opentrades.profit(0), "l")
            plot(strategy.opentrades.profit(1), "s")
            """, ctx);

        Assert.Equal(19, Last(runner, "l"), 9);
        Assert.Equal(28, Last(runner, "s"), 9);
    }
}
