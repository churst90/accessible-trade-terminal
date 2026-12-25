using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Rendering;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 10 part 2: the words, lists and table layout made from a script's drawings (ScriptDrawingSpeech,
// ScriptDrawingsReport, ScriptTableOverlay), and a script that only draws being one that can be added.
public class ScriptDrawingsReadingTests
{
    private static readonly DateTime Start = new(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc);

    // Bar i: open 100+i, high 110+i, low 90+i, close 101+i.
    private static List<Ohlcv> Bars(int n) =>
        Enumerable.Range(0, n)
            .Select(i => new Ohlcv(Start.AddDays(i), 100 + i, 110 + i, 90 + i, 101 + i, 1000))
            .ToList();

    private static PineIndicatorProvider Provider(string source) =>
        new(source, new SpyEventBus(), Substitute.For<IJournalService>());

    private static Dictionary<string, double[]> Calc(PineIndicatorProvider p, int bars)
    {
        var data = new Dictionary<string, double[]>();
        var buffer = new IndicatorResultBuffer(data, bars);
        p.Calculate(p.Code, Bars(bars).ToArray().AsSpan(), new(), buffer);
        return data;
    }

    private static (ScriptDrawings Closed, ScriptDrawings Current) Drawn(string source, int bars = 5)
    {
        var p = Provider(source);
        Calc(p, bars);
        Assert.True(p.TryGetDrawings(p.Code, new Dictionary<string, object>(), out var closed, out var current));
        return (closed, current);
    }

    private static string Price(double p) => SpeechPriceFormatter.FormatPrice(p);

