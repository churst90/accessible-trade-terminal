using System.Globalization;
using AccessibleTrader.Core.Services.MarketEvents;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>A day US stock markets are closed all day: the ISO day, the day in words, the holiday's name.</summary>
    public sealed record MarketsClosedDay(string Date, string Day, string Holiday);

    /// <summary>
    /// What one market page prints that changes (docs/MARKETS_SITE_DESIGN.md, "How the five pages are
    /// built"): its "Today, in words" sentences, its "Coming up" items, its hours, the next days it is
    /// closed, and the credits for the figures in those sentences. The words that never change are in
    /// the page itself.
    /// </summary>
    public sealed record MarketsMarketPage(
        string Id,
        IReadOnlyList<string> Today,
        IReadOnlyList<MarketsComingUpItem> ComingUp,
        string? Hours,
        IReadOnlyList<MarketsClosedDay> Closed,
        IReadOnlyList<string> Credits);

    /// <summary>
    /// The five market pages: stocks, crypto, forex, bonds and indices. Every sentence with a figure
    /// names its day, because the figures are fetched once a day after the US close; the clock
    /// sentences (open now, next open) are worked out when the page is asked for. No prices or index
    /// levels: those are licensed.
    ///
    /// <para>
    /// Closed days are the full-day US stock market holidays from the app's own rules
    /// (<see cref="MarketEventRules.Holidays"/>). Early closes are not listed: no rule for them has been
    /// checked against the exchange's published list, so the page sends people to the exchange for those.
    /// </para>
    /// </summary>
    public static class MarketsMarketPages
    {
        public static readonly IReadOnlyList<string> Ids = new[] { "stocks", "crypto", "forex", "bonds", "indices" };

        public const int ClosedDays = 6;
        public const int ComingUpCount = 2;

        private static readonly TimeOnly StocksOpen = new(9, 30), StocksClose = new(16, 0), ForexTurn = new(17, 0);

        public static IReadOnlyList<MarketsMarketPage> Build(
            MarketsFetchResult fetch,
            DateTime nowUtc,
            Func<IReadOnlyList<string>, IReadOnlyList<string>> creditsFor,
            IEnumerable<MarketEvent>? usEvents = null,
            IEnumerable<CentralBankMeetingList>? meetings = null)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            var snapshot = fetch.Snapshot;
            var events = usEvents?.ToList();

            // US releases and the Fed move every market; the other central banks are on the forex and bond pages.
            IReadOnlyList<MarketsComingUpItem> usOnly = ComingUp.Next(nowUtc, ComingUpCount, events, Array.Empty<CentralBankMeetingList>())
                .Select(Item).ToList();
            IReadOnlyList<MarketsComingUpItem> withBanks = ComingUp.Next(nowUtc, ComingUpCount, events, meetings)
                .Select(Item).ToList();

            var closed = Closed(nowUtc, ClosedDays);
            string stocksNow = StocksNow(nowUtc);
            string stocksHours = StocksHours(nowUtc);

            var (bonds, bondPublishers) = Bonds(snapshot);
            var (forex, forexPublishers) = Forex(snapshot);
            forex.Insert(0, ForexNow(nowUtc));

            return new[]
            {
                new MarketsMarketPage("stocks", new[] { stocksNow }, usOnly, stocksHours, closed, Array.Empty<string>()),
                new MarketsMarketPage("crypto",
                    new[] { "Crypto markets trade every day, around the clock, at weekends and on holidays too." },
                    usOnly, null, Array.Empty<MarketsClosedDay>(), Array.Empty<string>()),
                new MarketsMarketPage("forex", forex, withBanks, ForexHours(nowUtc), Array.Empty<MarketsClosedDay>(), creditsFor(forexPublishers)),
                new MarketsMarketPage("bonds", bonds, withBanks, null, Array.Empty<MarketsClosedDay>(), creditsFor(bondPublishers)),
                new MarketsMarketPage("indices", new[] { stocksNow }, usOnly, stocksHours, closed, Array.Empty<string>()),
            };
        }

        private static MarketsComingUpItem Item(ComingUpItem i) => new(Iso(i.Date), i.Sentence);

        // ---- US stocks and indices ----

        /// <summary>The next <paramref name="count"/> weekdays US stock markets are closed all day, from today (US Eastern) on.</summary>
        public static IReadOnlyList<MarketsClosedDay> Closed(DateTime nowUtc, int count)
        {
            var today = EasternDay(nowUtc);
            return Enumerable.Range(today.Year, 2)
                .SelectMany(MarketEventRules.Holidays)
                // New Year's Day on a Saturday is not moved to the Friday before (the year's last trading day).
                .Where(e => e.Date >= today && e.Date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                .OrderBy(e => e.Date)
                .Take(count)
                .Select(e => new MarketsClosedDay(Iso(e.Date), LongDay(e.Date), HolidayName(e.SpokenName, e.Date)))
                .ToList();
        }

        /// <summary>The holiday as the exchanges name it, with "(observed)" when it is kept on a weekday other than its date.</summary>
        internal static string HolidayName(string rule, DateOnly kept)
        {
            (string name, int month, int day) = rule switch
            {
                "New Year" => ("New Year's Day", 1, 1),
                "Martin Luther King" => ("Martin Luther King, Jr. Day", 0, 0),
                "Presidents" => ("Washington's Birthday (Presidents' Day)", 0, 0),
                "Good Friday" => ("Good Friday", 0, 0),
                "Memorial" => ("Memorial Day", 0, 0),
                "Juneteenth" => ("Juneteenth National Independence Day", 6, 19),
                "Independence" => ("Independence Day", 7, 4),
                "Labor" => ("Labor Day", 0, 0),
                "Thanksgiving" => ("Thanksgiving Day", 0, 0),
                "Christmas" => ("Christmas Day", 12, 25),
                _ => (rule, 0, 0),
            };
            return month != 0 && (kept.Month != month || kept.Day != day) ? name + " (observed)" : name;
        }

        private static bool StocksTrade(DateOnly day)
            => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)
               && !MarketEventRules.Holidays(day.Year).Any(h => h.Date == day);

        /// <summary>"US stock markets are open now, until ..." or "US stock markets are closed. They next open on ...".</summary>
        public static string StocksNow(DateTime nowUtc)
        {
            var eastern = Eastern(nowUtc);
            var today = DateOnly.FromDateTime(eastern);
            var time = TimeOnly.FromDateTime(eastern);
            if (StocksTrade(today) && time >= StocksOpen && time < StocksClose)
                return $"US stock markets are open now, until {MarketsWords.Time(Utc(today, StocksClose), today)}.";

            var next = time < StocksOpen ? today : today.AddDays(1);
            while (!StocksTrade(next)) next = next.AddDays(1);
            string when = next == today ? "later today" : "on " + LongDay(next);
            return $"US stock markets are closed. They next open {when} at {MarketsWords.Time(Utc(next, StocksOpen), next)}.";
        }

        /// <summary>
        /// The regular session in US Eastern and UTC, as on the next trading day; and, when the US clocks
        /// change in the next three weeks, the UTC times after the change.
        /// </summary>
        public static string StocksHours(DateTime nowUtc)
        {
            var day = EasternDay(nowUtc);
            while (!StocksTrade(day)) day = day.AddDays(1);
            string hours = $"Regular trading runs from 9:30 a.m. to 4:00 p.m. US Eastern, Monday to Friday: {UtcSpan(day)}.";
            if (ClockChange(day, 21) is { } changed)
            {
                while (!StocksTrade(changed)) changed = changed.AddDays(1);   // the clocks change on a Sunday
                hours += $" From {LongDay(changed)}, after the US clocks change, that is {UtcSpan(changed)}.";
            }
            return hours;
        }

        private static string UtcSpan(DateOnly day)
            => $"{Hhmm(Utc(day, StocksOpen))} to {Hhmm(Utc(day, StocksClose))} UTC";

        // ---- Forex ----

        /// <summary>The week's open, 5 p.m. US Eastern on Sunday, to its close at 5 p.m. on Friday.</summary>
        public static string ForexNow(DateTime nowUtc)
        {
            var eastern = Eastern(nowUtc);
            var today = DateOnly.FromDateTime(eastern);
            var time = TimeOnly.FromDateTime(eastern);
            bool weekend = today.DayOfWeek == DayOfWeek.Saturday
                || (today.DayOfWeek == DayOfWeek.Sunday && time < ForexTurn)
                || (today.DayOfWeek == DayOfWeek.Friday && time >= ForexTurn);
            if (weekend)
            {
                var sunday = today.AddDays(((int)DayOfWeek.Sunday - (int)today.DayOfWeek + 7) % 7);
                string when = sunday == today ? "later today" : "on " + LongDay(sunday);
                return $"The currency market is closed for the weekend. It opens again {when} at {MarketsWords.Time(Utc(sunday, ForexTurn), sunday)}.";
            }
            var friday = today.AddDays(((int)DayOfWeek.Friday - (int)today.DayOfWeek + 7) % 7);
            string on = friday == today ? "today" : "on " + LongDay(friday);
            return $"The currency market is open now, until {MarketsWords.Time(Utc(friday, ForexTurn), friday)} {on}.";
        }

        public static string ForexHours(DateTime nowUtc)
        {
            var today = EasternDay(nowUtc);
            var sunday = today.AddDays(((int)DayOfWeek.Sunday - (int)today.DayOfWeek + 7) % 7);
            string utc = Hhmm(Utc(sunday, ForexTurn));
            string hours = $"The currency market trades around the clock from 5:00 p.m. US Eastern on Sunday to 5:00 p.m. on Friday: {utc} UTC on Sunday to {utc} UTC on Friday.";
            if (ClockChange(today, 21) is { } changed)
                hours += $" From {LongDay(changed)}, after the US clocks change, that is {Hhmm(Utc(changed, ForexTurn))} UTC.";
            return hours;
        }

        // ---- Figures ----

        /// <summary>The US Treasury's 10-year, 2-year and 3-month yields and the curve; the euro area's 10-year.</summary>
        internal static (List<string> Sentences, IReadOnlyList<string> Publishers) Bonds(MarketsSnapshot snapshot)
        {
            var sentences = new List<string>();
            var publishers = new List<string>();
            if (snapshot.Get(MacroIds.Us10Y) is { Latest: { } ten } tenYear)
            {
                string change = tenYear.BeforeLatest is { } before
                    ? $", {MarketsWords.RateChange(ten.Value - before.Value)} from the day before"
                    : "";
                sentences.Add($"On {MarketsWords.Date(ten.Date)} the US 10-year Treasury yield was {MarketsWords.Percent(ten.Value)}{change}.");
                var others = new List<string>();
                if (snapshot.Get(MacroIds.Us2Y)?.OnOrBefore(ten.Date) is { } two && two.Date == ten.Date)
                    others.Add($"the 2-year yield was {MarketsWords.Percent(two.Value)}");
                if (snapshot.Get(MacroIds.Us3M)?.OnOrBefore(ten.Date) is { } three && three.Date == ten.Date)
                    others.Add($"the 3-month yield was {MarketsWords.Percent(three.Value)}");
                if (others.Count > 0)
                    sentences.Add(MarketsCalendar.Capitalise(string.Join(" and ", others)) + ".");
                if (snapshot.Get(MacroIds.Us2Y) is { } twoYear && BigPictureWording.YieldCurve("US", tenYear, twoYear) is { } curve)
                    sentences.Add(curve);
                publishers.Add("U.S. Treasury");
            }
            if (snapshot.Get(MacroIds.Ea10Y)?.Latest is { } ea)
            {
                sentences.Add($"On {MarketsWords.Date(ea.Date)} the 10-year yield on the euro area's AAA-rated government bonds was {MarketsWords.Percent(ea.Value)}.");
                publishers.Add("ECB");
            }
            return (sentences, publishers);
        }

        private static readonly (string Id, string One, string Many, int Decimals)[] EuroRates =
        {
            (MacroIds.EurUsd, "US dollar", "US dollars", 4),
            (MacroIds.EurGbp, "British pound", "British pounds", 4),
            (MacroIds.EurJpy, "Japanese yen", "Japanese yen", 2),
            (MacroIds.EurChf, "Swiss franc", "Swiss francs", 4),
        };

        /// <summary>The ECB's euro reference rates on their newest day, the euro's move against the dollar, and the Fed's broad dollar index.</summary>
        internal static (List<string> Sentences, IReadOnlyList<string> Publishers) Forex(MarketsSnapshot snapshot)
        {
            var sentences = new List<string>();
            var publishers = new List<string>();
            var newest = EuroRates.Select(r => snapshot.Get(r.Id)?.Latest?.Date).Where(d => d is not null).Max();
            if (newest is { } day)
            {
                var rates = EuroRates
                    .Select(r => (r, Point: snapshot.Get(r.Id)?.Latest))
                    .Where(x => x.Point is { } p && p.Date == day)
                    .Select(x => $"{Number(x.Point!.Value.Value, x.r.Decimals)} {(Math.Abs(x.Point!.Value.Value - 1) < 1e-9 ? x.r.One : x.r.Many)}")
                    .ToList();
                string list = rates.Count == 1 ? rates[0] : string.Join(", ", rates.Take(rates.Count - 1)) + " and " + rates[^1];
                sentences.Add($"On {MarketsWords.Date(day)} one euro bought {list}, at the European Central Bank's reference rates.");
                if (snapshot.Get(MacroIds.EurUsd) is { Latest: { } usd } dollar && usd.Date == day
                    && dollar.BeforeLatest is { } before && before.Value != 0)
                {
                    string move = MarketsWords.PercentMove(before.Value, usd.Value);
                    sentences.Add(move == "unchanged"
                        ? "The euro was unchanged against the US dollar from the day before."
                        : $"The euro was {move} against the US dollar from the day before.");
                }
                publishers.Add("ECB");
            }
            if (snapshot.Get(MacroIds.DollarBroad) is { Latest: { } index } broad)
            {
                string change = broad.BeforeLatest is { } before && before.Value != 0
                    ? $", {MarketsWords.PercentMove(before.Value, index.Value)} from the day before"
                    : "";
                sentences.Add($"On {MarketsWords.Date(index.Date)} the Federal Reserve's broad dollar index, which measures the US dollar against "
                    + $"the currencies of the main US trading partners, was {MarketsWords.Level(index.Value)}{change}.");
                publishers.Add("Federal Reserve Board");
            }
            return (sentences, publishers);
        }

        // ---- Clock helpers ----

        private static DateTime Eastern(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), ExchangeTime.UsEastern);

        private static DateOnly EasternDay(DateTime utc) => DateOnly.FromDateTime(Eastern(utc));

        /// <summary>A US Eastern time on a day, in UTC.</summary>
        private static DateTime Utc(DateOnly day, TimeOnly eastern)
            => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(day.ToDateTime(eastern), DateTimeKind.Unspecified), ExchangeTime.UsEastern);

        /// <summary>The first day after <paramref name="from"/>, within <paramref name="days"/>, whose noon is at a different UTC offset.</summary>
        private static DateOnly? ClockChange(DateOnly from, int days)
        {
            var offset = ExchangeTime.UsEastern.GetUtcOffset(from.ToDateTime(new TimeOnly(12, 0)));
            for (int i = 1; i <= days; i++)
            {
                var d = from.AddDays(i);
                if (ExchangeTime.UsEastern.GetUtcOffset(d.ToDateTime(new TimeOnly(12, 0))) != offset) return d;
            }
            return null;
        }

        private static string Hhmm(DateTime utc) => utc.ToString("HH:mm", CultureInfo.InvariantCulture);

        /// <summary>"Friday 1 January 2027".</summary>
        private static string LongDay(DateOnly d) => d.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture);

        private static string Number(double value, int decimals) => value.ToString("F" + decimals, CultureInfo.InvariantCulture);

        private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
