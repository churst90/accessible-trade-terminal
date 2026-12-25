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
        Assert.Equal(("Reversal bulge", 27.0, 0), (runner.Levels[0].Title, runner.Levels[0].Price, runner.Levels[0].Id));
        Assert.Equal(("Bulge exit", 26.5, 1), (runner.Levels[1].Title, runner.Levels[1].Price, runner.Levels[1].Id));
        // TradingView's look for an unstyled hline (probe o4): dashed, width 1, no colour of its own.
        Assert.All(runner.Levels, l => Assert.Equal(("dashed", 1, (uint?)null, true), (l.LineStyle, l.LineWidth, l.Colour, l.HasTitle)));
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
        var p1 = runner.Plots.Single(p => p.Title == "p1");
        var p2 = runner.Plots.Single(p => p.Title == "p2");
        Assert.Equal((PinePlotKind.Line, 2, "line", "dashed"), (p1.Kind, p1.Style.LineWidth, p1.Style.PlotStyle, p1.Style.LineStyle));
        Assert.Equal(PineDisplay.All & ~PineDisplay.StatusLine, p2.Style.Display);
        Assert.False(p2.HasColour);
        var fill = Assert.Single(runner.Fills);
        Assert.Equal((PineOutputDefaults.PlotFillTitle, false), (fill.Title, fill.HasTitle));
        Assert.Equal(new PineOutputHandle(PineOutputHandleKind.Plot, 0), fill.First);
        Assert.Equal(new PineOutputHandle(PineOutputHandleKind.Plot, 1), fill.Second);
        Assert.Equal(3, fill.Colours.Count);
        var background = runner.Plots.Single(p => p.Kind == PinePlotKind.Background);
        var bars = runner.Plots.Single(p => p.Kind == PinePlotKind.BarColour);
        Assert.Equal(PineOutputDefaults.BackgroundTitle, background.Title);
        Assert.Equal(PineOutputDefaults.BarColourTitle, bars.Title);
        Assert.All(background.Values, v => Assert.True(double.IsNaN(v)));
        Assert.Equal(3, background.Colours.Count);
        // Bars(...) makes open equal to close, so close > open is false and every bar is red.
        Assert.All(bars.Colours, c => Assert.Equal(0xFFF23645u, c));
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
    public void PlotcandleAndPlotbarRecordAllFourPricesAndTheirColours()
    {
        string source = """
//@version=6
indicator("candles")
plotcandle(open, high, low, close, "C", close > 25 ? color.teal : na, wickcolor = color.gray)
plotbar(open, high, low, close)
""";
        var bars = PineLibraryTestSupport.Ohlc((10, 12, 9, 11, 1), (20, 24, 19, 23, 1), (30, 31, 28, 29, 1));
        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(bars);
        Assert.Null(runner.Error);
        Assert.Empty(runner.Unsupported);
        var candle = runner.Plots[0];
        var bar = runner.Plots[1];
        Assert.Equal((PinePlotKind.Candle, "C"), (candle.Kind, candle.Title));
        Assert.Equal((PinePlotKind.OhlcBar, PineOutputDefaults.OhlcBarTitle), (bar.Kind, bar.Title));
        foreach (var s in new[] { candle, bar })
        {
            PineLibraryTestSupport.AssertSeries(new[] { 10.0, 20, 30 }, s.Open.ToArray());
            PineLibraryTestSupport.AssertSeries(new[] { 12.0, 24, 31 }, s.High.ToArray());
            PineLibraryTestSupport.AssertSeries(new[] { 9.0, 19, 28 }, s.Low.ToArray());
            PineLibraryTestSupport.AssertSeries(new[] { 11.0, 23, 29 }, s.Values.ToArray());
        }
        Assert.Equal(new uint?[] { null, null, 0xFF089981u }, candle.Colours.ToArray());
        Assert.Equal(0xFF787B86u, candle.Style.WickColour);
        Assert.Null(candle.Style.BorderColour);
        Assert.False(bar.HasColour);
    }

    [Fact]
    public void EveryOutputConstantLowersAndTwoDifferentConstantsAreNeverEqual()
    {
        string[] prefixes = { "shape.", "location.", "plot.", "hline.", "display.", "format." };
        var names = PineBuiltins.Instance.Constants.Keys
            .Where(n => prefixes.Any(p => n.StartsWith(p, StringComparison.Ordinal)))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(46, names.Count);
        // Within one family no two constants share a value; display.* carry TradingView's own flags
        // (probe o5), which a script adds and subtracts.
        var families = new Dictionary<string, HashSet<double>>();
        var lines = new List<string> { "//@version=6", "indicator(\"constants\")" };
        for (int i = 0; i < names.Count; i++)
        {
            Assert.True(PineBuiltinRegistry.IsSupportedConstant(names[i]), names[i]);
            double value = PineBuiltinRegistry.ConstantValue(names[i]).Number;
            Assert.False(double.IsNaN(value), names[i]);
            string family = prefixes.First(p => names[i].StartsWith(p, StringComparison.Ordinal));
            if (!families.TryGetValue(family, out var values)) families[family] = values = new HashSet<double>();
            Assert.True(values.Add(value), "duplicate value for " + names[i]);
            lines.Add($"c{i} = {names[i]}");
        }
        var display = names.Where(n => n.StartsWith("display.", StringComparison.Ordinal))
            .ToDictionary(n => n, n => PineBuiltinRegistry.ConstantValue(n).Number);
        Assert.Equal(new Dictionary<string, double>
        {
            ["display.all"] = 4294967295, ["display.data_window"] = 2, ["display.none"] = 0, ["display.pane"] = 1,
            ["display.pine_screener"] = 16, ["display.price_scale"] = 4, ["display.status_line"] = 8,
        }, display);
        var bound = PineCompiler.Check(string.Join("\n", lines));
        Assert.Empty(bound.Diagnostics);
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        Assert.Empty(runner.Unsupported);
    }

    // size.* are TradingView's own words (probe d1), because v6 drawings take a word or a number of points.
    [Fact]
    public void SizeConstantsAreTheirOwnWords()
    {
        var sizes = PineBuiltins.Instance.Constants.Keys
            .Where(n => n.StartsWith("size.", StringComparison.Ordinal))
            .ToDictionary(n => n, n => PineBuiltinRegistry.ConstantValue(n).AsString);
        Assert.Equal(new Dictionary<string, string?>
        {
            ["size.auto"] = "auto", ["size.tiny"] = "tiny", ["size.small"] = "small",
            ["size.normal"] = "normal", ["size.large"] = "large", ["size.huge"] = "huge",
        }, sizes);
    }
}
