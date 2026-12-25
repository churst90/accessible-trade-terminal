using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Theming;
using AccessibleTrader.Sdk.Models;
using SkiaSharp;

namespace AccessibleTrader.Core.Services.Rendering
{
    /// <summary>One cell of a script's table as the page draws it. Colours are CSS (#RRGGBBAA) or null for the page's own.</summary>
    public sealed record ScriptTableCellView(string Text, int ColSpan, int RowSpan, string? Background, string? Ink,
        string Size, string HAlign, string VAlign);

    /// <summary>
    /// A script's table placed on the chart: its pane's top and bottom as fractions of the chart's height, which of
    /// the nine places in that pane it sits (Vertical "top", "middle" or "bottom"; Horizontal "left", "center" or
    /// "right"), and its rows (cells under a merge are left out).
    /// </summary>
    public sealed record ScriptTableView(string SeriesName, int Number, double PaneTop, double PaneBottom,
        string Vertical, string Horizontal, string? Background, string? Border, int BorderWidth,
        IReadOnlyList<IReadOnlyList<ScriptTableCellView>> Rows);

    /// <summary>
    /// The tables Pine scripts draw, for the page to lay over the chart as TradingView does. A visual mirror only: the
    /// page marks them aria-hidden, and Script drawings (Alt+Y, Ctrl+Alt+T on its Tables tab) reads them as real tables.
    /// They are the current ones, the forming bar's included, as the painted drawings are.
    /// </summary>
    public static class ScriptTableOverlay
    {
        public static IReadOnlyList<ScriptTableView> Build(IEnumerable<ChartSeries> series,
            IReadOnlyList<(string BelowPaneName, float DividerFraction)> dividers, double plotBottom,
            SKColor? backing = null)
        {
            var views = new List<ScriptTableView>();
            foreach (var s in series)
            {
                if (!s.IsVisible || s.IsDrawing || !PineSpeech.IsPine(s)) continue;
                var drawings = ScriptDrawingStamp.Current(s.Data);
                if (drawings.Tables.Count == 0) continue;
                var (top, bottom) = PaneSpan(ChartPaneModel.KeyOf(s), dividers, plotBottom);
                foreach (var table in drawings.Tables)
                {
                    var rows = Rows(table, backing);
                    if (rows.Count == 0) continue;
                    var (vertical, horizontal) = Place(table.Position);
                    views.Add(new ScriptTableView(s.Name, table.Number, top, bottom, vertical, horizontal,
                        Css(table.BackgroundColor), Css(table.BorderColor ?? table.FrameColor),
                        Math.Max(table.BorderWidth, 0), rows));
                }
            }
            return views;
        }

        /// <summary>A pane's top and bottom as fractions of the chart: Main from the top to the first divider, any
        /// other from its divider to the next (or to the time axis).</summary>
        internal static (double Top, double Bottom) PaneSpan(string pane,
            IReadOnlyList<(string BelowPaneName, float DividerFraction)> dividers, double plotBottom)
        {
            if (!pane.Equals(ChartPaneModel.MainPaneKey, StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < dividers.Count; i++)
                {
                    if (!dividers[i].BelowPaneName.Equals(pane, StringComparison.OrdinalIgnoreCase)) continue;
                    double below = i + 1 < dividers.Count ? dividers[i + 1].DividerFraction : plotBottom;
                    return (dividers[i].DividerFraction, Math.Min(below, plotBottom));
                }
            }
            return (0, dividers.Count > 0 ? Math.Min(dividers[0].DividerFraction, plotBottom) : plotBottom);
        }

        /// <summary>"top_right" into ("top", "right"); anything unknown is the top right, TradingView's usual.</summary>
        internal static (string Vertical, string Horizontal) Place(string position)
        {
            var parts = (position ?? string.Empty).Split('_');
            string vertical = parts.Length == 2 && parts[0] is "top" or "middle" or "bottom" ? parts[0] : "top";
            string horizontal = parts.Length == 2 && parts[1] is "left" or "center" or "right" ? parts[1] : "right";
            return (vertical, horizontal);
        }

        /// <summary>
        /// The table's rows, cells under a merge left out. With <paramref name="backing"/> (the page colour shown where
        /// the script set no background), a cell's ink is the script's own only where it reaches 4.5:1 against what is
        /// behind it, else black or white, whichever reads better: TradingView's default cell ink is black, which on
        /// the chart's dark backing would not be seen.
        /// </summary>
        public static IReadOnlyList<IReadOnlyList<ScriptTableCellView>> Rows(ScriptTable table, SKColor? backing = null)
        {
            var covered = new HashSet<(int, int)>();
            var spans = new Dictionary<(int, int), (int Columns, int Rows)>();
            foreach (var m in table.Merges)
            {
                spans[(m.StartColumn, m.StartRow)] = (m.EndColumn - m.StartColumn + 1, m.EndRow - m.StartRow + 1);
                for (int r = m.StartRow; r <= m.EndRow; r++)
                for (int c = m.StartColumn; c <= m.EndColumn; c++)
                    if (r != m.StartRow || c != m.StartColumn) covered.Add((c, r));
            }
            var rows = new List<IReadOnlyList<ScriptTableCellView>>();
            bool any = false;
            for (int r = 0; r < table.Rows; r++)
            {
                var row = new List<ScriptTableCellView>();
                for (int c = 0; c < table.Columns; c++)
                {
                    if (covered.Contains((c, r))) continue;
                    var cell = table.Cell(c, r);
                    var span = spans.TryGetValue((c, r), out var s) ? s : (1, 1);
                    if (cell is not null) any = true;
                    row.Add(cell is null
                        ? new ScriptTableCellView(string.Empty, span.Item1, span.Item2, null, null, "normal", "center", "center")
                        : new ScriptTableCellView(cell.Text, span.Item1, span.Item2, Css(cell.BackgroundColor),
                            Ink(cell.TextColor, cell.BackgroundColor, table.BackgroundColor, backing),
                            cell.TextSize, cell.TextHAlign, cell.TextVAlign));
                }
                rows.Add(row);
            }
            // A table no cell was written to draws nothing in TradingView either.
            return any ? rows : Array.Empty<IReadOnlyList<ScriptTableCellView>>();
        }

        internal static string? Ink(uint? text, uint? cellBackground, uint? tableBackground, SKColor? backing)
        {
            if (backing is not { } page) return Css(text);
            // What the text sits on: the page backing, under the table's background, under the cell's.
            var behind = page.WithAlpha(255);
            if (tableBackground is { } t) behind = WcagContrast.Over(new SKColor(t), behind);
            if (cellBackground is { } c) behind = WcagContrast.Over(new SKColor(c), behind);
            if (text is { } ink && (ink >> 24) > 0 && WcagContrast.Ratio(new SKColor(ink), behind) >= 4.5) return Css(text);
            return Css((uint)WcagContrast.MostContrasting(behind, SKColors.Black, SKColors.White));
        }

        /// <summary>A packed ARGB colour as #RRGGBBAA; null for na.</summary>
        internal static string? Css(uint? argb) => argb is { } c
            ? $"#{(c >> 16) & 0xFF:X2}{(c >> 8) & 0xFF:X2}{c & 0xFF:X2}{(c >> 24) & 0xFF:X2}"
            : null;
    }
}
