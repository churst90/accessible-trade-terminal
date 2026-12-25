using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;
using NSubstitute;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Tests.Mocks;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 10 part 2: what the app reads of a script's drawings (PineIndicatorProvider.TryGetDrawings).
public class ScriptDrawingsTests
{
    private static readonly DateTime Start = new(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc);

    private static List<Ohlcv> Bars(int n) =>
        Enumerable.Range(0, n)
            .Select(i => new Ohlcv(Start.AddDays(i), 100 + i, 110 + i, 90 + i, 101 + i, 1000))
            .ToList();

    private static PineIndicatorProvider Provider(string source) =>
        new(source, new SpyEventBus(), Substitute.For<IJournalService>());

    private static void Calc(PineIndicatorProvider p, List<Ohlcv> bars)
    {
        var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count);
        p.Calculate(p.Code, bars.ToArray().AsSpan(), new(), buffer);
    }

    private static void Tick(PineIndicatorProvider p, List<Ohlcv> bars)
    {
        var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count);
        p.UpdateLast(p.Code, bars.ToArray().AsSpan(), new(), buffer);
    }

    private static (ScriptDrawings Closed, ScriptDrawings Current) Read(PineIndicatorProvider p)
    {
        Assert.True(p.TryGetDrawings(p.Code, new Dictionary<string, object>(), out var closed, out var current));
        return (closed, current);
    }

    [Fact]
    public void Closed_leaves_out_what_only_the_forming_bar_drew_and_current_has_it()
    {
        var p = Provider("""
            //@version=6
            indicator("Marks", overlay = true)
            label.new(bar_index, high, str.tostring(bar_index))
            plot(close)
            """);
        Calc(p, Bars(5));
        var (closed, current) = Read(p);
        Assert.Equal(new[] { "0", "1", "2", "3" }, closed.Labels.Select(l => l.Text));
        Assert.Equal(new[] { "0", "1", "2", "3", "4" }, current.Labels.Select(l => l.Text));
        Assert.Equal(new[] { 1, 2, 3, 4 }, closed.Labels.Select(l => l.Number));
        Assert.Equal(Start.AddDays(2), closed.Labels[2].At.Time);
        Assert.Equal(112, closed.Labels[2].At.Price);
    }

    [Fact]
    public void A_forming_bar_run_again_gives_its_label_the_same_number_and_closing_keeps_it()
    {
        var p = Provider("""
            //@version=6
            indicator("Marks", overlay = true)
            label.new(bar_index, high, str.tostring(bar_index))
            plot(close)
            """);
        var bars = Bars(5);
        Calc(p, bars);
        Tick(p, bars);
        Tick(p, bars);
        Assert.Equal(5, Read(p).Current.Labels[^1].Number);
        bars.Add(new Ohlcv(Start.AddDays(5), 105, 115, 95, 106, 1000));
        Tick(p, bars);
        var (closed, current) = Read(p);
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, closed.Labels.Select(l => l.Number));
        Assert.Equal(6, current.Labels[^1].Number);
    }

    [Fact]
    public void Numbers_count_each_kind_on_its_own_and_survive_a_trim()
    {
        var p = Provider("""
            //@version=6
            indicator("Lines", overlay = true, max_lines_count = 2)
            line.new(bar_index, low, bar_index + 1, high)
            if bar_index == 0
                box.new(0, 120, 2, 80)
            plot(close)
            """);
        Calc(p, Bars(12));
        var closed = Read(p).Closed;
        // Eleven closed bars made Lines 1 to 11; TradingView trims back to the limit once it is five over.
        Assert.Equal(11, closed.Lines[^1].Number);
        Assert.True(closed.Lines.Count < 11);
        Assert.Equal(1, Assert.Single(closed.Boxes).Number);
    }

    [Fact]
    public void A_label_moved_on_a_later_bar_follows_price_and_one_left_where_it_was_made_does_not()
    {
        var p = Provider("""
            //@version=6
            indicator("Follow", overlay = true)
            var follow = label.new(bar_index, close, "last")
            label.set_xy(follow, bar_index, close)
            var still = label.new(bar_index, close, "first")
            plot(close)
            """);
        Calc(p, Bars(4));
        var labels = Read(p).Closed.Labels;
        Assert.True(labels.Single(l => l.Text == "last").FollowsPrice);
        Assert.False(labels.Single(l => l.Text == "first").FollowsPrice);
    }

    [Fact]
    public void Above_and_below_bar_labels_sit_at_that_bars_high_and_low()
    {
        var p = Provider("""
            //@version=6
            indicator("Marks", overlay = true)
            if bar_index == 1
                label.new(bar_index, 0, "up", yloc = yloc.abovebar)
                label.new(bar_index, 0, "down", yloc = yloc.belowbar)
            plot(close)
            """);
        Calc(p, Bars(3));
        var labels = Read(p).Closed.Labels;
        Assert.Equal(111, labels.Single(l => l.Text == "up").At.Price);
        Assert.Equal(91, labels.Single(l => l.Text == "down").At.Price);
    }

    [Fact]
    public void A_time_placed_line_lands_on_its_bars_and_one_drawn_ahead_gets_a_time_past_the_end()
    {
        var p = Provider("""
            //@version=6
            indicator("Ahead", overlay = true)
            if bar_index == 2
                line.new(bar_index, close, bar_index + 3, close, extend = extend.right)
                line.new(time[1], low, time, high, xloc = xloc.bar_time)
            plot(close)
            """);
        Calc(p, Bars(4));
        var lines = Read(p).Closed.Lines;
        Assert.Equal(2, lines.Count);
        var ahead = lines[0];
        Assert.Equal(5, ahead.To.Bar);
        Assert.Equal(Start.AddDays(5), ahead.To.Time);
        Assert.Equal(ahead.From.Price, ahead.PriceAt(40));
        var timed = lines[1];
        Assert.Equal(1, timed.From.Bar);
        Assert.Equal(2, timed.To.Bar);
        Assert.Equal(Start.AddDays(1), timed.From.Time);
    }

    [Fact]
    public void Price_at_is_nan_outside_an_unextended_line_and_interpolates_inside()
    {
        var line = new ScriptLine(1, 0, new ScriptPoint(2, Start, 100), new ScriptPoint(6, Start, 120), "n", null, "sol", 1);
        Assert.Equal(110, line.PriceAt(4));
        Assert.True(double.IsNaN(line.PriceAt(1)));
        Assert.True(double.IsNaN(line.PriceAt(7)));
        var left = line with { Extend = "l" };
        Assert.Equal(95, left.PriceAt(1));
        Assert.True(double.IsNaN(left.PriceAt(7)));
    }

    [Fact]
    public void A_table_is_read_cell_by_cell_with_its_merges()
    {
        var p = Provider("""
            //@version=6
            indicator("Panel", overlay = true)
            var t = table.new(position.top_right, 2, 2)
            if bar_index == 2
                table.cell(t, 0, 0, "Trend")
                table.cell(t, 1, 0, "Up")
                table.merge_cells(t, 0, 1, 1, 1)
            plot(close)
            """);
        Calc(p, Bars(3));
        var (closed, current) = Read(p);
        var table = Assert.Single(current.Tables);
        Assert.Equal("top_right", table.Position);
        Assert.Equal("Up", table.Cell(1, 0)!.Text);
        Assert.Null(table.Cell(0, 1));
        Assert.Single(table.Merges);
        // The cells were written on the forming bar only.
        Assert.Null(Assert.Single(closed.Tables).Cell(0, 0));
    }

    [Fact]
    public void A_linefill_names_its_lines_by_number()
    {
        var p = Provider("""
            //@version=6
            indicator("Band", overlay = true)
            if bar_index == 1
                a = line.new(0, 90, 1, 90)
                b = line.new(0, 110, 1, 110)
                linefill.new(a, b, color.new(color.blue, 80))
            plot(close)
            """);
        Calc(p, Bars(3));
        var fill = Assert.Single(Read(p).Closed.Linefills);
        Assert.Equal((1, 2), (fill.Line1, fill.Line2));
    }

    [Fact]
    public void A_stopped_script_has_none_and_a_script_that_draws_nothing_reads_empty()
    {
        var stopped = Provider("""
            //@version=6
            indicator("Stops", overlay = true)
            label.new(bar_index, close, "x")
            if bar_index == 2
                runtime.error("boom")
            plot(close)
            """);
        Calc(stopped, Bars(4));
        Assert.False(stopped.TryGetDrawings(stopped.Code, new Dictionary<string, object>(), out var none, out _));
        Assert.True(none.IsEmpty);

        var plain = Provider("""
            //@version=6
            indicator("Plain")
            plot(close)
            """);
        Calc(plain, Bars(4));
        Assert.Same(ScriptDrawings.Empty, Read(plain).Closed);
    }
}
