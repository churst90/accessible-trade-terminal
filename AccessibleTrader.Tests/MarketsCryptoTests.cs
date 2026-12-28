using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The crypto page's summary (MarketsCrypto): bitcoin's move as the heading, the altcoins' move, the
/// dominance, the market's total, the supply, the top coins and the Fear and Greed Index, from
/// hand-made answers shaped like CoinLore's and alternative.me's (numbers as strings, as they send).
/// </summary>
public class MarketsCryptoTests
{
    private const string Global = """[{"coins_count":14000,"total_mcap":1757000000000,"total_volume":90000000000,"btc_d":"54.91","eth_d":"10.70","mcap_change":"-1.67"}]""";

    private static string Coin(int rank, string id, string symbol, string name, string price, string change, string cap,
        string priceBtc = "0.01", string csupply = "1000", string msupply = "")
        => $$"""{"id":"{{rank}}","symbol":"{{symbol}}","name":"{{name}}","nameid":"{{id}}","rank":{{rank}},"price_usd":"{{price}}","percent_change_24h":"{{change}}","price_btc":"{{priceBtc}}","market_cap_usd":"{{cap}}","csupply":"{{csupply}}","msupply":"{{msupply}}"}""";

    private static string Tickers(params string[] coins) => $$$"""{"data":[{{{string.Join(",", coins)}}}],"info":{"coins_num":14000,"time":1798459200}}""";

    private static readonly string[] Coins =
    {
        Coin(1, "bitcoin", "BTC", "Bitcoin", "48321.08", "-2.96", "965000000000", "1", "19970852", "21000000"),
        // Altcoins: 200 billion down 4%, 100 billion up 2%, by size: (192.0 + 102.0) / (200 + 100) ... see below.
        Coin(2, "ethereum", "ETH", "Ethereum", "1536.07", "-4.00", "192000000000"),
        Coin(3, "tether", "USDT", "Tether", "1.0001", "0.01", "150000000000"),
        Coin(4, "usd-coin", "USDC", "USD Coin", "0.9999", "-0.01", "60000000000"),
        Coin(5, "solana", "SOL", "Solana", "120.5", "2.00", "102000000000"),
        Coin(6, "dai", "DAI", "Dai", "1.00", "0.00", "5000000000"),
        Coin(7, "wrapped-bitcoin", "WBTC", "Wrapped Bitcoin", "48300", "-2.90", "4000000000", "0.9996"),
        Coin(8, "dogecoin", "DOGE", "Dogecoin", "0.24812", "0.00", "36000000000"),
        Coin(9, "pepe", "PEPE", "Pepe", "0.0000123", "5.5", "5000000000"),
    };

    private const string FearGreed = """{"name":"Fear and Greed Index","data":[{"value":"13","value_classification":"Extreme Fear","timestamp":"1798416000"}]}""";

    private static readonly DateTime Fetched = new(2026, 12, 28, 12, 5, 0, DateTimeKind.Utc);

