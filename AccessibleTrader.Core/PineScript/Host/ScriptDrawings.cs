using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// A point a script drew at: the chart bar (fractional between bars, past the last bar for one drawn ahead),
/// that bar's time, and the price.
/// </summary>
public readonly record struct ScriptPoint(double Bar, DateTime Time, double Price);

/// <summary>One drawing as the app reads it. Number counts that kind in the order the script made them.</summary>
public abstract record ScriptDrawing(int Number, int CreatedBar);

/// <summary>Extend is "n", "l", "r" or "b"; Style "sol", "dot", "dsh", "al", "ar" or "ab".</summary>
public sealed record ScriptLine(int Number, int CreatedBar, ScriptPoint From, ScriptPoint To, string Extend,
    uint? Color, string Style, int Width) : ScriptDrawing(Number, CreatedBar)
{
    /// <summary>The line's price at a bar, NaN where it does not reach (outside its ends and extension).</summary>
    public double PriceAt(double bar)
    {
        double left = Math.Min(From.Bar, To.Bar), right = Math.Max(From.Bar, To.Bar);
        bool reachesLeft = Extend is "l" or "b", reachesRight = Extend is "r" or "b";
        if ((bar < left && !reachesLeft) || (bar > right && !reachesRight)) return double.NaN;
        if (From.Bar == To.Bar) return bar == From.Bar ? From.Price : double.NaN;
        return From.Price + (To.Price - From.Price) * (bar - From.Bar) / (To.Bar - From.Bar);
    }
}

/// <summary>Price is where it sits: yloc.abovebar and belowbar resolve to that bar's high and low.</summary>
public sealed record ScriptLabel(int Number, int CreatedBar, ScriptPoint At, string YLoc, string Text,
    string Style, uint? Color, uint? TextColor, string Size, string? Tooltip, bool FollowsPrice)
    : ScriptDrawing(Number, CreatedBar);

public sealed record ScriptBox(int Number, int CreatedBar, ScriptPoint TopLeft, ScriptPoint BottomRight,
    string Extend, uint? BorderColor, string BorderStyle, int BorderWidth, uint? BackgroundColor, string Text,
    uint? TextColor, string TextSize) : ScriptDrawing(Number, CreatedBar)
{
    public double Top => Math.Max(TopLeft.Price, BottomRight.Price);
    public double Bottom => Math.Min(TopLeft.Price, BottomRight.Price);
}

/// <summary>Line1 and Line2 are the lines' numbers.</summary>
public sealed record ScriptLinefill(int Number, int CreatedBar, int Line1, int Line2, uint? Color)
    : ScriptDrawing(Number, CreatedBar);

public sealed record ScriptPolyline(int Number, int CreatedBar, IReadOnlyList<ScriptPoint> Points, bool Curved,
    bool Closed, uint? LineColor, uint? FillColor, string LineStyle, int LineWidth)
    : ScriptDrawing(Number, CreatedBar);

/// <summary>Cells row by row, null where the script never wrote one. Position is "top_right" and so on.</summary>
public sealed record ScriptTable(int Number, int CreatedBar, string Position, int Columns, int Rows,
    IReadOnlyList<PineTableCell?> Cells, IReadOnlyList<PineTableMerge> Merges, uint? BackgroundColor,
    uint? FrameColor, int FrameWidth, uint? BorderColor, int BorderWidth) : ScriptDrawing(Number, CreatedBar)
{
    public PineTableCell? Cell(int column, int row) =>
        column >= 0 && row >= 0 && column < Columns && row < Rows ? Cells[row * Columns + column] : null;
}

/// <summary>
/// What one script has drawn on one chart, each kind in the order the script made them. Immutable: the provider
/// takes a new one after every run, so a reader on another thread never sees one half updated.
/// </summary>
public sealed class ScriptDrawings
{
    public static readonly ScriptDrawings Empty = new(
        Array.Empty<ScriptLine>(), Array.Empty<ScriptLabel>(), Array.Empty<ScriptBox>(),
        Array.Empty<ScriptLinefill>(), Array.Empty<ScriptPolyline>(), Array.Empty<ScriptTable>());

    public ScriptDrawings(IReadOnlyList<ScriptLine> lines, IReadOnlyList<ScriptLabel> labels,
        IReadOnlyList<ScriptBox> boxes, IReadOnlyList<ScriptLinefill> linefills,
        IReadOnlyList<ScriptPolyline> polylines, IReadOnlyList<ScriptTable> tables)
    {
        Lines = lines;
        Labels = labels;
        Boxes = boxes;
        Linefills = linefills;
        Polylines = polylines;
        Tables = tables;
    }

    public IReadOnlyList<ScriptLine> Lines { get; }
    public IReadOnlyList<ScriptLabel> Labels { get; }
    public IReadOnlyList<ScriptBox> Boxes { get; }
    public IReadOnlyList<ScriptLinefill> Linefills { get; }
    public IReadOnlyList<ScriptPolyline> Polylines { get; }
    public IReadOnlyList<ScriptTable> Tables { get; }

    public bool IsEmpty => Lines.Count == 0 && Labels.Count == 0 && Boxes.Count == 0 && Linefills.Count == 0
        && Polylines.Count == 0 && Tables.Count == 0;

