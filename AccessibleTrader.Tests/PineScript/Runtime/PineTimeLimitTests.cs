using System.Diagnostics;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Tests.Mocks;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>
/// A script's time limits count the processor time its thread used, so a busy computer (the website's
/// other visitors) does not stop a script a quiet one finishes; TradingView's 500 ms per bar stops one
/// runaway bar; the wall clock is only a backstop for a run that cannot get a core at all.
/// </summary>
public class PineTimeLimitTests
{
    private const string Loop = "//@version=6\nindicator(\"Busy Bar\")\nn = 0\nfor i = 0 to 100000000\n    n += 1\nplot(n, \"n\")";

    [Fact]
    public void The_limits_count_processor_time_so_waiting_is_not_the_scripts()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows()) return;
        Assert.True(PineThreadClock.CountsProcessorTime);

        var before = PineThreadClock.Now();
        Thread.Sleep(300);
        var slept = PineThreadClock.Now() - before;
        Assert.True(slept < TimeSpan.FromMilliseconds(100), $"sleeping 300 ms counted {slept.TotalMilliseconds} ms");

        before = PineThreadClock.Now();
        var wall = Stopwatch.StartNew();
        double x = 0;
        while (wall.ElapsedMilliseconds < 300) x += Math.Sqrt(x + 1);
        var spun = PineThreadClock.Now() - before;
        Assert.True(spun > TimeSpan.FromMilliseconds(30), $"300 ms of work counted {spun.TotalMilliseconds} ms ({x})");
    }

    [Fact]
    public void One_bar_past_the_bar_limit_stops_with_TradingViews_words()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(Loop, PineRuntimeTestSupport.Untimed with
        {
            BarTimeBudget = TimeSpan.FromMilliseconds(20),
            MaxStepsPerBar = 1_000_000_000,
        });
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(3));
        var error = Assert.IsType<PineRuntimeError>(runner.Error);
        Assert.Equal(PineErrorCodes.BarTimeBudget, error.Code);
        Assert.Equal("One bar took more than 20 milliseconds, on bar 0.", error.Message);
        Assert.Equal(4, error.Line);
    }

    [Fact]
    public void The_bar_limit_is_TradingViews_500_milliseconds()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(500), new PineRuntimeOptions().BarTimeBudget);
    }

    [Fact]
    public void The_bar_limit_starts_again_on_every_bar()
    {
        // Each bar takes a little; together they take far more than the bar limit, and the run finishes.
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\nn = 0\nfor i = 0 to 20000\n    n += 1\nplot(n, \"n\")",
            PineRuntimeTestSupport.Untimed with { BarTimeBudget = TimeSpan.FromMilliseconds(40) });
        var clock = PineThreadClock.Now();
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(400));
        Assert.Null(runner.Error);
        Assert.True(PineThreadClock.Now() - clock > TimeSpan.FromMilliseconds(40), "the run was too quick to show it");
    }

    [Fact]
    public void A_run_starved_of_a_core_stops_on_the_wall_clock_backstop()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(Loop, PineRuntimeTestSupport.Untimed with
        {
            MaxStepsPerBar = 1_000_000_000,
            WallLimitOverride = TimeSpan.Zero,
        });
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(2));
        var error = Assert.IsType<PineRuntimeError>(runner.Error);
        Assert.Equal(PineErrorCodes.ServerBusy, error.Code);
        Assert.Equal("The computer was too busy to finish the run in 0 milliseconds, on bar 0.", error.Message);
    }

    [Fact]
    public void The_backstop_is_four_times_the_limit_and_a_second()
    {
        Assert.Equal(TimeSpan.FromSeconds(21), PineRunContext.WallLimit(TimeSpan.FromSeconds(5)));
        Assert.Equal(TimeSpan.FromMilliseconds(1400), PineRunContext.WallLimit(TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public void The_chart_says_which_bar_and_line_took_too_long()
    {
        var bus = new SpyEventBus();
        var p = new PineIndicatorProvider(Loop, bus, options: new PineRuntimeOptions
        {
            BarTimeBudget = TimeSpan.FromMilliseconds(20),
            MaxStepsPerBar = 1_000_000_000,
            // Under the default 500 ms bar limit, so the run limit would stop it first if the
            // chart did not use the bar limit it was given.
            HistoryTimeBudget = TimeSpan.FromMilliseconds(300),
        });
        var meta = p.GetIndicators().Single();
        var bars = Bars(4);
        p.Calculate(meta.Code, bars.AsSpan(), new(), new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Length));
        var spoken = Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
        Assert.StartsWith("Busy Bar stopped on ", spoken.Message);
        Assert.EndsWith(": one bar took more than 20 milliseconds, probably a loop (line 4).", spoken.Message);
        Assert.Equal(SpeechChannel.Interface, spoken.Channel);
    }

    [Fact]
    public void The_chart_says_the_computer_was_too_busy_and_how_to_try_again()
    {
        var bus = new SpyEventBus();
        var p = new PineIndicatorProvider(Loop, bus, options: new PineRuntimeOptions
        {
            MaxStepsPerBar = 1_000_000_000,
            HistoryTimeBudget = TimeSpan.FromMinutes(1),
            WallLimitOverride = TimeSpan.FromMilliseconds(30),
        });
        var meta = p.GetIndicators().Single();
        var bars = Bars(4);
        p.Calculate(meta.Code, bars.AsSpan(), new(), new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Length));
        var spoken = Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
        Assert.Equal("Busy Bar stopped: the computer was too busy to finish it in 30 milliseconds. Press Recalculate to try again.",
            spoken.Message);
    }

    [Fact]
    public void A_backtest_note_says_one_bar_took_too_long()
    {
        var error = new PineRuntimeError(PineErrorCodes.BarTimeBudget, "One bar took more than 500 milliseconds, on bar 12.", 12, 4, 1);
        Assert.Equal("The script stopped on bar 12: one bar took more than 500 milliseconds.", PineStrategy.StopNote(error, null));
        var busy = new PineRuntimeError(PineErrorCodes.ServerBusy, "The computer was too busy to finish the run in 21 seconds, on bar 3.", 3, 1, 1);
        Assert.Equal("The script stopped on bar 3: the computer was too busy to finish the run in 21 seconds.", PineStrategy.StopNote(busy, null));
    }

    private static Ohlcv[] Bars(int n)
    {
        var start = new DateTime(2026, 3, 12, 0, 0, 0, DateTimeKind.Utc);
        return Enumerable.Range(0, n)
            .Select(i => new Ohlcv(start.AddDays(i), 100 + i, 102 + i, 99 + i, 101 + i, 1000 + i))
            .ToArray();
    }
}
