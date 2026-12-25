using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// Lines, labels, boxes, linefills, polylines, tables and chart points (design phase 10). Limits, trimming and
// which drawings a variable keeps are pinned against TradingView in PineDrawingTradingViewProbeTests; these
// cover what a drawing holds, the errors TradingView raises (probes d8 to d11, e, bis) and rollback.
public class PineDrawingTests
{
    private static PineRunner Run(string body, int bars = 5, string header = "indicator(\"t\")")
    {
        var runner = PineRuntimeTestSupport.Run("//@version=6\n" + header + "\n" + body, bars);
        Assert.True(runner.Error is null, runner.Error?.Message);
        return runner;
    }

    private static PineRuntimeError Fails(string body, int bars = 5)
    {
        var runner = PineRuntimeTestSupport.Run("//@version=6\nindicator(\"t\")\n" + body, bars);
        Assert.NotNull(runner.Error);
        return runner.Error!;
    }

    private static double Last(PineRunner runner, string title) => PineRuntimeTestSupport.Plot(runner, title)[^1];

    [Fact]
    public void LineHoldsItsEndsAndTradingViewsDefaults()
    {
        var runner = Run("if barstate.islast\n    line.new(bar_index - 2, 10, bar_index, 14.5)\nplot(0, \"x\")");
        var line = Assert.IsType<PineLine>(Assert.Single(runner.Drawings));
        Assert.Equal(new PineLineState(2, 10, 4, 14.5, false, "n", 0xFF2962FFu, "sol", 1), line.State);
    }

    [Fact]
    public void LineArgumentsAreKeptAsGivenAndNaColourMeansNoColour()
    {
        var runner = Run(
            "if barstate.islast\n    line.new(0, 1, 2, 3, xloc.bar_index, extend.right, na, line.style_dashed, 3)\nplot(0, \"x\")");
        var line = Assert.IsType<PineLine>(Assert.Single(runner.Drawings));
        Assert.Equal(new PineLineState(0, 1, 2, 3, false, "r", null, "dsh", 3), line.State);
    }

    [Fact]
    public void GetPriceFollowsTheLinePastItsEndsAndIsNaOnAVerticalLine()
    {
        var runner = Run(
            "l = line.new(0, 10, 2, 14)\nv = line.new(1, 10, 1, 14)\n" +
            "plot(line.get_price(l, 5), \"beyond\")\nplot(line.get_price(l, 1), \"middle\")\nplot(line.get_price(v, 1), \"vertical\")");
        Assert.Equal(20, Last(runner, "beyond"));
        Assert.Equal(12, Last(runner, "middle"));
        Assert.True(double.IsNaN(Last(runner, "vertical")));
    }

    [Fact]
    public void GetPriceOnALineDrawnByTimeStopsTheScript()
    {
        var error = Fails("l = line.new(time, 1, time + 1, 2, xloc.bar_time)\nplot(line.get_price(l, 1), \"x\")");
        Assert.Equal(PineErrorCodes.LinePriceNeedsBarIndex, error.Code);
    }

    [Fact]
    public void ABarIndexMoreThanFiveHundredAheadStopsTheScript()
    {
        Run("line.new(bar_index, 1, bar_index + 500, 2)\nplot(0, \"x\")");
        var error = Fails("line.new(bar_index, 1, bar_index + 501, 2)\nplot(0, \"x\")");
        Assert.Equal(PineErrorCodes.DrawingTooFarAhead, error.Code);
        Assert.Contains("x2", error.Message);
    }

    [Fact]
    public void ABarIndexMoreThanFiveThousandBackStopsTheScriptButTimeHasNoLimit()
    {
        Run("label.new(bar_index - 5000, 1)\nplot(0, \"x\")");
        Run("label.new(time - 100000000000, 1, xloc = xloc.bar_time)\nplot(0, \"x\")");
        var error = Fails("label.new(bar_index - 5001, 1)\nplot(0, \"x\")");
        Assert.Equal(PineErrorCodes.DrawingTooFarBack, error.Code);
    }

