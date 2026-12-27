using System.Globalization;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>One "What changed" item as the site prints it: the link text, the rest, where it links.</summary>
    public sealed record MarketsChangedItem(string Date, string LinkText, string Rest, string Anchor);

    /// <summary>One "Coming up" item: the ISO day (for a time element) and the sentence.</summary>
    public sealed record MarketsComingUpItem(string Date, string Sentence);

    /// <summary>
    /// One publisher on the credits page: its credit line, the date of its newest figure, and from
    /// <see cref="MarketsSources.Publishers"/> its anchor id, full name, what we take and its terms page.
    /// </summary>
    public sealed record MarketsCreditItem(string Id, string Publisher, string Credit, string? Newest, string? NewestText,
        string FullName, string What, string? TermsUrl);

    /// <summary>
    /// The credit lines printed under each big-picture table, in a fixed order: only publishers whose
    /// figures are shown (today's or kept from an earlier day), so a table never credits figures it is
    /// not showing, nor shows figures uncredited.
    /// </summary>
    public sealed record MarketsSectionCredits(
        IReadOnlyList<string> CentralBankRates,
        IReadOnlyList<string> OvernightLending,
        IReadOnlyList<string> YieldCurves,
        IReadOnlyList<string> DollarAndOil);

    /// <summary>
    /// Everything the site's markets pages print, worked out once per request from the saved fetch:
    /// the site only places these words, so every sentence is tested here. Served as JSON at
    /// <c>/chart/api/markets</c>.
    /// </summary>
    public sealed record MarketsBriefModel(
        string Day,
        string? AsOf,
        string? AsOfText,
        bool Stale,
        string? StaleNotice,
        IReadOnlyList<string> BigPicture,
        IReadOnlyList<MarketsChangedItem> WhatChanged,
        string? NothingChanged,
        IReadOnlyList<MarketsComingUpItem> ComingUp,
        IReadOnlyList<MarketsCreditItem> Credits,
        IReadOnlyList<CentralBankRow> CentralBankRates,
        IReadOnlyList<OvernightRow> OvernightLending,
        IReadOnlyList<YieldCurveRow> YieldCurves,
        IReadOnlyList<PriceRow> DollarAndOil,
        MarketsSectionCredits SectionCredits,
        IReadOnlyList<MarketsCalendarWeek> Calendar)
    {
        /// <summary>
        /// The model for <paramref name="nowUtc"/>. "What changed" covers the newest day of figures:
        /// changes dated after the day before the newest figure, so a Friday decision is still there on
        /// Monday morning (no figures are published at the weekend) and gone once a newer day arrives.
        /// </summary>
        public static MarketsBriefModel Build(MarketsFetchResult fetch, DateTime nowUtc, int comingUpCount = MarketsBrief.ComingUp.HomeCount)
        {
            var snapshot = fetch.Snapshot;
            var today = DateOnly.FromDateTime(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));
            bool stale = MarketsSnapshotFile.IsStale(snapshot, today);
            var asOf = snapshot.AsOf;

            IReadOnlyList<MarketsChangedItem> changed = Array.Empty<MarketsChangedItem>();
            string? nothing = null;
            if (asOf is { } newest)
            {
                var after = newest.AddDays(-1);
                changed = MarketsBrief.WhatChanged.Since(snapshot, after)
                    .Select(i => new MarketsChangedItem(Iso(i.Date), i.LinkText, i.Rest, i.Anchor))
                    .ToList();
                if (changed.Count == 0) nothing = MarketsBrief.WhatChanged.NothingSince(after);
            }

            var credits = fetch.Sources
                .GroupBy(s => s.Publisher)
                .Select((g, n) =>
                {
                    var newestOfPublisher = g.Select(s => s.Newest).Where(d => d is not null).Max();
                    var about = MarketsSources.Publishers.FirstOrDefault(p => p.Publisher == g.Key);
                    // A publisher missing from the catalogue (a test forbids it) still gets a unique id.
                    return new MarketsCreditItem(about?.Id ?? $"source-unlisted-{n + 1}",
                        g.Key, g.First().Credit,
                        newestOfPublisher is { } d ? Iso(d) : null,
                        newestOfPublisher is { } t ? MarketsWords.Date(t) : null,
                        about?.FullName ?? g.Key, about?.What ?? "", about?.TermsUrl);
                })
                // The catalogue's order, not the order the publishers answered: the page's list stays put.
                .OrderBy(c => MarketsSources.Publishers.Select(p => p.Publisher).ToList().IndexOf(c.Publisher) is var i and >= 0 ? i : int.MaxValue)
                .ToList();

            var rates = MarketsTables.CentralBanks(snapshot, nowUtc);
            return new MarketsBriefModel(
                Iso(snapshot.Day),
                asOf is { } a ? Iso(a) : null,
                asOf is { } at ? MarketsWords.Date(at) : null,
                stale,
                stale ? MarketsWords.LastUpdated(snapshot.Day) : null,
                BigPictureWording.ThreeSentences(snapshot),
                changed,
                nothing,
                MarketsBrief.ComingUp.Next(nowUtc, comingUpCount).Select(i => new MarketsComingUpItem(Iso(i.Date), i.Sentence)).ToList(),
                credits,
                rates,
                MarketsTables.Overnight(snapshot),
                MarketsTables.YieldCurves(snapshot),
                MarketsTables.DollarAndOil(snapshot),
                new MarketsSectionCredits(
                    CreditsOf(fetch, MarketsTables.CentralBankPublishers),
                    CreditsOf(fetch, MarketsTables.OvernightPublishers),
                    CreditsOf(fetch, MarketsTables.YieldCurvePublishers),
                    CreditsOf(fetch, MarketsTables.DollarAndOilPublishers)),
                MarketsCalendar.Build(nowUtc, rates));
        }

        /// <summary>
        /// Every listed publisher whose figures are shown: today's answer, or an earlier one kept because
        /// today's request failed (its status still carries a newest date).
        /// </summary>
        private static IReadOnlyList<string> CreditsOf(MarketsFetchResult fetch, IReadOnlyList<string> publishers)
        {
            var answered = fetch.Sources.Where(s => s.Newest is not null).OrderByDescending(s => s.Ok).ToLookup(s => s.Publisher);
            return publishers.Where(p => answered.Contains(p)).Select(p => answered[p].First().Credit).ToList();
        }

        private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// When the server asks the publishers again: once a day at <see cref="DailyAtUtc"/>, after the
    /// US Treasury's afternoon yields and the New York Fed's morning rates are out, and at start when
    /// the saved fetch is older than the last such time.
    /// </summary>
    public static class MarketsRefreshSchedule
    {
        public static readonly TimeOnly DailyAtUtc = new(22, 30);

        /// <summary>The newest refresh time at or before <paramref name="nowUtc"/>.</summary>
        public static DateTime LastSlot(DateTime nowUtc)
        {
            var today = DateOnly.FromDateTime(nowUtc).ToDateTime(DailyAtUtc, DateTimeKind.Utc);
            return nowUtc >= today ? today : today.AddDays(-1);
        }

        public static bool Due(DateTime? lastFetchUtc, DateTime nowUtc) => lastFetchUtc is not { } last || last < LastSlot(nowUtc);

        /// <summary>How long to sleep before the next slot.</summary>
        public static TimeSpan UntilNext(DateTime nowUtc) => LastSlot(nowUtc).AddDays(1) - nowUtc;
    }
}
