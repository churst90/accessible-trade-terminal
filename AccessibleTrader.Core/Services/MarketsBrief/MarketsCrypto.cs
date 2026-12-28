using System.Globalization;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>One row of the crypto page's table: "Bitcoin", "BTC", "$48,321", "down 3.0%", "$965.0 billion".</summary>
    public sealed record MarketsCryptoCoin(string Name, string Symbol, string Price, string Change, string MarketValue);

    /// <summary>
    /// The crypto page's summary (Cody, 2026-12-28: "bitcoin is up/down x%, alt coins are up/down x%,
    /// btc dominance, btc price ... maybe show the top 5 or 10"): the key fact as a heading, the
    /// sentences under it, the top coins, and the Crypto Fear and Greed Index with its own day.
    /// </summary>
    public sealed record MarketsCryptoSummary(
        DateTime AsOfUtc,
        string Headline,
        IReadOnlyList<string> Sentences,
        IReadOnlyList<MarketsCryptoCoin> Top,
        string? FearGreed,
        string? FearGreedDate);

    /// <summary>
    /// Words the crypto summary from CoinLore's free API, which allows commercial use and websites with
    /// a visible link back ("Data provided by CoinLore", read 2026-12-28 at
    /// https://www.coinlore.com/cryptocurrency-data-api), and alternative.me's Crypto Fear and Greed
    /// Index, which allows commercial use "as long as the attribution is given right next to the display
    /// of the data" (https://alternative.me/crypto/fear-and-greed-index/). CoinGecko's free key and
    /// CoinPaprika's free tier are for non-commercial use only, so they are not used here.
    /// </summary>
    public static class MarketsCrypto
    {
        public const string GlobalUrl = "https://api.coinlore.net/api/global/";
        /// <summary>The 50 biggest coins: enough for the altcoins' move and ten rows after the coins left out.</summary>
        public const string TickersUrl = "https://api.coinlore.net/api/tickers/?start=0&limit=50";
        public const string FearGreedUrl = "https://api.alternative.me/fng/?limit=1";
        public const int TopCount = 10;

        /// <summary>
        /// A coin pegged to the US dollar (USDT, USDC, USDe, DAI, ...): its price says nothing about the
        /// market, so it is left out of the altcoins' move and the table. By the symbol, as CoinLore gives
        /// no category.
        /// </summary>
        public static bool IsDollarCoin(string symbol)
            => symbol.Contains("USD", StringComparison.OrdinalIgnoreCase) || symbol.Equals("DAI", StringComparison.OrdinalIgnoreCase);

        /// <summary>The summary, or null when CoinLore's answers have no bitcoin or no market total (the old summary is then kept).</summary>
        public static MarketsCryptoSummary? Build(string globalJson, string tickersJson, string? fearGreedJson, DateTime fetchedUtc)
        {
            JObject? global;
            JObject tickers;
            try
            {
                global = JToken.Parse(globalJson) is JArray { Count: > 0 } g ? g[0] as JObject : null;
                tickers = JObject.Parse(tickersJson);
            }
            catch (Newtonsoft.Json.JsonException) { return null; }
            if (global is null || tickers["data"] is not JArray data) return null;

            var coins = data.OfType<JObject>().Select(Coin).Where(c => c is not null).Select(c => c!.Value).ToList();
            var btc = coins.FirstOrDefault(c => c.Symbol == "BTC" && c.Id == "bitcoin");
            if (btc.Id is null || btc.Price <= 0) return null;
            if (Num(global["total_mcap"]) is not { } total || total <= 0) return null;

            var asOf = (long?)Num(tickers["info"]?["time"]) is { } unix and > 0
                ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
                : fetchedUtc;

            string headline = $"Bitcoin is {Move(btc.Change)} over 24 hours, at {Dollars(btc.Price)}";
            var sentences = new List<string>();

            // Altcoins: the biggest coins after bitcoin, weighted by size, without the dollar coins and
            // the coins that are bitcoin under another name (wrapped bitcoin, priced at one bitcoin).
            var alts = coins.Where(c => c.Id != "bitcoin" && !IsDollarCoin(c.Symbol) && !(c.PriceBtc is { } pb && Math.Abs(pb - 1) < 0.02)
                                        && c.MarketCap > 0 && c.Change > -100).ToList();
            if (alts.Count > 0)
            {
                double now = alts.Sum(c => c.MarketCap), before = alts.Sum(c => c.MarketCap / (1 + c.Change / 100));
                sentences.Add($"Altcoins are {Move((now / before - 1) * 100)} over 24 hours: the {alts.Count} biggest coins after bitcoin, "
                    + "weighted by their market value, leaving out coins pegged to the US dollar.");
            }
            if (Num(global["btc_d"]) is { } dominance)
                sentences.Add($"Bitcoin dominance is {Pct(dominance)}: bitcoin's share of the value of all crypto."
                    + (Num(global["eth_d"]) is { } eth ? $" Ethereum's share is {Pct(eth)}." : ""));
            sentences.Add($"All crypto together is worth {Big(total)}"
                + (Num(global["mcap_change"]) is { } mcap ? $", {Move(mcap)} over 24 hours." : "."));
            if (btc.Supply is { } supply && btc.MaxSupply is { } max && max > 0)
                sentences.Add($"{(supply / 1e6).ToString("F2", CultureInfo.InvariantCulture)} million of the "
                    + $"{(max / 1e6).ToString("0.##", CultureInfo.InvariantCulture)} million bitcoin there will ever be have been mined.");

            var top = coins.Where(c => !IsDollarCoin(c.Symbol) && !(c.Id != "bitcoin" && c.PriceBtc is { } p && Math.Abs(p - 1) < 0.02))
                .OrderBy(c => c.Rank).Take(TopCount)
                .Select(c => new MarketsCryptoCoin(c.Name, c.Symbol, Dollars(c.Price), Move(c.Change), Big(c.MarketCap)))
                .ToList();

            var (fearGreed, fearGreedDate) = FearGreed(fearGreedJson);
            return new MarketsCryptoSummary(asOf, headline, sentences, top, fearGreed, fearGreedDate);
        }

        /// <summary>"The Fear and Greed Index for 28 December 2026 is 13/100, extreme fear." and its day, or nulls.
        /// The day is in the sentence because the sentence is the page's heading (Cody, 2026-12-28: "Fear and
        /// Greed Index for [date] is 13/100, extreme fear").</summary>
        internal static (string? Sentence, string? Date) FearGreed(string? json)
        {
            if (json is null) return (null, null);
            try
            {
                if (JObject.Parse(json)["data"] is not JArray { Count: > 0 } data || data[0] is not JObject today) return (null, null);
                if (Num(today["value"]) is not { } value || value < 0 || value > 100) return (null, null);
                string reading = ((string?)today["value_classification"] ?? "").Trim().ToLowerInvariant();
                DateOnly? day = (long?)Num(today["timestamp"]) is { } unix and > 0
                    ? DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime)
                    : null;
                string forDay = day is { } d ? $" for {MarketsWords.Date(d)}" : "";
                return ($"The Fear and Greed Index{forDay} is {value.ToString("F0", CultureInfo.InvariantCulture)}/100"
                    + (reading.Length > 0 ? $", {reading}." : "."),
                    day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
            catch (Newtonsoft.Json.JsonException) { return (null, null); }
        }

        private readonly record struct CoinFigures(string Id, string Name, string Symbol, int Rank, double Price, double Change,
            double MarketCap, double? PriceBtc, double? Supply, double? MaxSupply);

        private static CoinFigures? Coin(JObject t)
        {
            string id = (string?)t["nameid"] ?? "", name = (string?)t["name"] ?? "", symbol = (string?)t["symbol"] ?? "";
            if (id.Length == 0 || name.Length == 0 || symbol.Length == 0) return null;
            if (Num(t["price_usd"]) is not { } price || Num(t["percent_change_24h"]) is not { } change) return null;
            return new CoinFigures(id, name.Trim(), symbol.Trim(), (int)(Num(t["rank"]) ?? int.MaxValue), price, change,
                Num(t["market_cap_usd"]) ?? 0, Num(t["price_btc"]), Num(t["csupply"]), Num(t["msupply"]));
        }

        /// <summary>CoinLore sends most numbers as strings, and "" for none.</summary>
        private static double? Num(JToken? token) => token?.Type switch
        {
            JTokenType.Integer or JTokenType.Float => (double)token,
            JTokenType.String when double.TryParse((string?)token, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
                && double.IsFinite(v) => v,
            _ => null,
        };

        /// <summary>"up 2.1%", "down 3.0%" or "unchanged", at one decimal.</summary>
        internal static string Move(double percent)
            => Math.Round(percent, 1, MidpointRounding.AwayFromZero) == 0 ? "unchanged"
                : (percent > 0 ? "up " : "down ") + Math.Abs(percent).ToString("F1", CultureInfo.InvariantCulture) + "%";

        /// <summary>"$48,321", "$1,536.07", "$0.2481", "$0.000012": whole dollars from a thousand up, cents from a dollar, four places below.</summary>
        internal static string Dollars(double value)
            => value >= 1000 ? "$" + value.ToString("N0", CultureInfo.InvariantCulture)
             : value >= 1 ? "$" + value.ToString("N2", CultureInfo.InvariantCulture)
             : value >= 0.0001 ? "$" + value.ToString("0.0000", CultureInfo.InvariantCulture)
             : "$" + value.ToString("0.########", CultureInfo.InvariantCulture);

        /// <summary>"$1.76 trillion", "$965.0 billion", "$812.4 million".</summary>
        internal static string Big(double value)
            => value >= 1e12 ? "$" + (value / 1e12).ToString("F2", CultureInfo.InvariantCulture) + " trillion"
             : value >= 1e9 ? "$" + (value / 1e9).ToString("F1", CultureInfo.InvariantCulture) + " billion"
             : "$" + (value / 1e6).ToString("F1", CultureInfo.InvariantCulture) + " million";

        private static string Pct(double value) => value.ToString("F1", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>
    /// Asks CoinLore (the market total, then the 50 biggest coins) and alternative.me (the Fear and
    /// Greed Index), one request at a time with a pause between: CoinLore asks for about one request a
    /// second at most.
    /// </summary>
    public static class MarketsCryptoFetcher
    {
        public static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);

        public static async Task<MarketsCryptoSummary?> FetchAsync(HttpClient http, DateTime nowUtc, CancellationToken ct,
            Func<TimeSpan, CancellationToken, Task>? pause = null)
        {
            pause ??= Task.Delay;
            if (await MarketsFeeds.GetAsync(http, MarketsCrypto.GlobalUrl, ct).ConfigureAwait(false) is not { } global) return null;
            await pause(Pause, ct).ConfigureAwait(false);
            if (await MarketsFeeds.GetAsync(http, MarketsCrypto.TickersUrl, ct).ConfigureAwait(false) is not { } tickers) return null;
            await pause(Pause, ct).ConfigureAwait(false);
            string? fearGreed = await MarketsFeeds.GetAsync(http, MarketsCrypto.FearGreedUrl, ct).ConfigureAwait(false);
            return MarketsCrypto.Build(global, tickers, fearGreed, nowUtc);
        }
    }

    /// <summary>One GET for the markets pages' quick sources, with the filings' agent and size cap; null on any failure.</summary>
    public static class MarketsFeeds
    {
        public static async Task<string?> GetAsync(HttpClient http, string url, CancellationToken ct)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("User-Agent", MarketsFilingsFetcher.UserAgent);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return null;
                if (response.Content.Headers.ContentLength > MarketsFilingsFetcher.MaxResponseBytes) return null;
                string text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return text.Length > MarketsFilingsFetcher.MaxResponseBytes ? null : text;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException) { return null; }
        }
    }
}