    [Fact]
    public void SettersCheckTheRangeToo()
    {
        var error = Fails("var b = box.new(0, 2, 1, 1)\nbox.set_right(b, bar_index + 600)\nplot(0, \"x\")");
        Assert.Equal(PineErrorCodes.DrawingTooFarAhead, error.Code);
    }

    [Fact]
    public void ADeletedDrawingReadsNaAndItsSettersDoNothing()
    {
        var runner = Run(
            "var l = line.new(0, 1, 1, 2)\nif bar_index == 1\n    line.delete(l)\nline.set_y1(l, 99)\n" +
            "plot(na(l) ? 1 : 0, \"na\")\nplot(line.get_y1(l), \"y1\")\nplot(line.all.size(), \"count\")");
        Assert.Equal(new[] { 0.0, 1, 1, 1, 1 }, PineRuntimeTestSupport.Plot(runner, "na"));
        Assert.True(double.IsNaN(Last(runner, "y1")));
        Assert.Equal(0, Last(runner, "count"));
    }

    [Fact]
    public void SettersOnNaDoNothing()
    {
        var runner = Run("line l = na\nline.set_x1(l, 3)\nlabel.set_text(label(na), \"a\")\nplot(line.get_x1(l), \"x\")");
        Assert.True(double.IsNaN(Last(runner, "x")));
    }

    [Fact]
    public void LabelHoldsTextStyleAndASizeInPoints()
    {
        var runner = Run(
            "if barstate.islast\n    label.new(bar_index, 5, \"Buy\", style = label.style_label_up, size = 14, textcolor = color.red)\nplot(0, \"x\")");
        var label = Assert.IsType<PineLabel>(Assert.Single(runner.Drawings));
        Assert.Equal("Buy", label.State.Text);
        Assert.Equal("lup", label.State.Style);
        Assert.Equal("14", label.State.Size);
        Assert.Equal("pr", label.State.YLoc);
        Assert.Equal(0xFF2962FFu, label.State.Color);
    }

    [Fact]
    public void LabelSettersChangeWhatTheGettersRead()
    {
        var runner = Run(
            "var lb = label.new(0, 1, \"a\")\nlabel.set_xy(lb, bar_index, 7)\nlabel.set_text(lb, \"bar \" + str.tostring(bar_index))\n" +
            "plot(label.get_x(lb), \"x\")\nplot(label.get_y(lb), \"y\")\nplot(str.length(label.get_text(lb)), \"len\")");
        Assert.Equal(4, Last(runner, "x"));
        Assert.Equal(7, Last(runner, "y"));
        Assert.Equal(5, Last(runner, "len"));
    }

    [Fact]
    public void ChartPointsCarryTimeIndexAndPrice()
    {
        var runner = Run(
            "p = chart.point.from_index(3, 5.5)\nq = chart.point.now()\nr = chart.point.copy(p)\nr.price := 9\n" +
            "plot(p.index, \"index\")\nplot(p.price, \"price\")\nplot(na(p.time) ? 1 : 0, \"no time\")\n" +
            "plot(q.index, \"now index\")\nplot(q.price, \"now price\")\nplot(r.price - p.price, \"copy apart\")");
        Assert.Equal(3, Last(runner, "index"));
        Assert.Equal(5.5, Last(runner, "price"));
        Assert.Equal(1, Last(runner, "no time"));
        Assert.Equal(4, Last(runner, "now index"));
        Assert.Equal(104, Last(runner, "now price"));
        Assert.Equal(3.5, Last(runner, "copy apart"));
    }

    [Fact]
    public void PointFormsUseTheIndexOrTheTimeAsXlocSays()
    {
        var runner = Run(
            "if barstate.islast\n" +
            "    line.new(chart.point.new(time, bar_index - 1, 2), chart.point.from_index(bar_index, 3))\n" +
            "    box.new(chart.point.new(time, bar_index - 1, 9), chart.point.new(time + 60000, bar_index, 8), xloc = xloc.bar_time)\n" +
            "plot(0, \"x\")");
        var line = Assert.Single(runner.Drawings.OfType<PineLine>());
        Assert.Equal((3.0, 2.0, 4.0, 3.0), (line.State.X1, line.State.Y1, line.State.X2, line.State.Y2));
        var box = Assert.Single(runner.Drawings.OfType<PineBox>());
        Assert.True(box.State.ByTime);
        Assert.Equal(60000, box.State.Right - box.State.Left);
        Assert.Equal((9.0, 8.0), (box.State.Top, box.State.Bottom));
    }

