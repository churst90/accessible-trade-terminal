using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests.PineScript.Host;

// One drawdown number per run (Cody, 2026-12-27): under TradingView's rules the Results show TradingView's
// own max drawdown (strategy.max_drawdown_percent, and strategy.max_drawdown in money), which counts the
// open loss at every point of the bar's path; under the terminal's rules, the terminal's measure, marked at
// each bar's close.
public class PineStrategyDrawdownTests
{
    // Flat at 100, but bar 5 dips to 50 and closes back at 100: an open loss seen only inside the bar.
    private static List<Ohlcv> FlatWithOneDip() => Enumerable.Range(0, 12)
        .Select(i => new Ohlcv(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(i), 100, 100, i == 5 ? 50 : 100, 100, 10))
        .ToList();

    private const string BuyOnBarOne = """
        //@version=6
        strategy("Dip", initial_capital = 1000, default_qty_type = strategy.fixed, default_qty_value = 1)
        if bar_index == 1
            strategy.entry("L", strategy.long)
        """;

    [Fact]
    public void Under_TradingViews_rules_the_drawdown_is_TradingViews_own()
    {
        var outcome = PineStrategyBacktest.Run(BuyOnBarOne, FlatWithOneDip(), "1h", FillRules.TradingView);
        var report = outcome.Report!;

        // Long 1 from 100 with 1,000: at the dip's low the equity is 950, 50 below the peak, 5 percent.
        Assert.Equal(0.05, report.Metrics.MaxDrawdown, 9);
        Assert.Equal(50, report.MaxDrawdownAmount, 9);
        Assert.Equal("Backtest complete. 1 trade, 0.0 percent profitable, net profit 0.00, maximum drawdown 5.0 percent, as TradingView measures it.",
            outcome.Message);
    }

    [Fact]
    public void Under_the_terminals_rules_the_drawdown_is_the_terminals()
    {
        var outcome = PineStrategyBacktest.Run(BuyOnBarOne, FlatWithOneDip(), "1h", FillRules.Terminal);
        var report = outcome.Report!;

        // Marked at each close, the dip is never seen; no money figure is given.
        Assert.Equal(0, report.Metrics.MaxDrawdown, 9);
        Assert.True(double.IsNaN(report.MaxDrawdownAmount));
        Assert.EndsWith("maximum drawdown 0.0 percent including open trades.", outcome.Message);
    }
}
