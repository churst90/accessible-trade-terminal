using AccessibleTrader.Core.Services.Accessibility;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// The words for a script's drawings, shared by the Script drawings dialog, arrowing and bar-close speech. A
/// drawing is named by its kind and number ("Line 3"), never by its colour; colour and style come last if at all.
/// </summary>
public static class ScriptDrawingSpeech
{
    /// <summary>How many labels one bar reads before "and N more".</summary>
    public const int LabelsPerBar = 2;

    /// <summary>How many lines and boxes the detail key reads before "and N more".</summary>
    public const int NearestCount = 5;

    /// <summary>A script whose labels land on more than this share of bars is not read at bar close.</summary>
    public const double ChattyLabelShare = 0.25;

    /// <summary>A script with no more labels than this is always read, however few bars there are: one label on a
    /// chart three bars long is a quarter of its bars, not a chatty script.</summary>
    public const int ChattyLabelFloor = 8;

    public static string Name(ScriptDrawing drawing) => drawing switch
    {
        ScriptLine l => $"Line {l.Number}",
        ScriptLabel l => $"Label {l.Number}",
        ScriptBox b => $"Box {b.Number}",
        ScriptLinefill f => $"Fill {f.Number}",
        ScriptPolyline p => $"Polyline {p.Number}",
        ScriptTable t => $"Table {t.Number}",
        _ => "Drawing",
    };

    /// <summary>"extends right", "extends left", "extends both ways", or null.</summary>
    public static string? Extends(string extend) => extend switch
    {
        "r" => "extends right",
        "l" => "extends left",
        "b" => "extends both ways",
        _ => null,
    };

    /// <summary>What a label says: its text, or for one with none, its shape ("triangle up").</summary>
    public static string LabelWords(ScriptLabel label)
    {
        string text = OneLine(label.Text);
        if (text.Length > 0) return text;
        return label.Style switch
        {
            "tup" => "triangle up",
            "tdn" => "triangle down",
            "aup" => "arrow up",
            "adn" => "arrow down",
            "xcr" => "x cross",
            "cr" => "cross",
            "flg" => "flag",
            "cir" => "circle",
            "sq" => "square",
            "dia" => "diamond",
            _ => "no text",
        };
    }

    /// <summary>"Label 4, Buy" plus ", follows price" for one the script moves along.</summary>
    public static string Label(ScriptLabel label) =>
        $"Label {label.Number}, {LabelWords(label)}" + (label.FollowsPrice ? ", follows price" : string.Empty);

    /// <summary>
    /// The labels on one bar, at most <see cref="LabelsPerBar"/> then "and N more labels", newest first. Null when
    /// there are none.
    /// </summary>
    public static string? LabelsOnBar(IEnumerable<ScriptLabel> labels, int bar)
    {
        var here = labels.Where(l => !double.IsNaN(l.At.Bar) && (int)Math.Round(l.At.Bar) == bar)
            .OrderByDescending(l => l.Number).ToList();
        if (here.Count == 0) return null;
        var said = here.Take(LabelsPerBar).Select(Label).ToList();
        int more = here.Count - said.Count;
        if (more > 0) said.Add(more == 1 ? "and 1 more label" : $"and {more} more labels");
        return string.Join("; ", said);
    }

    /// <summary>"Line 3, 43,210, extends right": the price where it is at that bar (or its end price) and how far
    /// it reaches.</summary>
    public static string Line(ScriptLine line, double? bar = null)
    {
        double price = bar is { } b ? line.PriceAt(b) : double.NaN;
        if (double.IsNaN(price)) price = line.To.Price;
        string text = $"Line {line.Number}, {SpeechPriceFormatter.FormatPrice(price)}";
        if (Extends(line.Extend) is { } reach) text += ", " + reach;
        return text;
    }

    /// <summary>"Box 2, 43,000 to 43,500".</summary>
    public static string Box(ScriptBox box)
    {
        string text = $"Box {box.Number}, {SpeechPriceFormatter.FormatPrice(box.Bottom)} to {SpeechPriceFormatter.FormatPrice(box.Top)}";
        string words = OneLine(box.Text);
        return words.Length > 0 ? text + ", " + words : text;
    }

