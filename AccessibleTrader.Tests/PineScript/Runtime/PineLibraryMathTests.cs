using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryMathTests
{
    [Fact]
    public void MathConstantsHaveTheReferenceValues()
    {
        string source = """
//@version=6
indicator("c")
plot(math.pi, "pi")
plot(math.e, "e")
plot(math.phi, "phi")
plot(math.rphi, "rphi")
""";
        var bars = PineLibraryTestSupport.Bars(1);
        PineLibraryTestSupport.AssertSeries(PineLibraryTestSupport.Values(3.1415926535897932),
            PineLibraryTestSupport.Plot(source, "pi", bars));
        PineLibraryTestSupport.AssertSeries(PineLibraryTestSupport.Values(2.7182818284590452),
            PineLibraryTestSupport.Plot(source, "e", bars));
        PineLibraryTestSupport.AssertSeries(PineLibraryTestSupport.Values(1.6180339887498948),
            PineLibraryTestSupport.Plot(source, "phi", bars));
        PineLibraryTestSupport.AssertSeries(PineLibraryTestSupport.Values(0.6180339887498948),
            PineLibraryTestSupport.Plot(source, "rphi", bars));
    }

    [Fact]
    public void TrigAndExponentialFunctionsHaveHandWorkedValuesAndPropagateNa()
    {
        string source = """
//@version=6
indicator("m")
plot(math.acos(0.5), "acos")
plot(math.asin(0.5), "asin")
plot(math.atan(1), "atan")
plot(math.cos(0), "cos")
plot(math.sin(0), "sin")
plot(math.tan(0), "tan")
plot(math.exp(0), "exp")
plot(math.exp(1), "exp1")
plot(math.log10(1000), "log10")
plot(math.todegrees(math.pi), "degrees")
plot(math.toradians(180), "radians")
plot(math.cos(close == 20 ? na : 0), "cosNa")
plot(math.log10(close == 20 ? na : 1000), "logNa")
plot(math.exp(close == 20 ? na : 0), "expNa")
""";
        var bars = PineLibraryTestSupport.Bars(10, 20, 30);
        var expected = new Dictionary<string, double>
        {
            ["acos"] = Math.PI / 3,
            ["asin"] = Math.PI / 6,
            ["atan"] = Math.PI / 4,
            ["cos"] = 1,
            ["sin"] = 0,
            ["tan"] = 0,
            ["exp"] = 1,
            ["exp1"] = Math.E,
            ["log10"] = 3,
            ["degrees"] = 180,
            ["radians"] = Math.PI,
        };
        foreach (var pair in expected)
        {
            double[] actual = PineLibraryTestSupport.Plot(source, pair.Key, bars);
            // bar 0 and 2 have the constant input; bar 1 in the na checks is separate
            if (pair.Key is "cosNa" or "logNa" or "expNa") continue;
            PineLibraryTestSupport.AssertSeries(new[] { pair.Value, pair.Value, pair.Value }, actual);
        }
        PineLibraryTestSupport.AssertSeries(new[] { 1, double.NaN, 1 },
            PineLibraryTestSupport.Plot(source, "cosNa", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 3, double.NaN, 3 },
            PineLibraryTestSupport.Plot(source, "logNa", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 1, double.NaN, 1 },
            PineLibraryTestSupport.Plot(source, "expNa", bars));
    }

    [Fact]
    public void MathAvgIsVariadicAndIgnoresMissingArgumentsButNotNa()
    {
        string source = """
//@version=6
indicator("avg")
plot(math.avg(1, 2, 4), "avg")
plot(math.avg(1, close == 20 ? na : 2, 4), "avgNa")
""";
        var bars = PineLibraryTestSupport.Bars(10, 20, 30);
        PineLibraryTestSupport.AssertSeries(new[] { 7.0 / 3, 7.0 / 3, 7.0 / 3 },
            PineLibraryTestSupport.Plot(source, "avg", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 7.0 / 3, double.NaN, 7.0 / 3 },
            PineLibraryTestSupport.Plot(source, "avgNa", bars));
    }

    [Fact]
    public void MathSumSkipsNaNeedsLengthValuesAndKeepsOneValuePerBarInALoop()
    {
        string source = """
//@version=6
indicator("sum")
plot(math.sum(close == 20 ? na : close, 3), "sum")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 20, 4, 5);
        // bar 0: 1 value, na; bar 1: 2 values, na; bar 2: still 1 and 2, na;
        // bar 3: 1 + 2 + 4 = 7; bar 4: 2 + 4 + 5 = 11
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN, 7, 11 },
            PineLibraryTestSupport.Plot(source, "sum", bars));

        string loop = """
//@version=6
indicator("sum loop")
total = 0.0
for i = 0 to 1
    total += math.sum(close, 2)
plot(total, "loop")
""";
        // sma-like sum of two: bar0 na, bar1 3, bar2 5, bar3 7; twice per bar, same bar not committed inside the loop
        var loopBars = PineLibraryTestSupport.Bars(1, 2, 3, 4);
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, 6, 10, 14 },
            PineLibraryTestSupport.Plot(loop, "loop", loopBars));
    }

    [Fact]
    public void MathRoundToMintickRoundsToTheTickAndNaWithoutOne()
    {
        string source = """
//@version=6
indicator("tick")
plot(math.round_to_mintick(1.2), "a")
plot(math.round_to_mintick(1.25), "b")
plot(math.round_to_mintick(close == 20 ? na : 1.2), "c")
""";
        var bars = PineLibraryTestSupport.Bars(10, 20, 30);
        var options = new PineRuntimeOptions { MinTick = 0.5 };
        // 1.2 / 0.5 = 2.4 ticks -> 2 ticks = 1.0; 1.25 / 0.5 = 2.5 -> ties up 3 ticks = 1.5
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, 1.0, 1.0 },
            PineLibraryTestSupport.Plot(source, "a", bars, options));
        PineLibraryTestSupport.AssertSeries(new[] { 1.5, 1.5, 1.5 },
            PineLibraryTestSupport.Plot(source, "b", bars, options));
        PineLibraryTestSupport.AssertSeries(new[] { 1.0, double.NaN, 1.0 },
            PineLibraryTestSupport.Plot(source, "c", bars, options));
        PineLibraryTestSupport.AssertSeries(new[] { double.NaN, double.NaN, double.NaN },
            PineLibraryTestSupport.Plot(source, "a", bars, new PineRuntimeOptions()));
    }

    [Fact]
    public void MathRandomIsDeterministicForASeedAndStaysInRange()
    {
        string source = """
//@version=6
indicator("rnd")
plot(math.random(0, 10, 42), "r")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3, 4, 5);
        var first = PineLibraryTestSupport.Plot(source, "r", bars);
        var second = PineLibraryTestSupport.Plot(source, "r", bars);
        Assert.Equal(first, second);
        Assert.Contains(first, value => value >= 0 && value < 10);

        string other = """
//@version=6
indicator("rnd")
plot(math.random(0, 10, 43), "r")
""";
        var different = PineLibraryTestSupport.Plot(other, "r", bars);
        Assert.NotEqual(first, different);
    }
}
