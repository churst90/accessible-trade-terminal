using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// request.security at a daily or longer timeframe reaches back before the chart's first bar, as on
// TradingView: the host's bars (PineRuntimeOptions.HigherBars) for the periods before the one the chart
// starts in are run first. The bank's request-daily-history cases check the same against TradingView.
public class PineRequestHistoryTests
{
    // Monday 2024-01-01 00:00 UTC.
    private const long Start = 1_704_067_200_000;
    private const long Hour = 3_600_000;
    private const long Day = 24 * Hour;
    private const double N = double.NaN;

    private static PineBar Bar(long time, double close, double volume = 1) =>
        new(time, close, close + 2, close - 1, close, volume);

    private static List<PineBar> Bars(int count, long periodMs, long start = Start)
    {
        var bars = new List<PineBar>();
        for (int i = 0; i < count; i++)
            bars.Add(Bar(start + i * periodMs, i));
        return bars;
    }

    // Five days before the chart, closing 100 to 104.
    private static List<PineBar> DaysBefore() =>
        Enumerable.Range(0, 5).Select(i => Bar(Start - (5 - i) * Day, 100 + i)).ToList();

    private static PineRunner Run(string body, List<PineBar> bars, Func<string, IReadOnlyList<PineBar>?>? higher,
        string timeframe = "360", int multiplier = 360)
    {
        var options = new PineRuntimeOptions
        {
            TimeframePeriod = timeframe,
            TimeframeMultiplier = multiplier,
            HigherBars = higher,
        };
        var runner = PineRuntimeTestSupport.CreateRunner("//@version=6\nindicator(\"t\")\n" + body, options);
        runner.RunHistory(bars);
        Assert.True(runner.Error is null, runner.Error?.Message);
        return runner;
    }

    private static double[] Values(PineRunner runner, string title = "x") =>
        PineRuntimeTestSupport.Plot(runner, title).ToArray();

    private static void Same(double[] expected, double[] actual) =>
        Assert.Equal(expected.Select(v => double.IsNaN(v) ? "na" : v.ToString("R")),
            actual.Select(v => double.IsNaN(v) ? "na" : v.ToString("R")));

