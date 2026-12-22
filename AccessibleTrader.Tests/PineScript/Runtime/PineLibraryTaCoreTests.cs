using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryTaCoreTests
{
    [Fact]
    public void TrueRangeFunctionAndVariablesDifferOnTheFirstBar()
    {
        string source = """
//@version=6
indicator("tr")
plot(ta.tr(true), "fnTrue")
plot(ta.tr(false), "fnFalse")
plot(ta.tr, "varTr")
""";
        var bars = PineLibraryTestSupport.Bars(10, 12, 11);
        // bar 0: high 11, low 9 -> true range 2; false range needs a previous close
        // bar 1: high 13, low 11, prev close 10 -> max(2, 3, 1) = 3
        // bar 2: high 12, low 10, prev close 12 -> max(2, 0, 2) = 2
        PineLibraryTestSupport.AssertSeries(new[] { 2.0, 3.0, 2.0 },
            PineLibraryTestSupport.Plot(source, "fnTrue", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 3.0, 2.0 },
            PineLibraryTestSupport.Plot(source, "fnFalse", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 3.0, 2.0 },
            PineLibraryTestSupport.Plot(source, "varTr", bars));
    }

    [Fact]
    public void AtrIsWilderSmoothedTrueRange()
    {
        string source = """
//@version=6
indicator("atr")
plot(ta.atr(2), "atr")
""";
        var bars = PineLibraryTestSupport.Bars(10, 12, 14, 16, 18);
        // true ranges are [2, 3, 3, 3, 3]
        // rma(2) seeds bar 1 with (2+3)/2 = 2.5, then 3 -> 2.75, 2.875, 2.9375
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 2.5, 2.75, 2.875, 2.9375 },
            PineLibraryTestSupport.Plot(source, "atr", bars));
    }

    [Fact]
    public void StdevAndVarianceAreBiasedByDefaultAndIgnoreNa()
    {
        string source = """
//@version=6
indicator("stdev")
plot(ta.stdev(close, 3), "stdev")
plot(ta.stdev(close, 3, false), "stdevUnbiased")
plot(ta.variance(close, 3), "variance")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        // window (1,2,3): mean 2, squared deviations 2, biased 2/3, unbiased 2/2 = 1
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, double.NaN, Math.Sqrt(2.0 / 3), Math.Sqrt(2.0 / 3), Math.Sqrt(2.0 / 3) },
            PineLibraryTestSupport.Plot(source, "stdev", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 1.0, 1.0, 1.0 },
            PineLibraryTestSupport.Plot(source, "stdevUnbiased", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2.0 / 3, 2.0 / 3, 2.0 / 3 },
            PineLibraryTestSupport.Plot(source, "variance", bars));

        string naSource = """
//@version=6
indicator("stdev na")
plot(ta.stdev(close == 20 ? na : close, 3), "stdev")
""";
        // valid source values are 10, 30, 40; window of the last 3 valid values is 10,30,40
        // mean 80/3, squared deviations 2500/9 + 100/9 + 1600/9 = 4200/9, /3 = 1400/9
        var naBars = PineLibraryTestSupport.Bars(10, 20, 30, 40);
        PineLibraryTestSupport.AssertSeries(
            new[] { double.NaN, double.NaN, double.NaN, Math.Sqrt(1400.0 / 9) },
            PineLibraryTestSupport.Plot(naSource, "stdev", naBars));
    }

    [Fact]
    public void Phase3WindowFunctionsSkipNaWhileEmaAndRmaReportNaAndKeepState()
    {
        string source = """
//@version=6
indicator("core na")
src = close == 4 ? na : close
plot(ta.sma(src, 2), "sma")
plot(ta.ema(src, 2), "ema")
plot(ta.rma(src, 2), "rma")
plot(ta.highest(src, 2), "highest")
plot(ta.lowest(src, 2), "lowest")
""";
        var bars = PineLibraryTestSupport.Bars(1, 3, 4, 5);
        // source values: 1, 3, na, 5
        // sma: window of last two non-na values; na bar keeps the previous result -> na,2,2,4
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 2.0, 2.0, 4.0 },
            PineLibraryTestSupport.Plot(source, "sma", bars));
        // ema/rma seed with the mean of two values (bar 1 = 2), give na on bar 2 and resume:
        // ema(2) alpha 2/3: 2/3*5 + 1/3*2 = 4; rma(2) alpha 1/2: 1/2*5 + 1/2*2 = 3.5
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 2.0, double.NaN, 4.0 },
            PineLibraryTestSupport.Plot(source, "ema", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 2.0, double.NaN, 3.5 },
            PineLibraryTestSupport.Plot(source, "rma", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 3.0, 3.0, 5.0 },
            PineLibraryTestSupport.Plot(source, "highest", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 1.0, 1.0, 3.0 },
            PineLibraryTestSupport.Plot(source, "lowest", bars));
    }

    [Fact]
    public void DevIsMeanAbsoluteDeviationOverTheWindow()
    {
        string source = """
//@version=6
indicator("dev")
plot(ta.dev(close, 3), "dev")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        // window (1,2,3), mean 2, |dev| sum = 2, /3 = 2/3
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2.0 / 3, 2.0 / 3 },
            PineLibraryTestSupport.Plot(source, "dev", bars));
    }

    [Fact]
    public void CciUsesMeanAbsoluteDeviationAndHandlesNa()
    {
        string source = """
//@version=6
indicator("cci")
plot(ta.cci(close, 3), "cci")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        // window (1,2,3): mean 2, md 2/3, (3-2)/(0.015 * 2/3) = 1/0.01 = 100
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 100.0, 100.0, 100.0 },
            PineLibraryTestSupport.Plot(source, "cci", bars));

        string naSource = """
//@version=6
indicator("cci na")
plot(ta.cci(close == 2 ? na : close, 3), "cci")
""";
        // na is included in cci's window and yields na while it remains in the last 3 bars;
        // at bar 4 the window is (3,4,5): mean 4, md 2/3, (5-4)/(0.015*2/3)=100.
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, double.NaN, 100.0 },
            PineLibraryTestSupport.Plot(naSource, "cci", bars));
    }

    [Fact]
    public void RsiIsWilderSmoothedUpDownRatio()
    {
        string source = """
//@version=6
indicator("rsi")
plot(ta.rsi(close, 3), "rsi")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5, 4);
        // changes: 1,1,1,1,-1. Up series seeds at bar 3 with mean 1, down 0 -> 100.
        // bar 5: up = (1/3)*0 + (2/3)*1 = 2/3; down = (1/3)*1 + (2/3)*0 = 1/3;
        // RS = 2 -> 100 - 100/3 = 66.66666666666667
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 100.0, 100.0, 66.66666666666667 },
            PineLibraryTestSupport.Plot(source, "rsi", bars));

        string loop = """
//@version=6
indicator("rsi loop")
acc = 0.0
for i = 0 to 1
    acc += nz(ta.rsi(close, 2), 10)
plot(acc, "loop")
""";
        // rsi(2) on (1,2,3,4): na,na,100,100; two calls per bar both see prior bars
        PineLibraryTestSupport.AssertSeries(new[] { 20.0, 20.0, 200.0, 200.0 },
            PineLibraryTestSupport.Plot(loop, "loop", PineLibraryTestSupport.Bars(1, 2, 3, 4)));
    }

    [Fact]
    public void MacdReturnsMacdSignalAndHistogram()
    {
        string source = """
//@version=6
indicator("macd")
[m, s, h] = ta.macd(close, 2, 3, 2)
plot(m, "macd")
plot(s, "signal")
plot(h, "hist")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5, 6);
        // fast ema(2): na,1.5,2.5,3.5,4.5,5.5; slow ema(3): na,na,2,3,4,5
        // macd: na,na,0.5,0.5,0.5,0.5; signal ema(2): na,na,na,0.5,0.5,0.5; hist 0
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 0.5, 0.5, 0.5, 0.5 },
            PineLibraryTestSupport.Plot(source, "macd", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 0.5, 0.5, 0.5 },
            PineLibraryTestSupport.Plot(source, "signal", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 0.0, 0.0, 0.0 },
            PineLibraryTestSupport.Plot(source, "hist", bars));
    }

    [Fact]
    public void CrossBarssinceAndHighestLowestBars()
    {
        string cross = """
//@version=6
indicator("cross")
plot(ta.cross(close, 15) ? 1 : 0, "cross")
""";
        // closes 10,14,16,12,16 cross 15 on bars 2 (up), 3 (down), 4 (up)
        var bars = PineLibraryTestSupport.Bars(10, 14, 16, 12, 16);
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 1.0, 1.0, 1.0 },
            PineLibraryTestSupport.Plot(cross, "cross", bars));

        string since = """
//@version=6
indicator("since")
plot(ta.barssince(close > 15), "since")
""";
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 0.0, 1.0, 2.0 },
            PineLibraryTestSupport.Plot(since, "since", PineLibraryTestSupport.Bars(10, 14, 16, 12, 13)));

        string extremes = """
//@version=6
indicator("extremes")
plot(ta.highestbars(close, 3), "hb")
plot(ta.lowestbars(close, 3), "lb")
""";
        // closes 5,3,7,4,6; highestbars: window 5,3,7 -> 0, then 7 at offset 1 -> -1, then 7 at offset 2 -> -2
        // lowestbars: 3 at offset 1 -> -1, at offset 2 -> -2, then 4 at offset 1 -> -1
        var extBars = PineLibraryTestSupport.Bars(5, 3, 7, 4, 6);
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 0.0, -1.0, -2.0 },
            PineLibraryTestSupport.Plot(extremes, "hb", extBars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, -1.0, -2.0, -1.0 },
            PineLibraryTestSupport.Plot(extremes, "lb", extBars));
    }

    [Fact]
    public void LinregMedianAndNaWindowClearing()
    {
        string lin = """
//@version=6
indicator("linreg")
plot(ta.linreg(close, 3, 0), "lineNow")
plot(ta.linreg(close, 3, 1), "linePrev")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 3.0, 4.0, 5.0 },
            PineLibraryTestSupport.Plot(lin, "lineNow", bars));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, 2.0, 3.0, 4.0 },
            PineLibraryTestSupport.Plot(lin, "linePrev", bars));

        string naLin = """
//@version=6
indicator("linreg na")
plot(ta.linreg(close == 2 ? na : close, 2, 0), "line")
""";
        // valid values 1,3,4: bar 3 window (3,4) slope 1, x=1 -> 4
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 4.0 },
            PineLibraryTestSupport.Plot(naLin, "line", PineLibraryTestSupport.Bars(1, 2, 3, 4)));

        string median = """
//@version=6
indicator("median")
plot(ta.median(close == 2 ? na : close, 3), "median")
""";
        // valid 1,3,4,5: bar 3 window (1,3,4) -> 3; bar 4 window (3,4,5) -> 4
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 3.0, 4.0 },
            PineLibraryTestSupport.Plot(median, "median", bars));
    }
}
