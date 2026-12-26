using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineStrategyTests
{
    private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

    private static Ohlcv Bar(int i, double open, double high, double low, double close) =>
        new(T0.AddHours(i), open, high, low, close, 10);

    private static StrategyResult RunE2E(string script, List<Ohlcv> bars,
        out PineStrategy strategy, double mintick = 0.01)
    {
        var created = PineStrategy.Create(script, new PineRuntimeOptions { MinTick = mintick });
        Assert.True(created.Strategy is not null,
            "problems: " + string.Join(" | ", created.Problems));
        strategy = created.Strategy!;
        var props = strategy.Properties;
        var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), new TerminalFillModel(), bars);
        var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
        for (int i = 0; i < bars.Count - 1; i++)
            runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, i));
        runner.Finish(bars[^1]);
        return runner.Result(props);
    }

    private static List<Ohlcv> Flat(int n, double price = 100) =>
        Enumerable.Range(0, n).Select(i => Bar(i, price, price + 1, price - 1, price)).ToList();

    private const string MarketEntry = """
        //@version=5
        strategy("M")
        if bar_index == 2
            strategy.entry("Long", strategy.long)
        """;

    [Fact]
    public void Market_entry_fills_at_the_next_open_and_runs_to_end_of_data()
    {
        // Bars: entry signal on bar 2; bar 3 opens 102 so the buy fills there at 102.
        // Bar 5 is the last bar, close 104: Finish closes the open trade at 104.
        // One trade: buy 1 at 102 on bar 3, sell at 104 on bar 5, profit 2 before costs (none here).
        var bars = new List<Ohlcv>
        {
            Bar(0, 100, 101, 99, 100),
            Bar(1, 100, 101, 99, 100),
            Bar(2, 100, 101, 99, 100),
            Bar(3, 102, 103, 101, 102),
            Bar(4, 102, 103, 101, 102),
            Bar(5, 102, 105, 101, 104),
        };
        var result = RunE2E(MarketEntry, bars, out _);

        var t = Assert.Single(result.Trades);
        Assert.Equal("Long", t.EntryId);
        Assert.Equal(OrderSide.Buy, t.Side);
        Assert.Equal(bars[3].Date, t.EntryTime);
        Assert.Equal(102, t.EntryPrice, 9);
        Assert.Equal(bars[5].Date, t.ExitTime);
        Assert.Equal(104, t.ExitPrice, 9);
        Assert.Equal(1, t.Quantity, 12);
        Assert.Equal(2, t.Pnl, 9);
        Assert.Equal("End of data", t.ExitReason);
    }

    [Fact]
    public void Limit_entry_waits_until_the_low_touches_the_limit()
    {
        // Bar 2 gives a buy limit at 99. Bar 3's low is 100, so nothing fills.
        // Bar 4 trades down to 98; the limit fills at 99. Last bar 5 closes 103, so profit is 4.
        var bars = new List<Ohlcv>
        {
            Bar(0, 100, 101, 99, 100),
            Bar(1, 100, 101, 99, 100),
            Bar(2, 100, 101, 99, 100),
            Bar(3, 100, 101, 100, 100),
            Bar(4, 100, 101, 98, 99),
            Bar(5, 100, 104, 99, 103),
        };
        const string script = """
            //@version=5
            strategy("L")
            if bar_index == 2
                strategy.entry("Lim", strategy.long, limit=99)
            """;
        var result = RunE2E(script, bars, out _);

        var t = Assert.Single(result.Trades);
        Assert.Equal(bars[4].Date, t.EntryTime);
        Assert.Equal(99, t.EntryPrice, 9);
        Assert.Equal(103, t.ExitPrice, 9);
        Assert.Equal(4, t.Pnl, 9);
    }

    [Fact]
    public void Stop_entry_waits_until_the_high_reaches_the_stop()
    {
        // Bar 2 gives a buy stop at 102. Bar 3's high reaches 102.5 so the stop fills at 102.
        // Last bar 5 closes 105, so profit is 3.
        var bars = new List<Ohlcv>
        {
            Bar(0, 100, 101, 99, 100),
            Bar(1, 100, 101, 99, 100),
            Bar(2, 100, 101, 99, 100),
            Bar(3, 100, 102.5, 99, 101),
            Bar(4, 101, 103, 100, 102),
            Bar(5, 102, 106, 101, 105),
        };
        const string script = """
            //@version=5
            strategy("S")
            if bar_index == 2
                strategy.entry("Stp", strategy.long, stop=102)
            """;
        var result = RunE2E(script, bars, out _);

        var t = Assert.Single(result.Trades);
        Assert.Equal(bars[3].Date, t.EntryTime);
        Assert.Equal(102, t.EntryPrice, 9);
        Assert.Equal(105, t.ExitPrice, 9);
        Assert.Equal(3, t.Pnl, 9);
    }

    [Fact]
    public void A_second_entry_while_a_position_is_open_is_skipped()
    {
        // Signals on bar 2 and bar 4. Bar 3 opens 102 and fills the first buy.
        // Bar 5 opens 103 while the first trade is still open, so the second entry is skipped.
        // Last bar 5 closes 104, so the one trade runs from 102 to 104 for a profit of 2.
        var bars = new List<Ohlcv>
        {
            Bar(0, 100, 101, 99, 100),
            Bar(1, 100, 101, 99, 100),
            Bar(2, 100, 101, 99, 100),
            Bar(3, 102, 103, 101, 102),
            Bar(4, 102, 103, 101, 102),
            Bar(5, 103, 105, 102, 104),
        };
        const string script = """
            //@version=5
            strategy("One")
            if bar_index == 2 or bar_index == 4
                strategy.entry("Long", strategy.long)
            """;
        var result = RunE2E(script, bars, out _);

        var t = Assert.Single(result.Trades);
        Assert.Equal(102, t.EntryPrice, 9);
        Assert.Equal(104, t.ExitPrice, 9);
        Assert.Contains(result.Notes, n => n.Contains("pyramiding limit") && n.Contains("Long"));
    }

    [Fact]
    public void Strategy_close_exits_at_the_next_open()
    {
        // Entry signal bar 2 fills at bar 3 open 102. Close signal on bar 4.
        // Last bar 5 opens 106: the close fills there at 106. Profit 4.
        var bars = new List<Ohlcv>
        {
            Bar(0, 100, 101, 99, 100),
            Bar(1, 100, 101, 99, 100),
            Bar(2, 100, 101, 99, 100),
            Bar(3, 102, 103, 101, 102),
            Bar(4, 102, 103, 101, 102),
            Bar(5, 106, 107, 105, 106),
        };
        const string script = """
            //@version=5
            strategy("C")
            if bar_index == 2
                strategy.entry("Long", strategy.long)
            if bar_index == 4
                strategy.close("Long")
            """;
        var result = RunE2E(script, bars, out _);

        var t = Assert.Single(result.Trades);
        Assert.Equal(102, t.EntryPrice, 9);
        Assert.Equal(bars[5].Date, t.ExitTime);
        Assert.Equal(106, t.ExitPrice, 9);
        Assert.Equal(4, t.Pnl, 9);
        Assert.Equal("Close entry(s) order Long", t.ExitReason);
    }

    [Fact]
    public void Strategy_close_all_exits_at_the_next_open()
    {
        // Same bars as the close test; close_all fills at bar 5's open 106.
        var bars = new List<Ohlcv>
        {
            Bar(0, 100, 101, 99, 100),
            Bar(1, 100, 101, 99, 100),
            Bar(2, 100, 101, 99, 100),
            Bar(3, 102, 103, 101, 102),
            Bar(4, 102, 103, 101, 102),
            Bar(5, 106, 107, 105, 106),
        };
        const string script = """
            //@version=5
            strategy("CA")
            if bar_index == 2
                strategy.entry("Long", strategy.long)
            if bar_index == 4
                strategy.close_all()
            """;
        var result = RunE2E(script, bars, out _);

        var t = Assert.Single(result.Trades);
        Assert.Equal(106, t.ExitPrice, 9);
        Assert.Equal("Close position order", t.ExitReason);
    }

    [Fact]
    public void Exit_with_only_a_stop_price_stops_out_on_the_stop()
    {
        // Market entry fills bar 3 at open 100. Stop at 98 is attached to the waiting entry.
        // Bar 3 stays above 98 (low 99). Bar 4's low reaches 97, so the stop fills at 98.
        // One trade: buy 100, sell 98, loss 2.
        var bars = new List<Ohlcv>
        {
            Bar(0, 100, 101, 99, 100),
            Bar(1, 100, 101, 99, 100),
            Bar(2, 100, 101, 99, 100),
            Bar(3, 100, 101, 99, 100),
            Bar(4, 100, 101, 97, 98),
            Bar(5, 98, 99, 97, 98),
        };
        const string script = """
            //@version=5
            strategy("Stp")
            if bar_index == 2
                strategy.entry("Long", strategy.long)
                strategy.exit("Stop", from_entry="Long", stop=98)
            """;
        var result = RunE2E(script, bars, out _);

        var t = Assert.Single(result.Trades);
        Assert.Equal(100, t.EntryPrice, 9);
        Assert.Equal(bars[4].Date, t.ExitTime);
        Assert.Equal(98, t.ExitPrice, 9);
        Assert.Equal(-2, t.Pnl, 9);
        Assert.Equal("Stop hit", t.ExitReason);
    }

    [Fact]
    public void Exit_with_only_a_profit_price_takes_profit_at_the_price()
    {
        // Market entry fills bar 3 at open 100. Target at 105 attached to the waiting entry.
        // Bar 3 high 101 misses it. Bar 4's high 106 reaches it, so it fills at 105.
        // One trade: buy 100, sell 105, profit 5.
        var bars = new List<Ohlcv>
        {
            Bar(0, 100, 101, 99, 100),
            Bar(1, 100, 101, 99, 100),
            Bar(2, 100, 101, 99, 100),
            Bar(3, 100, 101, 99, 100),
            Bar(4, 100, 106, 99, 105),
            Bar(5, 105, 106, 104, 105),
        };
        const string script = """
            //@version=5
            strategy("Tp")
            if bar_index == 2
                strategy.entry("Long", strategy.long)
                strategy.exit("Take", from_entry="Long", limit=105)
            """;
        var result = RunE2E(script, bars, out _);

        var t = Assert.Single(result.Trades);
        Assert.Equal(100, t.EntryPrice, 9);
        Assert.Equal(bars[4].Date, t.ExitTime);
        Assert.Equal(105, t.ExitPrice, 9);
        Assert.Equal(5, t.Pnl, 9);
    }

    [Theory]
    [InlineData("strategy.order(\"x\", strategy.long)", "strategy.order")]
    [InlineData("strategy.risk.max_cons_loss_days(3, \"\")", "strategy.risk.max_cons_loss_days")]
    [InlineData("strategy.convert_to_account(100)", "strategy.convert_to_account")]
    [InlineData("strategy.convert_to_symbol(100)", "strategy.convert_to_symbol")]
    public void Other_strategy_members_are_refused_by_name(string line, string name)
    {
        string script = "//@version=5\nstrategy(\"T\")\n" + line + "\n";
        var created = PineStrategy.Create(script, new PineRuntimeOptions { MinTick = 0.01 });
        Assert.Null(created.Strategy);
        Assert.Contains(created.Problems, p => p.Contains(name) && p.Contains("not available yet"));
    }

    [Theory]
    [InlineData("x = strategy.default_entry_qty(100)")]
    [InlineData("x = strategy.margin_liquidation_price")]
    [InlineData("x = strategy.opentrades.max_runup(0)")]
    [InlineData("x = strategy.closedtrades.max_drawdown_percent(0)")]
    [InlineData("x = strategy.closedtrades.profit_percent(0)")]
    [InlineData("x = strategy.opentrades.capital_held")]
    [InlineData("x = strategy.closedtrades.first_index")]
    [InlineData("x = strategy.avg_losing_trade_percent")]
    [InlineData("x = strategy.max_contracts_held_short")]
    [InlineData("x = strategy.account_currency")]
    public void The_strategy_statistics_are_accepted(string line)
    {
        string script = "//@version=6\nstrategy(\"T\")\n" + line + "\n";
        var created = PineStrategy.Create(script, new PineRuntimeOptions { MinTick = 0.01 });
        Assert.True(created.Strategy is not null, string.Join(" | ", created.Problems));
    }

    [Fact]
    public void Immediately_true_is_refused_at_check_time()
    {
        var created = PineStrategy.Create(
            "//@version=5\nstrategy(\"T\")\nstrategy.close(\"L\", immediately=true)\n",
            new PineRuntimeOptions { MinTick = 0.01 });
        Assert.Null(created.Strategy);
        Assert.Contains(created.Problems, p => p.Contains("immediately") && p.Contains("not available yet"));
    }

    [Fact]
    public void A_strategy_call_in_an_indicator_is_refused_at_check_time()
    {
        var created = PineStrategy.Create(
            "//@version=5\nindicator(\"I\")\nif bar_index == 1\n    strategy.entry(\"L\", strategy.long)\n",
            new PineRuntimeOptions { MinTick = 0.01 });
        Assert.Null(created.Strategy);
        Assert.NotEmpty(created.Problems);
    }

    [Fact]
    public void An_indicator_reading_a_strategy_value_is_not_runnable()
    {
        var bound = PineCompiler.Check("//@version=5\nindicator(\"I\")\nplot(strategy.position_size)\n");
        var runner = PineRunner.Create(bound, new PineRuntimeOptions { MinTick = 0.01 });

        Assert.Contains(runner.Unsupported, u => u.Name == "strategy.position_size");
    }

    [Fact]
    public void Bind_errors_are_returned_and_nothing_runs()
    {
        var created = PineStrategy.Create(
            "//@version=5\nstrategy(\"T\")\nplot(\"not a number\")\n",
            new PineRuntimeOptions { MinTick = 0.01 });
        Assert.Null(created.Strategy);
        Assert.NotEmpty(created.Problems);
    }

    [Fact]
    public void A_runtime_error_stops_and_is_kept_as_a_note()
    {
        const string script = """
            //@version=5
            strategy("T")
            if bar_index == 0
                strategy.exit("X", profit=10)
            """;
        var created = PineStrategy.Create(script, new PineRuntimeOptions { MinTick = double.NaN });
        Assert.NotNull(created.Strategy);
        var strategy = created.Strategy!;
        var ctx = new PineStrategyRuntimeOrderTests.RecordingContext();
        var bar = Bar(0, 100, 101, 99, 100);

        strategy.OnBar(ctx, new StrategyMarket(bar, new[] { bar }, WorkspaceState.Initial, 0));
        Assert.Single(strategy.Notes);
        Assert.Contains("profit", strategy.Notes[0]);
        Assert.Contains("tick size is not known", strategy.Notes[0]);
    }
}