    [Fact]
    public void BoxDefaultsAndSetters()
    {
        var runner = Run(
            "var b = box.new(0, 10, 2, 5, text = \"zone\")\nbox.set_rightbottom(b, bar_index, 4)\nbox.set_bgcolor(b, na)\n" +
            "plot(box.get_right(b), \"right\")\nplot(box.get_bottom(b), \"bottom\")\nplot(box.get_top(b), \"top\")");
        Assert.Equal(4, Last(runner, "right"));
        Assert.Equal(4, Last(runner, "bottom"));
        Assert.Equal(10, Last(runner, "top"));
        var box = Assert.IsType<PineBox>(Assert.Single(runner.Drawings));
        Assert.Equal("zone", box.State.Text);
        Assert.Null(box.State.BackgroundColor);
        Assert.Equal(0xFF2962FFu, box.State.BorderColor);
        Assert.Equal(0xFF363A45u, box.State.TextColor);
        Assert.Equal("auto", box.State.TextSize);
    }

    [Fact]
    public void TableCellsHoldTextAndMergesAndClearEmptiesThem()
    {
        var runner = Run(
            "var t = table.new(position.bottom_right, 3, 2, bgcolor = color.white)\n" +
            "if barstate.islast\n" +
            "    table.cell(t, 0, 0, \"Close\")\n    table.cell(t, 1, 0, str.tostring(close))\n" +
            "    table.cell_set_text(t, 2, 1, \"x\")\n    table.cell_set_bgcolor(t, 2, 1, color.red)\n" +
            "    table.merge_cells(t, 0, 1, 1, 1)\n    table.clear(t, 1, 0)\n" +
            "plot(0, \"x\")");
        var table = Assert.IsType<PineTable>(Assert.Single(runner.Drawings));
        Assert.Equal("bottom_right", table.State.Position);
        Assert.Equal("Close", table.Cell(0, 0)!.Text);
        Assert.Null(table.Cell(1, 0));
        Assert.Equal("x", table.Cell(2, 1)!.Text);
        Assert.NotNull(table.Cell(2, 1)!.BackgroundColor);
        Assert.Equal(new PineTableMerge(0, 1, 1, 1), Assert.Single(table.Merges));
        Assert.Equal("normal", table.Cell(0, 0)!.TextSize);
    }

    [Fact]
    public void ACellOutsideTheTableStopsTheScript()
    {
        var column = Fails("var t = table.new(position.top_right, 2, 2)\nif barstate.islast\n    table.cell(t, 2, 0, \"x\")\nplot(0, \"x\")");
        Assert.Equal(PineErrorCodes.TableCellOutOfRange, column.Code);
        Assert.Contains("2 columns", column.Message);
        var row = Fails("var t = table.new(position.top_right, 2, 2)\ntable.cell_set_text(t, 0, 5, \"x\")\nplot(0, \"x\")");
        Assert.Equal(PineErrorCodes.TableCellOutOfRange, row.Code);
        Assert.Contains("row 5", row.Message);
    }

    [Fact]
    public void LinefillOfANaLineIsNa()
    {
        var runner = Run("f = linefill.new(line.new(0, 1, 1, 2), na, color.red)\nplot(na(f) ? 1 : 0, \"na\")\nplot(linefill.all.size(), \"n\")");
        Assert.Equal(1, Last(runner, "na"));
        Assert.Equal(0, Last(runner, "n"));
    }

    [Fact]
    public void PolylineKeepsItsPointsInOrder()
    {
        var runner = Run(
            "if barstate.islast\n" +
            "    polyline.new(array.from(chart.point.from_index(0, 1), chart.point.from_index(2, 3), chart.point.from_index(4, 2)), closed = true)\n" +
            "plot(0, \"x\")");
        var polyline = Assert.IsType<PinePolyline>(Assert.Single(runner.Drawings));
        Assert.Equal(new[] { 0.0, 2, 4 }, polyline.State.Points.Select(p => p.Index));
        Assert.True(polyline.State.Closed);
        Assert.False(polyline.State.Curved);
    }

