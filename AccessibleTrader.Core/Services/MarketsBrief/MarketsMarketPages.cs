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
        IReadOnlyList<string> Credits)
    {
        /// <summary>
        /// The page's key fact, a heading ("The US dollar rose against 7 of 11 major currencies on 22
        /// December 2026"), so a screen reader user moving by heading hears the news, not "Today". It is
        /// <see cref="Today"/>'s first sentence without its full stop, and the page prints the rest under it.
        /// </summary>
        public string? Headline => Today.Count > 0 ? Today[0].TrimEnd('.') : null;

        /// <summary>The forex page's table: what one US dollar bought on the ECB's newest day. Empty on the other pages.</summary>
        public IReadOnlyList<MarketsFxRow> Rates { get; init; } = Array.Empty<MarketsFxRow>();

        /// <summary>The day <see cref="Rates"/> are for ("2026-12-22"), or null.</summary>
        public string? RatesDate { get; init; }
    }

    /// <summary>
    /// One currency in the forex table: what one US dollar bought ("0.9580"), and the dollar's move
    /// against it from the day before ("up 0.3%", "down 0.1%", "unchanged"), or null without one.
    /// </summary>
    public sealed record MarketsFxRow(string Code, string Name, string PerDollar, string? Move);

    /// <summary>
    /// The six market pages: stocks, crypto, forex, commodities (Cody, 2026-12-28), bonds and indices. Every sentence with a figure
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
        public static readonly IReadOnlyList<string> Ids = new[] { "stocks", "crypto", "forex", "commodities", "bonds", "indices" };

        public const int ClosedDays = 6;
        public const int ComingUpCount = 2;

        private static readonly TimeOnly StocksOpen = new(9, 30), StocksClose = new(16, 0), ForexTurn = new(17, 0);

        /// <summary>Nasdaq and NYSE Arca's extended trading (23/5, from 2026-12-06): 9:00 p.m. the evening before to 8:00 p.m.</summary>
        private static readonly TimeOnly ExtendedOpen = new(21, 0), ExtendedClose = new(20, 0);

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
            // Crypto: only the Fed, inflation and jobs, the US news crypto traders watch (Cody, 2026-12-28).
            IReadOnlyList<MarketsComingUpItem> crypto = ComingUp.Next(nowUtc, ComingUpCount,
                    (events ?? MarketEventSeed.Load().Events).Where(e => CryptoEvents.Contains(MarketsCalendar.Source(e))),
                    Array.Empty<CentralBankMeetingList>())
                .Select(Item).ToList();
            IReadOnlyList<MarketsComingUpItem> withBanks = ComingUp.Next(nowUtc, ComingUpCount, events, meetings)
                .Select(Item).ToList();

            var closed = Closed(nowUtc, ClosedDays);
            var stocksNow = StocksNow(nowUtc);
            string stocksHours = StocksHours(nowUtc);

            var (bonds, bondPublishers) = Bonds(snapshot);
            var (forex, forexPublishers) = Forex(snapshot);
            var (rates, ratesDate) = DollarRates(snapshot);
            var (oil, oilPublishers) = Oil(snapshot);
            var commodities = oil.Concat(IndicesNow(stocksNow, "US commodity funds")).ToList();
            // The clock is the key fact only when there are no rates to sum up.
            if (forex.Count > 0 && rates.Count > 0) forex.Insert(1, ForexNow(nowUtc));
            else forex.Insert(0, ForexNow(nowUtc));

            return new[]
            {
                new MarketsMarketPage("stocks", stocksNow, usOnly, stocksHours, closed, Array.Empty<string>()),
                new MarketsMarketPage("crypto",
                    new[] { "Crypto markets trade every day, around the clock, at weekends and on holidays too." },
                    crypto, null, Array.Empty<MarketsClosedDay>(), Array.Empty<string>()),
                new MarketsMarketPage("forex", forex, withBanks, ForexHours(nowUtc), Array.Empty<MarketsClosedDay>(), creditsFor(forexPublishers))
                    { Rates = rates, RatesDate = ratesDate },
                new MarketsMarketPage("commodities", commodities, usOnly, stocksHours, closed, creditsFor(oilPublishers)),
                new MarketsMarketPage("bonds", bonds, withBanks, null, Array.Empty<MarketsClosedDay>(), creditsFor(bondPublishers)),
                new MarketsMarketPage("indices", IndicesNow(stocksNow), usOnly, stocksHours, closed, Array.Empty<string>()),
            };
        }

        /// <summary>The US events on the crypto page's "Coming up", by the source in their ids.</summary>
        internal static readonly IReadOnlySet<string> CryptoEvents = new HashSet<string>(StringComparer.Ordinal) { "fomc", "cpi", "nfp" };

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

        /// <summary>
        /// Where US stocks stand now, in two or three sentences, the first a whole, short fact (the page's
        /// heading, with the times in the sentences after it): regular trading (9:30 a.m. to 4:00 p.m. US
        /// Eastern), and, since Sunday 6 December 2026, the extended trading on Nasdaq and NYSE Arca (23
        /// hours a day on weekdays: from 9:00 p.m. the evening before a trading day to 8:00 p.m. on it).
        /// No extended session is claimed before or on a full-day holiday: how the exchanges run those
        /// evenings has not been checked, so the page says nothing rather than something untrue.
        /// </summary>
        public static IReadOnlyList<string> StocksNow(DateTime nowUtc)
        {
            var eastern = Eastern(nowUtc);
            var today = DateOnly.FromDateTime(eastern);
            var time = TimeOnly.FromDateTime(eastern);
            if (StocksTrade(today) && time >= StocksOpen && time < StocksClose)
                return new[] { "US stock markets are open now for regular trading.",
                    $"Regular trading ends today at {MarketsWords.Time(Utc(today, StocksClose), today)}." };

            var next = time < StocksOpen ? today : today.AddDays(1);
            while (!StocksTrade(next)) next = next.AddDays(1);
            string when = next == today ? "later today" : "on " + LongDay(next);
            string regular = $"Regular trading next opens {when} at {MarketsWords.Time(Utc(next, StocksOpen), next)}.";

            if (StocksTrade(today) && time >= StocksClose && time < ExtendedClose)
                return new[] { "Nasdaq and NYSE Arca are open now for extended trading.",
                    $"Extended trading ends today at {MarketsWords.Time(Utc(today, ExtendedClose), today)}; regular trading next opens {when} at {MarketsWords.Time(Utc(next, StocksOpen), next)}." };
            // From 9:00 p.m. the evening before a trading day to its regular open.
            bool overnight = (time < StocksOpen && StocksTrade(today)) || (time >= ExtendedOpen && StocksTrade(today.AddDays(1)));
            if (overnight)
                return new[] { "Nasdaq and NYSE Arca are open now for overnight trading.", regular };

            // Closed: extended trading starts again at 9:00 p.m. the evening before the next trading day.
            var eve = next.AddDays(-1);
            string eveWhen = eve == today ? "later today" : "on " + LongDay(eve);
            return new[] { "US stock markets are closed.", regular,
                $"Nasdaq and NYSE Arca open again for overnight trading {eveWhen} at {MarketsWords.Time(Utc(eve, ExtendedOpen), eve)}." };
        }

        /// <summary>
        /// The indices page's sentences: its heading is about the funds that track the indices (no index
        /// levels are shown: their owners do not allow it), from the regular session alone, since every US
        /// index fund trades then; the stock sentences follow, less the one the heading already says. The
        /// commodities page's clock is the same, about its commodity funds.
        /// </summary>
        internal static IReadOnlyList<string> IndicesNow(IReadOnlyList<string> stocksNow, string funds = "US index funds")
        {
            bool regular = stocksNow[0] == "US stock markets are open now for regular trading.";
            string heading = regular ? $"{funds} are open now for regular trading." : $"{funds} are closed for regular trading.";
            bool same = regular || stocksNow[0] == "US stock markets are closed.";
            return new[] { heading }.Concat(stocksNow.Skip(same ? 1 : 0)).ToList();
        }

        /// <summary>
        /// The regular session in US Eastern and UTC, as on the next trading day; the extended trading on
        /// Nasdaq and NYSE Arca; and, when the US clocks change in the next three weeks, the UTC times after the change.
        /// </summary>
        public static string StocksHours(DateTime nowUtc)
        {
            var day = EasternDay(nowUtc);
            while (!StocksTrade(day)) day = day.AddDays(1);
            var sunday = day.AddDays(-(int)day.DayOfWeek);
            string hours = $"Regular trading runs from 9:30 a.m. to 4:00 p.m. US Eastern, Monday to Friday: {UtcSpan(day)}."
                + " Since Sunday 6 December 2026, Nasdaq and NYSE Arca also trade US stocks 23 hours a day on weekdays,"
                + $" from 9:00 p.m. US Eastern on Sunday to 8:00 p.m. on Friday ({UtcOn(Utc(sunday, ExtendedOpen))} to {UtcOn(Utc(sunday.AddDays(5), ExtendedClose))}),"
                + " stopping for an hour from 8:00 to 9:00 p.m. on the other evenings. The New York Stock Exchange itself keeps regular hours.";
            if (ClockChange(day, 21) is { } changed)
            {
                while (!StocksTrade(changed)) changed = changed.AddDays(1);   // the clocks change on a Sunday
                hours += $" From {LongDay(changed)}, after the US clocks change, regular trading is {UtcSpan(changed)}.";
            }
            return hours;
        }

        /// <summary>"02:00 UTC on Monday".</summary>
        private static string UtcOn(DateTime utc) => $"{Hhmm(utc)} UTC on {utc.DayOfWeek}";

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
                double? moved = tenYear.BeforeLatest is { } before ? Math.Round(ten.Value - before.Value, 2) : null;
                string verb = moved > 0 ? "rose to" : moved < 0 ? "fell to" : "was";
                sentences.Add($"The US 10-year Treasury yield {verb} {MarketsWords.Percent(ten.Value)} on {MarketsWords.Date(ten.Date)}.");
                if (moved is { } m)
                    sentences.Add(m == 0 ? "It was unchanged from the day before." : $"That is {MarketsWords.RateChange(m)} from the day before.");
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
                sentences.Add($"The 10-year yield on the euro area's AAA-rated government bonds was {MarketsWords.Percent(ea.Value)} on {MarketsWords.Date(ea.Date)}.");
                publishers.Add("ECB");
            }
            return (sentences, publishers);
        }

        /// <summary>
        /// WTI and Brent crude oil from the EIA's daily spot prices, each with its own day (the EIA
        /// publishes a few days late, so these are older than the funds' prices) and its move from the day
        /// before; Brent's day is said again only when it differs from WTI's. Nothing without the EIA key.
        /// </summary>
        internal static (List<string> Sentences, IReadOnlyList<string> Publishers) Oil(MarketsSnapshot snapshot)
        {
            var sentences = new List<string>();
            DateOnly? said = null;
            foreach (var (id, name) in new[] { (MacroIds.Wti, "WTI crude oil"), (MacroIds.Brent, "Brent crude oil") })
            {
                if (snapshot.Get(id) is not { Latest: { } last } series || last.Value <= 0) continue;
                string? move = series.BeforeLatest is { } before && before.Value > 0 ? MarketsWords.PercentMove(before.Value, last.Value) : null;
                string verb = move is null || move == "unchanged" ? "was" : move.StartsWith("up", StringComparison.Ordinal) ? "rose to" : "fell to";
                string day = said == last.Date ? "the same day" : MarketsWords.Date(last.Date);
                string change = move is null ? "" : move == "unchanged" ? ", unchanged from the day before" : $", {move} from the day before";
                sentences.Add($"{name} {verb} {MarketsStocks.Price(last.Value)} a barrel on {day}{change}.");
                said ??= last.Date;
            }
            return (sentences, sentences.Count > 0 ? new[] { "EIA" } : Array.Empty<string>());
        }

        /// <summary>
        /// The forex table's currencies, in the order Cody listed them (2026-12-28) with the Canadian and
        /// Australian dollars added: each as the ECB quotes it against the euro, and the decimals one US
        /// dollar's worth is shown to. The euro itself is the first row. No Russian rouble: the ECB
        /// stopped quoting it in March 2022.
        /// </summary>
        internal static readonly (string Code, string Name, string Id, int Decimals)[] Currencies =
        {
            ("EUR", "Euro", MacroIds.EurUsd, 4),
            ("JPY", "Japanese yen", MacroIds.EurJpy, 2),
            ("CNY", "Chinese yuan", MacroIds.EurCny, 4),
            ("GBP", "British pound", MacroIds.EurGbp, 4),
            ("CHF", "Swiss franc", MacroIds.EurChf, 4),
            ("CAD", "Canadian dollar", MacroIds.EurCad, 4),
            ("AUD", "Australian dollar", MacroIds.EurAud, 4),
            ("INR", "Indian rupee", MacroIds.EurInr, 2),
            ("BRL", "Brazilian real", MacroIds.EurBrl, 4),
            ("MXN", "Mexican peso", MacroIds.EurMxn, 4),
            ("ZAR", "South African rand", MacroIds.EurZar, 4),
        };

        /// <summary>
        /// What one US dollar bought on the ECB's newest day, worked out from the ECB's euro reference
        /// rates (a currency's rate divided by the dollar's), and the dollar's move from the ECB's day
        /// before, worked out the same way. A currency without a rate on that day is left out.
        /// </summary>
        internal static (IReadOnlyList<MarketsFxRow> Rows, string? Date) DollarRates(MarketsSnapshot snapshot)
        {
            if (snapshot.Get(MacroIds.EurUsd) is not { Latest: { } usd } dollar || usd.Value <= 0)
                return (Array.Empty<MarketsFxRow>(), null);
            var before = dollar.BeforeLatest is { } b && b.Value > 0 ? b : (MacroPoint?)null;
            var rows = new List<MarketsFxRow>();
            foreach (var (code, name, id, decimals) in Currencies)
            {
                double? now, then = null;
                if (code == "EUR")
                {
                    now = 1 / usd.Value;
                    if (before is { } eb) then = 1 / eb.Value;
                }
                else
                {
                    if (snapshot.Get(id) is not { } series || series.OnOrBefore(usd.Date) is not { } p || p.Date != usd.Date) continue;
                    now = p.Value / usd.Value;
                    if (before is { } db && series.OnOrBefore(db.Date) is { } q && q.Date == db.Date) then = q.Value / db.Value;
                }
                rows.Add(new MarketsFxRow(code, name, Number(now.Value, decimals),
                    then is { } t && t > 0 ? MarketsWords.PercentMove(t, now.Value) : null));
            }
            return (rows, Iso(usd.Date));
        }

        /// <summary>
        /// The forex page's sentences: how the US dollar did against the table's currencies (the key
        /// fact), the euro's move against the dollar, and the Fed's broad dollar index.
        /// </summary>
        internal static (List<string> Sentences, IReadOnlyList<string> Publishers) Forex(MarketsSnapshot snapshot)
        {
            var sentences = new List<string>();
            var publishers = new List<string>();
            var (rows, _) = DollarRates(snapshot);
            if (rows.Count > 0 && snapshot.Get(MacroIds.EurUsd) is { Latest: { } usd } dollar)
            {
                int up = rows.Count(r => r.Move?.StartsWith("up", StringComparison.Ordinal) == true);
                int down = rows.Count(r => r.Move?.StartsWith("down", StringComparison.Ordinal) == true);
                int moved = rows.Count(r => r.Move is not null);
                string day = MarketsWords.Date(usd.Date);
                sentences.Add(moved == 0 ? $"What one US dollar bought on {day}, at the European Central Bank's rates."
                    : up == moved ? $"The US dollar rose against all {moved} major currencies on {day}."
                    : down == moved ? $"The US dollar fell against all {moved} major currencies on {day}."
                    : up >= down ? $"The US dollar rose against {up} of {moved} major currencies on {day}."
                    : $"The US dollar fell against {down} of {moved} major currencies on {day}.");
                if (dollar.BeforeLatest is { } before && before.Value != 0)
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
                sentences.Add("The Federal Reserve's broad dollar index, which measures the US dollar against the currencies of the "
                    + $"main US trading partners, was {MarketsWords.Level(index.Value)} on {MarketsWords.Date(index.Date)}{change}.");
                publishers.Add("Federal Reserve Board");
            }
            return (sentences, publishers);
        }

        // ---- Clock helpers ----

        private static DateTime Eastern(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), ExchangeTime.UsEastern);

        private static DateOnly EasternDay(DateTime utc) => DateOnly.FromDateTime(Eastern(utc));

        /// <summary>The US Eastern day at <paramref name="utc"/>.</summary>
        public static DateOnly EasternToday(DateTime utc) => EasternDay(utc);

        /// <summary>Whether regular US trading (9:30 a.m. to 4:00 p.m. US Eastern on a trading day) is on at <paramref name="utc"/>.</summary>
        public static bool StocksRegularOpen(DateTime utc)
        {
            var eastern = Eastern(utc);
            var time = TimeOnly.FromDateTime(eastern);
            return StocksTrade(DateOnly.FromDateTime(eastern)) && time >= StocksOpen && time < StocksClose;
        }

        /// <summary>The last regular close (4:00 p.m. US Eastern on a trading day) at or before <paramref name="utc"/>, in UTC.</summary>
        public static DateTime LastRegularClose(DateTime utc)
        {
            utc = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            var day = EasternDay(utc);
            while (!StocksTrade(day) || Utc(day, StocksClose) > utc) day = day.AddDays(-1);
            return Utc(day, StocksClose);
        }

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
