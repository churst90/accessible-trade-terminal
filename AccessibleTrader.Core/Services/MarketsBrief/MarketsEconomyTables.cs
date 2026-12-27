using System.Globalization;
using AccessibleTrader.Core.Services.MarketEvents;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// One figure's row in the big picture's inflation, jobs and growth tables. Every cell names its month
    /// or quarter ("2.7% in the year to November 2026"), so an old figure never passes for a new one.
    /// <see cref="NextLink"/> is the calendar day of the next release when the calendar shows it.
    /// </summary>
    public sealed record ReleaseRow(string Id, string Name, string Latest, string Previous, string NextRelease, string? NextLink);

    /// <summary>One leading indicator's row: the latest value, what it reads as, and when.</summary>
    public sealed record LeadingRow(string Id, string Name, string Latest, string Reading, string? AsOf, string AsOfText);

    /// <summary>
    /// The big picture's sections 5 (inflation, jobs and growth) and 6 (leading indicators), as decided in
    /// docs/MARKETS_SITE_DESIGN.md ("Sections 5 and 6 as built"). US prices and jobs come from the Bureau of
    /// Labor Statistics, the euro area's from Eurostat, US growth from the shipped US events seed (the same
    /// rule as the calendar). A figure that needs a month nobody published says "Not available for" that
    /// month, never a figure from another month.
    /// </summary>
    public static class MarketsEconomyTables
    {
        public const string NotListed = "Not listed yet";
        public const string SeeBea = "See the Bureau of Economic Analysis";

        /// <summary>The Sahm rule's line: a rise this large has marked the start of past US recessions.</summary>
        public const double SahmLine = 0.50;

        /// <summary>
        /// How many of the 12 earlier three-month averages the Sahm rule needs. A month BLS did not publish
        /// (October 2025) leaves out the averages that include it, up to three of the twelve.
        /// </summary>
        public const int SahmMinimumAverages = 9;

        public static readonly IReadOnlyList<string> InflationPublishers = new[] { "Bureau of Labor Statistics", "Eurostat" };
        public static readonly IReadOnlyList<string> JobsPublishers = new[] { "Bureau of Labor Statistics", "Eurostat" };
        /// <summary>Eurostat only: US growth comes from the seed and is credited to BEA when shown.</summary>
        public static readonly IReadOnlyList<string> GrowthPublishers = new[] { "Eurostat" };
        public static readonly IReadOnlyList<string> LeadingPublishers = new[] { "U.S. Treasury", "Bureau of Labor Statistics" };

        public static IReadOnlyList<ReleaseRow> Inflation(MarketsSnapshot snapshot, DateTime nowUtc, IEnumerable<MarketEvent>? usEvents = null)
        {
            var us = UsEvents(usEvents);
            var next = NextRelease(us, "cpi", nowUtc);
            return new[]
            {
                Monthly("us-cpi", "US consumer prices (CPI)", snapshot.Get(MacroIds.UsCpi),
                    YearOnYear, (v, m) => $"{MarketsWords.Percent(v, 1)} in the year to {MarketsWords.Month(m)}", next),
                Monthly("us-cpi-core", "US core consumer prices, less food and energy", snapshot.Get(MacroIds.UsCoreCpi),
                    YearOnYear, (v, m) => $"{MarketsWords.Percent(v, 1)} in the year to {MarketsWords.Month(m)}", next),
                Monthly("ea-hicp", "Euro area consumer prices (HICP)", snapshot.Get(MacroIds.EaHicp),
                    Value, (v, m) => $"{MarketsWords.Percent(v, 1)} in the year to {MarketsWords.Month(m)}", (NotListed, null)),
            };
        }

        public static IReadOnlyList<ReleaseRow> Jobs(MarketsSnapshot snapshot, DateTime nowUtc, IEnumerable<MarketEvent>? usEvents = null)
        {
            var next = NextRelease(UsEvents(usEvents), "nfp", nowUtc);
            return new[]
            {
                Monthly("us-unemployment", "US unemployment rate", snapshot.Get(MacroIds.UsUnemployment),
                    Value, (v, m) => $"{MarketsWords.Percent(v, 1)} in {MarketsWords.Month(m)}", next),
                Monthly("us-payrolls", "US jobs added (nonfarm payrolls)", snapshot.Get(MacroIds.UsPayrolls),
                    MonthChange, (v, m) => $"{Jobs(v)} in {MarketsWords.Month(m)}", next),
                Monthly("ea-unemployment", "Euro area unemployment rate", snapshot.Get(MacroIds.EaUnemployment),
                    Value, (v, m) => $"{MarketsWords.Percent(v, 1)} in {MarketsWords.Month(m)}", (NotListed, null)),
            };
        }

        public static IReadOnlyList<ReleaseRow> Growth(MarketsSnapshot snapshot, DateTime nowUtc, IEnumerable<MarketEvent>? usEvents = null)
            => new[] { UsGdp(nowUtc, usEvents).Row, EuroGdp(snapshot) };

        /// <summary>
        /// The US growth row from the seed: the latest release already out, its figure only if the seed has
        /// one (else see BEA), and the release before it. <c>Shown</c> is the newest quarter with a figure
        /// on the row, for BEA's credit; null when the row shows none.
        /// </summary>
        internal static (ReleaseRow Row, DateOnly? Shown) UsGdp(DateTime nowUtc, IEnumerable<MarketEvent>? usEvents)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            var gdp = UsEvents(usEvents).Where(e => MarketsCalendar.Source(e) == "gdp").ToList();
            var next = NextRelease(gdp, "gdp", nowUtc);
            var past = gdp.Where(e => !Ahead(e, nowUtc)).ToList();
            const string id = "us-gdp", name = "US growth (GDP, at an annual rate)";
            if (past.Count == 0)
                return (new ReleaseRow(id, name, MarketsTables.NotAvailable, MarketsTables.NotAvailable, next.Text, next.Link), null);
            var latest = past[^1];
            var before = past.Count > 1 ? past[^2] : null;
            string? latestText = GdpFigure(latest), beforeText = before is null ? null : GdpFigure(before);
            DateOnly? shown = latestText is not null ? latest.Figures!.Period : beforeText is not null ? before!.Figures!.Period : null;
            return (new ReleaseRow(id, name, latestText ?? SeeBea, beforeText ?? MarketsTables.NotAvailable, next.Text, next.Link), shown);
        }

        /// <summary>"Grew 4.3% at an annual rate in the third quarter of 2026 (second estimate)", or null without a figure or quarter.</summary>
        private static string? GdpFigure(MarketEvent e)
        {
            if (e.Figures is not { Period: { } quarter } figures
                || figures.Figures.FirstOrDefault(f => f.Name == "GDP")?.Actual is not double growth) return null;
            string estimate = figures.EstimateNumber switch { 1 => " (first estimate)", 2 => " (second estimate)", 3 => " (third estimate)", _ => "" };
            return $"{Growth(growth)} at an annual rate in {MarketsWords.Quarter(quarter)}{estimate}";
        }

        internal static ReleaseRow EuroGdp(MarketsSnapshot snapshot)
        {
            const string id = "ea-gdp", name = "Euro area growth (GDP, on the previous quarter)";
            if (snapshot.Get(MacroIds.EaGdp) is not { Latest: { } latest } series)
                return new ReleaseRow(id, name, MarketsTables.NotAvailable, MarketsTables.NotAvailable, NotListed, null);
            var quarterBefore = latest.Date.AddMonths(-3);
            string previous = At(series, quarterBefore) is { } p
                ? $"{Growth(p)} in {MarketsWords.Quarter(quarterBefore)}"
                : $"{MarketsTables.NotAvailable} for {MarketsWords.Quarter(quarterBefore)}";
            return new ReleaseRow(id, name, $"{Growth(latest.Value)} in {MarketsWords.Quarter(latest.Date)}", previous, NotListed, null);
        }

        /// <summary>
        /// The home page's "What changed" items for US inflation and jobs releases dated after
        /// <paramref name="after"/> and on or before the snapshot's day, worded from the fetched BLS
        /// figures. A release only counts once its month is the newest one fetched (the December figure for
        /// a January release), so a fetch made before the release, or a seed date that moved, says nothing
        /// rather than last month's figure as news.
        /// </summary>
        public static IEnumerable<WhatChangedItem> Releases(MarketsSnapshot snapshot, DateOnly after, IEnumerable<MarketEvent>? usEvents = null)
        {
            const string anchor = "big-picture#inflation-jobs-growth";
            foreach (var e in UsEvents(usEvents).Where(e => e.Date > after && e.Date <= snapshot.Day))
            {
                var month = new DateOnly(e.Date.Year, e.Date.Month, 1).AddMonths(-1);
                var before = month.AddMonths(-1);
                switch (MarketsCalendar.Source(e))
                {
                    case "cpi" when snapshot.Get(MacroIds.UsCpi) is { Latest: { } latest } cpi && latest.Date == month
                                    && YearOnYear(cpi, month) is { } now:
                        yield return new WhatChangedItem(WhatChanged.PriorityRelease, e.Date,
                            $"US inflation was {MarketsWords.Percent(now, 1)} in the year to {MonthName(month)}",
                            YearOnYear(cpi, before) is { } then ? $", {Compared(now, then, before)}." : ".",
                            anchor);
                        break;
                    case "nfp" when snapshot.Get(MacroIds.UsUnemployment) is { Latest: { } latest } rate && latest.Date == month:
                        double? jobs = snapshot.Get(MacroIds.UsPayrolls) is { } payrolls ? MonthChange(payrolls, month) : null;
                        double? unemployment = At(rate, month), earlier = At(rate, before);
                        string link = jobs is { } j
                            ? Math.Round(j) == 0 ? $"US payrolls were unchanged in {MonthName(month)}"
                              : $"The US {(j > 0 ? "added" : "lost")} {MarketsWords.Thousands(Math.Abs(j))} jobs in {MonthName(month)}"
                            : $"US unemployment was {MarketsWords.Percent(unemployment!.Value, 1)} in {MonthName(month)}";
                        string rest = jobs is null
                            ? earlier is { } e1 ? $", {Compared(unemployment!.Value, e1, before)}." : "."
                            : earlier is { } e2 ? $", and unemployment was {MarketsWords.Percent(unemployment!.Value, 1)}, {Compared(unemployment.Value, e2, before)}."
                            : $", and unemployment was {MarketsWords.Percent(unemployment!.Value, 1)}.";
                        yield return new WhatChangedItem(WhatChanged.PriorityRelease, e.Date, link, rest, anchor);
                        break;
                }
            }
        }

        /// <summary>"down from 3.0% in October", "up from ...", "the same as in October", at one decimal.</summary>
        private static string Compared(double now, double then, DateOnly thenMonth)
        {
            double a = Math.Round(now, 1, MidpointRounding.AwayFromZero), b = Math.Round(then, 1, MidpointRounding.AwayFromZero);
            return a == b ? $"the same as in {MonthName(thenMonth)}"
                : $"{(a < b ? "down" : "up")} from {MarketsWords.Percent(then, 1)} in {MonthName(thenMonth)}";
        }

        private static string MonthName(DateOnly month) => month.ToString("MMMM", CultureInfo.InvariantCulture);

        /// <summary>The leading indicators: the US 10-year minus 3-month gap and the Sahm rule.</summary>
        public static IReadOnlyList<LeadingRow> Leading(MarketsSnapshot snapshot)
        {
            var rows = new List<LeadingRow>();
            const string curveId = "us-curve-3m", curveName = "US yield curve, 10-year minus 3-month";
            var spread = snapshot.Get(MacroIds.Us10Y) is { } ten && snapshot.Get(MacroIds.Us3M) is { } bill
                ? MacroSpread.Of(ten, bill)
                : Array.Empty<MacroPoint>();
            if (spread.Count > 0)
            {
                var last = spread[^1];
                bool inverted = last.Value < 0;
                string gap = Math.Round(last.Value, 2) == 0
                    ? "The two yields level"
                    : $"10-year {MarketsWords.Points(last.Value)} {(inverted ? "below" : "above")} the 3-month";
                var start = MacroSpread.CurrentRunStart(spread, out bool older)!.Value;
                rows.Add(new LeadingRow(curveId, curveName, gap,
                    $"{(inverted ? "Inverted" : "Normal")}, since {(older ? "at least " : "")}{MarketsWords.Date(start)}",
                    Iso(last.Date), MarketsWords.Date(last.Date)));
            }
            else
            {
                rows.Add(new LeadingRow(curveId, curveName, MarketsTables.NotAvailable, MarketsTables.NotAvailable, null, MarketsTables.NotAvailable));
            }

            const string sahmId = "us-sahm", sahmName = "Sahm rule (US unemployment)";
            if (snapshot.Get(MacroIds.UsUnemployment) is { Latest: { } month } unemployment && Sahm(unemployment) is { } rise)
            {
                double r = Math.Round(rise, 2, MidpointRounding.AwayFromZero);
                string latest = r < 0 ? "minus " + MarketsWords.Points(r) : MarketsWords.Points(r);
                string reading = r >= SahmLine
                    ? "At or above 0.50, the level that has marked the start of past US recessions"
                    : "Below 0.50, the level that has marked the start of past US recessions";
                rows.Add(new LeadingRow(sahmId, sahmName, latest, reading,
                    month.Date.ToString("yyyy-MM", CultureInfo.InvariantCulture), MarketsWords.Month(month.Date)));
            }
            else
            {
                rows.Add(new LeadingRow(sahmId, sahmName, MarketsTables.NotAvailable, MarketsTables.NotAvailable, null, MarketsTables.NotAvailable));
            }
            return rows;
        }

        /// <summary>
        /// The Sahm rule at the newest month: the three-month average of the unemployment rate minus the
        /// lowest such average in the 12 months before. Null when the newest three months are not all
        /// there, or fewer than <see cref="SahmMinimumAverages"/> earlier averages are.
        /// </summary>
        internal static double? Sahm(MacroSeries unemployment)
        {
            if (unemployment.Latest is not { } latest) return null;
            double? Average(DateOnly m)
                => At(unemployment, m) is { } a && At(unemployment, m.AddMonths(-1)) is { } b && At(unemployment, m.AddMonths(-2)) is { } c
                    ? (a + b + c) / 3
                    : null;
            if (Average(latest.Date) is not { } now) return null;
            var earlier = Enumerable.Range(1, 12).Select(k => Average(latest.Date.AddMonths(-k))).OfType<double>().ToList();
            return earlier.Count < SahmMinimumAverages ? null : now - earlier.Min();
        }

        /// <summary>The index's change over 12 months in percent, or null when either month is missing.</summary>
        internal static double? YearOnYear(MacroSeries series, DateOnly month)
            => At(series, month) is { } now && At(series, month.AddMonths(-12)) is { } then && then != 0
                ? (now / then - 1) * 100
                : null;

        /// <summary>The month's change in the level, or null when either month is missing.</summary>
        internal static double? MonthChange(MacroSeries series, DateOnly month)
            => At(series, month) is { } now && At(series, month.AddMonths(-1)) is { } then ? now - then : null;

        private static double? Value(MacroSeries series, DateOnly month) => At(series, month);

        /// <summary>The value filed under exactly this month or quarter (never a neighbour's).</summary>
        private static double? At(MacroSeries series, DateOnly firstDay)
            => series.OnOrBefore(firstDay) is { } p && p.Date == firstDay ? p.Value : null;

        /// <summary>A monthly figure's row: the newest month read, and the month before it.</summary>
        private static ReleaseRow Monthly(string id, string name, MacroSeries? series,
            Func<MacroSeries, DateOnly, double?> figure, Func<double, DateOnly, string> words, (string Text, string? Link) next)
        {
            if (series?.Latest is not { } latest)
                return new ReleaseRow(id, name, MarketsTables.NotAvailable, MarketsTables.NotAvailable, next.Text, next.Link);
            string Cell(DateOnly month) => figure(series, month) is { } v
                ? words(v, month)
                : $"{MarketsTables.NotAvailable} for {MarketsWords.Month(month)}";
            return new ReleaseRow(id, name, Cell(latest.Date), Cell(latest.Date.AddMonths(-1)), next.Text, next.Link);
        }

        /// <summary>"Up 64 thousand", "Down 6 thousand", "Unchanged".</summary>
        private static string Jobs(double change)
            => Math.Round(change) == 0 ? "Unchanged" : $"{(change > 0 ? "Up" : "Down")} {MarketsWords.Thousands(Math.Abs(change))}";

        /// <summary>"Grew 0.3%", "Shrank 0.1%", "Flat, 0.0%".</summary>
        private static string Growth(double pct)
        {
            double g = Math.Round(pct, 1, MidpointRounding.AwayFromZero);
            return g == 0 ? "Flat, 0.0%" : $"{(g < 0 ? "Shrank" : "Grew")} {MarketsWords.Percent(Math.Abs(g), 1)}";
        }

        /// <summary>
        /// The next release of a US figure from the seed: its day, linked to the calendar when the calendar
        /// shows it (this week and the three after), or "Not listed yet" past the seed's end.
        /// </summary>
        private static (string Text, string? Link) NextRelease(IEnumerable<MarketEvent> us, string source, DateTime nowUtc)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            var next = us.Where(e => MarketsCalendar.Source(e) == source && Ahead(e, nowUtc)).OrderBy(e => e.MomentUtc).FirstOrDefault();
            if (next is null) return (NotListed, null);
            var end = MarketsCalendar.Monday(DateOnly.FromDateTime(nowUtc)).AddDays(7 * MarketsCalendar.Weeks);
            return (MarketsWords.Day(next.Date) + " " + next.Date.Year.ToString(CultureInfo.InvariantCulture),
                next.Date < end ? "calendar#day-" + Iso(next.Date) : null);
        }

        /// <summary>Still to come: its moment is later when the time is known, else its day is today or later.</summary>
        private static bool Ahead(MarketEvent e, DateTime nowUtc)
            => e.Precision == MarketEventPrecision.Exact ? e.MomentUtc > nowUtc : e.Date >= DateOnly.FromDateTime(nowUtc);

        /// <summary>The seed's high-importance US releases the calendar shows, oldest first.</summary>
        internal static IReadOnlyList<MarketEvent> UsEvents(IEnumerable<MarketEvent>? usEvents)
            => (usEvents ?? MarketEventSeed.Load().Events)
                .Where(e => ComingUp.UsName(e) is not null)   // every kind named, whatever its importance: GDP and PPI are Medium in the seed
                .OrderBy(e => e.MomentUtc)
                .ToList();

        private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
