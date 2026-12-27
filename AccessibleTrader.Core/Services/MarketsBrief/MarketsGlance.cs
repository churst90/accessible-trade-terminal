using System.Globalization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>One point of a card's sparkline or a chart's line: its day and value.</summary>
    public sealed record MarketsChartPoint(string Date, double Value);

    /// <summary>
    /// One "At a glance" card on the home page, read as one line: the label (a link to
    /// <see cref="Anchor"/>, the page and section of its table), the figure, the change since the start of its
    /// line, then the date. With no figure, <see cref="Figure"/>, <see cref="Change"/> and the date are
    /// null and the site says "Not available today". <see cref="Direction"/> is "up", "down",
    /// "unchanged" or "none" (no figure, or nothing to compare with): for the decorative arrow only,
    /// since the change sentence already says it in words. <see cref="Shape"/> is "step" for a figure
    /// that is set rather than traded (the policy rate: drawn flat, then straight up or down on the day
    /// it changed) and "line" otherwise. <see cref="MinSpan"/> is the smallest range of values the
    /// sparkline's height stands for, so a small move looks small (the data-visualization review).
    /// </summary>
    public sealed record MarketsGlanceCard(string Id, string Label, string Anchor, string? Figure, string? Change,
        string Direction, string? Date, string? DateText, IReadOnlyList<MarketsChartPoint> Points,
        string Shape, double MinSpan);

    /// <summary>
    /// The home page's six "At a glance" cards (docs/MARKETS_SITE_DESIGN.md, "Look and feel"): each
    /// figure, a year of its history for the sparkline, and the change from the line's first point to
    /// its last in words, so what is heard is what the picture shows.
    /// </summary>
    public static class MarketsGlance
    {
        /// <summary>How far back a card's line reaches.</summary>
        public const int YearDays = 365;

        /// <summary>A daily line keeps one point a week, so a year is about 53 points.</summary>
        public const int StepDays = 7;

        public static IReadOnlyList<MarketsGlanceCard> Build(MarketsSnapshot snapshot) => new[]
        {
            PolicyRate(snapshot),
            Daily("us-10-year", "US 10-year yield", "big-picture#yield-curves", snapshot.Get(MacroIds.Us10Y), _ => 0.5, v => MarketsWords.Percent(v)),
            Monthly("us-inflation", "US inflation", "big-picture#bp-inflation", snapshot.Get(MacroIds.UsCpi), Inflation),
            Monthly("us-unemployment", "US unemployment", "big-picture#bp-jobs", snapshot.Get(MacroIds.UsUnemployment), (s, m) => At(s, m)),
            Daily("oil", "Oil (Brent)", "big-picture#dollar-and-oil", snapshot.Get(MacroIds.Brent), v => 0.15 * v, v => MarketsWords.Dollars(v) + " a barrel"),
            Daily("dollar", "The dollar (broad index)", "big-picture#dollar-and-oil", snapshot.Get(MacroIds.DollarBroad), v => 0.04 * v, v => MarketsWords.Level(v)),
        };

        /// <summary>A monthly percentage's sparkline stands for at least one percentage point.</summary>
        private const double MonthlyMinSpan = 1.0;

        /// <summary>
        /// The Fed's target range, its line and change following the top of the range. The change names
        /// the earlier range as a range ("up from the 3.50% to 3.75% range"): said as "up from 3.50% to
        /// 3.75%" it is heard as a rise from one to the other.
        /// </summary>
        private static MarketsGlanceCard PolicyRate(MarketsSnapshot snapshot)
        {
            var upper = snapshot.Get(MacroIds.FedUpper);
            var lower = snapshot.Get(MacroIds.FedLower);
            string Range(MacroPoint top) => lower?.OnOrBefore(top.Date) is { } bottom
                ? $"{MarketsWords.Percent(bottom.Value)} to {MarketsWords.Percent(top.Value)}"
                : MarketsWords.Percent(top.Value);
            string Then(MacroPoint top) => lower?.OnOrBefore(top.Date) is not null ? $"the {Range(top)} range" : Range(top);
            return Daily("us-policy-rate", "US policy rate", "big-picture#central-bank-rates", upper, _ => 0.5, null, Range, Then, step: true);
        }

        private static MarketsGlanceCard Daily(string id, string label, string anchor, MacroSeries? series,
            Func<double, double> minSpan, Func<double, string>? words, Func<MacroPoint, string>? pointWords = null,
            Func<MacroPoint, string>? thenWords = null, bool step = false)
        {
            pointWords ??= p => words!(p.Value);
            thenWords ??= pointWords;
            if (series?.Latest is not { } latest) return Missing(id, label, anchor);

            var start = series.OnOrBefore(latest.Date.AddDays(-YearDays)) ?? series.Points[0];
            var points = new List<MacroPoint>();
            if (step)
            {
                // A set rate: its first day, each day it changed, and the latest, so every step is drawn
                // on its own day rather than slanted across the week a weekly sample would put it in.
                points.Add(start);
                foreach (var p in series.Points)
                    if (p.Date > start.Date && p.Value != points[^1].Value) points.Add(p);
                if (points[^1].Date != latest.Date) points.Add(latest);
            }
            else
            {
                for (var day = latest.Date; day >= start.Date; day = day.AddDays(-StepDays))
                    if (series.OnOrBefore(day) is { } p && (points.Count == 0 || points[^1].Date != p.Date))
                        points.Add(p);
                if (points[^1].Date != start.Date) points.Add(start);
                points.Reverse();
            }

            string figure = pointWords(latest);
            string? change = null;
            string direction = "none";
            if (start.Date != latest.Date)
            {
                direction = pointWords(start) == figure ? "unchanged" : latest.Value > start.Value ? "up" : "down";
                change = $"{direction} from {thenWords(start)} on {MarketsWords.Date(start.Date)}";
            }
            return new MarketsGlanceCard(id, label, anchor, figure, change, direction,
                Iso(latest.Date), $"As of {MarketsWords.Date(latest.Date)}", points.Select(Point).ToList(),
                step ? "step" : "line", minSpan(latest.Value));
        }

        /// <summary>A monthly figure: the last 13 months it can be worked out for, so the line spans a year.</summary>
        private static MarketsGlanceCard Monthly(string id, string label, string anchor, MacroSeries? series,
            Func<MacroSeries, DateOnly, double?> figureOf)
        {
            if (series?.Latest is not { } latest || figureOf(series, latest.Date) is not { } now)
                return Missing(id, label, anchor);

            var points = new List<MacroPoint>();
            for (int back = 12; back >= 0; back--)
            {
                var month = latest.Date.AddMonths(-back);
                if (figureOf(series, month) is { } v) points.Add(new MacroPoint(month, v));
            }

            string figure = MarketsWords.Percent(now, 1);
            string? change = null;
            string direction = "none";
            var start = points[0];
            if (start.Date != latest.Date)
            {
                string then = MarketsWords.Percent(start.Value, 1);
                direction = then == figure ? "unchanged" : now > start.Value ? "up" : "down";
                change = $"{direction} from {then} in {MarketsWords.Month(start.Date)}";
            }
            return new MarketsGlanceCard(id, label, anchor, figure, change, direction,
                latest.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture), $"{MarketsWords.Month(latest.Date)} figure",
                points.Select(Point).ToList(), "line", MonthlyMinSpan);
        }

        private static MarketsGlanceCard Missing(string id, string label, string anchor)
            => new(id, label, anchor, null, null, "none", null, null, Array.Empty<MarketsChartPoint>(), "line", 0);

        /// <summary>Consumer prices' rise over the year to the month, as the inflation table says it.</summary>
        private static double? Inflation(MacroSeries cpi, DateOnly month) => MarketsEconomyTables.YearOnYear(cpi, month);

        /// <summary>The value filed under exactly this month (never a neighbour's).</summary>
        private static double? At(MacroSeries series, DateOnly month)
            => series.OnOrBefore(month) is { } p && p.Date == month ? p.Value : null;

        private static MarketsChartPoint Point(MacroPoint p) => new(Iso(p.Date), p.Value);

        private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
