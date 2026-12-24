using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>
/// Pine <c>strategy.*</c> scripts run end to end through the step 4 broker: pyramiding, brackets in
/// ticks, trails, stop-limit entries, one-cancels-all groups, exits waiting on an entry, the
/// TradingView path, commission kinds and closing one entry of several. Every expected number is
/// worked out by hand from the bars in the test.
/// </summary>
public class PineStrategyEndToEndTests
{
    private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

    private static Ohlcv Bar(int i, double open, double high, double low, double close) =>
        new(T0.AddHours(i), open, high, low, close, 10);

    /// <summary>Open and close 100, high 101, low 99.</summary>
    private static Ohlcv Flat(int i) => Bar(i, 100, 101, 99, 100);

    /// <summary>A quiet bar at 100 that reaches no level a test sets (high 100.5, low 99.5).</summary>
    private static Ohlcv Quiet(int i) => Bar(i, 100, 100.5, 99.5, 100);

    private static StrategyResult Run(string script, List<Ohlcv> bars,
        FillRules rules = FillRules.Terminal, double mintick = 0.01)
    {
        var created = PineStrategy.Create(script, new PineRuntimeOptions { MinTick = mintick }, rules);
        Assert.True(created.Strategy is not null, "problems: " + string.Join(" | ", created.Problems));
        var strategy = created.Strategy!;
        var props = strategy.Properties;
        var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), FillModels.For(props), bars);
        var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
        for (int i = 0; i < bars.Count - 1; i++)
            runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, i));
        runner.Finish(bars[^1]);
        Assert.Empty(strategy.Notes);
        return runner.Result(props);
    }

    [Fact]
    public void Pyramiding_two_holds_two_entries_with_the_same_id_and_skips_the_third()
    {
        // "Long" is given on bars 1, 2 and 3 and fills at the next open (100). The limit of 2 lets
        // the bar 2 and bar 3 fills stand and skips the bar 4 one. close_all on bar 5 fills at bar
        // 6's open, closing both.
        const string script = """
            //@version=5
            strategy("P", pyramiding=2)
            if bar_index >= 1 and bar_index <= 3
                strategy.entry("Long", strategy.long)
            if bar_index == 5
                strategy.close_all()
            """;
        var bars = Enumerable.Range(0, 8).Select(Flat).ToList();

        var result = Run(script, bars);

        Assert.Equal(2, result.Trades.Count);
        Assert.All(result.Trades, t => Assert.Equal("Long", t.EntryId));
        Assert.Equal(new[] { bars[2].Date, bars[3].Date }, result.Trades.Select(t => t.EntryTime));
        Assert.All(result.Trades, t => Assert.Equal(bars[6].Date, t.ExitTime));
        Assert.Contains(result.Notes, n => n.Contains("pyramiding limit 2"));
    }

    [Fact]
    public void A_bracket_in_ticks_is_measured_from_the_fill_and_the_target_fills()
    {
        // Fill at 100 on bar 2. profit=150 and loss=100 ticks of 0.01: target 101.5, stop 99.
        // Bar 2 reaches neither; bar 3's high 101.6 reaches the target and its low 99.6 not the stop.
        const string script = """
            //@version=5
            strategy("B")
            if bar_index == 1
                strategy.entry("Long", strategy.long)
                strategy.exit("x", "Long", profit=150, loss=100)
            """;
        var bars = new List<Ohlcv> { Flat(0), Flat(1), Quiet(2), Bar(3, 100, 101.6, 99.6, 101), Quiet(4) };

        var t = Assert.Single(Run(script, bars).Trades);

        Assert.Equal(100, t.EntryPrice, 9);
        Assert.Equal(bars[3].Date, t.ExitTime);
        Assert.Equal(101.5, t.ExitPrice, 9);
        Assert.Equal("x", t.ExitId);
        Assert.Equal(1.5, t.Pnl, 9);
    }

    [Fact]
    public void A_bracket_written_in_price_over_mintick_is_that_price_distance()
    {
        // The portable form: profit=1.5 / syminfo.mintick is 1.5 whatever the tick. With a tick of
        // 0.25 the target is 101.5 and the stop 99 as in the test above.
        const string script = """
            //@version=5
            strategy("BM")
            if bar_index == 1
                strategy.entry("Long", strategy.long)
            strategy.exit("x", "Long", profit=1.5 / syminfo.mintick, loss=1 / syminfo.mintick)
            """;
        var bars = new List<Ohlcv> { Flat(0), Flat(1), Quiet(2), Bar(3, 100, 101.6, 99.6, 101), Quiet(4) };

        var t = Assert.Single(Run(script, bars, mintick: 0.25).Trades);

        Assert.Equal(bars[3].Date, t.ExitTime);
        Assert.Equal(101.5, t.ExitPrice, 9);
    }

    [Theory]
    // Bar 3 opens at 101, nearer its high (101.6) than its low (98.8), and reaches both the target
    // 101.5 and the stop 99. TradingView's path goes to the high first, so the target fills; the
    // Terminal rules take the stop when one bar reaches both.
    [InlineData(FillRules.TradingView, 101.5)]
    [InlineData(FillRules.Terminal, 99.0)]
    public void A_bar_that_reaches_both_bracket_legs_follows_the_rules(FillRules rules, double exitPrice)
    {
        const string script = """
            //@version=5
            strategy("Path")
            if bar_index == 1
                strategy.entry("Long", strategy.long)
                strategy.exit("x", "Long", profit=150, loss=100)
            """;
        var bars = new List<Ohlcv> { Flat(0), Flat(1), Quiet(2), Bar(3, 101, 101.6, 98.8, 100), Quiet(4) };

        var t = Assert.Single(Run(script, bars, rules).Trades);

        Assert.Equal(bars[3].Date, t.ExitTime);
        Assert.Equal(exitPrice, t.ExitPrice, 9);
    }

    [Fact]
    public void A_trail_activates_at_its_points_and_stops_one_offset_behind_the_best_high()
    {
        // Fill at 100 on bar 2. trail_points=100 activates at 101, trail_offset=50 trails 0.5
        // behind. Bar 3 reaches 102: the stop becomes 101.5 at the bar's end. Bar 4 opens at 101.8
        // and its low 101 reaches 101.5, which fills at the stop.
        const string script = """
            //@version=5
            strategy("T")
            if bar_index == 1
                strategy.entry("Long", strategy.long)
                strategy.exit("t", "Long", trail_points=100, trail_offset=50)
            """;
        var bars = new List<Ohlcv>
        {
            Flat(0), Flat(1), Quiet(2), Bar(3, 100, 102, 99.8, 101.8), Bar(4, 101.8, 101.9, 101, 101.2), Quiet(5),
        };

        var t = Assert.Single(Run(script, bars).Trades);

        Assert.Equal(bars[4].Date, t.ExitTime);
        Assert.Equal(101.5, t.ExitPrice, 9);
        Assert.Equal("Trailing stop hit", t.ExitReason);
    }

    [Fact]
    public void A_trail_given_again_on_every_bar_keeps_the_best_price_it_has_seen()
    {
        // The usual Pine form: strategy.exit is called on every bar with the same id. Each call
        // replaces the order, but the trail keeps running: same bars and the same exit as above.
        // Replacing used to start the trail over each bar, so it never fired.
        const string script = """
            //@version=5
            strategy("T2")
            if bar_index == 1
                strategy.entry("Long", strategy.long)
            strategy.exit("t", "Long", trail_points=100, trail_offset=50)
            """;
        var bars = new List<Ohlcv>
        {
            Flat(0), Flat(1), Quiet(2), Bar(3, 100, 102, 99.8, 101.8), Bar(4, 101.8, 101.9, 101, 101.2), Quiet(5),
        };

        var t = Assert.Single(Run(script, bars).Trades);

        Assert.Equal(bars[4].Date, t.ExitTime);
        Assert.Equal(101.5, t.ExitPrice, 9);
        Assert.Equal("Trailing stop hit", t.ExitReason);
    }

    [Theory]
    // The TradingView path walks the trail point by point. Bar 3 opens at 100.2, nearer its low
    // (100) than its high (102), so the path is 100.2, 100, 102, 101.4: 102 is the best, the stop
    // becomes 101.5 and the close at 101.4 crosses it on the same bar. Under the Terminal rules the
    // stop moves at the bar's end and bar 4's low 101 fills it.
    [InlineData(FillRules.TradingView, 3)]
    [InlineData(FillRules.Terminal, 4)]
    public void A_trail_given_on_every_bar_fires_under_each_rule_set(FillRules rules, int exitBar)
    {
        const string script = """
            //@version=5
            strategy("T3")
            if bar_index == 1
                strategy.entry("Long", strategy.long)
            strategy.exit("t", "Long", trail_points=100, trail_offset=50)
            """;
        var bars = new List<Ohlcv>
        {
            Flat(0), Flat(1), Quiet(2), Bar(3, 100.2, 102, 100, 101.4), Bar(4, 101.6, 101.7, 101, 101.2), Quiet(5),
        };

        var t = Assert.Single(Run(script, bars, rules).Trades);

        Assert.Equal(bars[exitBar].Date, t.ExitTime);
        Assert.Equal(101.5, t.ExitPrice, 9);
    }

    [Fact]
    public void A_stop_limit_entry_waits_for_its_stop_and_fills_there()
    {
        // Stop 101, limit 101.2. Bar 2 stays below the stop. Bar 3's high 101.5 reaches it; the
        // stop price is inside the limit, so the entry fills at 101 on bar 3.
        const string script = """
            //@version=5
            strategy("SL")
            if bar_index == 1
                strategy.entry("Long", strategy.long, stop=101, limit=101.2)
            """;
        var bars = new List<Ohlcv> { Flat(0), Flat(1), Quiet(2), Bar(3, 100, 101.5, 99.8, 101), Quiet(4) };

        var t = Assert.Single(Run(script, bars).Trades);

        Assert.Equal(bars[3].Date, t.EntryTime);
        Assert.Equal(101, t.EntryPrice, 9);
    }

    [Fact]
    public void A_stop_limit_entry_whose_stop_fired_rests_as_a_limit_on_later_bars()
    {
        // Stop 101, limit 100.5. Bar 2's high 101.2 fires the stop but its low 100.8 stays above
        // the limit, so the limit rests. Bar 3 does not reach the stop again (high 100.9); its low
        // 100.4 reaches the resting limit, which fills at 100.5.
        const string script = """
            //@version=5
            strategy("SLR")
            if bar_index == 1
                strategy.entry("Long", strategy.long, stop=101, limit=100.5)
            """;
        var bars = new List<Ohlcv>
        {
            Flat(0), Flat(1), Bar(2, 101, 101.2, 100.8, 101), Bar(3, 100.8, 100.9, 100.4, 100.6), Quiet(4),
        };

        var t = Assert.Single(Run(script, bars).Trades);

        Assert.Equal(bars[3].Date, t.EntryTime);
        Assert.Equal(100.5, t.EntryPrice, 9);
    }

    [Fact]
    public void An_oca_cancel_group_lets_only_the_first_entry_fill()
    {
        // A breakout pair: buy stop 101.5 and sell stop 98.5 in one cancel group. Bar 2 reaches
        // 101.5 and the sell stop is cancelled, so bar 3 reaching 98 fills nothing.
        const string script = """
            //@version=5
            strategy("OCA")
            if bar_index == 1
                strategy.entry("Up", strategy.long, stop=101.5, oca_name="g", oca_type=strategy.oca.cancel)
                strategy.entry("Dn", strategy.short, stop=98.5, oca_name="g", oca_type=strategy.oca.cancel)
            """;
        var bars = new List<Ohlcv> { Flat(0), Flat(1), Bar(2, 100, 101.8, 99.5, 101), Bar(3, 101, 101.5, 98, 99), Quiet(4) };

        var t = Assert.Single(Run(script, bars).Trades);

        Assert.Equal("Up", t.EntryId);
        Assert.Equal(101.5, t.EntryPrice, 9);
    }

    [Fact]
    public void An_oca_reduce_group_shrinks_the_other_entry_by_what_filled()
    {
        // Buy limits at 99.5 (qty 1) and 99 (qty 2) in one reduce group. Bar 2's low 99.4 fills
        // the first; the second shrinks to 1 and fills at 99 on bar 3.
        const string script = """
            //@version=5
            strategy("R", pyramiding=2)
            if bar_index == 1
                strategy.entry("A", strategy.long, qty=1, limit=99.5, oca_name="g", oca_type=strategy.oca.reduce)
                strategy.entry("B", strategy.long, qty=2, limit=99, oca_name="g", oca_type=strategy.oca.reduce)
            """;
        var bars = new List<Ohlcv> { Flat(0), Flat(1), Bar(2, 100, 100.5, 99.4, 100), Bar(3, 100, 100.5, 98.9, 100), Quiet(4) };

        var trades = Run(script, bars).Trades;

        Assert.Equal(2, trades.Count);
        Assert.Equal(("A", 1.0, 99.5), (trades[0].EntryId, trades[0].Quantity, trades[0].EntryPrice));
        Assert.Equal(("B", 1.0, 99.0), (trades[1].EntryId, trades[1].Quantity, trades[1].EntryPrice));
    }

    [Fact]
    public void An_exit_given_while_its_entry_waits_is_measured_from_the_entry_fill()
    {
        // The limit entry at 99.5 fills on bar 2. loss=50 ticks is 0.5 below that fill: 99. Bar 2
        // is the fill bar and does not stop out (Terminal rules); bar 3's low 98.9 does, at 99.
        const string script = """
            //@version=5
            strategy("W")
            if bar_index == 1
                strategy.entry("Long", strategy.long, limit=99.5)
                strategy.exit("x", "Long", loss=50)
            """;
        var bars = new List<Ohlcv> { Flat(0), Flat(1), Bar(2, 100, 100.5, 99.4, 100), Bar(3, 100, 100.5, 98.9, 99.5), Quiet(4) };

        var t = Assert.Single(Run(script, bars).Trades);

        Assert.Equal(99.5, t.EntryPrice, 9);
        Assert.Equal(bars[3].Date, t.ExitTime);
        Assert.Equal(99, t.ExitPrice, 9);
        Assert.Equal(-0.5, t.Pnl, 9);
    }

    [Theory]
    // Two units bought at 100 and sold at 100: the only cost is commission on both fills.
    // percent 0.1: 0.2 a side. cash_per_contract 2: 4 a side. cash_per_order 3: 3 a side.
    [InlineData("strategy.commission.percent", 0.1, 0.4)]
    [InlineData("strategy.commission.cash_per_contract", 2, 8)]
    [InlineData("strategy.commission.cash_per_order", 3, 6)]
    public void Each_commission_kind_is_charged_on_entry_and_exit(string kind, double value, double total)
    {
        string script = $"""
            //@version=5
            strategy("C", initial_capital=10000, default_qty_value=2, commission_type={kind}, commission_value={value})
            if bar_index == 1
                strategy.entry("Long", strategy.long)
            if bar_index == 2
                strategy.close("Long")
            """;
        var bars = Enumerable.Range(0, 5).Select(Flat).ToList();

        var result = Run(script, bars);

        var t = Assert.Single(result.Trades);
        Assert.Equal(2, t.Quantity, 9);
        Assert.Equal(10000 - total, result.Equity[^1].Equity, 9);
    }

    [Fact]
    public void Closing_one_entry_by_id_leaves_the_other_open()
    {
        // "A" and "B" both fill at bar 2's open. strategy.close("A") on bar 3 fills at bar 4's
        // open; "B" runs to the end of the data.
        const string script = """
            //@version=5
            strategy("Two", pyramiding=2)
            if bar_index == 1
                strategy.entry("A", strategy.long)
                strategy.entry("B", strategy.long)
            if bar_index == 3
                strategy.close("A")
            """;
        var bars = Enumerable.Range(0, 7).Select(Flat).ToList();

        var trades = Run(script, bars).Trades;

        Assert.Equal(2, trades.Count);
        var a = Assert.Single(trades, t => t.EntryId == "A");
        var b = Assert.Single(trades, t => t.EntryId == "B");
        Assert.Equal(bars[4].Date, a.ExitTime);
        Assert.Equal("close A", a.ExitId);
        Assert.Equal(bars[^1].Date, b.ExitTime);
    }
}
