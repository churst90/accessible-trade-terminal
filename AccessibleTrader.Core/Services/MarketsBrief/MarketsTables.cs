using System.Globalization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// One central bank's row on the big picture page. Every cell has words, never an empty cell:
    /// "Not available" for a missing figure, "Not announced in advance" for a bank that lists no decision days.
    /// Cells never repeat their column header (a screen reader says the header first).
    /// </summary>
    public sealed record CentralBankRow(string Id, string Bank, string Economy, string RateName, string Rate,
        string? AsOf, string AsOfText, string LastChange, string NextDecision);

    /// <summary>One overnight rate's row: name with its abbreviation, the rate, its day and the month's change.</summary>
    public sealed record OvernightRow(string Id, string Name, string Economy, string Rate, string? AsOf, string AsOfText, string MonthChange);

    /// <summary>One price or index row (the dollar, oil): the level and its move over a day and over a month.</summary>
    public sealed record PriceRow(string Id, string Name, string Latest, string DayChange, string MonthChange, string? AsOf, string AsOfText);

    /// <summary>One yield curve's row: the two yields, the gap in words and the shape since when.</summary>
    public sealed record YieldCurveRow(string Economy, string TwoYear, string TenYear, string Gap, string Shape, string? AsOf, string AsOfText, string? Sentence);

    /// <summary>
    /// The big picture page's tables (docs/MARKETS_SITE_DESIGN.md, "Accessibility decisions": no empty
    /// cells, an "As of" column where rows update on different days, units in words).
    /// </summary>
    public static class MarketsTables
    {
        public const string NotAvailable = "Not available";
        public const string NotAnnounced = "Not announced in advance";

        /// <summary>Who each table's figures come from, as <see cref="MacroSource.Publisher"/> names, in credit order.</summary>
        public static readonly IReadOnlyList<string> CentralBankPublishers =
            new[] { "New York Fed", "ECB", "Bank of England", "Bank of Canada", "Reserve Bank of Australia", "BIS" };
        public static readonly IReadOnlyList<string> OvernightPublishers = new[] { "New York Fed", "ECB", "Bank of England", "Bank of Canada" };
        public static readonly IReadOnlyList<string> YieldCurvePublishers = new[] { "U.S. Treasury", "ECB" };
        public static readonly IReadOnlyList<string> DollarAndOilPublishers = new[] { "Federal Reserve Board", "EIA" };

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
                    : bank.Id == "pboc" ? NotAnnounced : "Not listed yet";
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
                    ? (Math.Round(c, 2) == 0 ? "About the same" : Capitalise(MarketsWords.RateChange(c)))
                    : NotAvailable;
                rows.Add(new OvernightRow(info.Id, $"{Capitalise(info.FullName)} ({info.ShortName})", info.Economy,
                    MarketsWords.Percent(latest.Value), Iso(latest.Date), MarketsWords.Date(latest.Date), change));
            }
            return rows;
        }

        public static IReadOnlyList<YieldCurveRow> YieldCurves(MarketsSnapshot snapshot)
        {
            var rows = new List<YieldCurveRow>();
            foreach (var (economy, rowName, tenId, twoId) in new[]
            {
                ("US", "United States", MacroIds.Us10Y, MacroIds.Us2Y),
                ("euro area", "Euro area", MacroIds.Ea10Y, MacroIds.Ea2Y),
            })
            {
                if (snapshot.Get(tenId) is not { } ten || snapshot.Get(twoId) is not { } two) continue;
                var spread = MacroSpread.Of(ten, two);
                if (spread.Count == 0) continue;
                var last = spread[^1];
                bool inverted = last.Value < 0;
                string gap = Math.Round(last.Value, 2) == 0
                    ? "Level"
                    : $"{MarketsWords.Points(last.Value)} {(inverted ? "below" : "above")}";
                var start = MacroSpread.CurrentRunStart(spread, out bool older)!.Value;
                string shape = $"{(inverted ? "Inverted" : "Normal")}, since {(older ? "at least " : "")}{MarketsWords.Date(start)}";
                rows.Add(new YieldCurveRow(rowName,
                    MarketsWords.Percent(two.OnOrBefore(last.Date)!.Value.Value),
                    MarketsWords.Percent(ten.OnOrBefore(last.Date)!.Value.Value),
                    gap, shape, Iso(last.Date), MarketsWords.Date(last.Date),
                    BigPictureWording.YieldCurve(economy, ten, two)));
            }
            return rows;
        }

        /// <summary>The dollar and oil: the Fed's broad dollar index, and WTI and Brent once the EIA key is set.</summary>
        public static IReadOnlyList<PriceRow> DollarAndOil(MarketsSnapshot snapshot)
        {
            var rows = new List<PriceRow>();
            foreach (var (id, name, perBarrel) in new[]
            {
                (MacroIds.DollarBroad, "Broad dollar index (Federal Reserve)", false),
                (MacroIds.Wti, "WTI crude oil", true),
                (MacroIds.Brent, "Brent crude oil", true),
            })
            {
                if (snapshot.Get(id) is not { } series || series.Latest is not { } latest) continue;
                string level = perBarrel ? MarketsWords.Dollars(latest.Value) + " a barrel" : MarketsWords.Level(latest.Value);
                string day = series.BeforeLatest is { } before && before.Value != 0
                    ? Capitalise(MarketsWords.PercentMove(before.Value, latest.Value))
                    : NotAvailable;
                string month = series.OnOrBefore(latest.Date.AddDays(-MonthDays)) is { } then && then.Value != 0
                    ? Capitalise(MarketsWords.PercentMove(then.Value, latest.Value))
                    : NotAvailable;
                rows.Add(new PriceRow(id, name, level, day, month, Iso(latest.Date), MarketsWords.Date(latest.Date)));
            }
            return rows;
        }

        /// <summary>"Federal Reserve" for a row header: the name without its leading "the".</summary>
        private static string RowName(string name) => Capitalise(name.StartsWith("the ", StringComparison.Ordinal) ? name[4..] : name);

        private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

        private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