    [Fact]
    public void TheDaysBeforeTheChartAreRunFirst()
    {
        var days = DaysBefore();
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"D\", close), \"x\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", ta.cum(close)), \"cum\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", bar_index), \"index\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", time), \"time\")",
            Bars(8, 6 * Hour), tf => tf == "D" ? days : null);
        Same(new[] { 104.0, 104, 104, 3, 3, 3, 3, 7 }, Values(runner));
        Same(new[] { 510.0, 510, 510, 513, 513, 513, 513, 520 }, Values(runner, "cum"));
        Same(new[] { 4.0, 4, 4, 5, 5, 5, 5, 6 }, Values(runner, "index"));
        double before = Start - Day;
        Same(new[] { before, before, before, Start, Start, Start, Start, Start + Day }, Values(runner, "time"));
    }

    [Fact]
    public void WithoutTheHostsBarsTheRequestStartsWithTheChart()
    {
        foreach (var higher in new Func<string, IReadOnlyList<PineBar>?>?[] { null, _ => null, _ => Array.Empty<PineBar>() })
        {
            var runner = Run("plot(request.security(syminfo.tickerid, \"D\", close), \"x\")", Bars(8, 6 * Hour), higher);
            Same(new[] { N, N, N, 3, 3, 3, 3, 7 }, Values(runner));
        }
    }

    // On TradingView a 4-hour request on an hourly chart is na until the chart's first 4 hours close.
    [Fact]
    public void AnIntradayTimeframeStartsWithTheChartAndIsNotAskedFor()
    {
        var asked = new List<string>();
        var fours = Enumerable.Range(0, 6).Select(i => Bar(Start - (6 - i) * 4 * Hour, 100 + i)).ToList();
        var runner = Run("plot(request.security(syminfo.tickerid, \"240\", close), \"x\")", Bars(8, Hour), tf =>
        {
            asked.Add(tf);
            return fours;
        }, "60", 60);
        Same(new[] { N, N, N, 3, 3, 3, 3, 7 }, Values(runner));
        Assert.Empty(asked);
    }

    [Fact]
    public void BarsFromTheDayTheChartStartsOnAndLaterAreNotRunBeforeIt()
    {
        var days = DaysBefore();
        days.Add(Bar(Start, 500));
        days.Add(Bar(Start + Day, 600));
        var runner = Run("plot(request.security(syminfo.tickerid, \"D\", ta.cum(close)), \"x\")", Bars(8, 6 * Hour),
            _ => days);
        Same(new[] { 510.0, 510, 510, 513, 513, 513, 513, 520 }, Values(runner));
    }

    [Fact]
    public void SeveralOfTheHostsBarsInOnePeriodMakeOneBar()
    {
        // Two half days for the day before the chart.
        var halves = new List<PineBar>
        {
            new(Start - Day, 10, 30, 5, 20, 2),
            new(Start - Day / 2, 20, 40, 1, 25, 3),
        };
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"D\", open), \"o\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", high), \"h\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", low), \"l\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", close), \"c\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", volume), \"v\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", bar_index), \"i\")",
            Bars(2, 6 * Hour), _ => halves);
        Same(new[] { 10.0, 10 }, Values(runner, "o"));
        Same(new[] { 40.0, 40 }, Values(runner, "h"));
        Same(new[] { 1.0, 1 }, Values(runner, "l"));
        Same(new[] { 25.0, 25 }, Values(runner, "c"));
        Same(new[] { 5.0, 5 }, Values(runner, "v"));
        Same(new[] { 0.0, 0 }, Values(runner, "i"));
    }

    // With gaps on, the day before the chart has no chart bar of its own to close on: TradingView shows
    // it on the chart's first bar.
    [Fact]
    public void WithGapsOnTheDayBeforeTheChartShowsOnItsFirstBar()
    {
        var days = DaysBefore();
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"D\", close, gaps = barmerge.gaps_on), \"x\")",
            Bars(8, 6 * Hour), _ => days);
        Same(new[] { 104.0, N, N, 3, N, N, N, 7 }, Values(runner));
    }

    // The chart starts at noon: the day it starts on takes its opening, high, low, volume and time from
    // the host's bar for that day, as TradingView's daily series has the whole day.
    [Fact]
    public void AChartStartingPartWayThroughADayGetsTheWholeDay()
    {
        var days = new List<PineBar>
        {
            new(Start - Day, 10, 12, 9, 11, 7),
            new(Start, 50, 200, -5, 1, 40),
            new(Start + Day, 2, 9, 1, 5, 4),
        };
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"D\", open, lookahead = barmerge.lookahead_on), \"o\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", high, lookahead = barmerge.lookahead_on), \"h\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", low, lookahead = barmerge.lookahead_on), \"l\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", close, lookahead = barmerge.lookahead_on), \"c\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", volume, lookahead = barmerge.lookahead_on), \"v\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", time, lookahead = barmerge.lookahead_on), \"t\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", open), \"x\")",
            Bars(6, 6 * Hour, Start + 12 * Hour), _ => days);
        Same(new[] { 50.0, 50, 2, 2, 2, 2 }, Values(runner, "o"));
        Same(new[] { 200.0, 200, 7, 7, 7, 7 }, Values(runner, "h"));
        Same(new[] { -5.0, -5, 1, 1, 1, 1 }, Values(runner, "l"));
        Same(new[] { 1.0, 1, 5, 5, 5, 5 }, Values(runner, "c"));
        Same(new[] { 40.0, 40, 4, 4, 4, 4 }, Values(runner, "v"));
        double day1 = Start, day2 = Start + Day;
        Same(new[] { day1, day1, day2, day2, day2, day2 }, Values(runner, "t"));
        Same(new[] { 10.0, 50, 50, 50, 50, 2 }, Values(runner, "x"));
    }

    // The host's last bar may still be forming, so it is not taken for the day the chart starts on.
    [Fact]
    public void TheHostsLastBarIsNotTakenForTheDayTheChartStartsOn()
    {
        var days = new List<PineBar>
        {
            new(Start - Day, 10, 12, 9, 11, 7),
            new(Start, 50, 200, -5, 1, 40),
        };
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"D\", open, lookahead = barmerge.lookahead_on), \"o\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", volume, lookahead = barmerge.lookahead_on), \"v\")",
            Bars(6, 6 * Hour, Start + 12 * Hour), _ => days);
        Same(new[] { 0.0, 0, 2, 2, 2, 2 }, Values(runner, "o"));
        Same(new[] { 2.0, 2, 4, 4, 4, 4 }, Values(runner, "v"));
    }

    // A chart starting at the day's start has nothing to take from the host's bar for that day.
    [Fact]
    public void AChartStartingAtTheDaysStartBuildsTheDayItself()
    {
        var days = new List<PineBar>
        {
            new(Start - Day, 10, 12, 9, 11, 7),
            new(Start, 50, 200, -5, 1, 40),
            new(Start + Day, 2, 9, 1, 5, 4),
        };
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"D\", open, lookahead = barmerge.lookahead_on), \"o\")",
            Bars(4, 6 * Hour), _ => days);
        Same(new[] { 0.0, 0, 0, 0 }, Values(runner, "o"));
    }

    [Fact]
    public void AWeekOnADailyChartStartingMidweekIsStampedWithItsMonday()
    {
        // Wednesday 2024-01-03 onwards; the host has the week before and the chart's week.
        var weeks = new List<PineBar>
        {
            new(Start - 7 * Day, 10, 12, 9, 11, 7),
            new(Start, 50, 200, -5, 1, 40),
            new(Start + 7 * Day, 2, 9, 1, 5, 4),
        };
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"W\", time, lookahead = barmerge.lookahead_on), \"t\")\n" +
            "plot(request.security(syminfo.tickerid, \"W\", close), \"x\")",
            Bars(5, Day, Start + 2 * Day), _ => weeks, "1D", 1);
        double monday = Start;
        Same(new[] { monday, monday, monday, monday, monday }, Values(runner, "t"));
        Same(new[] { 11.0, 11, 11, 11, 4 }, Values(runner, "x"));
    }

    // Heikin Ashi bars start from the host's first bar, so the chart's first day already carries
    // the days before it.
    [Fact]
    public void HeikinAshiDaysCarryTheDaysBeforeTheChart()
    {
        var days = DaysBefore();
        var runner = Run(
            "ha = ticker.heikinashi(syminfo.tickerid)\n" +
            "plot(request.security(ha, \"D\", open, lookahead = barmerge.lookahead_on), \"x\")",
            Bars(4, 6 * Hour), _ => days);
        Same(new[] { 103.3046875, 103.3046875, 103.3046875, 103.3046875 }, Values(runner));
    }

    [Fact]
    public void AFailureWhileRunningTheDaysBeforeTheChartNamesTheTimeframe()
    {
        var days = DaysBefore();
        var options = new PineRuntimeOptions { TimeframePeriod = "360", TimeframeMultiplier = 360, HigherBars = _ => days };
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\n" +
            "f() =>\n    if close > 102\n        runtime.error(\"boom\")\n    close\n" +
            "plot(request.security(syminfo.tickerid, \"D\", f()), \"x\")", options);
        runner.RunHistory(Bars(4, 6 * Hour));
        Assert.NotNull(runner.Error);
        Assert.Contains("boom", runner.Error!.Message);
        Assert.Contains("request.security at the D timeframe", runner.Error.Message);
        // It stops the chart on its first bar, where the days before it are run.
        Assert.Equal(0, runner.Error.BarIndex);
    }

    [Fact]
    public void TheDayTheChartStartsOnIsWholeWhileItIsStillTheChartsLastDay()
    {
        var days = new List<PineBar>
        {
            new(Start - Day, 10, 12, 9, 11, 7),
            new(Start, 50, 200, -5, 1, 40),
            new(Start + Day, 2, 9, 1, 5, 4),
        };
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"D\", open, lookahead = barmerge.lookahead_on), \"o\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", volume, lookahead = barmerge.lookahead_on), \"v\")",
            Bars(1, 6 * Hour, Start + 12 * Hour), _ => days);
        Same(new[] { 50.0 }, Values(runner, "o"));
        Same(new[] { 40.0 }, Values(runner, "v"));
    }

    [Fact]
    public void AChartWithNoHistoryRunsTheDaysBeforeItsFirstLiveBar()
    {
        var days = DaysBefore();
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"D\", close), \"x\")\n" +
            "plot(request.security(syminfo.tickerid, \"D\", bar_index), \"index\")",
            new List<PineBar>(), _ => days);
        runner.UpdateForming(Bar(Start, 3));
        Assert.True(runner.Error is null, runner.Error?.Message);
        runner.CloseBar(Bar(Start, 3));
        runner.UpdateForming(Bar(Start + 6 * Hour, 4));
        Assert.True(runner.Error is null, runner.Error?.Message);
        // Live bars show the forming day; the days before the chart give its bar_index.
        Same(new[] { 3.0, 4 }, Values(runner));
        Same(new[] { 5.0, 5 }, Values(runner, "index"));
    }
}
