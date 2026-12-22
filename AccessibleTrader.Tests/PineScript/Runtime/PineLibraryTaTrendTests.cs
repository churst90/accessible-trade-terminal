using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryTaTrendTests
{
    private static List<PineBar> SarBars() => PineLibraryTestSupport.Ohlc(
        (10, 11, 9, 10, 100),
        (10, 12, 9.5, 11, 100),
        (11, 13, 10.5, 12, 100),
        (12, 12.5, 10, 10.5, 100));

    [Fact]
    public void SarStartsAfterTheFirstBarAndTrailsBelowAnUptrend()
    {
        string source = """
//@version=6
indicator("sar")
plot(ta.sar(0.02, 0.02, 0.2), "sar")
""";
        // bar 1: close 11 > previous close 10 -> uptrend; start 9, high 12, acceleration .02
        //       9 + .02*(12-9) = 9.06, clamped by min(low[1]=9.5? no, final min low[1]=9) -> 9
        // bar 2: 9 + .02*(12-9) = 9.06, high 13 raises maxMin to 13 and acc to .04,
        //        clamped by min(low[1]=9.5, low[2]=9) -> 9
        // bar 3: 9 + .04*(13-9) = 9.16, clamped by min(low[1]=10.5, low[2]=9.5) -> 9.16
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 9.0, 9.0, 9.16 },
            PineLibraryTestSupport.Plot(source, "sar", SarBars()));
    }

    [Fact]
    public void SupertrendUsesAtrBandsAndDirection()
    {
        string source = """
//@version=6
indicator("st")
[st, dir] = ta.supertrend(2, 2)
plot(st, "st")
plot(dir, "dir")
""";
        // true ranges 2, 2.5, 2.5, 2.5 -> atr rma(2): na, 2.25, 2.375, 2.4375
        // hl2: 10, 10.75, 11.75, 11.25
        // bar 0: no atr yet, bands nz to 0, direction 1, supertrend = upper = 0
        // bar 1: upper = 10.75 + 2*2.25 = 15.25; close[1]=10 > prevUpper 0 -> 15.25
        // bars 2-3 keep upper 15.25 and direction 1 (closes below upper)
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 15.25, 15.25, 15.25 },
            PineLibraryTestSupport.Plot(source, "st", SarBars()));
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 1.0, 1.0, 1.0 },
            PineLibraryTestSupport.Plot(source, "dir", SarBars()));
    }

    [Fact]
    public void VwapAnchorsDailyByDefaultAndResetsOnAnExplicitAnchor()
    {
        string source = """
//@version=6
indicator("vwap")
plot(ta.vwap(close), "fn")
plot(ta.vwap, "var")
plot(ta.vwap(close, close == 1 or close == 3), "anchored")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3);
        // equal volume 100, hlc3 == close: cumulative mean 1, 1.5, 2
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 1.5, 2.0 },
            PineLibraryTestSupport.Plot(source, "fn", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 1.5, 2.0 },
            PineLibraryTestSupport.Plot(source, "var", bars));
        // anchor true at bars 0 and 2: bar0 1, bar1 (1+2)/2 = 1.5, bar2 reset -> 3
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 1.5, 3.0 },
            PineLibraryTestSupport.Plot(source, "anchored", bars));

        string bands = """
//@version=6
indicator("vwap bands")
[v, u, l] = ta.vwap(close, close == 1, 2)
plot(v, "v")
plot(u, "u")
plot(l, "l")
""";
        // cumulative variance at bar 2 of (1,2,3) is 2/3; stdev sqrt(2/3) ≈ 0.816496580927726
        // bands are mean +/- 2*stdev
        double sd = Math.Sqrt(2.0 / 3);
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 1.5, 2.0 },
            PineLibraryTestSupport.Plot(bands, "v", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 2.5, 2 + 2 * sd },
            PineLibraryTestSupport.Plot(bands, "u", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 0.5, 2 - 2 * sd },
            PineLibraryTestSupport.Plot(bands, "l", bars));
    }

    [Fact]
    public void VwapResetsWhenTheDayChangesInTheTimeZone()
    {
        long first = new DateTimeOffset(2024, 1, 1, 23, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        long second = new DateTimeOffset(2024, 1, 2, 1, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var bars = new List<PineBar>
        {
            new(first, 10, 11, 9, 10, 100),
            new(second, 20, 21, 19, 20, 100),
        };
        string source = """
//@version=6
indicator("vwap day")
plot(ta.vwap(close), "v")
""";
        PineLibraryTestSupport.AssertSeries(new[] { 10.0, 20.0 },
            PineLibraryTestSupport.Plot(source, "v", bars, new PineRuntimeOptions { TimeZone = "Etc/UTC" }));
    }

    // Bar times are milliseconds; times near 1970 are small but still milliseconds (the AEP daily bank
    // case failed from 1966-10-31 when they were taken for seconds).
    [Fact]
    public void VwapResetsEachDayOnDailyBarsNear1970()
    {
        var bars = new List<PineBar>();
        for (int i = 0; i < 4; i++)
        {
            long time = new DateTimeOffset(1967, 3, 6 + i, 14, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            bars.Add(new PineBar(time, 10 + i, 10 + i, 10 + i, 10 + i, 100 + i));
        }
        string source = """
//@version=6
indicator("vwap 1967")
plot(ta.vwap(close), "v")
""";
        PineLibraryTestSupport.AssertSeries(new[] { 10.0, 11.0, 12.0, 13.0 },
            PineLibraryTestSupport.Plot(source, "v", bars, new PineRuntimeOptions { TimeZone = "America/New_York" }));
    }

    [Fact]
    public void PivotPointLevelsUsePreviousPeriodAndReturnAnArray()
    {
        string source = """
//@version=6
indicator("pivots")
p = ta.pivot_point_levels("Traditional", close >= 3)
plot(array.get(p, 0), "p")
plot(array.get(p, 1), "r1")
plot(array.get(p, 2), "s1")
plot(array.get(p, 5), "r3")
plot(array.get(p, 6), "s3")
plot(array.get(p, 9), "r5")
plot(array.get(p, 10), "s5")
""";
        // anchor at bar 2: previous period bars 0..1 are O=1, H=3, L=0, C=2
        // P=(3+0+2)/3=5/3; R1=2P-L=10/3; S1=2P-H=1/3
        // R3=H+2*(P-L)=3+10/3=19/3; S3=L-2*(H-P)=-8/3
        // R5=H+4*(P-L)=3+20/3=29/3; S5=L-4*(H-P)=-16/3
        var bars = PineLibraryTestSupport.Bars(1, 2, 3);
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 5.0 / 3 },
            PineLibraryTestSupport.Plot(source, "p", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 10.0 / 3 },
            PineLibraryTestSupport.Plot(source, "r1", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 1.0 / 3 },
            PineLibraryTestSupport.Plot(source, "s1", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 19.0 / 3 },
            PineLibraryTestSupport.Plot(source, "r3", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, -8.0 / 3 },
            PineLibraryTestSupport.Plot(source, "s3", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 29.0 / 3 },
            PineLibraryTestSupport.Plot(source, "r5", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, -16.0 / 3 },
            PineLibraryTestSupport.Plot(source, "s5", bars));

        string dm = """
//@version=6
indicator("dm")
p = ta.pivot_point_levels("DM", close >= 3)
plot(array.get(p, 0), "p")
plot(array.get(p, 1), "r1")
plot(array.get(p, 2), "s1")
plot(array.get(p, 3), "r2")
""";
        // prev open 1, close 2 > open -> X = 2*3 + 0 + 2 = 8; P=2, R1=4-0=4, S1=4-3=1; R2 absent = na
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2.0 },
            PineLibraryTestSupport.Plot(dm, "p", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 4.0 },
            PineLibraryTestSupport.Plot(dm, "r1", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 1.0 },
            PineLibraryTestSupport.Plot(dm, "s1", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN },
            PineLibraryTestSupport.Plot(dm, "r2", bars));

        string woodie = """
//@version=6
indicator("woodie")
ta.pivot_point_levels("Woodie", true, true)
""";
        var runner = PineRuntimeTestSupport.CreateRunner(woodie);
        runner.RunHistory(bars);
        Assert.NotNull(runner.Error);
        Assert.Contains("Woodie", runner.Error!.Message);
    }

    [Fact]
    public void VolumeBasedVariablesHaveHandWorkedValues()
    {
        string source = """
//@version=6
indicator("volume vars")
plot(ta.iii, "iii")
plot(ta.wvad, "wvad")
plot(ta.obv, "obv")
plot(ta.accdist, "accdist")
plot(ta.pvt, "pvt")
plot(ta.wad, "wad")
plot(ta.nvi, "nvi")
plot(ta.pvi, "pvi")
""";
        var bars = PineLibraryTestSupport.Ohlc(
            (10, 11, 9, 10, 100),
            (10, 12, 10, 11, 200),
            (11, 12, 9, 10, 150),
            (10, 11, 9, 11, 300));
        // iii = ((2C-H-L)/(H-L))*V: 0, 0, (-1/3)*150=-50, 1*300=300
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, -50.0, 300.0 },
            PineLibraryTestSupport.Plot(source, "iii", bars));
        // wvad = (C-O)/(H-L)*V: 0, (1/2)*200=100, (-1/3)*150=-50, (1/2)*300=150
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 100.0, -50.0, 150.0 },
            PineLibraryTestSupport.Plot(source, "wvad", bars));
        // obv: na, +1*200=200, -1*150 -> 50, +1*300 -> 350
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 200.0, 50.0, 350.0 },
            PineLibraryTestSupport.Plot(source, "obv", bars));
        // accdist mfm: 0, 0, -1/3*150=-50, 1*300=300 -> cumulative 0,0,-50,250
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, -50.0, 250.0 },
            PineLibraryTestSupport.Plot(source, "accdist", bars));
        // pvt: na, (1/10)*200=20, (-1/11)*150=-150/11 -> 70/11, +30 -> 400/11
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, 20.0, 70.0 / 11, 400.0 / 11 },
            PineLibraryTestSupport.Plot(source, "pvt", bars));
        // wad: 0, close 11 - trueLow 10 = 1, close 10 - trueHigh 12 = -2 -> -1, close 11 - trueLow 9 = 2 -> 1
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 1.0, -1.0, 1.0 },
            PineLibraryTestSupport.Plot(source, "wad", bars));
        // nvi: 1; volume 200 < 100 false; 150 < 200 true -> 1 + (10-11)/11 = 10/11; 300 < 150 false
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 1.0, 10.0 / 11, 10.0 / 11 },
            PineLibraryTestSupport.Plot(source, "nvi", bars));
        // pvi: 1; 200 > 100 -> 1 + 1/10 = 1.1; 150 > 200 false; 300 > 150 -> 1.1 + 1.1/10 = 1.21
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 1.1, 1.1, 1.21 },
            PineLibraryTestSupport.Plot(source, "pvi", bars));
    }
}
