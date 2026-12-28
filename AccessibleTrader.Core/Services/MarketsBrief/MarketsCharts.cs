using System.Globalization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// One value a chart draws: <see cref="X"/> is its day ("2026-12-24") on a line, or its bank's name on
    /// a bar; <see cref="Text"/> is the value in words, for an end label or a bar's label. A bar for a
    /// range (the Fed's) has <see cref="Low"/>, its bottom; <see cref="Value"/> is the top.
    /// </summary>
    public sealed record MarketsChartValue(string X, double Value, string Text, double? Low = null);

    /// <summary>One line of a chart, or a chart's set of bars, oldest or highest first.</summary>
    public sealed record MarketsChartSeries(string Name, IReadOnlyList<MarketsChartValue> Values);

    /// <summary>
    /// One chart on the big picture page (docs/MARKETS_SITE_DESIGN.md, "Big picture charts"). The
    /// picture is hidden from screen readers: <see cref="Caption"/> says what it shows and the table
    /// beside it holds every figure. <see cref="Kind"/> is "line" (dated values) or "bars".
    /// <see cref="MinSpan"/> is the smallest range of values its height stands for, and
    /// <see cref="IncludeZero"/> keeps zero on the scale (a line drawn against "above or below zero",
    /// and every bar). <see cref="ListenName"/> names its Listen button and <see cref="ListenHow"/> is
    /// the sentence tied to it, saying what is heard and in which order.
    /// </summary>
    public sealed record MarketsChart(string Id, string Kind, string Title, string Caption, string Unit,
        double MinSpan, bool IncludeZero, string ListenName, string ListenHow, IReadOnlyList<MarketsChartSeries> Series);

    /// <summary>
    /// The big picture page's charts: oil prices, the gap between 10-year and 2-year yields, and the
    /// central banks' rates, each with its caption in words. A chart with nothing to draw is left out.
    /// </summary>
    public static class MarketsCharts
    {
        public static IReadOnlyList<MarketsChart> Build(MarketsSnapshot snapshot)
        {
            var charts = new List<MarketsChart>();
            if (Oil(snapshot) is { } oil) charts.Add(oil);
            if (YieldGap(snapshot) is { } gap) charts.Add(gap);
            if (CentralBankRates(snapshot) is { } rates) charts.Add(rates);
            return charts;
        }

        /// <summary>
        /// A year of a daily series with one point a week, oldest first: the latest, then the last point on
        /// or before each week back, each kept once, and the line's first day. The year starts at the last
        /// point a year before the latest, or the series' first point when it is younger.
        /// </summary>
        public static IReadOnlyList<MacroPoint> Weekly(MacroSeries series)
        {
            if (series.Latest is not { } latest) return Array.Empty<MacroPoint>();
            var start = YearStart(series, latest);
            var points = new List<MacroPoint>();
            for (var day = latest.Date; day >= start.Date; day = day.AddDays(-MarketsGlance.StepDays))
                if (series.OnOrBefore(day) is { } p && (points.Count == 0 || points[^1].Date != p.Date))
                    points.Add(p);
            if (points[^1].Date != start.Date) points.Add(start);
            points.Reverse();
            return points;
        }

        /// <summary>Where a line's year begins: the last point a year before the latest, or the first point.</summary>
        private static MacroPoint YearStart(MacroSeries series, MacroPoint latest)
            => series.OnOrBefore(latest.Date.AddDays(-MarketsGlance.YearDays)) ?? series.Points[0];

        /// <summary>
        /// The lowest and highest of every point in the line's year, not only the weekly ones drawn, so the
        /// caption's range is true on the day it was reached.
        /// </summary>
        private static (double Low, double High) Range(MacroSeries series, IReadOnlyList<MacroPoint> weekly)
        {
            var year = series.Points.Where(p => p.Date >= weekly[0].Date).Select(p => p.Value).ToList();
            return (year.Min(), year.Max());
        }

        /// <summary>WTI then Brent, the oil table's order, in dollars a barrel.</summary>
        private static MarketsChart? Oil(MarketsSnapshot snapshot)
        {
            var lines = new List<(string Name, IReadOnlyList<MacroPoint> Points, (double Low, double High) Range)>();
            foreach (var (id, name) in new[] { (MacroIds.Wti, "WTI"), (MacroIds.Brent, "Brent") })
                if (snapshot.Get(id) is { } series && Weekly(series) is { Count: >= 2 } points)
                    lines.Add((name, points, Range(series, points)));
            if (lines.Count == 0) return null;

            static string Price(double v) => MarketsWords.Dollars(v);
            var sentences = lines.Select(l =>
            {
                var (first, last) = (l.Points[0], l.Points[^1]);
                string then = Price(first.Value) == Price(last.Value) ? "unchanged from" : last.Value > first.Value ? "up from" : "down from";
                return $"{l.Name} ended at {Price(last.Value)} a barrel, {then} {Price(first.Value)} on {MarketsWords.Date(first.Date)}. "
                     + (Price(l.Range.Low) == Price(l.Range.High)
                         ? $"All year at {Price(l.Range.Low)}."
                         : $"Over the year, between {Price(l.Range.Low)} and {Price(l.Range.High)}.");
            });
            double highest = lines.Max(l => l.Points[^1].Value);
            return new MarketsChart("oil", "line", "Oil prices over the year",
                string.Join(" ", sentences) + " " + Period(lines.Select(l => l.Points)),
                "dollars a barrel", 0.15 * highest, false,
                "Listen to oil prices",
                $"Higher price, higher pitch. {Order(lines.Select(l => l.Name))}, one note a week, oldest first, {Played(lines.Select(l => l.Points.Count))}",
                lines.Select(l => new MarketsChartSeries(l.Name,
                    l.Points.Select(p => new MarketsChartValue(Iso(p.Date), p.Value, Price(p.Value))).ToList())).ToList());
        }

        /// <summary>
        /// The Listen button plays a note every 100 ms and pans each line from left to right, as the
        /// app does at its default speed (markets-listen.js copies AudioSequencer's 100 ms a bar and
        /// AudioConstants.CalculatePan): "moving from left to right, about 5 seconds each."
        /// </summary>
        internal static string Played(IEnumerable<int> notes)
        {
            int seconds = Math.Max(1, (int)Math.Round(notes.Max() * ListenSecondsPerNote, MidpointRounding.AwayFromZero));
            return $"moving from left to right, about {seconds} second{(seconds == 1 ? "" : "s")} each.";
        }

        /// <summary>markets-listen.js's NOTE_SECONDS.</summary>
        internal const double ListenSecondsPerNote = 0.1;

        /// <summary>
        /// The 10-year yield minus the 2-year over the year, the US then the euro area, on the days both
        /// yields were published. Said in steps, never "up from 0.10 below", which is heard as a move from
        /// one figure to another; the year's range as "it ranged from 0.10 less to 0.35 more", with "no gap"
        /// at an end that rounds to zero, or "All year it paid ..." when both ends say the same.
        /// </summary>
        private static MarketsChart? YieldGap(MarketsSnapshot snapshot)
        {
            var lines = new List<(string Name, string Subject, IReadOnlyList<MacroPoint> Points, (double Low, double High) Range)>();
            foreach (var (name, subject, tenId, twoId) in new[]
            {
                ("United States", "The US", MacroIds.Us10Y, MacroIds.Us2Y),
                ("Euro area", "The euro area", MacroIds.Ea10Y, MacroIds.Ea2Y),
            })
            {
                if (snapshot.Get(tenId) is not { } ten || snapshot.Get(twoId) is not { } two) continue;
                var gap = MacroSpread.Of(ten, two);
                if (gap.Count == 0) continue;
                var gapSeries = new MacroSeries(tenId + "-" + twoId, gap);
                var points = Weekly(gapSeries);
                if (points.Count >= 2) lines.Add((name, subject, points, Range(gapSeries, points)));
            }
            if (lines.Count == 0) return null;

            var sentences = lines.Select(l =>
            {
                var (first, last) = (l.Points[0], l.Points[^1]);
                return $"{l.Subject} 10-year pays {Gap(last.Value)} the 2-year; on {MarketsWords.Date(first.Date)} it paid {Gap(first.Value, short_: true)}. "
                     + YearRange(l.Range.Low, l.Range.High);
            });
            return new MarketsChart("yield-gap", "line", "The gap between 10-year and 2-year yields over the year",
                string.Join(" ", sentences) + " " + Period(lines.Select(l => l.Points)),
                "percentage points", 1.0, true,
                "Listen to the gap between 10-year and 2-year yields",
                "Higher gap, higher pitch. Before each line a short note plays at zero: above it the 10-year pays more "
                + $"(normal), below it the curve is inverted. {Order(lines.Select(l => l.Name))}, one note a week, oldest first, {Played(lines.Select(l => l.Points.Count))}",
                lines.Select(l => new MarketsChartSeries(l.Name,
                    l.Points.Select(p => new MarketsChartValue(Iso(p.Date), p.Value, Gap(p.Value, short_: true))).ToList())).ToList());
        }

        /// <summary>
        /// Each bank's latest rate, highest first (the Fed by the top of its range; equal rates keep the
        /// table's order). A bank with no figure has no bar and the caption names it.
        /// </summary>
        private static MarketsChart? CentralBankRates(MarketsSnapshot snapshot)
        {
            var bars = new List<(string Name, MarketsChartValue Value)>();
            var missing = new List<string>();
            foreach (var bank in MacroCatalog.CentralBanks)
            {
                string name = RowName(bank.Name);
                if (snapshot.Get(bank.SeriesId)?.Latest is not { } top)
                {
                    missing.Add(bank.Name);
                    continue;
                }
                var bottom = bank.LowerSeriesId is { } lowerId ? snapshot.Get(lowerId)?.OnOrBefore(top.Date) : null;
                string text = bottom is { } b
                    ? $"{MarketsWords.Percent(b.Value)} to {MarketsWords.Percent(top.Value)}"
                    : MarketsWords.Percent(top.Value);
                bars.Add((name, new MarketsChartValue(name, top.Value, text, bottom?.Value)));
            }
            if (bars.Count == 0) return null;

            var sorted = bars.OrderByDescending(b => b.Value.Value).Select(b => b.Value).ToList();
            string caption = $"Highest: {Said(sorted[0])}; lowest: {Said(sorted[^1])}.";
            if (missing.Count > 0) caption += $" No figure: {Join(missing)}.";
            caption += " Each bank's latest rate; the table gives the day of each.";
            return new MarketsChart("central-bank-rates", "bars", "Central bank rates", caption, "percent", 0, true,
                "Listen to central bank rates",
                "Higher rate, higher pitch, one note a bank from the highest rate down. The Federal Reserve plays the top of its range.",
                new[] { new MarketsChartSeries("Policy rates", sorted) });

            static string Said(MarketsChartValue v) => $"the {v.X} at {v.Text}";
        }

        /// <summary>
        /// "0.35 percentage points more than" (the first mention), then "0.10 less" (the unit said once);
        /// "the same as" or "the same" for a gap that rounds to zero.
        /// </summary>
        private static string Gap(double value, bool short_ = false)
        {
            if (Math.Round(value, 2) == 0) return short_ ? "the same" : "the same as";
            string size = short_ ? Math.Abs(value).ToString("F2", CultureInfo.InvariantCulture) : MarketsWords.Points(value);
            return $"{size} {(value > 0 ? "more" : "less")}{(short_ ? "" : " than")}";
        }

        /// <summary>
        /// The year's lowest and highest gap: "Over the year, it ranged from 0.10 less to 0.35 more.", "no gap"
        /// for an end that rounds to zero, and "All year it paid the same." when the two ends read alike.
        /// </summary>
        private static string YearRange(double low, double high)
        {
            static string End(double v) => Math.Round(v, 2) == 0 ? "no gap" : Gap(v, short_: true);
            return End(low) == End(high)
                ? $"All year it paid {Gap(low, short_: true)}."
                : $"Over the year, it ranged from {End(low)} to {End(high)}.";
        }

        /// <summary>"Weekly, 24 December 2025 to 24 December 2026.", across every line.</summary>
        private static string Period(IEnumerable<IReadOnlyList<MacroPoint>> lines)
        {
            var all = lines.ToList();
            return $"Weekly, {MarketsWords.Date(all.Min(l => l[0].Date))} to {MarketsWords.Date(all.Max(l => l[^1].Date))}.";
        }

        /// <summary>"WTI then Brent", or the one name.</summary>
        private static string Order(IEnumerable<string> names) => string.Join(" then ", names);

        private static string Join(IReadOnlyList<string> names)
            => names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];

        private static string RowName(string name) => name.StartsWith("the ", StringComparison.Ordinal) ? name[4..] : name;

        private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