    [Fact]
    public void StrategyTakesTheDrawingLimitsToo()
    {
        var runner = Run("line.new(bar_index, 1, bar_index + 1, 2)\nplot(line.all.size(), \"n\")", bars: 12,
            header: "strategy(\"t\", max_lines_count = 2)");
        // Two kept, up to five more before the oldest go: 1..7, then back to 2.
        Assert.Equal(new[] { 1.0, 2, 3, 4, 5, 6, 7, 2, 3, 4, 5, 6 }, PineRuntimeTestSupport.Plot(runner, "n"));
    }

    [Fact]
    public void ArraysOfDrawingsHoldThem()
    {
        var runner = Run(
            "var a = array.new_line()\na.push(line.new(bar_index, 1, bar_index + 1, 2))\nvar t = array.new_table(2)\n" +
            "plot(a.size(), \"n\")\nplot(line.get_x1(a.last()), \"x1\")\nplot(t.size(), \"tables\")");
        Assert.Equal(5, Last(runner, "n"));
        Assert.Equal(4, Last(runner, "x1"));
        Assert.Equal(2, Last(runner, "tables"));
    }

    // A forming bar draws, moves and deletes; each new tick starts from the last closed bar, so the closed
    // bar ends with exactly what one run of it draws.
    [Fact]
    public void TicksOnAFormingBarLeaveTheSameDrawingsAsOneRun()
    {
        string source = "//@version=6\nindicator(\"t\", max_lines_count = 3)\n" +
            "var keep = line.new(0, 1, 1, 2)\n" +
            "line.set_y2(keep, close)\n" +
            "l = line.new(bar_index, close, bar_index + 1, open)\n" +
            "if close > 150\n    line.delete(keep)\n" +
            "var t = table.new(position.top_right, 2, 2)\n" +
            "table.cell(t, 0, 0, str.tostring(close))\n" +
            "var lb = label.new(0, 0, \"start\")\n" +
            "label.set_text(lb, str.tostring(bar_index))\n" +
            "linefill.new(l, keep, color.red)\n" +
            // Changed on some ticks only, so a change that is not undone outlives the tick that made it.
            "var mark = label.new(0, 0, \"calm\")\n" +
            "if close > 150\n    label.set_text(mark, \"hot\")\n    table.cell(t, 1, 1, \"hot\")\n" +
            "plot(line.all.size(), \"lines\")";
        var history = PineRuntimeTestSupport.MakeBars(12);
        var finalBar = new PineBar(history[^1].Time + 240_000L, 149, 151, 147, 149.5, 2000);

        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(history);
        foreach (double close in new[] { 155.0, 140, 160, 145, 149 })
            runner.UpdateForming(new PineBar(finalBar.Time, close, close + 2, close - 2, close, 900));
        runner.CloseBar(finalBar);

        var reference = PineRuntimeTestSupport.CreateRunner(source);
        reference.RunHistory(history.Concat(new[] { finalBar }).ToList());

        Assert.Null(runner.Error);
        Assert.Equal(reference.Drawings.Select(Describe), runner.Drawings.Select(Describe));
        Assert.Equal(PineRuntimeTestSupport.Plot(reference, "lines"), PineRuntimeTestSupport.Plot(runner, "lines"));
    }

