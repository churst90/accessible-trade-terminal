using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>The kinds the Script drawings dialog has a tab for, in tab order.</summary>
public enum ScriptDrawingKind { Labels, Lines, Boxes, Polylines, Tables }

/// <summary>
/// What the Script drawings dialog (Alt+Y) lists: the drawings that survived the last bar close, for each Pine script
/// on the chart that has any. Labels newest first; lines, boxes and polylines in chart order, left to right.
/// </summary>
public static class ScriptDrawingsReport
{
    /// <summary>The chart's Pine scripts that have drawn something, the focused one first.</summary>
    public static IReadOnlyList<(ChartSeries Series, ScriptDrawings Drawings)> Scripts(WorkspaceState state)
    {
        var found = new List<(ChartSeries, ScriptDrawings)>();
        foreach (var s in state.ActiveSeries)
        {
            if (s.IsDrawing || !PineSpeech.IsPine(s)) continue;
            var drawings = ScriptDrawingStamp.Closed(s.Data);
            if (!drawings.IsEmpty) found.Add((s, drawings));
        }
        return found.OrderBy(f => f.Item1.Id == state.FocusedSeriesId ? 0 : 1).ToList();
    }

    /// <summary>
    /// The Object Tree's note on a script: "drew 3 lines, 12 labels", plus "labels not read at bar close" when it labels too
    /// many bars for bar-close speech. Null for a script that drew nothing. <paramref name="closedBars"/> is the
    /// chart's bar count less the forming bar.
    /// </summary>
    public static string? TreeNote(ChartSeries series, int closedBars)
    {
        if (!PineSpeech.IsPine(series)) return null;
        var drawings = ScriptDrawingStamp.Closed(series.Data);
        if (ScriptDrawingSpeech.Counts(drawings) is not { } counts) return null;
        return ScriptDrawingSpeech.LabelsTooFrequent(drawings, closedBars)
            ? $"drew {counts}, labels not read at bar close"
            : $"drew {counts}";
    }

    /// <summary>The kinds this script has, in tab order. Fills are listed under Lines, so they open that tab.</summary>
    public static IReadOnlyList<ScriptDrawingKind> Kinds(ScriptDrawings d)
    {
        var kinds = new List<ScriptDrawingKind>();
        if (d.Labels.Count > 0) kinds.Add(ScriptDrawingKind.Labels);
        if (d.Lines.Count > 0 || d.Linefills.Count > 0) kinds.Add(ScriptDrawingKind.Lines);
        if (d.Boxes.Count > 0) kinds.Add(ScriptDrawingKind.Boxes);
        if (d.Polylines.Count > 0) kinds.Add(ScriptDrawingKind.Polylines);
        if (d.Tables.Count > 0) kinds.Add(ScriptDrawingKind.Tables);
        return kinds;
    }

    public static int Count(ScriptDrawings d, ScriptDrawingKind kind) => kind switch
    {
        ScriptDrawingKind.Labels => d.Labels.Count,
        ScriptDrawingKind.Lines => d.Lines.Count,
        ScriptDrawingKind.Boxes => d.Boxes.Count,
        ScriptDrawingKind.Polylines => d.Polylines.Count,
        _ => d.Tables.Count,
    };

    /// <summary>
    /// The tab's name with its count as a word a screen reader says plainly: "Labels, 12". Fills are listed on the
    /// Lines tab, so it names them too: "Lines, 2, and 1 fill", or "Fills, 1" when the script kept no lines.
    /// </summary>
    public static string TabName(ScriptDrawings d, ScriptDrawingKind kind)
    {
        if (kind != ScriptDrawingKind.Lines || d.Linefills.Count == 0) return $"{kind}, {Count(d, kind)}";
        int fills = d.Linefills.Count;
        return d.Lines.Count == 0
            ? $"Fills, {fills}"
            : $"Lines, {d.Lines.Count}, and {fills} {(fills == 1 ? "fill" : "fills")}";
    }

    /// <summary>The table's caption: what it lists, how many, and in which order.</summary>
    public static string Caption(ScriptDrawings d, ScriptDrawingKind kind) => kind switch
    {
        ScriptDrawingKind.Labels => $"Labels, {d.Labels.Count}, newest first",
        ScriptDrawingKind.Lines => $"Lines, {d.Lines.Count}, left to right",
        ScriptDrawingKind.Boxes => $"Boxes, {d.Boxes.Count}, left to right",
        ScriptDrawingKind.Polylines => $"Polylines, {d.Polylines.Count}, left to right",
        _ => $"Tables, {d.Tables.Count}",
    };

    public static IReadOnlyList<ScriptLabel> Labels(ScriptDrawings d) =>
        d.Labels.OrderByDescending(l => l.Number).ToList();

    public static IReadOnlyList<ScriptLine> Lines(ScriptDrawings d) =>
        d.Lines.OrderBy(l => Left(l.From.Bar, l.To.Bar)).ThenBy(l => l.Number).ToList();

    public static IReadOnlyList<ScriptBox> Boxes(ScriptDrawings d) =>
        d.Boxes.OrderBy(b => Left(b.TopLeft.Bar, b.BottomRight.Bar)).ThenBy(b => b.Number).ToList();

    public static IReadOnlyList<ScriptPolyline> Polylines(ScriptDrawings d) =>
        d.Polylines.OrderBy(p => p.Points.Count == 0 ? double.MaxValue : p.Points.Min(x => x.Bar))
            .ThenBy(p => p.Number).ToList();

    /// <summary>"Fill 1, between Line 3 and Line 4".</summary>
    public static string Fill(ScriptLinefill fill) => $"Fill {fill.Number}, between Line {fill.Line1} and Line {fill.Line2}";

    /// <summary>"top_right" as "top right", in TradingView's own words ("middle center").</summary>
    public static string Position(string position) => (position ?? string.Empty).Replace('_', ' ');

    /// <summary>
    /// The bar a row takes the chart to: a label's bar, the left end of a line, box or polyline. Null when that bar is
    /// not one of the <paramref name="barCount"/> loaded bars, or the drawing is a table (tables sit on no bar).
    /// </summary>
    public static int? JumpBar(ScriptDrawing drawing, int barCount)
    {
        double bar = drawing switch
        {
            ScriptLabel l => l.At.Bar,
            ScriptLine l => Left(l.From.Bar, l.To.Bar),
            ScriptBox b => Left(b.TopLeft.Bar, b.BottomRight.Bar),
            ScriptPolyline p when p.Points.Count > 0 => p.Points.Min(x => x.Bar),
            _ => double.NaN,
        };
        if (double.IsNaN(bar)) return null;
        int index = (int)Math.Round(bar);
        return index >= 0 && index < barCount ? index : null;
    }

    private static double Left(double a, double b) =>
        double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Min(a, b);
}
