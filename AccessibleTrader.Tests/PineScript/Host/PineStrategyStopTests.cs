using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests.PineScript.Host;

// A strategy whose script stops (a runtime error, a time or step limit) places nothing more. What it left
// must not run on without it: a trade it had open ran to the end of the data and counted (2026-12-26).
public class PineStrategyStopTests
{
    private static List<Ohlcv> Rising(int count) => Enumerable.Range(0, count)
        .Select(i => new Ohlcv(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(i), 100 + i, 101.25 + i, 99.5 + i, 100.5 + i, 10))
        .ToList();

    private static PineBacktestOutcome Run(string body, bool onClose = false)
    {
        string source = "//@version=6\nstrategy(\"Stops\", initial_capital = 10000, default_qty_type = strategy.fixed, default_qty_value = 1, " +
            $"process_orders_on_close = {(onClose ? "true" : "false")})\n" + body;
        var outcome = PineStrategyBacktest.Run(source, Rising(30), "60", FillRules.TradingView);
        Assert.NotNull(outcome.Report);
        return outcome;
    }

    private const string EnterThenStop = """
        if bar_index == 3
            strategy.entry("L", strategy.long)
        if bar_index == 8
            runtime.error("boom")
        """;

    [Fact]
    public void An_open_position_is_closed_where_the_script_stopped()
    {
        var outcome = Run(EnterThenStop);
        var report = outcome.Report!;

        var trade = Assert.Single(report.Trades);
        Assert.Equal(PineStrategy.StoppedReason, trade.ExitReason);
        // Ordered on bar 8's close, filled at bar 9's open, as strategy.close_all would be.
        Assert.Equal(new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc), trade.ExitTime);
        Assert.Equal(109, trade.ExitPrice);
        Assert.Contains("The script stopped on bar 8: boom. Its open position was closed at the next bar's open.", report.Notes);
        // Said first, so the numbers are heard as covering part of the data.
        Assert.StartsWith("Backtest stopped early on bar 8. 1 trade, ", outcome.Message);
    }

    [Fact]
    public void Filling_on_the_bar_close_closes_on_the_stopping_bar()
    {
        var report = Run(EnterThenStop, onClose: true).Report!;

        var trade = Assert.Single(report.Trades);
        Assert.Equal(PineStrategy.StoppedReason, trade.ExitReason);
        Assert.Equal(new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc), trade.ExitTime);
        Assert.Equal(108.5, trade.ExitPrice);
        Assert.Contains("The script stopped on bar 8: boom. Its open position was closed at that bar's close.", report.Notes);
    }

    [Fact]
    public void A_script_that_runs_to_the_end_is_complete()
    {
        var outcome = Run("""
            if bar_index == 3
                strategy.entry("L", strategy.long)
            """);
        Assert.StartsWith("Backtest complete. 1 trade, ", outcome.Message);
        Assert.DoesNotContain(outcome.Report!.Notes, n => n.StartsWith("The script stopped", StringComparison.Ordinal));
    }

    [Fact]
    public void Orders_left_waiting_are_cancelled()
    {
        // A sell limit at 120 would fill on bar 19 of the rising bars.
        var report = Run("""
            if bar_index == 5
                strategy.entry("S", strategy.short, limit = 120)
            if bar_index == 8
                runtime.error("boom")
            """).Report!;

        Assert.Empty(report.Trades);
        Assert.Contains("The script stopped on bar 8: boom.", report.Notes);
    }

    [Fact]
    public void A_time_limit_names_the_bar_not_an_update()
    {
        var error = new PineRuntimeError(PineErrorCodes.TimeBudget, "The update took more than 5 seconds, on bar 1,234.", 1234, 3, 1);
        Assert.Equal("The script stopped on bar 1,234: one bar took more than 5 seconds.", PineStrategy.StopNote(error, null));

        var other = new PineRuntimeError(PineErrorCodes.StepBudget, "The script ran more than 1,000 steps on one bar, on bar 2.", 2, 3, 1);
        Assert.Equal("The script stopped on bar 2: it ran more than 1,000 steps on one bar. Its open position was closed at the next bar's open.",
            PineStrategy.StopNote(other, "the next bar's open"));

        // A script's own runtime.error text is kept as written.
        var own = new PineRuntimeError(PineErrorCodes.ScriptError, "Out of range!, on bar 1,234.", 1234, 3, 1);
        Assert.Equal("The script stopped on bar 1,234: Out of range!", PineStrategy.StopNote(own, null));
    }
}