    // TradingView's own strings for the drawing constants (probe d1, read back through runtime.error).
    [Fact]
    public void DrawingConstantsCarryTradingViewsStrings()
    {
        var expected = new Dictionary<string, string>
        {
            ["xloc.bar_index"] = "bi", ["xloc.bar_time"] = "bt",
            ["yloc.price"] = "pr", ["yloc.abovebar"] = "ab", ["yloc.belowbar"] = "bl",
            ["extend.none"] = "n", ["extend.left"] = "l", ["extend.right"] = "r", ["extend.both"] = "b",
            ["line.style_solid"] = "sol", ["line.style_dotted"] = "dot", ["line.style_dashed"] = "dsh",
            ["line.style_arrow_left"] = "al", ["line.style_arrow_right"] = "ar", ["line.style_arrow_both"] = "ab",
            ["label.style_none"] = "n", ["label.style_xcross"] = "xcr", ["label.style_cross"] = "cr",
            ["label.style_triangleup"] = "tup", ["label.style_triangledown"] = "tdn", ["label.style_flag"] = "flg",
            ["label.style_circle"] = "cir", ["label.style_arrowup"] = "aup", ["label.style_arrowdown"] = "adn",
            ["label.style_label_up"] = "lup", ["label.style_label_down"] = "ldn",
            ["label.style_label_left"] = "llf", ["label.style_label_right"] = "lrg",
            ["label.style_label_lower_left"] = "llwlf", ["label.style_label_lower_right"] = "llwrg",
            ["label.style_label_upper_left"] = "luplf", ["label.style_label_upper_right"] = "luprg",
            ["label.style_label_center"] = "lcn", ["label.style_square"] = "sq", ["label.style_diamond"] = "dia",
            ["label.style_text_outline"] = "to",
            ["text.align_left"] = "left", ["text.align_center"] = "center", ["text.align_right"] = "right",
            ["text.align_top"] = "top", ["text.align_bottom"] = "bottom",
            ["text.wrap_auto"] = "auto", ["text.wrap_none"] = "none",
            ["font.family_default"] = "default", ["font.family_monospace"] = "monospace",
            ["position.top_left"] = "top_left", ["position.top_center"] = "top_center",
            ["position.top_right"] = "top_right", ["position.middle_left"] = "middle_left",
            ["position.middle_center"] = "middle_center", ["position.middle_right"] = "middle_right",
            ["position.bottom_left"] = "bottom_left", ["position.bottom_center"] = "bottom_center",
            ["position.bottom_right"] = "bottom_right",
        };
        foreach (var pair in expected)
            Assert.True(PineBuiltinRegistry.ConstantValue(pair.Key).AsString == pair.Value, pair.Key);
    }

    [Fact]
    public void EveryLineSetterLands()
    {
        var runner = Run(
            "if barstate.islast\n" +
            "    a = line.new(0, 1, 1, 2)\n    line.set_xy1(a, 2, 3)\n    line.set_xy2(a, 4, 5)\n" +
            "    line.set_extend(a, extend.both)\n    line.set_color(a, color.red)\n" +
            "    line.set_style(a, line.style_arrow_both)\n    line.set_width(a, 4)\n" +
            "    b = line.copy(a)\n    line.set_first_point(b, chart.point.from_index(1, 7))\n" +
            "    line.set_second_point(b, chart.point.from_index(3, 8))\n" +
            "    c = line.new(0, 1, 1, 2)\n    line.set_xloc(c, time, time + 60000, xloc.bar_time)\n" +
            "    line.set_style(c, line.style_dotted)\n    line.set_style(line.copy(c), line.style_arrow_left)\n" +
            "    line.set_style(line.copy(c), line.style_arrow_right)\n    line.set_style(line.copy(c), line.style_solid)\n" +
            "    line.set_extend(line.copy(c), extend.left)\n    line.set_extend(line.copy(c), extend.none)\n" +
            "plot(0, \"x\")");
        var lines = runner.Drawings.OfType<PineLine>().ToList();
        Assert.Equal(new PineLineState(2, 3, 4, 5, false, "b", 0xFFF23645u, "ab", 4), lines[0].State);
        Assert.Equal(lines[0].State with { X1 = 1, Y1 = 7, X2 = 3, Y2 = 8 }, lines[1].State);
        Assert.True(lines[2].State.ByTime);
        Assert.Equal(60000, lines[2].State.X2 - lines[2].State.X1);
        Assert.Equal(new[] { "dot", "al", "ar", "sol", "dot", "dot" }, lines.Skip(2).Select(l => l.State.Style));
        Assert.Equal(new[] { "l", "n" }, lines.Skip(6).Select(l => l.State.Extend));
    }