    /// <summary>
    /// Reads the runner's live drawings against the bars it ran on (bar i is <paramref name="bars"/>[i]). A time
    /// x (xloc.bar_time) becomes the bar at or before it; a bar past the end gets a time one bar step on per bar.
    /// </summary>
    internal static ScriptDrawings Capture(PineRunner runner, ReadOnlySpan<Ohlcv> bars)
    {
        var all = runner.Drawings;
        if (all.Count == 0) return Empty;
        var axis = new BarAxis(bars);
        var lines = new List<ScriptLine>();
        var labels = new List<ScriptLabel>();
        var boxes = new List<ScriptBox>();
        var linefills = new List<ScriptLinefill>();
        var polylines = new List<ScriptPolyline>();
        var tables = new List<ScriptTable>();
        foreach (var drawing in all)
        {
            switch (drawing)
            {
                case PineLine line:
                {
                    var s = line.State;
                    lines.Add(new ScriptLine(line.Number, line.CreatedBar, axis.Point(s.X1, s.ByTime, s.Y1),
                        axis.Point(s.X2, s.ByTime, s.Y2), s.Extend, s.Color, s.Style, s.Width));
                    break;
                }
                case PineLabel label:
                {
                    var s = label.State;
                    var at = axis.Point(s.X, s.ByTime, s.Y);
                    double price = s.YLoc switch
                    {
                        "ab" => axis.High(at.Bar) ?? s.Y,
                        "bl" => axis.Low(at.Bar) ?? s.Y,
                        _ => s.Y,
                    };
                    labels.Add(new ScriptLabel(label.Number, label.CreatedBar, at with { Price = price }, s.YLoc,
                        s.Text, s.Style, s.Color, s.TextColor, s.Size, s.Tooltip, label.Moved));
                    break;
                }
                case PineBox box:
                {
                    var s = box.State;
                    boxes.Add(new ScriptBox(box.Number, box.CreatedBar, axis.Point(s.Left, s.ByTime, s.Top),
                        axis.Point(s.Right, s.ByTime, s.Bottom), s.Extend, s.BorderColor, s.BorderStyle,
                        s.BorderWidth, s.BackgroundColor, s.Text, s.TextColor, s.TextSize));
                    break;
                }
                case PineLinefill fill:
                {
                    var s = fill.State;
                    linefills.Add(new ScriptLinefill(fill.Number, fill.CreatedBar, s.Line1.Number, s.Line2.Number,
                        s.Color));
                    break;
                }
                case PinePolyline polyline:
                {
                    var s = polyline.State;
                    var points = new List<ScriptPoint>(s.Points.Count);
                    foreach (var p in s.Points)
                    {
                        double x = s.ByTime ? p.Time : p.Index;
                        if (double.IsNaN(x) || double.IsNaN(p.Price)) continue;
                        points.Add(axis.Point(x, s.ByTime, p.Price));
                    }
                    polylines.Add(new ScriptPolyline(polyline.Number, polyline.CreatedBar, points, s.Curved,
                        s.Closed, s.LineColor, s.FillColor, s.LineStyle, s.LineWidth));
                    break;
                }
                case PineTable table:
                {
                    var s = table.State;
                    var cells = new PineTableCell?[Math.Max(0, s.Columns) * Math.Max(0, s.Rows)];
                    for (int row = 0; row < s.Rows; row++)
                    for (int column = 0; column < s.Columns; column++)
                        cells[row * s.Columns + column] = table.Cell(column, row);
                    tables.Add(new ScriptTable(table.Number, table.CreatedBar, s.Position, s.Columns, s.Rows, cells,
                        table.Merges.ToArray(), s.BackgroundColor, s.FrameColor, s.FrameWidth, s.BorderColor,
                        s.BorderWidth));
                    break;
                }
            }
        }
        return new ScriptDrawings(lines, labels, boxes, linefills, polylines, tables);
    }

    // Bar numbers and times for the bars one run saw; reads them in place (it runs after every tick).
    private readonly ref struct BarAxis
    {
        private readonly ReadOnlySpan<Ohlcv> _bars;
        private readonly long _step;

        public BarAxis(ReadOnlySpan<Ohlcv> bars)
        {
            _bars = bars;
            _step = bars.Length >= 2 ? Math.Max(1, Millis(bars[^1].Date) - Millis(bars[^2].Date)) : 60_000;
        }

        public ScriptPoint Point(double x, bool byTime, double price)
        {
            double bar = byTime ? BarOf(x) : x;
            return new ScriptPoint(bar, TimeOf(byTime ? x : TimeAt(bar)), price);
        }

        public double? High(double bar) => Index(bar) is { } i ? _bars[i].High : null;

        public double? Low(double bar) => Index(bar) is { } i ? _bars[i].Low : null;

        private int? Index(double bar)
        {
            if (double.IsNaN(bar)) return null;
            int i = (int)Math.Round(bar);
            return i >= 0 && i < _bars.Length ? i : null;
        }

        private long At(int i) => Millis(_bars[i].Date);

        private double TimeAt(double bar)
        {
            if (_bars.Length == 0 || double.IsNaN(bar)) return double.NaN;
            if (bar <= 0) return At(0) + bar * _step;
            int last = _bars.Length - 1;
            if (bar >= last) return At(last) + (bar - last) * _step;
            int i = (int)Math.Floor(bar);
            return At(i) + (bar - i) * (At(i + 1) - At(i));
        }

        private double BarOf(double millis)
        {
            if (_bars.Length == 0 || double.IsNaN(millis)) return double.NaN;
            int last = _bars.Length - 1;
            if (millis >= At(last)) return last + Math.Floor((millis - At(last)) / _step);
            if (millis < At(0)) return Math.Floor((millis - At(0)) / _step);
            int lo = 0, hi = last;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (At(mid) <= millis) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        private static long Millis(DateTime date) =>
            new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

        private static DateTime TimeOf(double millis) =>
            double.IsNaN(millis) || double.IsInfinity(millis) ? DateTime.MinValue
                : DateTime.UnixEpoch.AddMilliseconds(Math.Clamp(millis, -6.2e13, 2.5e14));
    }
}
