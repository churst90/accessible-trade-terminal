using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryTaBandsTests
{
    [Fact]
    public void WmaIsLinearlyWeightedAndNaIsSkipped()
    {
        string source = """
//@version=6
indicator("wma")
plot(ta.wma(close, 3), "wma")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        // weights 1,2,3 / 6: (1+4+9)/6 = 14/6; (2+6+12)/6 = 20/6
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 14.0 / 6, 20.0 / 6 },
            PineLibraryTestSupport.Plot(source, "wma", bars));
    }

    [Fact]
    public void WmaReturnsNaOnAnNaBarAndFillsNaPositionsFromTheLastValue()
    {
        string source = """
//@version=6
indicator("wma na")
plot(ta.wma(close == 4 ? na : close, 2), "wma")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5, 6);
        // source: 1,2,3,na,5,6; bar 3 is na; bar 4 replaces bar 3's na with 3:
        // (1*3 + 2*5)/3 = 13/3; bar 5: (1*5 + 2*6)/3 = 17/3
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, 5.0 / 3, 8.0 / 3, double.NaN, 13.0 / 3, 17.0 / 3 },
            PineLibraryTestSupport.Plot(source, "wma", bars));
    }

    [Fact]
    public void VwmaWeightsByVolumeAndSkipsNaPairs()
    {
        string source = """
//@version=6
indicator("vwma")
plot(ta.vwma(close, 2), "vwma")
plot(ta.vwma(close == 2 ? na : close, 2), "vwmaNa")
""";
        var bars = PineLibraryTestSupport.Ohlc(
            (1, 2, 0, 1, 100),
            (2, 3, 1, 2, 200),
            (3, 4, 2, 3, 300),
            (4, 5, 3, 4, 400));
        // (1*100 + 2*200)/300 = 5/3; (2*200 + 3*300)/500 = 13/5; (3*300 + 4*400)/700 = 25/7
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, 5.0 / 3, 13.0 / 5, 25.0 / 7 },
            PineLibraryTestSupport.Plot(source, "vwma", bars));
        // bar 1 source na -> skipped; bar 2 uses pairs (1,100) and (3,300): 1000/400 = 2.5
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, double.NaN, 2.5, 25.0 / 7 },
            PineLibraryTestSupport.Plot(source, "vwmaNa", bars));
    }

    [Fact]
    public void SwmaUsesTheSymmetricFourBarWeightsAndSkipsNa()
    {
        string source = """
//@version=6
indicator("swma")
plot(ta.swma(close), "swma")
plot(ta.swma(close == 2 ? na : close), "swmaNa")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5, 6);
        // weights 1,2,2,1 / 6: (1+4+6+4)/6 = 2.5; (2+6+8+5)/6 = 3.5
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, double.NaN, double.NaN, 15.0 / 6, 21.0 / 6, 27.0 / 6 },
            PineLibraryTestSupport.Plot(source, "swma", bars));
        // na is included, so the window only becomes valid once the na leaves it at bar 5: (3,4,5,6)
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 27.0 / 6 },
            PineLibraryTestSupport.Plot(source, "swmaNa", bars));
    }

    [Fact]
    public void HmaCombinesTwoWmaLengths()
    {
        string source = """
//@version=6
indicator("hma")
plot(ta.hma(close, 4), "hma")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5, 6, 7, 8);
        // wma2: 5/3, 11/3, 17/3, 23/3, 29/3, 35/3, 41/3
        // wma4: 3 (1..4), 4 (2..5), 5 (3..6), 6 (4..7), 7 (5..8)
        // diff = 2*wma2 - wma4: 13/3, 16/3, 19/3, 22/3, 25/3
        // wma2(diff) at bars 4,5: (13/3 + 32/3)/3 = 5; (16/3 + 38/3)/3 = 6
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, double.NaN, double.NaN, double.NaN, 5.0, 6.0, 7.0, 8.0 },
            PineLibraryTestSupport.Plot(source, "hma", bars));
    }

    [Fact]
    public void AlmaIsGaussianWeightedAndNaProducesNa()
    {
        string source = """
//@version=6
indicator("alma")
plot(ta.alma(close, 3, 0.5, 3), "alma")
plot(ta.alma(close == 4 ? na : close, 3, 0.5, 3), "almaNa")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        // length 3, offset 0.5, sigma 3: m = 1.7? no, m = floor(0.5*(3-1)) = 1,
        // s = 3/3 = 1, symmetric weights exp(0), exp(-1/2), exp(0) around the middle 2.
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2.0, 3.0 },
            PineLibraryTestSupport.Plot(source, "alma", bars));
        // na is included in the window and produces na (reference remarks)
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2.0, double.NaN },
            PineLibraryTestSupport.Plot(source, "almaNa", bars));
    }

    [Fact]
    public void BollingerBandsAndWidthUsePopulationStdev()
    {
        string source = """
//@version=6
indicator("bb")
[basis, upper, lower] = ta.bb(close, 3, 2)
plot(basis, "basis")
plot(upper, "upper")
plot(lower, "lower")
plot(ta.bbw(close, 3, 2), "bbw")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        double sd = Math.Sqrt(2.0 / 3);
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2.0, 3.0 },
            PineLibraryTestSupport.Plot(source, "basis", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2 + 2 * sd, 3 + 2 * sd },
            PineLibraryTestSupport.Plot(source, "upper", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2 - 2 * sd, 3 - 2 * sd },
            PineLibraryTestSupport.Plot(source, "lower", bars));
        // width = 2 * mult * stdev = 4*sd; relative to basis: 4*sd/2, 4*sd/3
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 200 * sd, 400 * sd / 3 },
            PineLibraryTestSupport.Plot(source, "bbw", bars));
    }

    [Fact]
    public void KeltnerUsesEmaBasisAndSelectableRange()
    {
        string source = """
//@version=6
indicator("kc")
[m1, u1, l1] = ta.kc(close, 2, 2, true)
plot(m1, "mid")
plot(u1, "up")
plot(l1, "lo")
[m2, u2, l2] = ta.kc(close, 2, 2, false)
plot(u2, "upFalse")
plot(l2, "loFalse")
plot(ta.kcw(close, 2, 2), "kcw")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        // ema2 basis: na,1.5,2.5,3.5,4.5
        // true range (handle_na false): na,2,2,2,2 -> ema2 range: na,na,2,2,2
        // high-low: 2,2,2,2,2 -> ema2 range: na,2,2,2,2
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 1.5, 2.5, 3.5, 4.5 },
            PineLibraryTestSupport.Plot(source, "mid", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 6.5, 7.5, 8.5 },
            PineLibraryTestSupport.Plot(source, "up", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, -1.5, -0.5, 0.5 },
            PineLibraryTestSupport.Plot(source, "lo", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 5.5, 6.5, 7.5, 8.5 },
            PineLibraryTestSupport.Plot(source, "upFalse", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, -2.5, -1.5, -0.5, 0.5 },
            PineLibraryTestSupport.Plot(source, "loFalse", bars));
        // width (upper-lower)/basis = (4*rangeEma)/basis: 8/2.5, 8/3.5, 8/4.5
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 8.0 / 2.5, 8.0 / 3.5, 8.0 / 4.5 },
            PineLibraryTestSupport.Plot(source, "kcw", bars));
    }
}
