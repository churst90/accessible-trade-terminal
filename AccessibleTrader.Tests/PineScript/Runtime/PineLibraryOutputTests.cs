using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryOutputTests
{
    [Fact]
    public void PlotshapePlotcharPlotarrowAndAlertconditionRecordTitlesKindsAndValues()
    {
        string source = """
//@version=6
indicator("outputs")
cond = close == 15 ? na : close > 10
plotshape(cond, "Buy", shape.labelup, location.belowbar, color.green, text = "Buy")
plotchar(cond, "Mark", "x")
plotchar(cond, "MarkNoChar")
plotshape(close == 15 ? na : close, "Numeric")
plotarrow(close - 15, "Arrow")
alertcondition(cond, "Alarm", "message")
""";
        var bars = PineLibraryTestSupport.Bars(5, 15, 20);
        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(bars);
        Assert.Null(runner.Error);
        var buy = runner.Plots.First(p => p.Title == "Buy");
        var mark = runner.Plots.First(p => p.Title == "Mark");
        var markNoChar = runner.Plots.First(p => p.Title == "MarkNoChar");
        var numeric = runner.Plots.First(p => p.Title == "Numeric");
        var arrow = runner.Plots.First(p => p.Title == "Arrow");
        var alarm = runner.Plots.First(p => p.Title == "Alarm");
        Assert.Equal(PinePlotKind.Shape, buy.Kind);
        Assert.Equal(PinePlotKind.Character, mark.Kind);
        Assert.Equal(PinePlotKind.Character, markNoChar.Kind);
        Assert.Equal(PinePlotKind.Shape, numeric.Kind);
        Assert.Equal(PinePlotKind.Arrow, arrow.Kind);
        Assert.Equal(PinePlotKind.AlertCondition, alarm.Kind);
        // false=0, na=0, true=1
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 1.0 }, buy.Values.ToArray());
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 1.0 }, mark.Values.ToArray());
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 1.0 }, markNoChar.Values.ToArray());
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 1.0 }, alarm.Values.ToArray());
        // numeric plotshape keeps the value and keeps na as na
        PineLibraryTestSupport.AssertSeries(new[] { 5.0, double.NaN, 20.0 }, numeric.Values.ToArray());
        PineLibraryTestSupport.AssertSeries(new[] { -10.0, 0.0, 5.0 }, arrow.Values.ToArray());
    }

    [Fact]
    public void HlineRecordsEachLevelOnceWithoutASeries()
    {
        string source = """
//@version=6
indicator("levels")
hline(27, "Reversal bulge")
hline(26.5, "Bulge exit")
""";
        var bars = PineLibraryTestSupport.Bars(10, 20, 30, 40, 50);
        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(bars);
        Assert.Null(runner.Error);
        Assert.Empty(runner.Plots);
        Assert.Equal(2, runner.Levels.Count);
        Assert.Equal(new PineLevel("Reversal bulge", 27), runner.Levels[0]);
        Assert.Equal(new PineLevel("Bulge exit", 26.5), runner.Levels[1]);
    }

    [Fact]
    public void FillBgcolorBarcolorAndPlotExtraArgumentsAreAcceptedAndEvaluated()
    {
        string source = """
//@version=6
indicator("accepted")
p1 = plot(close, "p1", color.new(color.red, 50), 2, plot.style_line, linestyle = plot.linestyle_dashed)
p2 = plot(open, "p2", display = display.all - display.status_line)
fill(p1, p2, color.new(color.green, 90))
bgcolor(close > 0 ? color.new(color.red, 70) : color.red)
barcolor(close > open ? color.green : color.red)
""";
        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(PineLibraryTestSupport.Bars(10, 20, 30));
        Assert.Null(runner.Error);
        Assert.Contains(runner.Plots, p => p.Title == "p1" && p.Kind == PinePlotKind.Line);
        Assert.Equal(PinePlotKind.Line, runner.Plots.First(p => p.Title == "p1").Kind);
    }

    [Fact]
    public void RuntimeErrorInsideAnOutputArgumentIsStillRaised()
    {
        string fail = """
//@version=6
indicator("err")
fail() =>
    runtime.error("output argument broke")
    color.red
bgcolor(fail())
plot(close, "p", color = fail())
""";
        var bound = PineCompiler.Check(fail);
        Assert.Empty(bound.Diagnostics);
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        runner.RunHistory(PineLibraryTestSupport.Bars(10, 20));
        Assert.NotNull(runner.Error);
        Assert.Contains("output argument broke", runner.Error!.Message);
    }

    [Fact]
    public void PlotcandleAndPlotbarAreRefusedByNameForNow()
    {
        string source = """
//@version=6
indicator("candles")
plotcandle(open, high, low, close)
plotbar(open, high, low, close)
""";
        var bound = PineCompiler.Check(source);
        Assert.Empty(bound.Diagnostics);
        var result = PineLowering.Lower(bound, new PineRuntimeOptions());
        Assert.False(result.Succeeded);
        Assert.Equal(new[] { "plotcandle", "plotbar" },
            result.Unsupported.Select(u => u.Name).ToArray());
    }

    [Fact]
    public void EveryOutputConstantLowersAndTwoDifferentConstantsAreNeverEqual()
    {
        string[] prefixes = { "shape.", "location.", "size.", "plot.", "hline.", "display.", "format." };
        var names = PineBuiltins.Instance.Constants.Keys
            .Where(n => prefixes.Any(p => n.StartsWith(p, StringComparison.Ordinal)))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(52, names.Count);
        var values = new HashSet<double>();
        var lines = new List<string> { "//@version=6", "indicator(\"constants\")" };
        for (int i = 0; i < names.Count; i++)
        {
            Assert.True(PineBuiltinRegistry.IsSupportedConstant(names[i]), names[i]);
            double value = PineBuiltinRegistry.ConstantValue(names[i]).Number;
            Assert.False(double.IsNaN(value), names[i]);
            Assert.True(values.Add(value), "duplicate value for " + names[i]);
            lines.Add($"c{i} = {names[i]}");
        }
        var bound = PineCompiler.Check(string.Join("\n", lines));
        Assert.Empty(bound.Diagnostics);
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        Assert.Empty(runner.Unsupported);
    }
}
