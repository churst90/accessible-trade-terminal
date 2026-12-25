using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Tests.PineScript.Host;

public class PineProviderMetadataTests
{
    private static (PineIndicatorProvider Provider, IndicatorMetadata Meta) Load(string body,
        string header = "indicator(\"Test\", overlay=true)")
        => LoadRaw($"//@version=6\n{header}\n{body}\n");

    private static (PineIndicatorProvider Provider, IndicatorMetadata Meta) LoadRaw(string source)
    {
        var p = new PineIndicatorProvider(source);
        Assert.True(p.Diagnostics.Count == 0, string.Join(" | ", p.Diagnostics.Select(d => d.Message)));
        Assert.True(p.Unsupported.Count == 0, string.Join(" | ", p.Unsupported.Select(u => u.Message)));
        var meta = Assert.Single(p.GetIndicators());
        return (p, meta);
    }

    [Theory]
    [InlineData("plot(close, style=plot.style_line)", ComponentDisplayType.Line)]
    [InlineData("plot(close, style=plot.style_linebr)", ComponentDisplayType.Line)]
    [InlineData("plot(close, style=plot.style_stepline)", ComponentDisplayType.StepLine)]
    [InlineData("plot(close, style=plot.style_stepline_diamond)", ComponentDisplayType.StepLine)]
    [InlineData("plot(close, style=plot.style_area)", ComponentDisplayType.Area)]
    [InlineData("plot(close, style=plot.style_areabr)", ComponentDisplayType.Area)]
    [InlineData("plot(close, style=plot.style_histogram)", ComponentDisplayType.Histogram)]
    [InlineData("plot(close, style=plot.style_columns)", ComponentDisplayType.Bar)]
    [InlineData("plot(close, style=plot.style_circles)", ComponentDisplayType.Dot)]
    [InlineData("plot(close, style=plot.style_cross)", ComponentDisplayType.Cross)]
    [InlineData("plot(close)", ComponentDisplayType.Line)]
    public void PlotStyleMap(string statement, ComponentDisplayType expected)
    {
        var (_, meta) = Load(statement);
        Assert.Equal(expected, meta.Components.Single().DisplayType);
    }

    [Theory]
    [InlineData("triangleup", ComponentDisplayType.TriangleUp)]
    [InlineData("triangledown", ComponentDisplayType.TriangleDown)]
    [InlineData("diamond", ComponentDisplayType.Diamond)]
    [InlineData("square", ComponentDisplayType.Square)]
    [InlineData("xcross", ComponentDisplayType.Cross)]
    [InlineData("cross", ComponentDisplayType.Cross)]
    [InlineData("circle", ComponentDisplayType.Dot)]
    [InlineData("arrowup", ComponentDisplayType.Arrow)]
    [InlineData("arrowdown", ComponentDisplayType.Arrow)]
    [InlineData("flag", ComponentDisplayType.Dot)]
    [InlineData("labelup", ComponentDisplayType.Dot)]
    [InlineData("labeldown", ComponentDisplayType.Dot)]
    public void ShapeStyleMap(string shape, ComponentDisplayType expected)
    {
        var (_, meta) = Load($"plotshape(close > 0, style=shape.{shape}, location=location.abovebar, title=\"{shape}\")");
        var c = meta.Components.Single();
        Assert.Equal(expected, c.DisplayType);
        if (shape is "flag" or "labelup" or "labeldown")
            Assert.Equal(shape, c.ShapeName);
    }