    /// <summary>Where a close sits against a box: "price inside", "price above", "price below".</summary>
    public static string BoxRelation(ScriptBox box, double close) =>
        close > box.Top ? "price above" : close < box.Bottom ? "price below" : "price inside";

    /// <summary>Whether a box spans a bar, counting its extension.</summary>
    public static bool BoxCovers(ScriptBox box, double bar)
    {
        double left = Math.Min(box.TopLeft.Bar, box.BottomRight.Bar), right = Math.Max(box.TopLeft.Bar, box.BottomRight.Bar);
        bool reachesLeft = box.Extend is "l" or "b", reachesRight = box.Extend is "r" or "b";
        return (bar >= left || reachesLeft) && (bar <= right || reachesRight);
    }

    /// <summary>
    /// The detail key's reading for one bar: the <see cref="NearestCount"/> lines and boxes nearest the close at that
    /// bar, each with where price sits against it, then "and N more, see Script drawings". Null when none reach it.
    /// </summary>
    public static string? NearestAt(ScriptDrawings drawings, int bar, double close, double? previousClose)
    {
        var found = new List<(double Distance, string Text)>();
        foreach (var line in drawings.Lines)
        {
            double price = line.PriceAt(bar);
            if (double.IsNaN(price)) continue;
            double? before = previousClose is null ? null : line.PriceAt(bar - 1);
            string? relation = DrawingSpeech.RelationClause(price, close,
                before is { } p && !double.IsNaN(p) ? p : null, previousClose);
            string text = Line(line, bar) + (relation is null ? string.Empty : ", " + relation);
            found.Add((Math.Abs(price - close), text));
        }
        foreach (var box in drawings.Boxes)
        {
            if (!BoxCovers(box, bar)) continue;
            double distance = close > box.Top ? close - box.Top : close < box.Bottom ? box.Bottom - close : 0;
            found.Add((distance, Box(box) + ", " + BoxRelation(box, close)));
        }
        if (found.Count == 0) return null;
        var said = found.OrderBy(f => f.Distance).Take(NearestCount).Select(f => f.Text).ToList();
        int more = found.Count - said.Count;
        if (more > 0) said.Add($"and {more} more, see Script drawings");
        return string.Join("; ", said);
    }

    /// <summary>
    /// True when a script makes labels so often (more than a quarter of the bars, and more than
    /// <see cref="ChattyLabelFloor"/>) that reading each new one at bar close would drown the chart out.
    /// <paramref name="closedBars"/> counts the bars it has run on.
    /// </summary>
    public static bool LabelsTooFrequent(ScriptDrawings drawings, int closedBars)
    {
        if (closedBars <= 0 || drawings.Labels.Count == 0) return false;
        int made = drawings.Labels.Max(l => l.Number);
        return made > ChattyLabelFloor && made > closedBars * ChattyLabelShare;
    }

    /// <summary>
    /// The labels the script made on the bar that just closed, for bar-close speech: not ones it moves along (those
    /// are listed once, flagged "follows price"). Null when there are none.
    /// </summary>
    public static string? NewLabelsAt(ScriptDrawings drawings, int closedBar)
    {
        var made = drawings.Labels.Where(l => l.CreatedBar == closedBar && !l.FollowsPrice).ToList();
        if (made.Count == 0) return null;
        return LabelsOnBar(made.Select(l => l with { At = l.At with { Bar = closedBar } }), closedBar);
    }

    /// <summary>"3 lines, 12 labels, 1 table": what a script has drawn, in words a count reads well in. Null when
    /// it has drawn nothing.</summary>
    public static string? Counts(ScriptDrawings drawings)
    {
        var parts = new List<string>();
        void Add(int n, string one, string many)
        {
            if (n > 0) parts.Add(n == 1 ? $"1 {one}" : $"{n} {many}");
        }
        Add(drawings.Lines.Count, "line", "lines");
        Add(drawings.Labels.Count, "label", "labels");
        Add(drawings.Boxes.Count, "box", "boxes");
        Add(drawings.Linefills.Count, "fill", "fills");
        Add(drawings.Polylines.Count, "polyline", "polylines");
        Add(drawings.Tables.Count, "table", "tables");
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    // Label and cell text can hold line breaks; speech reads them as pauses.
    public static string OneLine(string? text) =>
        string.IsNullOrWhiteSpace(text) ? string.Empty
            : string.Join(", ", text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
