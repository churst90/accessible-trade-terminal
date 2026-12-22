using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryTaWindowTests
{
    [Fact]
    public void RangeMaxAndMinHandleNaWindows()
    {
        string source = """
//@version=6
indicator("range")
plot(ta.range(close == 1 ? na : close, 3), "range")
plot(ta.max(close == 1 ? na : close), "max")
plot(ta.min(close == 1 ? na : close), "min")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 5, 4, 3);
        // non-na values: 2 (bar1), 5 (bar2), 4 (bar3), 3 (bar4)
        // range windows need 3 valid values: bar3 (2,5,4 -> 3), bar4 (5,4,3 -> 2)
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 3.0, 2.0 },
            PineLibraryTestSupport.Plot(source, "range", bars));
        // max ignores the na at bar0: first valid at bar1 = 2, then 5
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 2.0, 5.0, 5.0, 5.0 },
            PineLibraryTestSupport.Plot(source, "max", bars));
        // min ignores the na at bar0: first valid at bar1 = 2 and stays 2
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 2.0, 2.0, 2.0, 2.0 },
            PineLibraryTestSupport.Plot(source, "min", bars));
    }

    [Fact]
    public void DevAndRisingUseNaAsTheProbesShow()
    {
        string source = """
//@version=6
indicator("na semantics")
plot(ta.dev(close == 3 ? na : close, 2), "dev")
plot(ta.rising(close == 4 ? na : close, 2) ? 1 : 0, "rising")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        // dev length 2 includes na: bar 1 (1,2) -> .5; windows with na -> na; bar 4 (4,5) -> .5
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 0.5, double.NaN, double.NaN, 0.5 },
            PineLibraryTestSupport.Plot(source, "dev", bars));
        // source values: 1, 2, 3, na, 5 (bar 3 is na).
        // bar 2: 3 > max(1,2) -> 1; bar 3 repeats 1; bar 4 has an na previous bar so repeats 1
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 1.0, 1.0, 1.0 },
            PineLibraryTestSupport.Plot(source, "rising", bars));
    }

    [Fact]
    public void MaxAndMinAreRunningExtremes()
    {
        string source = """
//@version=6
indicator("extremes")
plot(ta.max(close), "max")
plot(ta.min(close), "min")
""";
        var bars = PineLibraryTestSupport.Bars(3, 1, 4, 2);
        PineLibraryTestSupport.AssertSeries(new[] { 3.0, 3.0, 4.0, 4.0 },
            PineLibraryTestSupport.Plot(source, "max", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 3.0, 1.0, 1.0, 1.0 },
            PineLibraryTestSupport.Plot(source, "min", bars));
    }

    [Fact]
    public void ModePicksTheMostFrequentAndTiesGoToTheSmallerValue()
    {
        string source = """
//@version=6
indicator("mode")
plot(ta.mode(close, 3), "mode")
plot(ta.mode(close, 2), "tie")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 2, 3, 2);
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2.0, 2.0, 2.0 },
            PineLibraryTestSupport.Plot(source, "mode", bars));

        string tie = """
//@version=6
indicator("mode tie")
plot(ta.mode(close, 2), "tie")
""";
        var tieBars = PineLibraryTestSupport.Bars(1, 2, 3);
        // bar 1 window (1,2): tie -> 1; bar 2 window (2,3): tie -> 2
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 1.0, 2.0 },
            PineLibraryTestSupport.Plot(tie, "tie", tieBars));
    }

    [Fact]
    public void PercentRankAndPercentilesFollowTheirWindowDefinitions()
    {
        string pr = """
//@version=6
indicator("pr")
plot(ta.percentrank(close == 2 ? na : close, 2), "pr")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        // percentrank compares with the previous length raw values; na compares false.
        // bar 2: previous (1,na) <= 3 -> 1/2 = 50; bar 3: (na,3) <= 4 -> 1/2 = 50.
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 50.0, 50.0 },
            PineLibraryTestSupport.Plot(pr, "pr", bars));

        string pct = """
//@version=6
indicator("pct")
plot(ta.percentile_linear_interpolation(close, 4, 25), "linear25")
plot(ta.percentile_linear_interpolation(close, 4, 50), "linear50")
plot(ta.percentile_nearest_rank(close, 4, 50), "nearest50")
plot(ta.percentile_nearest_rank(close, 4, 100), "nearest100")
""";
        var pctBars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        // sorted (1,2,3,4); TradingView's position is length * p / 100 - 0.5 (tunsure capture):
        // 4 * .25 - .5 = .5 -> 1.5, and 4 * .5 - .5 = 1.5 -> 2.5
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 1.5 },
            PineLibraryTestSupport.Plot(pct, "linear25", pctBars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 2.5 },
            PineLibraryTestSupport.Plot(pct, "linear50", pctBars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 2.0 },
            PineLibraryTestSupport.Plot(pct, "nearest50", pctBars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 4.0 },
            PineLibraryTestSupport.Plot(pct, "nearest100", pctBars));

        string naPct = """
//@version=6
indicator("pct na")
plot(ta.percentile_linear_interpolation(close == 2 ? na : close, 2, 50), "naPct")
""";
        var naBars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        // [3,4] at bar 3; position 2 * .5 - .5 = .5 -> 3.5
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 3.5 },
            PineLibraryTestSupport.Plot(naPct, "naPct", naBars));
    }

    [Fact]
    public void CorrelationSkipsNaPairsAndRisingFallingCountConsecutiveMoves()
    {
        string corr = """
//@version=6
indicator("corr")
plot(ta.correlation(close, close == 2 ? na : close * 2, 3), "corr")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        // each math.sum in correlation runs over its own last 3 non-na values with n fixed at 3.
        // bar 3: x last3 (2,3,4), y last3 non-na (2,6,8) [bar1 na]:
        // sx=9, sy=16, sxx=29, syy=104, sxy=2+18+32=52;
        // num=3*52-9*16=12; var product=(87-81)*(312-256)=6*56; corr=12/sqrt(336)=0.6546536707079771.
        // bar 4: x last3 (3,4,5), y last3 (6,8,10) -> 1.
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, double.NaN, double.NaN, 0.6546536707079771, 1.0 },
            PineLibraryTestSupport.Plot(corr, "corr", bars));

        string rolling = """
//@version=6
indicator("rolling")
plot(ta.rising(close, 2) ? 1 : 0, "rising")
plot(ta.falling(close, 2) ? 1 : 0, "falling")
""";
        var rollBars = PineLibraryTestSupport.Bars(1, 2, 4, 3, 5, 1, 0);
        // TradingView needs length consecutive rises (tunsure capture): 1,2,4 rises twice; 5 is above
        // both 4 and 3 but rose once, so it is not rising. Falling: 5,1,0 falls twice.
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 0.0 },
            PineLibraryTestSupport.Plot(rolling, "rising", rollBars));
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 1.0 },
            PineLibraryTestSupport.Plot(rolling, "falling", rollBars));
    }

    [Fact]
    public void ValuewhenSearchesPastAndCurrentOccurrences()
    {
        string source = """
//@version=6
indicator("vw")
plot(ta.valuewhen(close > 2, close, 0), "now")
plot(ta.valuewhen(close > 2, close, 1), "previous")
""";
        var bars = PineLibraryTestSupport.Bars(1, 3, 2, 4, 5);
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 3.0, 3.0, 4.0, 5.0 },
            PineLibraryTestSupport.Plot(source, "now", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 3.0, 4.0 },
            PineLibraryTestSupport.Plot(source, "previous", bars));
    }

    [Fact]
    public void CumIgnoresNaAndPivotsNeedBothSides()
    {
        string cum = """
//@version=6
indicator("cum")
plot(ta.cum(close == 2 ? na : close), "cum")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        // ta.cum gives na on the na bar but keeps the running sum for later bars
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, double.NaN, 4.0, 8.0 },
            PineLibraryTestSupport.Plot(cum, "cum", bars));

        string pivots = """
//@version=6
indicator("pivots")
plot(ta.pivothigh(close, 1, 1), "ph")
plot(ta.pivotlow(close, 1, 1), "pl")
""";
        var pivotBars = PineLibraryTestSupport.Bars(1, 3, 2, 4, 2);
        // pivothigh returned one bar later: bar1 is 3 -> at bar2; bar3 is 4 -> at bar4
        // pivotlow: bar2 is 2 -> at bar3
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 3.0, double.NaN, 4.0 },
            PineLibraryTestSupport.Plot(pivots, "ph", pivotBars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 2.0, double.NaN },
            PineLibraryTestSupport.Plot(pivots, "pl", pivotBars));
    }
}