    [Fact]
    public void OtherOutputKindsMapToExpectedComponents()
    {
        var (p, meta) = Load("""
            plotchar(close > 0, "Star", "🚀", location=location.belowbar)
            plotarrow(close > open ? 1 : close < open ? -1 : 0, "Arrow", colorup=color.lime, colordown=color.red)
            alertcondition(close > open, "Cross", "Alert!")
            bgcolor(color.new(color.yellow, 80), title="Tint")
            barcolor(color.red, title="Paint")
            plotcandle(open, high, low, close, "Candles")
            plotbar(open, high, low, close, "Bars OHLC")
            """);
        var c = meta.Components;
        Assert.Equal(ComponentDisplayType.Dot, c[0].DisplayType);
        Assert.Equal("🚀", c[0].MarkerText);
        Assert.Equal(MarkerAnchor.BelowBar, c[0].DefaultMarkerAnchor);
        Assert.Equal(ComponentDisplayType.Arrow, c[1].DisplayType);
        Assert.Equal("#FF00E676", c[1].DefaultColorHex);
        Assert.Equal("#FFF23645", c[1].DefaultColorHexSecondary);
        Assert.False(c[2].IsVisible);
        Assert.False(c[2].DefaultIsDrawn);
        Assert.Equal(ComponentDisplayType.BackgroundColor, c[3].DisplayType);
        Assert.Equal(ComponentDisplayType.BarColor, c[4].DisplayType);
        Assert.Equal(ComponentDisplayType.Candle, c[5].DisplayType);
        Assert.Equal("#FF737375", c[5].DefaultWickColorHex);
        Assert.Equal("#FF000000", c[5].DefaultBorderColorHex);
        Assert.Equal(ComponentDisplayType.OhlcBar, c[6].DisplayType);
    }

    [Fact]
    public void DefaultAndDuplicateDisplayNames()
    {
        var (_, meta) = Load("""
            plot(close)
            plot(open)
            plot(high, "Wave")
            plot(low, "Wave")
            plotshape(close > 0)
            """);
        Assert.Equal(new[] { "Plot 1", "Plot 2", "Wave", "Wave 2", "X above bar" },
            meta.Components.Select(c => c.DisplayName));
        Assert.Equal(Enumerable.Range(0, 5).Select(i => "p" + i), meta.Components.Select(c => c.Name));
    }

    [Fact]
    public void DisplayNoneStartsHiddenAndUndrawnAndMuted()
    {
        var (_, meta) = Load("plot(close, title=\"Hidden\", display=display.none)\nplot(open, title=\"Shown\")");
        Assert.False(meta.Components[0].IsVisible);
        Assert.True(meta.Components[0].DefaultIsMuted);
        Assert.True(meta.Components[1].IsVisible);
    }

    [Fact]
    public void MetadataTitleAndPane()
    {
        var src = "//@version=6\nindicator(\"My Script\", shorttitle=\"Short\")\nplot(close)";
        var (p, meta) = LoadRaw(src);
        Assert.Equal("My Script", meta.Name);
        Assert.Equal("Pane_" + meta.Code, meta.DefaultPane);
        Assert.Empty(meta.Parameters);
        Assert.Equal("PINE_", meta.Code[..5]);
        Assert.Equal(8, meta.Code.Length - 5);
        Assert.Matches("^[0-9A-F]{8}$", meta.Code[5..]);
        var overlay = LoadRaw("//@version=6\nindicator(\"Over\", overlay=true)\nplot(close)");
        Assert.Equal("Main", overlay.Meta.DefaultPane);
        Assert.Equal(meta.Code, new PineIndicatorProvider(src).Code);
    }

    [Fact]
    public void OffsetShiftsValuesAndNegativeOffsetIsHindsight()
    {
        var bars = PineProviderTests.Bars(10);
        var (p, meta) = Load("plot(close, \"Fwd\", offset=2)\nplot(close, \"Back\", offset=-2)");
        var r = PineProviderTests.Calculate(p, meta.Code, bars);
        for (int i = 0; i < 8; i++) Assert.Equal(bars[i].Close, r["p0"][i + 2]);
        Assert.True(double.IsNaN(r["p0"][0]) && double.IsNaN(r["p0"][1]));
        for (int i = 2; i < 10; i++) Assert.Equal(bars[i].Close, r["p1"][i - 2]);
        Assert.True(double.IsNaN(r["p1"][8]) && double.IsNaN(r["p1"][9]));
        Assert.Equal(ComponentCausality.Lookahead, meta.Components[1].Causality);
        Assert.Equal(ComponentCausality.Causal, meta.Components[0].Causality);
        Assert.Equal(ComponentCausality.Causal, meta.Causality);
    }

