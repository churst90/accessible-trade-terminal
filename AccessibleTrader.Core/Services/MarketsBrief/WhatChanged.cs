namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// One thing that changed, as the home page lists it. <see cref="LinkText"/> is the phrase that
    /// becomes the link (never the whole sentence, never "read more") and <see cref="Rest"/> follows it;
    /// <see cref="Anchor"/> is the page and section it opens.
    /// </summary>
    public sealed record WhatChangedItem(int Priority, DateOnly Date, string LinkText, string Rest, string Anchor)
    {
        public string Sentence => LinkText + Rest;
    }

    /// <summary>
    /// The home page's "What changed": up to three items dated after a given day, by fixed rules in a
    /// fixed priority order (docs/MARKETS_SITE_DESIGN.md): a central bank's rate, a US release (worded
    /// by the calendar and passed in), a yield curve turning, an overnight rate moving 0.10 percentage
    /// points or more, the Chicago Fed's index crossing zero, oil moving 5% or more, the broad dollar
    /// index moving 1% or more.
    /// </summary>
    public static class WhatChanged
    {
        public const int MaxItems = 3;
        public const double OvernightMoveAtLeast = 0.10;
        public const double OilMovePercentAtLeast = 5.0;
        public const double DollarMovePercentAtLeast = 1.0;

        public const int PriorityCentralBank = 1;
        public const int PriorityRelease = 2;
        public const int PriorityYieldCurve = 3;
        public const int PriorityOvernight = 4;
        public const int PriorityConditions = 5;
        public const int PriorityOil = 6;
        public const int PriorityDollar = 7;

        /// <summary>
        /// Everything dated after <paramref name="after"/> (exclusive), highest priority first and newest
        /// first within a priority, at most <see cref="MaxItems"/>.
        /// </summary>
        public static IReadOnlyList<WhatChangedItem> Since(
            MarketsSnapshot snapshot, DateOnly after, IEnumerable<WhatChangedItem>? releases = null)
        {
            var items = new List<WhatChangedItem>();
            items.AddRange(CentralBanks(snapshot, after));
            if (releases is not null) items.AddRange(releases.Where(r => r.Date > after));
            items.AddRange(YieldCurves(snapshot, after));
            items.AddRange(Overnight(snapshot, after));
            items.AddRange(Conditions(snapshot, after));
            items.AddRange(PriceMoves(snapshot, after));
            return items
                .OrderBy(i => i.Priority)
                .ThenByDescending(i => i.Date)
                .Take(MaxItems)
                .ToList();
        }

        /// <summary>"No big changes since 26 December." The real date, never "yesterday", which an old snapshot would make false.</summary>
        public static string NothingSince(DateOnly after) => $"No big changes since {MarketsWords.ShortDate(after)}.";

        private static IEnumerable<WhatChangedItem> CentralBanks(MarketsSnapshot snapshot, DateOnly after)
        {
            foreach (var bank in MacroCatalog.CentralBanks)
            {
                if (snapshot.Get(bank.SeriesId)?.LastStep() is not { } step || step.Date <= after) continue;
                string verb = step.Size < 0 ? "cut" : "raised";
                string to = MarketsWords.Percent(step.To);
                if (bank.LowerSeriesId is { } lowerId && snapshot.Get(lowerId)?.OnOrBefore(step.Date) is { } lower)
                    to = $"a range of {MarketsWords.Percent(lower.Value)} to {MarketsWords.Percent(step.To)}";
                yield return new WhatChangedItem(PriorityCentralBank, step.Date,
                    $"{Capitalise(bank.Name)} {verb} its {bank.RateName}",
                    $" by {MarketsWords.Points(step.Size)}, to {to}, on {MarketsWords.ShortDate(step.Date)}.",
                    "big-picture#central-bank-rates");
            }
        }

        private static IEnumerable<WhatChangedItem> YieldCurves(MarketsSnapshot snapshot, DateOnly after)
        {
            foreach (var (economy, tenId, twoId) in new[] { ("US", MacroIds.Us10Y, MacroIds.Us2Y), ("euro area", MacroIds.Ea10Y, MacroIds.Ea2Y) })
            {
                if (snapshot.Get(tenId) is not { } ten || snapshot.Get(twoId) is not { } two) continue;
                var spread = MacroSpread.Of(ten, two);
                if (MacroSpread.CurrentRunStart(spread, out bool olderThanHistory) is not { } start
                    || olderThanHistory || start <= after) continue;
                bool inverted = spread[^1].Value < 0;
                yield return new WhatChangedItem(PriorityYieldCurve, start,
                    inverted ? $"The {economy} yield curve turned inverted" : $"The {economy} yield curve turned back to normal",
                    inverted
                        ? $" on {MarketsWords.ShortDate(start)}: short-term rates are now above long-term ones."
                        : $" on {MarketsWords.ShortDate(start)}: long-term rates are above short-term ones again.",
                    "big-picture#yield-curves");
            }
        }

        private static IEnumerable<WhatChangedItem> Overnight(MarketsSnapshot snapshot, DateOnly after)
        {
            foreach (var info in MacroCatalog.OvernightRates)
            {
                if (snapshot.Get(info.Id) is not { } series
                    || series.Latest is not { } latest || latest.Date <= after
                    || series.BeforeLatest is not { } before) continue;
                double move = latest.Value - before.Value;
                if (Math.Round(Math.Abs(move), 2) < OvernightMoveAtLeast) continue;
                yield return new WhatChangedItem(PriorityOvernight, latest.Date,
                    Capitalise(info.FirstMention),
                    $" {(move < 0 ? "fell" : "rose")} {MarketsWords.Points(move)} to {MarketsWords.Percent(latest.Value)} on {MarketsWords.ShortDate(latest.Date)}.",
                    "big-picture#overnight-lending");
            }
        }

        private static IEnumerable<WhatChangedItem> Conditions(MarketsSnapshot snapshot, DateOnly after)
        {
            if (snapshot.Get(MacroIds.Nfci) is not { } nfci
                || nfci.Latest is not { } latest || latest.Date <= after
                || nfci.BeforeLatest is not { } before
                || latest.Value < 0 == before.Value < 0) yield break;
            yield return new WhatChangedItem(PriorityConditions, latest.Date,
                "US borrowing conditions",
                $" became {(latest.Value < 0 ? "easier" : "harder")} than average in the week ending {MarketsWords.ShortDate(latest.Date)}, "
                    + $"by the Chicago Fed's measure ({MarketsWords.Level(latest.Value)}).",
                "big-picture#leading-indicators");
        }

        private static IEnumerable<WhatChangedItem> PriceMoves(MarketsSnapshot snapshot, DateOnly after)
        {
            foreach (var (id, name, threshold, priority, perBarrel) in new[]
            {
                (MacroIds.Wti, "WTI crude oil", OilMovePercentAtLeast, PriorityOil, true),
                (MacroIds.Brent, "Brent crude oil", OilMovePercentAtLeast, PriorityOil, true),
                (MacroIds.DollarBroad, "The Federal Reserve's broad dollar index", DollarMovePercentAtLeast, PriorityDollar, false),
            })
            {
                if (snapshot.Get(id) is not { } series
                    || series.Latest is not { } latest || latest.Date <= after
                    || series.BeforeLatest is not { } before || before.Value == 0) continue;
                double pct = (latest.Value - before.Value) / before.Value * 100;
                if (Math.Round(Math.Abs(pct), 1) < threshold) continue;
                string level = perBarrel
                    ? $" to {MarketsWords.Dollars(latest.Value)} a barrel"
                    : $" to {MarketsWords.Level(latest.Value)}";
                yield return new WhatChangedItem(priority, latest.Date, name,
                    $" {(pct < 0 ? "fell" : "rose")} {Math.Abs(pct).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}%{level} on {MarketsWords.ShortDate(latest.Date)}.",
                    "big-picture#dollar-and-oil");
            }
        }

        private static string Capitalise(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    }
}
