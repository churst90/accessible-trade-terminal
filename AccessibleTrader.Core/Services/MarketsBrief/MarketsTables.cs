using System.Globalization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// One central bank's row on the big picture page. Every cell has words, never an empty cell:
    /// "Not available" for a missing figure, "Not published" for a bank that lists no decision days.
    /// </summary>
    public sealed record CentralBankRow(string Id, string Bank, string Economy, string RateName, string Rate,
        string? AsOf, string AsOfText, string LastChange, string NextDecision);

    /// <summary>One overnight rate's row: name with its abbreviation, the rate, its day and the month's change.</summary>
    public sealed record OvernightRow(string Id, string Name, string Economy, string Rate, string? AsOf, string AsOfText, string MonthChange);

    /// <summary>One yield curve's row: the two yields, the gap in words and the shape since when.</summary>
    public sealed record YieldCurveRow(string Economy, string TwoYear, string TenYear, string Gap, string Shape, string? AsOf, string AsOfText, string? Sentence);

    /// <summary>
    /// The big picture page's tables (docs/MARKETS_SITE_DESIGN.md, "Accessibility decisions": no empty
    /// cells, an "As of" column where rows update on different days, units in words).
    /// </summary>
    public static class MarketsTables
    {
        public const string NotAvailable = "Not available";

        /// <summary>How far back a month's change is measured for overnight rates, as in the three sentences.</summary>
        public const int MonthDays = 30;

        public static IReadOnlyList<CentralBankRow> CentralBanks(MarketsSnapshot snapshot, DateTime nowUtc,
            IEnumerable<AccessibleTrader.Core.Services.MarketEvents.MarketEvent>? usEvents = null,
            IEnumerable<CentralBankMeetingList>? meetings = null)
        {
            var rows = new List<CentralBankRow>();
            foreach (var bank in MacroCatalog.CentralBanks)
            {
                string next = ComingUp.NextDecision(bank.Id, nowUtc, usEvents, meetings) is { } d
                    ? d.When
                    : bank.Id == "pboc" ? "Not published" : "Not listed yet";
                if (snapshot.Get(bank.SeriesId) is not { } series || series.Latest is not { } latest)
                {
                    rows.Add(new CentralBankRow(bank.Id, RowName(bank.Name), bank.Economy, bank.RateName,
                        NotAvailable, null, NotAvailable, NotAvailable, next));
                    continue;
                }
                string rate = MarketsWords.Percent(latest.Value);
                if (bank.LowerSeriesId is { } lowerId && snapshot.Get(lowerId)?.OnOrBefore(latest.Date) is { } lower)
                    rate = $"{MarketsWords.Percent(lower.Value)} to {MarketsWords.Percent(latest.Value)}";
                string last = series.LastStep() is { } step
                    ? $"{(step.Size < 0 ? "Cut" : "Raised")} {MarketsWords.Points(step.Size)} on {MarketsWords.Date(step.Date)}"
                    : $"No change since at least {MarketsWords.Date(series.Points[0].Date)}";
                rows.Add(new CentralBankRow(bank.Id, RowName(bank.Name), bank.Economy, bank.RateName,
                    rate, Iso(latest.Date), MarketsWords.Date(latest.Date), last, next));
            }
            return rows;
        }

        public static IReadOnlyList<OvernightRow> Overnight(MarketsSnapshot snapshot)
        {
            var rows = new List<OvernightRow>();
            foreach (var info in MacroCatalog.OvernightRates)
            {
                // Rates whose publisher has not allowed showing them are not read, so they have no row.
                if (snapshot.Get(info.Id) is not { } series || series.Latest is not { } latest) continue;
                string change = series.ChangeOver(MonthDays) is { } c
                    ? (Math.Round(c, 2) == 0 ? "About the same as a month ago" : Capitalise(MarketsWords.RateChange(c)) + " from a month ago")
                    : NotAvailable;
                rows.Add(new OvernightRow(info.Id, $"{Capitalise(info.FullName)} ({info.ShortName})", info.Economy,
                    MarketsWords.Percent(latest.Value), Iso(latest.Date), MarketsWords.Date(latest.Date), change));
            }
            return rows;
        }

        public static IReadOnlyList<YieldCurveRow> YieldCurves(MarketsSnapshot snapshot)
        {
            var rows = new List<YieldCurveRow>();
            foreach (var (economy, tenId, twoId) in new[] { ("US", MacroIds.Us10Y, MacroIds.Us2Y), ("euro area", MacroIds.Ea10Y, MacroIds.Ea2Y) })
            {
                if (snapshot.Get(tenId) is not { } ten || snapshot.Get(twoId) is not { } two) continue;
                var spread = MacroSpread.Of(ten, two);
                if (spread.Count == 0) continue;
                var last = spread[^1];
                bool inverted = last.Value < 0;
                string gap = Math.Round(last.Value, 2) == 0
                    ? "Level"
                    : $"10-year {MarketsWords.Points(last.Value)} {(inverted ? "below" : "above")} the 2-year";
                var start = MacroSpread.CurrentRunStart(spread, out bool older)!.Value;
                string shape = $"{(inverted ? "Inverted" : "Normal")} since {(older ? "at least " : "")}{MarketsWords.Date(start)}";
                rows.Add(new YieldCurveRow(Capitalise(economy),
                    MarketsWords.Percent(two.OnOrBefore(last.Date)!.Value.Value),
                    MarketsWords.Percent(ten.OnOrBefore(last.Date)!.Value.Value),
                    gap, shape, Iso(last.Date), MarketsWords.Date(last.Date),
                    BigPictureWording.YieldCurve(economy, ten, two)));
            }
            return rows;
        }

        /// <summary>"Federal Reserve" for a row header: the name without its leading "the".</summary>
        private static string RowName(string name) => Capitalise(name.StartsWith("the ", StringComparison.Ordinal) ? name[4..] : name);

        private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

        private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