    [Theory]
    [InlineData("last_bar_index")]
    [InlineData("last_bar_time")]
    [InlineData("timenow")]
    [InlineData("barstate.islast ? 1 : 0")]
    [InlineData("barstate.islastconfirmedhistory ? 1 : 0")]
    [InlineData("request.security(syminfo.tickerid, \"D\", close, lookahead = barmerge.lookahead_on)")]
    public void LookaheadNamesMakeWholeIndicatorLookahead(string expr)
    {
        var (_, meta) = Load($"plot({expr})");
        Assert.Equal(ComponentCausality.Lookahead, meta.Causality);
        Assert.All(meta.Components, c => Assert.Equal(ComponentCausality.Lookahead, c.Causality));
    }

    [Fact]
    public void ARequestTheChartCannotAnswerStillLoads()
    {
        // The probe works the expression out on the chart, so the plots are still known.
        var (_, meta) = Load("plot(request.security(\"NASDAQ:AAPL\", \"5\", close))");
        Assert.Single(meta.Components);
    }

    [Fact]
    public void OrdinaryScriptIsCausal()
    {
        var (_, meta) = Load("plot(ta.sma(close, 3))");
        Assert.Equal(ComponentCausality.Causal, meta.Causality);
        Assert.All(meta.Components, c => Assert.Equal(ComponentCausality.Causal, c.Causality));
    }

    [Fact]
    public void LevelsMapColourDashWidthAndHidden()
    {
        var (p, meta) = Load(
            "hline(70, \"OB\", color=color.red, linestyle=hline.style_solid, linewidth=3)\n" +
            "hline(30, color=color.green, linestyle=hline.style_dotted)\n" +
            "hline(50, \"Hidden\", color=color.blue, linestyle=hline.style_dashed, display=display.none)");
        var levels = p.GetDefaultLevels(meta.Code);
        Assert.Equal(3, levels.Count);
        Assert.Equal("OB", levels[0].Name);
        Assert.Equal(70, levels[0].Value);
        Assert.Equal("#FFF23645", levels[0].ColorHex);
        Assert.Equal(DashStyle.Solid, levels[0].Dash);
        Assert.Equal(3, levels[0].Thickness);
        Assert.True(levels[0].IsDrawn);
        Assert.Equal("Level 30", levels[1].Name);
        Assert.Equal(DashStyle.Dot, levels[1].Dash);
        Assert.Equal(DashStyle.Dash, levels[2].Dash);
        Assert.False(levels[2].IsDrawn);
    }

    [Fact]
    public void CompileErrorsAreReportedNotThrown()
    {
        var p = new PineIndicatorProvider("//@version=6\nindicator(\"Bad\")\nplot(\n");
        Assert.NotEmpty(p.Diagnostics);
        Assert.Empty(p.GetIndicators());
        Assert.Equal("Bad", p.Title);
        string line = PineIndicatorProvider.CompileErrorSentence(p.Title, p.Diagnostics);
        Assert.Contains("Bad has", line);
        Assert.Contains("First, line ", line);
    }

    [Fact]
    public void ThicknessAndSizeMap()
    {
        var (_, meta) = Load("""
            plot(close, "L", linewidth=4)
            plotshape(close > 0, "Tiny", size=size.tiny)
            plotshape(close < 0, "Big", size=size.large)
            """);
        Assert.Equal(4, meta.Components[0].DefaultThickness);
        Assert.Equal(1.5f, meta.Components[1].DefaultThickness);
        Assert.Equal(5f, meta.Components[2].DefaultThickness);
    }
}