    [Fact]
    public void EveryLabelSetterLands()
    {
        var runner = Run(
            "if barstate.islast\n" +
            "    a = label.new(0, 1)\n    label.set_x(a, 2)\n    label.set_y(a, 3)\n" +
            "    label.set_color(a, color.red)\n    label.set_textcolor(a, na)\n" +
            "    label.set_style(a, label.style_diamond)\n    label.set_size(a, size.large)\n" +
            "    label.set_textalign(a, text.align_left)\n    label.set_tooltip(a, \"tip\")\n" +
            "    label.set_text_font_family(a, font.family_monospace)\n    label.set_yloc(a, yloc.abovebar)\n" +
            "    b = label.copy(a)\n    label.set_point(b, chart.point.from_index(4, 9))\n" +
            "    label.set_xloc(b, time, xloc.bar_time)\n    label.set_yloc(b, yloc.belowbar)\n" +
            "    label.delete(label.new(0, 0))\n" +
            "plot(0, \"x\")");
        var labels = runner.Drawings.OfType<PineLabel>().ToList();
        Assert.Equal(2, labels.Count);
        Assert.Equal(new PineLabelState(2, 3, false, "ab", string.Empty, 0xFFF23645u, "dia", null, "large", "left",
            "tip", "monospace"), labels[0].State);
        Assert.True(labels[1].State.ByTime);
        Assert.Equal((9.0, "bl"), (labels[1].State.Y, labels[1].State.YLoc));
    }

    [Fact]
    public void EveryBoxSetterLands()
    {
        var runner = Run(
            "if barstate.islast\n" +
            "    a = box.new(0, 10, 1, 5)\n    box.set_left(a, 1)\n    box.set_right(a, 3)\n" +
            "    box.set_top(a, 12)\n    box.set_bottom(a, 4)\n    box.set_border_color(a, color.red)\n" +
            "    box.set_border_width(a, 2)\n    box.set_border_style(a, line.style_dashed)\n" +
            "    box.set_extend(a, extend.right)\n    box.set_text(a, \"z\")\n    box.set_text_color(a, na)\n" +
            "    box.set_text_size(a, size.small)\n    box.set_text_halign(a, text.align_right)\n" +
            "    box.set_text_valign(a, text.align_top)\n    box.set_text_wrap(a, text.wrap_auto)\n" +
            "    box.set_text_font_family(a, font.family_monospace)\n" +
            "    b = box.copy(a)\n    box.set_lefttop(b, 0, 20)\n    box.set_bottom_right_point(b, chart.point.from_index(2, 1))\n" +
            "    c = box.copy(b)\n    box.set_top_left_point(c, chart.point.from_time(time, 30))\n" +
            "    box.set_xloc(c, time, time + 60000, xloc.bar_time)\n" +
            "    box.set_text_valign(box.copy(c), text.align_bottom)\n    box.set_text_halign(box.copy(c), text.align_center)\n" +
            "    box.set_text_wrap(box.copy(c), text.wrap_none)\n" +
            "    box.delete(box.new(0, 1, 1, 0))\n" +
            "plot(box.all.size() > 0 ? box.get_left(box.all.get(0)) : na, \"left\")");
        var boxes = runner.Drawings.OfType<PineBox>().ToList();
        Assert.Equal(6, boxes.Count);
        var a = boxes[0].State;
        Assert.Equal((1.0, 12.0, 3.0, 4.0), (a.Left, a.Top, a.Right, a.Bottom));
        Assert.Equal((0xFFF23645u, 2, "dsh", "r"), (a.BorderColor!.Value, a.BorderWidth, a.BorderStyle, a.Extend));
        Assert.Equal(("z", (uint?)null, "small", "right", "top", "auto", "monospace"),
            (a.Text, a.TextColor, a.TextSize, a.TextHAlign, a.TextVAlign, a.TextWrap, a.FontFamily));
        Assert.Equal((0.0, 20.0, 2.0, 1.0), (boxes[1].State.Left, boxes[1].State.Top, boxes[1].State.Right, boxes[1].State.Bottom));
        Assert.True(boxes[2].State.ByTime);
        Assert.Equal(30, boxes[2].State.Top);
        Assert.Equal(new[] { "bottom", "top", "top" }, boxes.Skip(3).Select(b => b.State.TextVAlign));
        Assert.Equal("center", boxes[4].State.TextHAlign);
        Assert.Equal("none", boxes[5].State.TextWrap);
        Assert.Equal(1, Last(runner, "left"));
    }

