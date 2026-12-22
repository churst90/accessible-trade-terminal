using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryTaOscTests
{
    [Fact]
    public void MomentumRocAndCmoUseNumericChangesAndTolerance()
    {
        string source = """
//@version=6
indicator("osc")
plot(ta.mom(close, 2), "mom")
plot(ta.roc(close, 2), "roc")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 4, 7, 11);
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 3.0, 5.0, 7.0 },
            PineLibraryTestSupport.Plot(source, "mom", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 300.0, 250.0, 175.0 },
            PineLibraryTestSupport.Plot(source, "roc", bars));

        string cmo = """
//@version=6
indicator("cmo")
plot(ta.cmo(close, 3), "cmo")
""";
        var cmoBars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 3, 2);
        // changes bar1..5: 1,1,1,-1,-1. up sums (3 values): 2,3,2,1; down sums: na,na,0,1,2
        // cmo = 100*(up-down)/(up+down): na,na,na,100,100/3,-100/3
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, double.NaN, double.NaN, 100.0, 100.0 / 3, -100.0 / 3 },
            PineLibraryTestSupport.Plot(cmo, "cmo", cmoBars));
    }

    [Fact]
    public void StochasticAndWilliamsPercentRUseHighestHighAndLowestLow()
    {
        string source = """
//@version=6
indicator("stoch wpr")
plot(ta.stoch(close, high, low, 3), "stoch")
plot(ta.wpr(3), "wpr")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        // window bars 0..2: high 4, low 0, close 3 -> stoch 100*(3-0)/4 = 75; wpr = -100*(4-3)/4 = -25
        // every later 3-bar window has range 4 and close at high-1 -> same values
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 75.0, 75.0, 75.0 },
            PineLibraryTestSupport.Plot(source, "stoch", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, -25.0, -25.0, -25.0 },
            PineLibraryTestSupport.Plot(source, "wpr", bars));
    }

    [Fact]
    public void TsiIsDoubleSmoothedMomentumRatio()
    {
        string source = """
//@version=6
indicator("tsi")
plot(ta.tsi(close, 2, 3), "tsi")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        // momentum bar1..4 is 1; long ema(3) first value bar3 = 1, abs also 1;
        // short ema(2) of long first value bar4 = 1, ratio 1 (TSI is in [-1, 1])
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, double.NaN, 1.0 },
            PineLibraryTestSupport.Plot(source, "tsi", bars));
    }

    [Fact]
    public void CogWeightsNewestNearestAndRciRanksCorrelation()
    {
        string source = """
//@version=6
indicator("cog rci")
plot(-ta.cog(close, 3), "cogNeg")
plot(ta.rci(close, 4), "rci")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        // cog len 3: window (1,2,3) -> -(1*3 + 2*2 + 3*1)/6 = -10/6
        // next window (2,3,4) -> -(2*3 + 3*2 + 4*1)/9 = -16/9
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 10.0 / 6, 16.0 / 9 },
            PineLibraryTestSupport.Plot(source, "cogNeg", bars));

        string rci = """
//@version=6
indicator("rci")
plot(ta.rci(close, 4), "rci")
""";
        var rciBars = PineLibraryTestSupport.Bars(1, 3, 2, 4, 5);
        // rci needs length+1 bars (warm-up at bar 3 is na). At bar 4 the last 4 values
        // are (3,2,4,5), ranks (2,1,3,4) vs time (1,2,3,4): d^2 sum = 2, rho = 0.8 -> 80.
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, double.NaN, 80.0 },
            PineLibraryTestSupport.Plot(rci, "rci", rciBars));
    }

    [Fact]
    public void CogIncludesNaAndProducesNaUntilTheWindowClears()
    {
        string source = """
//@version=6
indicator("cog na")
plot(ta.cog(close == 3 ? na : close, 2), "cog")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        // source: 1,2,na,4,5; bar 1 window (1,2) -> -(1*2 + 2*1)/3 = -4/3;
        // windows with na -> na; bar 4 (4,5) -> -(1*5 + 2*4)/(5+4) = -13/9
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, -4.0 / 3, double.NaN, double.NaN, -13.0 / 9 },
            PineLibraryTestSupport.Plot(source, "cog", bars));
    }

    [Fact]
    public void MfiSumsVolumeWeightedUpAndDownFlowAndReturns100WhenDownIsZero()
    {
        string source = """
//@version=6
indicator("mfi")
plot(ta.mfi(close, 2), "mfi")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 2, 1);
        // constant volume 100. bar0 flows both 100*1 (change na takes source branch);
        // bar1 up=100*2, lower=0; bar2 up=100*3; bar3 down=100*2; bar4 down=100*1
        // bar1 window flows: up 100+200=300, down 100+0=100 -> 75
        // bar2 up 200+300=500, down 0 -> lower sum zero -> 100
        // bar3 up 300+0=300, down 0+200=200 -> 100-100/(1+1.5)=60
        // bar4 up 0, down 200+100=300 -> 0
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 75.0, 100.0, 60.0, 0.0 },
            PineLibraryTestSupport.Plot(source, "mfi", bars));
    }

    [Fact]
    public void DmiUsesNaDmOnTheFirstBarAndNoDimOutputUntilAtrSmoothedIsReady()
    {
        string source = """
//@version=6
indicator("dmi")
[p, m, a] = ta.dmi(2, 2)
plot(p, "plus")
plot(m, "minus")
plot(a, "adx")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        // highs 2,3,4,5,6; lows 0,1,2,3,4; up/down moves are 1,-1 from bar1 onward.
        // plus DM is 1 from bar1, minus DM 0; true range is 2 from bar1.
        // rma(2) seeds at bar2: plus 1, minus 0, tr 2 -> +DI 50, -DI 0.
        // dx = 100 each bar from bar2; adx rma(2) seeds at bar3 with 100.
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 50.0, 50.0, 50.0 },
            PineLibraryTestSupport.Plot(source, "plus", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 0.0, 0.0, 0.0 },
            PineLibraryTestSupport.Plot(source, "minus", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 100.0, 100.0 },
            PineLibraryTestSupport.Plot(source, "adx", bars));
    }
}