    [Fact]
    public void Labels_on_one_bar_read_newest_first_two_at_most_then_how_many_more()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Three", overlay = true)
            if bar_index == 2
                label.new(bar_index, high, "a")
                label.new(bar_index, high, "b")
                label.new(bar_index, high, "c")
            plot(close)
            """);
        Assert.Equal("Label 3, c; Label 2, b; and 1 more label", ScriptDrawingSpeech.LabelsOnBar(closed.Labels, 2));
        Assert.Null(ScriptDrawingSpeech.LabelsOnBar(closed.Labels, 1));
        Assert.Equal("Label 3, c; Label 2, b; and 1 more label", ScriptDrawingSpeech.NewLabelsAt(closed, 2));
        Assert.Null(ScriptDrawingSpeech.NewLabelsAt(closed, 3));
    }

    [Fact]
    public void A_label_with_no_text_says_its_shape_and_line_breaks_read_as_pauses()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Shapes", overlay = true)
            if bar_index == 1
                label.new(bar_index, low, style = label.style_triangleup)
                label.new(bar_index, high, "Buy\nnow")
            plot(close)
            """);
        Assert.Equal("Label 1, triangle up", ScriptDrawingSpeech.Label(closed.Labels[0]));
        Assert.Equal("Label 2, Buy, now", ScriptDrawingSpeech.Label(closed.Labels[1]));
    }

    [Fact]
    public void A_label_moved_along_says_follows_price_and_is_not_read_as_new_at_bar_close()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Tag", overlay = true)
            var l = label.new(bar_index, close, "Last")
            label.set_xy(l, bar_index, close)
            plot(close)
            """);
        var label = Assert.Single(closed.Labels);
        Assert.Equal("Label 1, Last, follows price", ScriptDrawingSpeech.Label(label));
        Assert.Null(ScriptDrawingSpeech.NewLabelsAt(closed, 0));
    }

    [Fact]
    public void A_line_reads_its_price_at_the_bar_and_how_far_it_reaches()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Ray", overlay = true)
            if bar_index == 0
                line.new(0, 100, 4, 104, extend = extend.right)
            plot(close)
            """);
        var line = Assert.Single(closed.Lines);
        Assert.Equal($"Line 1, {Price(102)}, extends right", ScriptDrawingSpeech.Line(line, 2));
        Assert.Equal($"Line 1, {Price(104)}, extends right", ScriptDrawingSpeech.Line(line));
    }

    [Fact]
    public void The_detail_key_reads_the_nearest_drawings_first_with_where_price_is()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Zone", overlay = true)
            if bar_index == 0
                box.new(0, 105, 3, 95)
                line.new(0, 150, 3, 150)
            plot(close)
            """);
        // Bar 2 closes at 103: inside the box, far below the line.
        string said = ScriptDrawingSpeech.NearestAt(closed, 2, 103, 102)!;
        Assert.StartsWith($"Box 1, {Price(95)} to {Price(105)}, price inside; Line 1, {Price(150)}", said);
        Assert.Equal("price above", ScriptDrawingSpeech.BoxRelation(closed.Boxes[0], 106));
        var boxOnly = new ScriptDrawings(Array.Empty<ScriptLine>(), closed.Labels, closed.Boxes, closed.Linefills,
            closed.Polylines, closed.Tables);
        // The box ends at bar 3 and does not extend.
        Assert.Null(ScriptDrawingSpeech.NearestAt(boxOnly, 4, 105, 104));
    }

    [Fact]
    public void A_script_labelling_more_than_a_quarter_of_the_bars_is_too_frequent_to_narrate()
    {
        var (every, _) = Drawn("""
            //@version=6
            indicator("Every", overlay = true)
            label.new(bar_index, high, "x")
            plot(close)
            """, 21);
        Assert.True(ScriptDrawingSpeech.LabelsTooFrequent(every, 20));
        // However few bars, a script with a handful of labels is read.
        Assert.False(ScriptDrawingSpeech.LabelsTooFrequent(Drawn("""
            //@version=6
            indicator("Few", overlay = true)
            label.new(bar_index, high, "x")
            plot(close)
            """, 9).Closed, 8));
        var (once, _) = Drawn("""
            //@version=6
            indicator("Once", overlay = true)
            if bar_index == 3
                label.new(bar_index, high, "x")
            plot(close)
            """, 9);
        Assert.False(ScriptDrawingSpeech.LabelsTooFrequent(once, 8));
    }

    [Fact]
    public void Counts_name_each_kind_once_singular_or_plural()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Mix", overlay = true)
            var t = table.new(position.top_right, 1, 1)
            if bar_index == 1
                line.new(0, 100, 1, 101)
                label.new(bar_index, high, "a")
                label.new(bar_index, low, "b")
            table.cell(t, 0, 0, "x")
            plot(close)
            """);
        Assert.Equal("1 line, 2 labels, 1 table", ScriptDrawingSpeech.Counts(closed));
        Assert.Null(ScriptDrawingSpeech.Counts(ScriptDrawings.Empty));
    }

    [Fact]
    public void The_dialog_lists_labels_newest_first_and_lines_left_to_right_with_captions()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Order", overlay = true)
            if bar_index == 0
                line.new(3, 100, 4, 101)
                line.new(0, 100, 1, 101)
            if bar_index == 1 or bar_index == 2
                label.new(bar_index, high, str.tostring(bar_index))
            plot(close)
            """);
        Assert.Equal(new[] { 2, 1 }, ScriptDrawingsReport.Labels(closed).Select(l => l.Number));
        Assert.Equal(new[] { 2, 1 }, ScriptDrawingsReport.Lines(closed).Select(l => l.Number));
        Assert.Equal(new[] { ScriptDrawingKind.Labels, ScriptDrawingKind.Lines }, ScriptDrawingsReport.Kinds(closed));
        Assert.Equal("Labels, 2", ScriptDrawingsReport.TabName(closed, ScriptDrawingKind.Labels));
        Assert.Equal("Labels, 2, newest first", ScriptDrawingsReport.Caption(closed, ScriptDrawingKind.Labels));
        Assert.Equal("Lines, 2, left to right", ScriptDrawingsReport.Caption(closed, ScriptDrawingKind.Lines));
        Assert.Equal(1, ScriptDrawingsReport.JumpBar(ScriptDrawingsReport.Labels(closed)[1], 5));
        Assert.Equal(0, ScriptDrawingsReport.JumpBar(ScriptDrawingsReport.Lines(closed)[0], 5));
        Assert.Equal("top right", ScriptDrawingsReport.Position("top_right"));
    }

    [Fact]
    public void A_drawing_off_the_loaded_bars_or_a_table_has_no_bar_to_go_to()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Ahead", overlay = true)
            var t = table.new(position.bottom_left, 1, 1)
            if bar_index == 0
                line.new(10, 100, 12, 101)
            table.cell(t, 0, 0, "x")
            plot(close)
            """);
        Assert.Null(ScriptDrawingsReport.JumpBar(closed.Lines[0], 5));
        Assert.Null(ScriptDrawingsReport.JumpBar(closed.Tables[0], 5));
    }

    [Fact]
    public void The_dialog_lists_what_the_last_bar_close_left_and_the_chart_overlay_shows_the_forming_bars_tables()
    {
        // The forming bar's run made a label and a table that the closed run had not: the dialog's list (Scripts)
        // waits for the close, the table on the chart does not.
        var (provider, meta) = PineSpeechTestKit.Load("""
            indicator("Late", overlay = true)
            if bar_index == 5
                label.new(bar_index, high, "Now")
                var t = table.new(position.top_right, 1, 1)
                table.cell(t, 0, 0, "Live")
            plot(close)
            """);
        var bars = PineSpeechTestKit.Bars(6);
        var series = PineSpeechTestKit.Series(provider, meta, bars);
        Assert.True(provider.TryGetDrawings(meta.Code, new Dictionary<string, object>(), out var closed, out var current));
        Assert.Empty(closed.Labels);
        Assert.Single(current.Tables);
        ScriptDrawingStamp.Set(series.Data, closed, current);
        var state = PineSpeechTestKit.State(bars, series);

        Assert.Empty(ScriptDrawingsReport.Scripts(state));
        var table = Assert.Single(ScriptTableOverlay.Build(new[] { series }, Array.Empty<(string, float)>(), 0.9));
        Assert.Equal("Live", table.Rows[0][0].Text);
    }

    [Fact]
    public void A_table_cell_is_inked_to_be_read_on_what_is_behind_it()
    {
        // TradingView's default cell ink is black; on the chart's dark backing it becomes white. A script's own ink
        // that reads stays; on a cell the script made white, black stays.
        var dark = new SkiaSharp.SKColor(0x1E, 0x22, 0x2D);
        Assert.Equal("#FFFFFFFF", ScriptTableOverlay.Ink(0xFF000000, null, null, dark));
        Assert.Equal("#FFEB3BFF", ScriptTableOverlay.Ink(0xFFFFEB3B, null, null, dark));
        Assert.Equal("#000000FF", ScriptTableOverlay.Ink(0xFF000000, 0xFFFFFFFF, null, dark));
        Assert.Equal("#000000FF", ScriptTableOverlay.Ink(0xFF000000, null, 0xFFFFFFFF, dark));
        // Without a backing (the dialog), the script's colour is passed through untouched.
        Assert.Equal("#000000FF", ScriptTableOverlay.Ink(0xFF000000, null, null, null));
    }

    [Fact]
    public void Fills_alone_open_the_lines_tab_and_name_their_lines()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Band", overlay = true)
            if bar_index == 1
                a = line.new(0, 90, 1, 90)
                b = line.new(0, 110, 1, 110)
                linefill.new(a, b, color.new(color.blue, 80))
            plot(close)
            """);
        Assert.Equal("Fill 1, between Line 1 and Line 2", ScriptDrawingsReport.Fill(closed.Linefills[0]));
        var fillsOnly = new ScriptDrawings(Array.Empty<ScriptLine>(), closed.Labels, closed.Boxes, closed.Linefills,
            closed.Polylines, closed.Tables);
        Assert.Equal(new[] { ScriptDrawingKind.Lines }, ScriptDrawingsReport.Kinds(fillsOnly));
        // The tab names what is on it: not "Lines, 0".
        Assert.Equal("Fills, 1", ScriptDrawingsReport.TabName(fillsOnly, ScriptDrawingKind.Lines));
        Assert.Equal("Lines, 2, and 1 fill", ScriptDrawingsReport.TabName(closed, ScriptDrawingKind.Lines));
    }

    [Fact]
    public void The_object_tree_note_counts_the_drawings_and_says_when_labels_are_not_narrated()
    {
        var p = Provider("""
            //@version=6
            indicator("Every", overlay = true)
            label.new(bar_index, high, "x")
            plot(close)
            """);
        Calc(p, 21);
        Assert.True(p.TryGetDrawings(p.Code, new Dictionary<string, object>(), out var closed, out var current));
        var cfg = new SeriesConfig { Id = "s", Name = "Every", IndicatorCode = p.Code };
        var buffer = new SeriesDataBuffer { SeriesId = "s" };
        var series = new ChartSeries(cfg, buffer);
        Assert.Null(ScriptDrawingsReport.TreeNote(series, 20));
        ScriptDrawingStamp.Set(buffer, closed, current);
        Assert.Equal("drew 20 labels, labels not read at bar close", ScriptDrawingsReport.TreeNote(series, 20));
        Assert.Equal("drew 20 labels", ScriptDrawingsReport.TreeNote(series, 200));

        var plain = new ChartSeries(new SeriesConfig { Id = "r", Name = "RSI", IndicatorCode = "RSI" }, buffer);
        Assert.Null(ScriptDrawingsReport.TreeNote(plain, 20));
    }

    [Fact]
    public void A_table_lays_out_its_merges_as_spans_and_its_colours_as_css()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Panel", overlay = true)
            var t = table.new(position.bottom_center, 2, 2, bgcolor = color.rgb(17, 34, 51))
            table.cell(t, 0, 0, "Trend")
            table.cell(t, 1, 0, "Up", text_color = color.rgb(255, 0, 0, 50))
            table.cell(t, 0, 1, "Both")
            table.merge_cells(t, 0, 1, 1, 1)
            plot(close)
            """);
        var table = Assert.Single(closed.Tables);
        var rows = ScriptTableOverlay.Rows(table);
        Assert.Equal(new[] { "Trend", "Up" }, rows[0].Select(c => c.Text));
        var merged = Assert.Single(rows[1]);
        Assert.Equal(("Both", 2, 1), (merged.Text, merged.ColSpan, merged.RowSpan));
        Assert.Equal("#112233FF", ScriptTableOverlay.Css(table.BackgroundColor));
        Assert.Equal("#FF000080", rows[0][1].Ink);
        Assert.Equal(("bottom", "center"), ScriptTableOverlay.Place(table.Position));
        Assert.Equal(("top", "right"), ScriptTableOverlay.Place("somewhere"));
        Assert.Null(ScriptTableOverlay.Css(null));
    }

    [Fact]
    public void A_table_no_cell_was_written_to_lays_out_nothing()
    {
        var (closed, _) = Drawn("""
            //@version=6
            indicator("Blank", overlay = true)
            var t = table.new(position.top_right, 2, 2)
            plot(close)
            """);
        Assert.Empty(ScriptTableOverlay.Rows(Assert.Single(closed.Tables)));
    }

    [Fact]
    public void A_table_sits_in_its_own_pane_between_its_divider_and_the_next()
    {
        var dividers = new List<(string, float)> { ("RSI", 0.6f), ("MACD", 0.8f) };
        static (double, double) Round((double Top, double Bottom) s) => (Math.Round(s.Top, 3), Math.Round(s.Bottom, 3));
        Assert.Equal((0, 0.6), Round(ScriptTableOverlay.PaneSpan("Main", dividers, 0.95)));
        Assert.Equal((0.6, 0.8), Round(ScriptTableOverlay.PaneSpan("RSI", dividers, 0.95)));
        Assert.Equal((0.8, 0.95), Round(ScriptTableOverlay.PaneSpan("MACD", dividers, 0.95)));
        Assert.Equal((0, 0.95), Round(ScriptTableOverlay.PaneSpan("Main", new List<(string, float)>(), 0.95)));
    }

    [Fact]
    public void A_script_that_only_draws_can_be_added_with_one_hidden_empty_part()
    {
        var p = Provider("""
            //@version=6
            indicator("Only Labels", overlay = true)
            label.new(bar_index, high, "Hi")
            """);
        Assert.True(p.CanRun);
        var part = Assert.Single(Assert.Single(p.GetIndicators()).Components);
        Assert.Equal(("drawings", "Drawings", false, false), (part.Name, part.DisplayName, part.IsVisible, part.DefaultIsDrawn));
        var data = Calc(p, 5);
        Assert.Equal(5, data["drawings"].Length);
        Assert.All(data["drawings"], v => Assert.True(double.IsNaN(v)));
        Assert.True(p.TryGetDrawings(p.Code, new Dictionary<string, object>(), out var closed, out _));
        Assert.Equal(4, closed.Labels.Count);

        // One that draws nothing gets no part, so the Check still says there is nothing to add.
        Assert.Empty(Assert.Single(Provider("""
            //@version=6
            indicator("Nothing")
            x = close
            """).GetIndicators()).Components);
    }
}
