using System.Globalization;
using AccessibleTrader.Sdk.Services;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>One fund or company the stocks pages show: its symbol, the name the page gives it, and its group.</summary>
    public sealed record MarketsStockListing(string Symbol, string Name, string Group);

    /// <summary>One answer from Twelve Data's quote: the last price, the move on the day, the day, and the minute it is from.</summary>
    public sealed record MarketsStockQuote(string Symbol, double Price, double ChangePercent, DateOnly Day, DateTime AsOfUtc);

    /// <summary>One row of a stocks table: "S&amp;P 500 fund", "SPY", "$612.40", "up 0.8%".</summary>
    public sealed record MarketsStockRow(string Symbol, string Name, string Price, string Change);

    /// <summary>
    /// The stocks and indices pages' figures (Cody, 2026-12-28: "primarily I want the stocks page to have
    /// something on it"): each page's key fact as a heading, the sentences under it, and the tables of
    /// index funds, sector funds and the biggest companies. Every heading names its day; "so far" while
    /// regular trading was on when the prices were asked for, "closed" after.
    /// </summary>
    public sealed record MarketsStocksSummary(
        DateTime AsOfUtc,
        string Day,
        bool Closed,
        string Headline,
        IReadOnlyList<string> Sentences,
        string IndicesHeadline,
        IReadOnlyList<string> IndicesSentences,
        IReadOnlyList<MarketsStockRow> Funds,
        IReadOnlyList<MarketsStockRow> Sectors,
        IReadOnlyList<MarketsStockRow> Companies);

    /// <summary>
    /// Words the stocks summary from Twelve Data's <c>/quote</c>, with the server's own Twelve Data key
    /// (the one the hosted terminal's charts use). No index levels: those are the index owners' to
    /// license; the funds that track them are ordinary listed shares.
    ///
    /// <para>
    /// Twelve Data's free Basic plan is "Internal non-display usage" on its pricing page
    /// (https://twelvedata.com/pricing, read 2026-12-28); showing its prices to the public needs a
    /// business plan. Cody chose to use the free key anyway (2026-12-28, the site's traffic being small);
    /// see docs/MARKETS_SITE_DESIGN.md, "Sources and their terms".
    /// </para>
    /// </summary>
    public static class MarketsStocks
    {
        public const string Fund = "fund", Sector = "sector", Company = "company";

        /// <summary>The S&amp;P 500 fund: the stocks page's key fact. Without its answer nothing is saved.</summary>
        public const string Lead = "SPY";

        /// <summary>
        /// What is asked for, in the order the pages show it: the four index funds, the eleven SPDR sector
        /// funds and the eight biggest US companies. 23 Twelve Data credits a check (one a symbol).
        /// </summary>
        public static readonly IReadOnlyList<MarketsStockListing> Listings = new MarketsStockListing[]
        {
            new("SPY", "S&P 500 fund", Fund),
            new("QQQ", "Nasdaq 100 fund", Fund),
            new("DIA", "Dow Jones fund", Fund),
            new("IWM", "Russell 2000 fund", Fund),
            new("XLK", "Technology", Sector),
            new("XLF", "Financials", Sector),
            new("XLV", "Health care", Sector),
            new("XLE", "Energy", Sector),
            new("XLY", "Consumer discretionary", Sector),
            new("XLP", "Consumer staples", Sector),
            new("XLI", "Industrials", Sector),
            new("XLB", "Materials", Sector),
            new("XLU", "Utilities", Sector),
            new("XLRE", "Real estate", Sector),
            new("XLC", "Communication services", Sector),
            new("AAPL", "Apple", Company),
            new("MSFT", "Microsoft", Company),
            new("NVDA", "Nvidia", Company),
            new("AMZN", "Amazon", Company),
            new("GOOGL", "Alphabet", Company),
            new("META", "Meta Platforms", Company),
            new("TSLA", "Tesla", Company),
            new("AVGO", "Broadcom", Company),
        };

        /// <summary>
        /// One <c>/quote</c> answer for <paramref name="symbol"/>, or null when it is an error, another
        /// symbol, or has no price, move or day. <paramref name="outOfCredits"/> is set on Twelve Data's
        /// "API request limit reached" (code 429), so the check stops asking.
        /// </summary>
        public static MarketsStockQuote? Read(string? json, string symbol, out bool outOfCredits)
        {
            outOfCredits = false;
            if (json is null) return null;
            JObject o;
            try { o = JObject.Parse(json); }
            catch (Newtonsoft.Json.JsonException) { return null; }
            if (string.Equals((string?)o["status"], "error", StringComparison.OrdinalIgnoreCase))
            {
                outOfCredits = (int?)Num(o["code"]) == 429;
                return null;
            }
            if (!string.Equals(((string?)o["symbol"])?.Trim(), symbol, StringComparison.OrdinalIgnoreCase)) return null;
            if (Num(o["close"]) is not { } price || price <= 0 || Num(o["percent_change"]) is not { } change) return null;
            string date = ((string?)o["datetime"] ?? "").Trim();
            if (date.Length < 10 || !DateOnly.TryParseExact(date[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                return null;
            long unix = (long?)Num(o["last_quote_at"]) ?? (long?)Num(o["timestamp"]) ?? 0;
            var asOf = unix > 0 ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime : day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            return new MarketsStockQuote(symbol, price, change, day, asOf);
        }

        /// <summary>
        /// The summary from the quotes of one day (the S&amp;P 500 fund's), or null without that fund.
        /// A quote from another day (one kept from an earlier check whose symbol failed this time) is left out.
        /// </summary>
        public static MarketsStocksSummary? Build(IReadOnlyList<MarketsStockQuote> quotes, DateTime fetchedUtc)
        {
            fetchedUtc = DateTime.SpecifyKind(fetchedUtc, DateTimeKind.Utc);
            if (quotes.FirstOrDefault(q => q.Symbol == Lead) is not { } lead) return null;
            var day = lead.Day;
            var bySymbol = quotes.Where(q => q.Day == day).GroupBy(q => q.Symbol).ToDictionary(g => g.Key, g => g.First());
            bool closed = !(MarketsMarketPages.StocksRegularOpen(fetchedUtc) && day == MarketsMarketPages.EasternToday(fetchedUtc));
            string date = MarketsWords.Date(day);

            var shown = Listings.Where(l => bySymbol.ContainsKey(l.Symbol)).Select(l => (Listing: l, Quote: bySymbol[l.Symbol])).ToList();
            var funds = shown.Where(s => s.Listing.Group == Fund).ToList();
            var sectors = shown.Where(s => s.Listing.Group == Sector).ToList();
            string isUp = closed ? "closed" : "is";

            var sentences = new List<string>();
            // "The Nasdaq 100 fund (QQQ) is up 1.1%, the Dow Jones fund (DIA) up 0.4% and ..."
            var others = funds.Skip(1).Select(f => $"the {Named(f)} {Move(f)}").ToList();
            if (others.Count > 0)
                sentences.Add(Capital(Insert(others[0], isUp)) + (others.Count == 1 ? "." : $", {List(others.Skip(1).ToList())}."));
            if (sectors.Count > 0)
            {
                int up = sectors.Count(s => Round(s.Quote.ChangePercent) > 0);
                var best = sectors.OrderByDescending(s => s.Quote.ChangePercent).First();
                var worst = sectors.OrderBy(s => s.Quote.ChangePercent).First();
                string count = up == sectors.Count ? $"All {sectors.Count} sector funds" : $"{up} of {sectors.Count} sector funds";
                string verb = closed ? "closed up" : (up == 1 ? "is up" : "are up");
                sentences.Add(sectors.Count == 1
                    ? $"{best.Listing.Name} ({best.Listing.Symbol}) {isUp} {Move(best)}."
                    : $"{count} {verb}; the strongest is {Lower(best.Listing.Name)} ({best.Listing.Symbol}), {Move(best)}, and the weakest {Lower(worst.Listing.Name)} ({worst.Listing.Symbol}), {Move(worst)}.");
            }
            string asOf = closed
                ? $"Prices at the close on {date}, from Twelve Data."
                : $"Prices as of {MarketsWords.Time(lead.AsOfUtc, day)} on {date}, from Twelve Data.";
            sentences.Add(asOf);

            // The indices page: how many of the index funds are up, then each one.
            int fundsUp = funds.Count(f => Round(f.Quote.ChangePercent) > 0);
            int fundsDown = funds.Count(f => Round(f.Quote.ChangePercent) < 0);
            string soFar = closed ? "on" : "so far on";
            string fundsWord = funds.Count == 1 ? "US index fund" : "US index funds";
            string indicesHeadline = (closed, fundsUp, fundsDown) switch
            {
                _ when funds.Count == 1 => $"The {Named(funds[0])} {isUp} {Move(funds[0])} {soFar} {date}",
                _ when fundsUp == funds.Count => $"All {funds.Count} {fundsWord} {(closed ? "closed up" : "are up")} {soFar} {date}",
                _ when fundsDown == funds.Count => $"All {funds.Count} {fundsWord} {(closed ? "closed down" : "are down")} {soFar} {date}",
                _ => $"{fundsUp} of {funds.Count} {fundsWord} {(closed ? "closed up" : (fundsUp == 1 ? "is up" : "are up"))} {soFar} {date}",
            };
            var indicesSentences = new List<string>();
            if (funds.Count > 1)
            {
                var each = funds.Select(f => $"the {Named(f)} {Move(f)}").ToList();
                indicesSentences.Add($"{Capital(Insert(each[0], isUp))}, {List(each.Skip(1).ToList())}.");
            }
            indicesSentences.Add(asOf);

            return new MarketsStocksSummary(
                lead.AsOfUtc,
                day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                closed,
                $"The {Named(funds[0])} {isUp} {Move(funds[0])} {soFar} {date}",
                sentences,
                indicesHeadline,
                indicesSentences,
                Rows(shown, Fund), Rows(shown, Sector), Rows(shown, Company));
        }

        private static IReadOnlyList<MarketsStockRow> Rows(List<(MarketsStockListing Listing, MarketsStockQuote Quote)> shown, string group)
            => shown.Where(s => s.Listing.Group == group)
                .Select(s => new MarketsStockRow(s.Listing.Symbol, s.Listing.Name, Price(s.Quote.Price), MarketsCrypto.Move(s.Quote.ChangePercent)))
                .ToList();

        /// <summary>"$612.40", "$1,234.56": shares are priced in cents.</summary>
        internal static string Price(double value) => "$" + value.ToString("N2", CultureInfo.InvariantCulture);

        private static string Named((MarketsStockListing Listing, MarketsStockQuote Quote) s) => $"{s.Listing.Name} ({s.Listing.Symbol})";

        private static string Move((MarketsStockListing Listing, MarketsStockQuote Quote) s) => MarketsCrypto.Move(s.Quote.ChangePercent);

        /// <summary>"the Nasdaq 100 fund (QQQ) up 1.1%" with the verb after the name: "the Nasdaq 100 fund (QQQ) is up 1.1%".</summary>
        private static string Insert(string clause, string verb)
        {
            int at = clause.IndexOf(')', StringComparison.Ordinal);
            return at < 0 ? clause : clause[..(at + 1)] + " " + verb + clause[(at + 1)..];
        }

        /// <summary>"a", "a and b", "a, b and c".</summary>
        private static string List(IReadOnlyList<string> items)
            => items.Count switch
            {
                0 => "",
                1 => items[0],
                _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1],
            };

        private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

        private static string Lower(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];

        private static double Round(double percent) => Math.Round(percent, 1, MidpointRounding.AwayFromZero);

        /// <summary>Twelve Data sends prices as strings and times as numbers.</summary>
        private static double? Num(JToken? token) => token?.Type switch
        {
            JTokenType.Integer or JTokenType.Float => (double)token,
            JTokenType.String when double.TryParse((string?)token, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                && double.IsFinite(v) => v,
            _ => null,
        };
    }

    /// <summary>
    /// Asks Twelve Data for each of <see cref="MarketsStocks.Listings"/>, one at a time and
    /// <see cref="Pause"/> apart, each request waiting on the server's one Twelve Data budget (the one
    /// the hosted terminal's charts wait on, so the site can never push the key past its limit). Four
    /// a minute at most, so the terminal keeps the other half of the key's eight a minute.
    /// </summary>
    public static class MarketsStocksFetcher
    {
        public const string QuoteUrl = "https://api.twelvedata.com/quote";

        public static readonly TimeSpan Pause = TimeSpan.FromSeconds(15);

        /// <summary>
        /// Every listing's quote: this check's answer, else the one in <paramref name="previous"/>.
        /// Fresh is how many answered. Stops at an "out of credits" answer or at no answer at all (Twelve
        /// Data down or refusing), keeping the rest as they were; a symbol Twelve Data does not know is passed over.
        /// </summary>
        public static async Task<(IReadOnlyList<MarketsStockQuote> Quotes, int Fresh, bool LeadAnswered)> FetchAsync(
            HttpClient http, string apiKey, IReadOnlyList<MarketsStockQuote> previous, RateLimiter? budget, CancellationToken ct,
            Func<TimeSpan, CancellationToken, Task>? pause = null)
        {
            pause ??= Task.Delay;
            var old = previous.GroupBy(q => q.Symbol).ToDictionary(g => g.Key, g => g.First());
            var got = new Dictionary<string, MarketsStockQuote>();
            for (int i = 0; i < MarketsStocks.Listings.Count; i++)
            {
                string symbol = MarketsStocks.Listings[i].Symbol;
                if (i > 0) await pause(Pause, ct).ConfigureAwait(false);
                if (budget is not null) await budget.WaitAsync(ct).ConfigureAwait(false);
                string url = $"{QuoteUrl}?symbol={Uri.EscapeDataString(symbol)}&apikey={Uri.EscapeDataString(apiKey)}";
                string? body = await MarketsFeeds.GetAsync(http, url, ct).ConfigureAwait(false);
                var quote = MarketsStocks.Read(body, symbol, out bool outOfCredits);
                if (quote is not null) got[symbol] = quote;
                if (body is null || outOfCredits) break;   // down, refused or out of credits: ask again at the next check
            }
            var quotes = MarketsStocks.Listings
                .Select(l => got.TryGetValue(l.Symbol, out var q) ? q : old.GetValueOrDefault(l.Symbol))
                .Where(q => q is not null).Select(q => q!).ToList();
            return (quotes, got.Count, got.ContainsKey(MarketsStocks.Lead));
        }
    }
}
