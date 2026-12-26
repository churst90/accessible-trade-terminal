using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests.PineScript.Host;

// A strategy runs each bar as a closing bar, which the runtime timed with the live update limit (100 ms).
// A pause of the machine on one bar stopped a backtest part way, so its trades depended on the load. The
// update limit is set to nothing here, so any bar timed by it stops at once: the backtest must still run
// every bar, timed by the history limit.
public class PineStrategyTimeLimitTests
{
    private const string Script = """
        //@version=6
        strategy("Every ten", initial_capital = 10000, default_qty_type = strategy.fixed, default_qty_value = 1)
        if bar_index % 10 == 0
            strategy.entry("L", strategy.long)
        if bar_index % 10 == 5
            strategy.close("L")
        """;

    private static List<Ohlcv> Rising(int count) => Enumerable.Range(0, count)
        .Select(i => new Ohlcv(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(i), 100 + i, 101.25 + i, 99.5 + i, 100.5 + i, 10))
        .ToList();

    [Fact]
    public void A_backtest_bar_is_not_held_to_the_live_update_limit()
    {
        var bars = Rising(60);
        var options = new PineRuntimeOptions
        {
            MinTick = 0.01,
            UpdateTimeBudget = TimeSpan.Zero,
        };
        var created = PineStrategy.Create(Script, options, FillRules.TradingView);
        var strategy = Assert.IsType<PineStrategy>(created.Strategy);
        var props = created.Properties ?? new StrategyProperties();
        var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), FillModels.For(props), bars, strategy.DayZone);
        var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
        for (int i = 0; i < bars.Count - 1; i++)
            runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, i));
        runner.Finish(bars[^1]);
        var run = runner.Result(props);

        Assert.DoesNotContain(strategy.Notes, n => n.Contains("took more than", StringComparison.Ordinal));
        Assert.Equal(6, run.Metrics.TotalSignals);
    }

    // The history limit holds each bar: a strategy given none stops on its first bar, however long the
    // live update limit is.
    [Fact]
    public void The_history_limit_still_stops_a_backtest()
    {
        var bars = Rising(60);
        var options = new PineRuntimeOptions
        {
            MinTick = 0.01,
            HistoryTimeBudget = TimeSpan.Zero,
            UpdateTimeBudget = TimeSpan.FromMinutes(1),
        };
        var created = PineStrategy.Create(Script, options, FillRules.TradingView);
        var strategy = Assert.IsType<PineStrategy>(created.Strategy);
        var props = created.Properties ?? new StrategyProperties();
        var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), FillModels.For(props), bars, strategy.DayZone);
        var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
        for (int i = 0; i < bars.Count - 1; i++)
            runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, i));
        runner.Finish(bars[^1]);
        var run = runner.Result(props);

        Assert.Contains("The script stopped on bar 0: one bar took more than 0 milliseconds.", strategy.Notes);
        Assert.Equal(0, run.Metrics.TotalSignals);
    }
}
