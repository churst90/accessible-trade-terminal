using System.Globalization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// The big picture in words: fixed rules in a fixed order, never an opinion and never a forecast,
    /// so a reader who comes back every day meets the same phrasing with new figures. Every sentence is
    /// left out when its figures are missing or too old, rather than said about stale data.
    /// </summary>
    public static class BigPictureWording
    {
        /// <summary>A policy rate change older than this counts as "not changed in the past year".</summary>
        public const int CentralBankLookbackDays = 365;

        /// <summary>The overnight sentence compares with the rate this many days earlier.</summary>
        public const int OvernightCompareDays = 30;

        /// <summary>A month's move in overnight lending smaller than this is "about the same".</summary>
        public const double OvernightSameWithin = 0.05;

        /// <summary>A daily figure older than this is not talked about as current.</summary>
        public const int DailyFreshDays = 7;

        /// <summary>A weekly figure (the Chicago Fed's index) older than this is not talked about as current.</summary>
        public const int WeeklyFreshDays = 21;

        /// <summary>
        /// The three sentences, in order, each one present only when its figures are. The third is the
        /// Chicago Fed's financial conditions when the snapshot holds them, otherwise the US yield
        /// curve's shape: the Chicago Fed allows non-commercial use only, so its index is read only once
        /// it gives permission (sources check, 2026-12-27).
        /// </summary>
        public static IReadOnlyList<string> ThreeSentences(MarketsSnapshot snapshot)
            => new[] { CentralBanks(snapshot), OvernightLending(snapshot), FinancialConditions(snapshot) ?? UsCurveShape(snapshot) }
                .Where(s => s is not null)
                .Select(s => s!)
                .ToList();

        /// <summary>
        /// "Of the eight large central banks, five last cut rates, one last raised rates, and two have
        /// not changed rates in the past year." Only banks with figures count; with none, null.
        /// </summary>
        public static string? CentralBanks(MarketsSnapshot snapshot)
        {
            int cut = 0, raised = 0, held = 0;
            DateOnly since = snapshot.Day.AddDays(-CentralBankLookbackDays);
            foreach (var bank in MacroCatalog.CentralBanks)
            {
                if (snapshot.Get(bank.SeriesId) is not { } series) continue;
                if (series.LastStep() is { } step && step.Date > since)
                {
                    if (step.Size < 0) cut++; else raised++;
                }
                else
                {
                    held++;
                }
            }
            int total = cut + raised + held;
            if (total == 0) return null;

            if (held == total)
                return $"None of the {Count(total)} large central banks has changed its rate in the past year.";

            var parts = new List<string>();
            if (cut > 0) parts.Add($"{Count(cut)} last cut rates");
            if (raised > 0) parts.Add($"{Count(raised)} last raised rates");
            if (held > 0) parts.Add(held == 1
                ? "one has not changed its rate in the past year"
                : $"{Count(held)} have not changed rates in the past year");
            return $"Of the {Count(total)} large central banks, {JoinAnd(parts)}.";
        }

        /// <summary>
        /// "Banks in the US now lend to each other overnight at a lower rate than a month ago: 3.64%, down
        /// 0.25 percentage points." From the effective federal funds rate, the rate banks charge each
        /// other overnight without collateral.
        /// </summary>
        public static string? OvernightLending(MarketsSnapshot snapshot)
        {
            if (snapshot.Get(MacroIds.Effr) is not { } effr) return null;
            if (effr.Latest is not { } latest || !Fresh(latest.Date, snapshot.Day, DailyFreshDays)) return null;
            if (effr.ChangeOver(OvernightCompareDays) is not { } change) return null;

            string rate = MarketsWords.Percent(latest.Value);
            if (Math.Abs(change) < OvernightSameWithin)
                return $"Banks in the US lend to each other overnight at about the same rate as a month ago: {rate}.";
            return change < 0
                ? $"Banks in the US now lend to each other overnight at a lower rate than a month ago: {rate}, {MarketsWords.RateChange(change)}."
                : $"Banks in the US now lend to each other overnight at a higher rate than a month ago: {rate}, {MarketsWords.RateChange(change)}.";
        }

        /// <summary>
        /// "Borrowing in the US is easier than average, by the Chicago Fed's measure of financial
        /// conditions (minus 0.52 in the week ending 19 December)." Below zero is looser than average.
        /// </summary>
        public static string? FinancialConditions(MarketsSnapshot snapshot)
        {
            if (snapshot.Get(MacroIds.Nfci) is not { } nfci) return null;
            if (nfci.Latest is not { } latest || !Fresh(latest.Date, snapshot.Day, WeeklyFreshDays)) return null;

            string how = latest.Value < 0 ? "easier" : "harder";
            return $"Borrowing in the US is {how} than average, by the Chicago Fed's measure of financial "
                + $"conditions ({MarketsWords.Level(latest.Value)} in the week ending {MarketsWords.ShortDate(latest.Date)}).";
        }

        /// <summary>
        /// "In the US, long-term interest rates are above short-term ones, the normal shape." Or below
        /// them, "an inverted yield curve". From Treasury yields at most a week old.
        /// </summary>
        public static string? UsCurveShape(MarketsSnapshot snapshot)
        {
            if (snapshot.Get(MacroIds.Us10Y) is not { } ten || snapshot.Get(MacroIds.Us2Y) is not { } two) return null;
            var spread = MacroSpread.Of(ten, two);
            if (spread.Count == 0 || !Fresh(spread[^1].Date, snapshot.Day, DailyFreshDays)) return null;
            return spread[^1].Value < 0
                ? "In the US, long-term interest rates are below short-term ones, an inverted yield curve."
                : "In the US, long-term interest rates are above short-term ones, the normal shape.";
        }

        /// <summary>
        /// "The US yield curve is normal, with long-term rates above short-term ones: the 10-year yield,
        /// 4.21%, is 0.26 percentage points above the 2-year, 3.95%. It has been normal since 6 September
        /// 2024." Null when the two yields share no day.
        /// </summary>
        public static string? YieldCurve(string economy, MacroSeries tenYear, MacroSeries twoYear)
        {
            var spread = MacroSpread.Of(tenYear, twoYear);
            if (spread.Count == 0) return null;
            var last = spread[^1];
            double ten = tenYear.OnOrBefore(last.Date)!.Value.Value;
            double two = twoYear.OnOrBefore(last.Date)!.Value.Value;
            bool inverted = last.Value < 0;

            string shape = inverted
                ? $"The {economy} yield curve is inverted, which means short-term rates are above long-term ones"
                : $"The {economy} yield curve is normal, with long-term rates above short-term ones";
            string gap = Math.Round(last.Value, 2) == 0
                ? $"the 10-year yield, {MarketsWords.Percent(ten)}, is level with the 2-year, {MarketsWords.Percent(two)}"
                : $"the 10-year yield, {MarketsWords.Percent(ten)}, is {MarketsWords.Points(last.Value)} "
                    + $"{(inverted ? "below" : "above")} the 2-year, {MarketsWords.Percent(two)}";

            var start = MacroSpread.CurrentRunStart(spread, out bool olderThanHistory)!.Value;
            string since = $"It has been {(inverted ? "inverted" : "normal")} since "
                + $"{(olderThanHistory ? "at least " : "")}{MarketsWords.Date(start)}.";
            return $"{shape}: {gap}. {since}";
        }

        internal static bool Fresh(DateOnly figure, DateOnly today, int days) => today.DayNumber - figure.DayNumber <= days;

        internal static string Count(int n) => n switch
        {
            0 => "none",
            1 => "one",
            2 => "two",
            3 => "three",
            4 => "four",
            5 => "five",
            6 => "six",
            7 => "seven",
            8 => "eight",
            _ => n.ToString(CultureInfo.InvariantCulture),
        };

        internal static string JoinAnd(IReadOnlyList<string> parts) => parts.Count switch
        {
            0 => "",
            1 => parts[0],
            2 => $"{parts[0]} and {parts[1]}",
            _ => string.Join(", ", parts.Take(parts.Count - 1)) + ", and " + parts[^1],
        };
    }
}