    [Fact]
    public void Bitcoin_leads_then_the_altcoins_dominance_total_and_supply()
    {
        var summary = MarketsCrypto.Build(Global, Tickers(Coins), FearGreed, Fetched)!;
        Assert.Equal("Bitcoin is down 3.0% over 24 hours, at $48,321", summary.Headline);
        // Altcoins without bitcoin, the dollar coins and wrapped bitcoin: ETH 192 billion now (200 before),
        // SOL 102 (100), DOGE 36 (36), PEPE 5 (5/1.055): 335 now against 340.74 before, down 1.7%.
        Assert.Equal(new[]
        {
            "Altcoins are down 1.7% over 24 hours: the 4 biggest coins after bitcoin, weighted by their market value, leaving out coins pegged to the US dollar.",
            "Bitcoin dominance is 54.9%: bitcoin's share of the value of all crypto. Ethereum's share is 10.7%.",
            "All crypto together is worth $1.76 trillion, down 1.7% over 24 hours.",
            "19.97 million of the 21 million bitcoin there will ever be have been mined.",
        }, summary.Sentences);
        // CoinLore's own time (12:00), not the fetch's (12:05).
        Assert.Equal(new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc), summary.AsOfUtc);
    }

    [Fact]
    public void The_table_is_the_biggest_coins_without_the_dollar_coins_or_wrapped_bitcoin()
    {
        var summary = MarketsCrypto.Build(Global, Tickers(Coins), FearGreed, Fetched)!;
        Assert.Equal(new[]
        {
            new MarketsCryptoCoin("Bitcoin", "BTC", "$48,321", "down 3.0%", "$965.0 billion"),
            new MarketsCryptoCoin("Ethereum", "ETH", "$1,536", "down 4.0%", "$192.0 billion"),
            new MarketsCryptoCoin("Solana", "SOL", "$120.50", "up 2.0%", "$102.0 billion"),
            new MarketsCryptoCoin("Dogecoin", "DOGE", "$0.2481", "unchanged", "$36.0 billion"),
            new MarketsCryptoCoin("Pepe", "PEPE", "$0.0000123", "up 5.5%", "$5.0 billion"),
        }, summary.Top);
        var many = Enumerable.Range(10, 20).Select(r => Coin(r, "coin" + r, "C" + r, "Coin " + r, "2", "1", "1000000000"));
        Assert.Equal(MarketsCrypto.TopCount, MarketsCrypto.Build(Global, Tickers(Coins.Concat(many).ToArray()), null, Fetched)!.Top.Count);
    }

    [Fact]
    public void The_Fear_and_Greed_Index_is_a_sentence_with_its_own_day_and_is_left_out_when_missing_or_odd()
    {
        var summary = MarketsCrypto.Build(Global, Tickers(Coins), FearGreed, Fetched)!;
        Assert.Equal("The Fear and Greed Index for 28 December 2026 is 13/100, extreme fear.", summary.FearGreed);
        Assert.Equal("2026-12-28", summary.FearGreedDate);
        Assert.Equal((null, null), MarketsCrypto.FearGreed(null));
        Assert.Equal((null, null), MarketsCrypto.FearGreed("""{"data":[{"value":"130","value_classification":"Greed","timestamp":"1798416000"}]}"""));
        Assert.Equal((null, null), MarketsCrypto.FearGreed("not json"));
        // No day from the publisher: the reading still stands, without one.
        Assert.Equal(("The Fear and Greed Index is 55/100, greed.", null),
            MarketsCrypto.FearGreed("""{"data":[{"value":"55","value_classification":"Greed"}]}"""));
        var noIndex = MarketsCrypto.Build(Global, Tickers(Coins), "<html>", Fetched)!;
        Assert.Null(noIndex.FearGreed);
        Assert.Equal(summary.Headline, noIndex.Headline);
    }

    [Fact]
    public void No_bitcoin_or_no_market_total_gives_nothing_so_the_old_summary_stays()
    {
        Assert.Null(MarketsCrypto.Build(Global, Tickers(Coins.Skip(1).ToArray()), FearGreed, Fetched));
        Assert.Null(MarketsCrypto.Build("[]", Tickers(Coins), FearGreed, Fetched));
        Assert.Null(MarketsCrypto.Build("""[{"total_mcap":""}]""", Tickers(Coins), FearGreed, Fetched));
        Assert.Null(MarketsCrypto.Build("<html>", Tickers(Coins), FearGreed, Fetched));
        Assert.Null(MarketsCrypto.Build(Global, "{}", FearGreed, Fetched));
        // A coin calling itself BTC is not bitcoin.
        Assert.Null(MarketsCrypto.Build(Global, Tickers(Coin(1, "bitcoin-fake", "BTC", "Fake", "1", "1", "1")), FearGreed, Fetched));
    }

    [Theory]
    [InlineData(48321.08, "$48,321")]
    [InlineData(1536.074, "$1,536")]
    [InlineData(999.994, "$999.99")]
    [InlineData(1.0, "$1.00")]
    [InlineData(0.24812, "$0.2481")]
    [InlineData(0.0000123, "$0.0000123")]
    public void Prices_keep_the_digits_that_matter(double price, string words) => Assert.Equal(words, MarketsCrypto.Dollars(price));

    [Fact]
    public void Moves_and_market_values_in_words()
    {
        Assert.Equal("up 2.1%", MarketsCrypto.Move(2.06));
        Assert.Equal("down 3.0%", MarketsCrypto.Move(-2.96));
        Assert.Equal("unchanged", MarketsCrypto.Move(-0.04));
        Assert.Equal("$1.76 trillion", MarketsCrypto.Big(1.757e12));
        Assert.Equal("$965.0 billion", MarketsCrypto.Big(9.65e11));
        Assert.Equal("$812.4 million", MarketsCrypto.Big(8.124e8));
        Assert.True(MarketsCrypto.IsDollarCoin("USDe"));
        Assert.True(MarketsCrypto.IsDollarCoin("DAI"));
        Assert.False(MarketsCrypto.IsDollarCoin("ETH"));
    }

    [Fact]
    public async Task A_check_asks_CoinLore_then_alternative_me_one_at_a_time_with_a_contact_and_a_pause()
    {
        var asked = new List<string>();
        var pauses = new List<TimeSpan>();
        var http = new HttpClient(new Answer(r =>
        {
            asked.Add(r.RequestUri!.ToString());
            Assert.Contains("support@accessibletrader.com", r.Headers.UserAgent.ToString());
            return r.RequestUri!.Host switch
            {
                "api.alternative.me" => FearGreed,
                _ when r.RequestUri.AbsolutePath.Contains("global") => Global,
                _ => Tickers(Coins),
            };
        }));
        var summary = await MarketsCryptoFetcher.FetchAsync(http, Fetched, CancellationToken.None, (t, _) => { pauses.Add(t); return Task.CompletedTask; });
        Assert.NotNull(summary);
        Assert.Equal(new[] { MarketsCrypto.GlobalUrl, MarketsCrypto.TickersUrl, MarketsCrypto.FearGreedUrl }, asked);
        Assert.Equal(new[] { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1) }, pauses);

        // CoinLore failing: nothing, and alternative.me is not asked.
        asked.Clear();
        var failing = new HttpClient(new Answer(r => { asked.Add(r.RequestUri!.ToString()); return null; }));
        Assert.Null(await MarketsCryptoFetcher.FetchAsync(failing, Fetched, CancellationToken.None, (_, _) => Task.CompletedTask));
        Assert.Equal(new[] { MarketsCrypto.GlobalUrl }, asked);
    }

    /// <summary>Answers each request with the text <c>answer</c> gives, or a 503 for null.</summary>
    internal sealed class Answer(Func<HttpRequestMessage, string?> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(answer(request) is { } text
                ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(text) }
                : new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));
    }
}