    [Fact]
    public void EveryTableSetterLands()
    {
        var runner = Run(
            "var t = table.new(position.top_left, 2, 2)\n" +
            "if barstate.islast\n" +
            "    table.set_bgcolor(t, color.red)\n    table.set_frame_color(t, color.blue)\n    table.set_frame_width(t, 2)\n" +
            "    table.set_border_color(t, na)\n    table.set_border_width(t, 3)\n" +
            "    table.cell(t, 1, 1, \"a\")\n    table.cell_set_width(t, 1, 1, 10)\n    table.cell_set_height(t, 1, 1, 20)\n" +
            "    table.cell_set_text_color(t, 1, 1, color.white)\n    table.cell_set_text_halign(t, 1, 1, text.align_left)\n" +
            "    table.cell_set_text_valign(t, 1, 1, text.align_bottom)\n    table.cell_set_text_size(t, 1, 1, size.tiny)\n" +
            "    table.cell_set_tooltip(t, 1, 1, \"tip\")\n    table.cell_set_text_font_family(t, 1, 1, font.family_monospace)\n" +
            "    table.new(position.top_center, 1, 1)\n    table.new(position.middle_left, 1, 1)\n" +
            "    table.new(position.middle_right, 1, 1)\n    table.delete(table.new(position.bottom_center, 1, 1))\n" +
            "plot(table.all.size(), \"tables\")");
        var table = runner.Drawings.OfType<PineTable>().First();
        Assert.Equal(new PineTableState("top_left", 2, 2, 0xFFF23645u, 0xFF2962FFu, 2, null, 3), table.State);
        Assert.Equal(new PineTableCell("a", 10, 20, 0xFFFFFFFFu, "left", "bottom", "tiny", null, "tip", "monospace"),
            table.Cell(1, 1));
        Assert.Equal(4, Last(runner, "tables"));
    }

    [Fact]
    public void LinefillAndPolylineSettersAndDeletes()
    {
        var runner = Run(
            "if barstate.islast\n" +
            "    a = line.new(0, 1, 1, 2)\n    b = line.new(0, 3, 1, 4)\n    f = linefill.new(a, b, color.red)\n" +
            "    linefill.set_color(f, color.blue)\n" +
            "    linefill.delete(linefill.new(line.new(0, 5, 1, 6), line.new(0, 7, 1, 8), color.red))\n" +
            "    polyline.delete(polyline.new(array.from(chart.point.from_index(0, 1))))\n" +
            "var lb = array.new_label(1)\nvar bx = array.new_box()\nvar lf = array.new_linefill(0, na)\n" +
            "plot(line.get_y1(linefill.get_line2(linefill.all.first())), \"line2 y1\")\n" +
            "plot(linefill.all.size(), \"fills\")\nplot(polyline.all.size(), \"polylines\")\n" +
            "plot(lb.size() + bx.size() + lf.size(), \"arrays\")");
        var fill = Assert.Single(runner.Drawings.OfType<PineLinefill>());
        Assert.Equal(0xFF2962FFu, fill.State.Color);
        Assert.Equal(3, Last(runner, "line2 y1"));
        Assert.Equal(1, Last(runner, "fills"));
        Assert.Equal(0, Last(runner, "polylines"));
        Assert.Equal(1, Last(runner, "arrays"));
    }

    private static string Describe(PineDrawing drawing) => drawing switch
    {
        PineLine line => "line " + line.State,
        PineLabel label => "label " + label.State,
        PineLinefill fill => $"linefill {fill.State.Line1.State.Y1} {fill.State.Line2.State.Y1} {fill.State.Color}",
        PineTable table => $"table {table.State} {table.Cell(0, 0)} {table.Cell(1, 1)}",
        _ => drawing.Kind.ToString(),
    };
}
