using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace AccessibleTrader.Sharing.Contracts
{
    /// <summary>
    /// <b>Whether a ShareDocument is one the app will hold, send or draw.</b> Strict: it refuses, it
    /// does not repair (the repair is <see cref="ShareText.Plain"/>, which the reader runs first).
    /// The refusal reason is one short sentence, safe to show a person and to log; it never repeats
    /// the document's own text.
    /// </summary>
    public static class ShareDocumentValidator
    {
        private static readonly Regex Colour = new(
            "^(#([0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})|[A-Za-z]{1,30})$",
            RegexOptions.CultureInvariant);

        private static readonly Regex Ident = new("^[A-Za-z0-9._:-]{1,64}$", RegexOptions.CultureInvariant);

        // Year 1970 to 3000, in ms.
        private const long MaxTime = 32_503_680_000_000;

        public static bool Validate(ShareDocument? d, out string why)
        {
            why = "";
            if (d == null) return Fail("The chart was empty.", out why);
            if (d.Format != ShareWords.FormatName) return Fail("This is not a shared chart.", out why);
            if (d.Version < 1) return Fail("This shared chart has no version.", out why);
            if (d.Version > ShareWords.CurrentVersion) return Fail("This shared chart was made by a newer version.", out why);
            if (!Ident.IsMatch(d.Id ?? "")) return Fail("The shared chart has no usable id.", out why);
            if (d.Owner == null || !Text(d.Owner.Name, ShareWords.MaxOwnerName, required: true))
                return Fail("The shared chart has no usable owner name.", out why);
            if (!Time(d.ChangedAt)) return Fail("The shared chart has a time that is not possible.", out why);
            if (d.Source == null || !ShareWords.SourceKinds.Contains(d.Source.Kind ?? "")
                || !Text(d.Source.AppVersion, ShareWords.MaxKey, required: false))
                return Fail("The shared chart says it came from somewhere unknown.", out why);

            var i = d.Instrument;
            if (i == null || !Text(i.Market, ShareWords.MaxKey, true) || !Text(i.Provider, ShareWords.MaxKey, true)
                || !Text(i.Symbol, ShareWords.MaxKey, true) || !Text(i.Timeframe, ShareWords.MaxKey, true))
                return Fail("The shared chart has no symbol.", out why);

            if (!ValidView(d.View)) return Fail("The shared chart's view is not usable.", out why);

            if (!ValidBars(d.Bars, out var barCount, out var barWhy)) return Fail(barWhy, out why);

            var series = d.Series ?? [];
            if (d.Series == null || series.Count > ShareWords.MaxSeries) return Fail("The shared chart has too many indicators.", out why);
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in series)
            {
                if (!ValidSeries(s, barCount, out var seriesWhy)) return Fail(seriesWhy, out why);
                if (!ids.Add(s.Id)) return Fail("The shared chart repeats an indicator.", out why);
            }

            var drawings = d.Drawings;
            if (drawings == null || drawings.Count > ShareWords.MaxDrawings) return Fail("The shared chart has too many drawings.", out why);
            var drawingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in drawings)
            {
                if (!ValidDrawing(g)) return Fail("A drawing in the shared chart is not usable.", out why);
                if (!drawingIds.Add(g.Id)) return Fail("The shared chart repeats a drawing.", out why);
            }
            return true;
        }

        private static bool Fail(string reason, out string why) { why = reason; return false; }

        private static bool Time(long t) => t >= 0 && t <= MaxTime;
        private static bool Finite(double v) => double.IsFinite(v);

        /// <summary>Text that is already plain (so the reader's clean step changed nothing) and within the cap.</summary>
        private static bool Text(string? s, int max, bool required) =>
            s != null && s.Length <= max && ShareText.Plain(s, max) == s && (!required || s.Length > 0);

        private static bool Colour_(string? c) => c == null || (c.Length <= 30 + 1 && Colour.IsMatch(c) && ShareText.Plain(c, 40) == c);

        private static bool ValidView(ShareView? v)
        {
            if (v == null || !ShareWords.ChartTypes.Contains(v.ChartType ?? "")) return false;
            if (v.Scale == null || !ShareWords.ScaleModes.Contains(v.Scale.Mode ?? "")) return false;
            if (v.Bricks != null
                && (!ShareWords.BrickChartTypes.Contains(v.Bricks.Type ?? "") || !Finite(v.Bricks.BoxSize) || v.Bricks.BoxSize < 0))
                return false;
            var heights = v.PaneHeights;
            if (heights == null || heights.Count > ShareWords.MaxPanes) return false;
            return heights.All(h => Finite(h) && h > 0 && h <= 1);
        }

        private static bool ValidBars(ShareBars? b, out int count, out string why)
        {
            count = 0;
            why = "";
            if (b?.Time == null || b.Open == null || b.High == null || b.Low == null || b.Close == null || b.Volume == null)
                return Fail("The shared chart has no prices.", out why);
            int n = b.Time.Length;
            if (n == 0) return Fail("The shared chart has no prices.", out why);
            if (n > ShareWords.MaxBars) return Fail("The shared chart has too many bars.", out why);
            if (b.Open.Length != n || b.High.Length != n || b.Low.Length != n || b.Close.Length != n || b.Volume.Length != n)
                return Fail("The shared chart's price columns are not the same length.", out why);
            long prev = -1;
            for (int k = 0; k < n; k++)
            {
                if (!Time(b.Time[k]) || b.Time[k] <= prev) return Fail("The shared chart's bars are not in time order.", out why);
                prev = b.Time[k];
                if (!Finite(b.Open[k]) || !Finite(b.High[k]) || !Finite(b.Low[k]) || !Finite(b.Close[k]) || !Finite(b.Volume[k]))
                    return Fail("The shared chart has a price that is not a number.", out why);
            }
            count = n;
            return true;
        }

        private static bool ValidSeries(ShareSeries? s, int barCount, out string why)
        {
            why = "An indicator in the shared chart is not usable.";
            if (s == null || !Ident.IsMatch(s.Id ?? "") || !Text(s.Name, ShareWords.MaxLabel, true)
                || !ShareWords.SeriesKinds.Contains(s.Kind ?? "") || s.Pane < 0 || s.Pane >= ShareWords.MaxPanes)
                return false;
            var outputs = s.Outputs;
            if (outputs == null || outputs.Count > ShareWords.MaxOutputsPerSeries) return false;
            foreach (var o in outputs)
            {
                if (o == null || !Text(o.Name, ShareWords.MaxLabel, true) || !ShareWords.OutputStyles.Contains(o.Style ?? "")
                    || !Colour_(o.Color) || o.Values == null)
                    return false;
                if (o.Values.Length != barCount)
                {
                    why = "An indicator's values are not the same length as the bars.";
                    return false;
                }
                foreach (var v in o.Values)
                    if (v is { } x && !Finite(x))
                    {
                        why = "An indicator has a value that is not a number.";
                        return false;
                    }
            }
            if (s.Levels != null && (s.Levels.Count > ShareWords.MaxLevelsPerSeries || s.Levels.Any(l => !Finite(l))))
                return false;
            return true;
        }

        private static bool ValidDrawing(ShareDrawing? g)
        {
            if (g == null || !Ident.IsMatch(g.Id ?? "") || !ShareWords.DrawingTypes.Contains(g.Type ?? "")
                || !Colour_(g.Color) || (g.Label != null && !Text(g.Label, ShareWords.MaxText, false)))
                return false;
            var pts = g.Points;
            if (pts == null || pts.Count > ShareWords.MaxPointsPerDrawing) return false;
            return pts.All(p => p != null && Time(p.Time) && Finite(p.Price));
        }
    }

    /// <summary>Plain text: no markup, no control, format or direction-override characters.</summary>
    public static class ShareText
    {
        /// <summary>
        /// The text with control characters turned into spaces; format characters (direction
        /// overrides, zero width) and the markup characters &lt; and &gt; removed; cut to
        /// <paramref name="max"/> characters and trimmed.
        /// </summary>
        public static string Plain(string? text, int max = ShareWords.MaxText)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(Math.Min(text.Length, max));
            foreach (char c in text)
            {
                if (sb.Length >= max) break;
                var cat = char.GetUnicodeCategory(c);
                if (cat == UnicodeCategory.Format || c is '<' or '>') continue;
                sb.Append(char.IsControl(c) || cat is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator ? ' ' : c);
            }
            return sb.ToString().Trim();
        }
    }
}
