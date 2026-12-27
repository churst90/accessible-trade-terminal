using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests.PineScript.Host;

// The Strategies window's Pine Script tab: strategies saved beside the imported scripts and libraries,
// and a backtest of the source in the box over the chart's bars.
public class PineStrategyListTests
{
    private const string Breakout = """
        //@version=6
        strategy("Breakout")
        if close > open
            strategy.entry("L", strategy.long)
        """;

    private const string NoTitle = """
        //@version=6
        strategy()
        strategy.entry("L", strategy.long)
        """;

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private static PineScriptStore NewStore(string? dir = null) => new(new Paths(dir ?? TestTemp.NewDir("att-pine-strategies-")));

    [Fact]
    public void A_saved_strategy_is_named_from_its_strategy_line_and_found_after_a_restart()
    {
        string dir = TestTemp.NewDir("att-pine-strategies-");
        var first = new PineStrategyLibrary(NewStore(dir));
        var saved = first.Save(null, Breakout);
        Assert.True(saved.Ok, saved.Error);
        Assert.False(saved.Updated);
        Assert.Equal("Breakout", saved.Record!.Name);

        var again = new PineStrategyLibrary(NewStore(dir)).Strategies;
        var only = Assert.Single(again);
        Assert.Equal(saved.Record.Id, only.Id);
        Assert.Equal(Breakout, only.Source);
    }

    [Fact]
    public void Saving_over_a_saved_strategy_keeps_its_id_and_takes_the_new_title()
    {
        var lib = new PineStrategyLibrary(NewStore());
        var first = lib.Save(null, Breakout).Record!;
        var second = lib.Save(first.Id, Breakout.Replace("\"Breakout\"", "\"Breakout fast\""));
        Assert.True(second.Updated);
        Assert.Equal(first.Id, second.Record!.Id);
        Assert.Equal("Breakout fast", Assert.Single(lib.Strategies).Name);
    }

    [Fact]
    public void A_strategy_with_no_title_is_numbered_and_keeps_its_number_when_saved_again()
    {
        var lib = new PineStrategyLibrary(NewStore());
        var one = lib.Save(null, NoTitle).Record!;
        var two = lib.Save(null, NoTitle).Record!;
        Assert.Equal("Untitled strategy 1", one.Name);
        Assert.Equal("Untitled strategy 2", two.Name);
        Assert.Equal("Untitled strategy 1", lib.Save(one.Id, NoTitle + "\n").Record!.Name);
    }

    [Theory]
    [InlineData("", "Paste a Pine strategy first.")]
    [InlineData("//@version=6\nindicator(\"I\")\nplot(close)\n", "This is not a strategy script")]
    [InlineData("//@version=6\nstrategy(\"S\"\n", "Line ")]
    public void What_is_not_a_strategy_is_not_saved_and_says_why(string source, string start)
    {
        var lib = new PineStrategyLibrary(NewStore());
        var result = lib.Save(null, source);
        Assert.False(result.Ok);
        Assert.StartsWith(start, result.Error);
        Assert.Empty(lib.Strategies);
    }

