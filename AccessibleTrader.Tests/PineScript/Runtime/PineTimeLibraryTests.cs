using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineTimeLibraryTests
{
    [Fact]
    public void TimestampAndCalendarValuesMatchHandWorkedUtc()
    {
        const string source = """
//@version=6
indicator("time")
plot(timestamp("2020-01-01T00:00:00Z"), "ts")
plot(timestamp("UTC", 2020, 1, 1, 0, 0), "parts")
plot(time, "time")
plot(time_close, "close")
plot(time_tradingday, "trading")
plot(time("D"), "timeD")
plot(time_close("D"), "closeD")
plot(year, "year")
plot(month, "month")
plot(dayofmonth, "day")
plot(dayofweek, "dow")
plot(hour, "hour")
plot(minute, "minute")
plot(second, "second")
plot(weekofyear, "week")
plot(timenow, "now")
plot(last_bar_index, "lasti")
plot(last_bar_time, "lastt")
plot(na(ask) ? 1 : 0, "askna")
plot(na(bid) ? 1 : 0, "bidna")
plot(na(aggressor_side) ? 1 : 0, "aggna")
plot(runtime.calculation.mode == "chart" ? 1 : 0, "mode")
plot(time("60"), "time60")
plot(timestamp("America/New_York", 2020, 1, 1, 0, 0), "zone")
plot(timestamp("America/New_York", 2024, 3, 10, 2, 30), "gap")
""";
        var options = new PineRuntimeOptions
        {
            TimeZone = "UTC",
            TimeframeMultiplier = 240,
            TimeframePeriod = "240",
            Now = 12345,
        };
        var bars = PineRuntimeTestSupport.MakeBars(2);
        var runner = PineRuntimeTestSupport.Run(source, barList: bars, options: options);
        Assert.Null(runner.Error);
        Assert.Equal(1577836800000.0, PineRuntimeTestSupport.Plot(runner, "ts")[0]);
        Assert.Equal(1577836800000.0, PineRuntimeTestSupport.Plot(runner, "parts")[0]);
        Assert.Equal(1_700_000_000_000.0, PineRuntimeTestSupport.Plot(runner, "time")[0]);
        Assert.Equal(1_700_006_400_000.0, PineRuntimeTestSupport.Plot(runner, "close")[0]);
        Assert.Equal(2023.0, PineRuntimeTestSupport.Plot(runner, "year")[0]);
        Assert.Equal(11.0, PineRuntimeTestSupport.Plot(runner, "month")[0]);
        Assert.Equal(14.0, PineRuntimeTestSupport.Plot(runner, "day")[0]);
        Assert.Equal(3.0, PineRuntimeTestSupport.Plot(runner, "dow")[0]);
        Assert.Equal(22.0, PineRuntimeTestSupport.Plot(runner, "hour")[0]);
        Assert.Equal(13.0, PineRuntimeTestSupport.Plot(runner, "minute")[0]);
        Assert.Equal(20.0, PineRuntimeTestSupport.Plot(runner, "second")[0]);
        Assert.Equal(46.0, PineRuntimeTestSupport.Plot(runner, "week")[0]);
        Assert.Equal(12345.0, PineRuntimeTestSupport.Plot(runner, "now")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "lasti")[0]);
        Assert.Equal(1_700_000_240_000.0, PineRuntimeTestSupport.Plot(runner, "lastt")[0]);
        foreach (string title in new[] { "askna", "bidna", "aggna", "mode" })
            Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, title)[0]);
        Assert.Equal(1_699_920_000_000.0, PineRuntimeTestSupport.Plot(runner, "trading")[0]);
        Assert.Equal(1_699_920_000_000.0, PineRuntimeTestSupport.Plot(runner, "timeD")[0]);
        Assert.Equal(1_700_006_400_000.0, PineRuntimeTestSupport.Plot(runner, "closeD")[0]);
        Assert.Equal(1_577_854_800_000.0, PineRuntimeTestSupport.Plot(runner, "zone")[0]);
        Assert.Equal(1_710_055_800_000.0, PineRuntimeTestSupport.Plot(runner, "gap")[0]);
    }

    [Fact]
    public void TimeframesAndSessionNamesAreAvailable()
    {
        const string source = """
//@version=6
indicator("tf")
plot(timeframe.in_seconds(), "sec")
plot(timeframe.in_seconds("W"), "secW")
plot(timeframe.from_seconds(172800) == "2D" ? 1 : 0, "from")
plot(timeframe.multiplier, "mul")
plot(timeframe.period == "240" ? 1 : 0, "period")
plot(timeframe.main_period == "240" ? 1 : 0, "main")
plot(timeframe.isdaily ? 1 : 0, "daily")
plot(timeframe.isintraday ? 1 : 0, "intra")
plot(timeframe.isweekly ? 1 : 0, "weekly")
plot(timeframe.ismonthly ? 1 : 0, "monthly")
plot(timeframe.isdwm ? 1 : 0, "dwm")
plot(timeframe.isminutes ? 1 : 0, "minutes")
plot(timeframe.isseconds ? 1 : 0, "seconds")
plot(timeframe.isticks ? 1 : 0, "ticks")
plot(timeframe.change("D") ? 1 : 0, "change")
plot(session.ismarket ? 1 : 0, "market")
plot(session.ispremarket ? 1 : 0, "pre")
plot(session.ispostmarket ? 1 : 0, "post")
plot(session.isfirstbar ? 1 : 0, "firstbar")
plot(session.islastbar ? 1 : 0, "lastbar")
plot(session.isfirstbar_regular ? 1 : 0, "firstreg")
plot(session.islastbar_regular ? 1 : 0, "lastreg")
plot(session.regular == "regular" ? 1 : 0, "regular")
plot(session.extended == "extended" ? 1 : 0, "extended")
plot(dayofweek.monday == 2 ? 1 : 0, "monday")
plot(dayofweek.sunday == 1 and dayofweek.monday == 2 and dayofweek.tuesday == 3 and dayofweek.wednesday == 4 and dayofweek.thursday == 5 and dayofweek.friday == 6 and dayofweek.saturday == 7 ? 1 : 0, "days")
plot(aggressor.buy == 1 and aggressor.sell == 2 ? 1 : 0, "aggressor")
""";
        var options = new PineRuntimeOptions { TimeZone = "UTC", TimeframeMultiplier = 4, TimeframePeriod = "240" };
        var runner = PineRuntimeTestSupport.Run(source, 1, options);
        Assert.Null(runner.Error);
        Assert.Equal(14400.0, PineRuntimeTestSupport.Plot(runner, "sec")[0]);
        Assert.Equal(604800.0, PineRuntimeTestSupport.Plot(runner, "secW")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "from")[0]);
        Assert.Equal(4.0, PineRuntimeTestSupport.Plot(runner, "mul")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "period")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "intra")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "minutes")[0]);
        Assert.Equal(0.0, PineRuntimeTestSupport.Plot(runner, "daily")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "market")[0]);
        Assert.Equal(0.0, PineRuntimeTestSupport.Plot(runner, "pre")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "firstbar")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "monday")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "days")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "aggressor")[0]);
    }

    [Fact]
    public void NewYorkSessionAndOvernightSessionUseLocalRules()
    {
        const string source = """
//@version=6
indicator("session")
plot(time("D"), "day")
plot(time(timeframe.period, "0930-1600"), "reg")
plot(time(timeframe.period, "2000-0300"), "overnight")
plot(time(timeframe.period, "0930-1600", "America/New_York"), "ny")
""";
        // 2024-01-02 14:30 UTC is 09:30 in New York (winter).
        var bar = new List<PineBar> { new(1_704_205_800_000, 10, 11, 9, 10, 1) };
        var options = new PineRuntimeOptions
        {
            TimeZone = "Etc/UTC", TimeframeMultiplier = 60, TimeframePeriod = "60",
            SymbolInfo = new PineSymbolInfo { Type = "stock", Timezone = "America/New_York", Session = "regular" },
        };
        var runner = PineRuntimeTestSupport.Run(source, barList: bar, options: options);
        Assert.Null(runner.Error);
        Assert.Equal(1_704_205_800_000.0, PineRuntimeTestSupport.Plot(runner, "day")[0]);
        Assert.Equal(1_704_205_800_000.0, PineRuntimeTestSupport.Plot(runner, "reg")[0]);
        Assert.Equal(1_704_205_800_000.0, PineRuntimeTestSupport.Plot(runner, "ny")[0]);
        Assert.True(double.IsNaN(PineRuntimeTestSupport.Plot(runner, "overnight")[0]));
    }

    [Fact]
    public void IntradaySessionAnchorUsesTheExplicitSession()
    {
        const string source = """
//@version=6
indicator("session anchor")
plot(time("240", "0930-1600"), "sess")
""";
        var bar = new List<PineBar> { new(1_704_205_800_000, 10, 11, 9, 10, 1) };
        var options = new PineRuntimeOptions { TimeZone = "UTC", TimeframeMultiplier = 4, TimeframePeriod = "240" };
        var runner = PineRuntimeTestSupport.Run(source, barList: bar, options: options);
        Assert.Null(runner.Error);
        Assert.Equal(1_704_202_200_000.0, PineRuntimeTestSupport.Plot(runner, "sess")[0]);
    }

    [Fact]
    public void TimeframeChangeFiresWhenTheBucketChanges()
    {
        const string source = """
//@version=6
indicator("change")
plot(timeframe.change("D") ? 1 : 0, "d")
""";
        var bars = new List<PineBar>
        {
            new(1_704_153_600_000, 1, 1, 1, 1, 1), // 2024-01-01 00:00 UTC
            new(1_704_157_200_000, 1, 1, 1, 1, 1), // 01:00 same day
            new(1_704_240_000_000, 1, 1, 1, 1, 1), // 2024-01-02 00:00 UTC
        };
        var options = new PineRuntimeOptions { TimeZone = "Etc/UTC" };
        var runner = PineRuntimeTestSupport.Run(source, barList: bars, options: options);
        Assert.Null(runner.Error);
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "d").ToArray());
    }
}