    [Fact]
    public void Deleting_removes_it_and_tells_the_window()
    {
        var lib = new PineStrategyLibrary(NewStore());
        int changes = 0;
        lib.Changed += () => changes++;
        var saved = lib.Save(null, Breakout).Record!;
        Assert.True(lib.Delete(saved.Id));
        Assert.False(lib.Delete(saved.Id));
        Assert.Empty(lib.Strategies);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Two_strategies_with_the_same_title_are_told_apart_by_a_number()
    {
        var lib = new PineStrategyLibrary(NewStore());
        lib.Save(null, Breakout);
        lib.Save(null, Breakout.Replace("\"Breakout\"", "\"breakout\""));
        lib.Save(null, NoTitle);
        Assert.Equal(new[] { "Breakout", "breakout (2)", "Untitled strategy 1" }, PineStrategyLibrary.DisplayNames(lib.Strategies));
    }

    [Fact]
    public void Strategies_scripts_and_libraries_share_the_file_without_losing_each_other()
    {
        var store = NewStore();
        var now = new DateTime(2026, 12, 26, 0, 0, 0, DateTimeKind.Utc);
        Assert.True(store.Save(new[] { new PineScriptRecord("ABCD1234", "Plain", "//@version=6\nindicator(\"Plain\")\nplot(close)\n", now, now) }));
        Assert.True(store.SaveLibraries(new[] { new PineLibraryRecord("cody", "MathLib", 1, "//@version=6\nlibrary(\"MathLib\")\n", now, now) }));
        var lib = new PineStrategyLibrary(store);
        Assert.True(lib.Save(null, Breakout).Ok);

        Assert.True(store.Save(new[] { new PineScriptRecord("ABCD1234", "Plain 2", "x", now, now) }));
        Assert.True(store.SaveLibraries(Array.Empty<PineLibraryRecord>()));
        Assert.Single(store.LoadStrategies());
        Assert.Equal("Plain 2", Assert.Single(store.Load()).Name);

        Assert.True(store.SaveStrategies(Array.Empty<PineStrategyRecord>()));
        Assert.Single(store.Load());
    }

    [Fact]
    public void A_file_from_before_strategies_were_saved_reads_as_none()
    {
        string dir = TestTemp.NewDir("att-pine-strategies-");
        File.WriteAllText(Path.Combine(dir, PineScriptStore.FileName),
            """{"Version":1,"Scripts":[{"Id":"ABCD1234","Name":"Plain","Source":"x","AddedUtc":"2026-12-01T00:00:00Z","UpdatedUtc":"2026-12-01T00:00:00Z"}]}""");
        var store = NewStore(dir);
        Assert.Empty(store.LoadStrategies());
        Assert.Single(store.Load());
    }

    // ----- backtest -----

    // Bar i opens at 100 + i and closes at 100.5 + i, so every bar is up and every price is a
    // quarter or half: the tick the bars show is 0.01 (two decimals for 100.25).
    private static List<Ohlcv> Rising(int count) => Enumerable.Range(0, count)
        .Select(i => new Ohlcv(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(i), 100 + i, 101.25 + i, 99.5 + i, 100.5 + i, 10))
        .ToList();

    // Enters on bars 0, 10, 20, ... and closes on bars 5, 15, 25, ...: each order fills at the next
    // bar's open, so each trade buys at 101 + 10k and sells at 106 + 10k, 5 points on one contract.
    // (A version 6 strategy otherwise sizes at 100 percent of equity, which these rising bars cannot
    // afford under TradingView's rules: the next open is above the close the size was worked from.)
    private const string Every10 = """
        //@version=6
        strategy("Every ten", initial_capital = 10000, default_qty_type = strategy.fixed, default_qty_value = 1)
        if bar_index % 10 == 0
            strategy.entry("L", strategy.long)
        if bar_index % 10 == 5
            strategy.close("L")
        """;

    [Fact]
    public void A_backtest_runs_the_script_over_the_bars_and_says_what_it_found()
    {
        var outcome = PineStrategyBacktest.Run(Every10, Rising(60), "1h", FillRules.TradingView);
        Assert.True(outcome.Ok, outcome.Message + string.Join("; ", outcome.Problems));
        var r = outcome.Report!;
        Assert.Equal(6, r.Metrics.TotalSignals);
        Assert.Equal(30, r.Metrics.TotalPnL, 6);
        Assert.Equal(6, r.Trades.Count);
        Assert.Equal(101, r.Trades[0].EntryPrice, 6);
        Assert.Equal(106, r.Trades[0].ExitPrice!.Value, 6);
        Assert.True(double.IsNaN(r.ProfitFactor));
        Assert.Equal(60, r.BarsUsed);
        Assert.Equal(0.01, r.Mintick, 12);
        Assert.Equal(FillRules.TradingView, r.RulesUsed);
        Assert.Equal("Backtest complete. 6 trades, 100.0 percent profitable, net profit 30.00, maximum drawdown 0.0 percent, as TradingView measures it.",
            outcome.Message);
    }

    [Fact]
    public void A_script_that_cannot_run_gives_its_problems_and_no_report()
    {
        var outcome = PineStrategyBacktest.Run("//@version=6\nindicator(\"I\")\nplot(close)\n", Rising(20), "1h", FillRules.TradingView);
        Assert.False(outcome.Ok);
        Assert.StartsWith("The strategy cannot run:", outcome.Message);
        Assert.NotEmpty(outcome.Problems);
    }

    [Fact]
    public void A_backtest_needs_bars()
    {
        var outcome = PineStrategyBacktest.Run(Every10, Rising(1), "1h", FillRules.TradingView);
        Assert.False(outcome.Ok);
        Assert.Equal("Load chart data first.", outcome.Message);
    }

    [Fact]
    public void The_summary_says_loss_and_one_trade_plainly()
    {
        var m = new StrategyMetrics(1, 0, 0, 0.0612, -12.5, 0);
        Assert.Equal("1 trade, 0.0 percent profitable, net loss 12.50, maximum drawdown 6.1 percent including open trades.",
            PineStrategyBacktest.Summary(m));
        Assert.Equal("0 trades, net profit 0.00, maximum drawdown 0.0 percent including open trades.",
            PineStrategyBacktest.Summary(new StrategyMetrics(0, 0, 0, 0, 0, 0)));
    }

    [Theory]
    [InlineData(new[] { 100.0, 101.0 }, 1.0)]
    [InlineData(new[] { 100.0, 100.25 }, 0.01)]
    [InlineData(new[] { 0.30000000000000004, 1.0 }, 0.1)]
    [InlineData(new[] { 0.00012345, 1.0 }, 0.00000001)]
    public void The_tick_is_the_smallest_step_the_prices_show(double[] prices, double tick)
    {
        var bars = prices.Select((p, i) => new Ohlcv(new DateTime(2026, 1, 1).AddHours(i), p, p, p, p, 1)).ToList();
        Assert.Equal(tick, PineStrategyBacktest.EstimateMintick(bars), 15);
    }

    [Fact]
    public void Bars_with_no_usable_price_give_no_tick()
    {
        var bars = new List<Ohlcv> { new(new DateTime(2026, 1, 1), 0, 0, 0, 0, 0), new(new DateTime(2026, 1, 1, 1, 0, 0), double.NaN, double.NaN, double.NaN, double.NaN, 0) };
        Assert.True(double.IsNaN(PineStrategyBacktest.EstimateMintick(bars)));
    }
}
