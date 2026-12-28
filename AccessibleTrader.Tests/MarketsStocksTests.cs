using System.Net;
using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The stocks and indices pages' prices (MarketsStocks): the S&amp;P 500 fund's move as the heading, the
/// other index funds, the sector funds, the companies, "so far" while regular trading is on and "closed"
/// after, from hand-made answers shaped like Twelve Data's <c>/quote</c> as its documentation shows it
/// (prices as strings, times as numbers). UNVERIFIED against a live answer: no key here (2026-12-28);
/// check the first answer on the server against <see cref="Documented"/>.
/// </summary>
public class MarketsStocksTests
{
    /// <summary>Twelve Data's own example answer, from https://twelvedata.com/docs (quote), 2026-12-28.</summary>
    private const string Documented = """{"symbol":"AAPL","name":"Apple Inc","exchange":"NASDAQ","mic_code":"XNAS","currency":"USD","datetime":"2021-09-16","timestamp":1631772000,"last_quote_at":1631772000,"open":"148.44000","high":"148.96840","low":"147.22099","close":"148.85001","volume":"67903927","previous_close":"149.09000","change":"-0.23999","percent_change":"-0.16097","average_volume":"83571571","is_market_open":false,"fifty_two_week":{"low":"103.10000","high":"157.25999","low_change":"45.75001","high_change":"-8.40999","low_change_percent":"44.37440","high_change_percent":"-5.34800","range":"103.099998 - 157.259995"}}""";

    private const string OutOfCredits = """{"code":429,"message":"You have run out of API credits for the current minute.","status":"error"}""";

    // Monday 28 December 2026, 11:00 a.m. US Eastern: regular trading on.
    private static readonly DateTime Open = new(2026, 12, 28, 16, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime LastQuote = new(2026, 12, 28, 15, 59, 0, DateTimeKind.Utc);
    // Thursday 24 December 2026, 5:00 p.m. US Eastern: after the close.
    private static readonly DateTime AfterClose = new(2026, 12, 24, 22, 0, 0, DateTimeKind.Utc);

    private static string Quote(string symbol, string close, string percent, string date, DateTime lastQuote)
        => $$"""{"symbol":"{{symbol}}","name":"x","exchange":"NYSE","currency":"USD","datetime":"{{date}}","timestamp":{{new DateTimeOffset(lastQuote).ToUnixTimeSeconds()}},"last_quote_at":{{new DateTimeOffset(lastQuote).ToUnixTimeSeconds()}},"close":"{{close}}","percent_change":"{{percent}}","is_market_open":true}""";

    /// <summary>The moves the tests use, by symbol; every other listing is up 0.1%.</summary>
    private static readonly Dictionary<string, string> Moves = new()
    {
        ["SPY"] = "0.81", ["QQQ"] = "1.12", ["DIA"] = "0.40", ["IWM"] = "-0.24",
        ["XLK"] = "1.53", ["XLE"] = "-0.92", ["XLU"] = "-0.31", ["XLRE"] = "0.04",
        ["AAPL"] = "-0.16", ["NVDA"] = "2.3",
        ["GLD"] = "-0.42", ["USO"] = "2.1", ["UNG"] = "-1.38", ["XAU/USD"] = "-1.25878",
    };

    private static string PriceOf(string symbol) => symbol switch { "SPY" => "612.4", "AAPL" => "1234.567", "XAU/USD" => "3587.1736", _ => "100" };

    private static List<MarketsStockQuote> Quotes(DateOnly day, DateTime lastQuote, Func<string, bool>? only = null)
        => MarketsStocks.Listings.Where(l => only?.Invoke(l.Symbol) ?? true)
            .Select(l => MarketsStocks.Read(Quote(l.Symbol, PriceOf(l.Symbol), Moves.GetValueOrDefault(l.Symbol, "0.1"), day.ToString("yyyy-MM-dd"), lastQuote), l.Symbol, out _)!)
            .ToList();

    [Fact]
    public void The_documented_answer_reads_and_errors_others_and_gaps_give_nothing()
    {
        var q = MarketsStocks.Read(Documented, "AAPL", out bool spent)!;
        Assert.False(spent);
        Assert.Equal(("AAPL", 148.85001, -0.16097, new DateOnly(2021, 9, 16)), (q.Symbol, q.Price, q.ChangePercent, q.Day));
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1631772000).UtcDateTime, q.AsOfUtc);

        Assert.Null(MarketsStocks.Read(OutOfCredits, "AAPL", out spent));
        Assert.True(spent);
        Assert.Null(MarketsStocks.Read("""{"code":400,"message":"**symbol** not found: ZZZZ.","status":"error"}""", "ZZZZ", out spent));
        Assert.False(spent);
        Assert.Null(MarketsStocks.Read(Documented, "MSFT", out _));                                     // another symbol
        Assert.Null(MarketsStocks.Read(Documented.Replace("\"close\":\"148.85001\"", "\"close\":null"), "AAPL", out _));
        Assert.Null(MarketsStocks.Read(Documented.Replace("\"percent_change\":\"-0.16097\"", "\"percent_change\":null"), "AAPL", out _));
        Assert.Null(MarketsStocks.Read(Documented.Replace("2021-09-16", "16/09/2021"), "AAPL", out _));
        Assert.Null(MarketsStocks.Read(Documented.Replace("\"close\":\"148.85001\"", "\"close\":\"NaN\""), "AAPL", out _));
        Assert.Null(MarketsStocks.Read("{ not json", "AAPL", out _));
        Assert.Null(MarketsStocks.Read(null, "AAPL", out _));
    }

    [Fact]
    public void While_trading_is_on_stocks_count_the_companies_and_indices_the_funds_so_far_with_the_time()
    {
        var day = new DateOnly(2026, 12, 28);
        var s = MarketsStocks.Build(Quotes(day, LastQuote), Open)!;

        Assert.False(s.Closed);
        Assert.Equal("2026-12-28", s.Day);
        // The stocks page is the companies (Cody: "stocks like apple, tsla, amzn, mstr"), the indices page the funds.
        Assert.Equal("11 of 12 US companies are up so far on 28 December 2026", s.Headline);
        Assert.Equal(new[]
        {
            "The strongest is Nvidia (NVDA), up 2.3%, and the weakest Apple (AAPL), down 0.2%.",
            "Prices as of 10:59 a.m. US Eastern (15:59 UTC) on 28 December 2026, from Twelve Data.",
        }, s.Sentences);
        Assert.Equal("3 of 4 US index funds are up so far on 28 December 2026", s.IndicesHeadline);
        Assert.Equal(new[]
        {
            "The S&P 500 fund (SPY) is up 0.8%, the Nasdaq 100 fund (QQQ) up 1.1%, the Dow Jones fund (DIA) up 0.4% and the Russell 2000 fund (IWM) down 0.2%.",
            "8 of 11 sector funds are up; the strongest is technology (XLK), up 1.5%, and the weakest energy (XLE), down 0.9%.",
            "Prices as of 10:59 a.m. US Eastern (15:59 UTC) on 28 December 2026, from Twelve Data.",
        }, s.IndicesSentences);

        Assert.Equal(new[] { "SPY", "QQQ", "DIA", "IWM" }, s.Funds.Select(r => r.Symbol));
        Assert.Equal(11, s.Sectors.Count);
        Assert.Equal(12, s.Companies.Count);
        Assert.Contains(s.Companies, r => r.Symbol == "MSTR");
        Assert.Equal(new MarketsStockRow("SPY", "S&P 500 fund", "$612.40", "up 0.8%"), s.Funds[0]);
        Assert.Equal(new MarketsStockRow("AAPL", "Apple", "$1,234.57", "down 0.2%"), s.Companies[0]);
        // A move that rounds to nothing is unchanged, and is not counted as up.
        Assert.Equal("unchanged", s.Sectors.Single(r => r.Symbol == "XLRE").Change);
    }

    [Fact]
    public void After_the_close_the_headings_say_closed_and_the_prices_are_the_closing_prices()
    {
        var day = new DateOnly(2026, 12, 24);
        var s = MarketsStocks.Build(Quotes(day, new DateTime(2026, 12, 24, 21, 0, 0, DateTimeKind.Utc)), AfterClose)!;

        Assert.True(s.Closed);
        Assert.Equal("11 of 12 US companies closed up on 24 December 2026", s.Headline);
        Assert.Equal("Prices at the close on 24 December 2026, from Twelve Data.", s.Sentences[^1]);
        Assert.Equal("3 of 4 US index funds closed up on 24 December 2026", s.IndicesHeadline);
        Assert.Equal("The S&P 500 fund (SPY) closed up 0.8%, the Nasdaq 100 fund (QQQ) up 1.1%, the Dow Jones fund (DIA) up 0.4% and the Russell 2000 fund (IWM) down 0.2%.", s.IndicesSentences[0]);
        Assert.StartsWith("8 of 11 sector funds closed up;", s.IndicesSentences[1]);
        Assert.Equal("Prices at the close on 24 December 2026, from Twelve Data.", s.IndicesSentences[^1]);

        // Asked for during trading but for an earlier day (Twelve Data's day ahead of the open): closed too.
        var early = MarketsStocks.Build(Quotes(day, AfterClose), Open)!;
        Assert.True(early.Closed);
        Assert.Equal("11 of 12 US companies closed up on 24 December 2026", early.Headline);
    }

    [Fact]
    public void All_up_or_all_down_say_so_and_one_fund_is_named()
    {
        var day = new DateOnly(2026, 12, 28);
        var up = Quotes(day, LastQuote).Select(q => q with { ChangePercent = Math.Abs(q.ChangePercent) + 0.1 }).ToList();
        Assert.Equal("All 4 US index funds are up so far on 28 December 2026", MarketsStocks.Build(up, Open)!.IndicesHeadline);
        Assert.StartsWith("All 11 sector funds are up;", MarketsStocks.Build(up, Open)!.IndicesSentences[1]);
        Assert.Equal("All 12 US companies are up so far on 28 December 2026", MarketsStocks.Build(up, Open)!.Headline);
        var down = up.Select(q => q with { ChangePercent = -q.ChangePercent }).ToList();
        var downClosed = MarketsStocks.Build(down, new DateTime(2026, 12, 28, 21, 30, 0, DateTimeKind.Utc))!;
        Assert.Equal("All 4 US index funds closed down on 28 December 2026", downClosed.IndicesHeadline);
        Assert.Equal("All 12 US companies closed down on 28 December 2026", downClosed.Headline);

        var alone = MarketsStocks.Build(Quotes(day, LastQuote, s => s == "SPY"), Open)!;
        Assert.Equal("The S&P 500 fund (SPY) is up 0.8% so far on 28 December 2026", alone.IndicesHeadline);
        // No company answered: the stocks page has no heading of its own (it says its hours instead).
        Assert.Null(alone.Headline);
        Assert.Equal(new[] { "Prices as of 10:59 a.m. US Eastern (15:59 UTC) on 28 December 2026, from Twelve Data." }, alone.Sentences);
        Assert.Equal(alone.Sentences, alone.IndicesSentences);
    }

    [Fact]
    public void Commodities_count_the_commodity_funds_and_name_the_strongest_and_weakest()
    {
        var day = new DateOnly(2026, 12, 28);
        var s = MarketsStocks.Build(Quotes(day, LastQuote), Open)!;
        Assert.Equal("4 of 6 commodity funds are up so far on 28 December 2026", s.CommoditiesHeadline);
        Assert.Equal(new[]
        {
            "The strongest is the oil fund (USO), up 2.1%, and the weakest the natural gas fund (UNG), down 1.4%.",
            "Prices as of 10:59 a.m. US Eastern (15:59 UTC) on 28 December 2026, from Twelve Data.",
            "Gold was $3,587.17 a troy ounce at 10:59 a.m. US Eastern (15:59 UTC), down 1.3% on the day.",
        }, s.CommoditiesSentences);
        Assert.Equal(new[] { "GLD", "SLV", "USO", "UNG", "CPER", "DBA" }, s.Commodities.Select(r => r.Symbol));
        Assert.Equal(new MarketsStockRow("GLD", "Gold fund", "$100.00", "down 0.4%"), s.Commodities[0]);
        // The commodity funds are on no other page, and spot gold is in no table (it is not a fund).
        Assert.DoesNotContain(s.Funds.Concat(s.Sectors).Concat(s.Companies), r => s.Commodities.Any(c => c.Symbol == r.Symbol));
        Assert.DoesNotContain(s.Funds.Concat(s.Sectors).Concat(s.Companies).Concat(s.Commodities), r => r.Symbol == "XAU/USD");

        var closed = MarketsStocks.Build(Quotes(day, LastQuote), new DateTime(2026, 12, 28, 21, 30, 0, DateTimeKind.Utc))!;
        Assert.Equal("4 of 6 commodity funds closed up on 28 December 2026", closed.CommoditiesHeadline);

        // One fund is named; none gives no heading and no sentences (the page then leads with oil or its hours).
        var gold = MarketsStocks.Build(Quotes(day, LastQuote, x => x is "SPY" or "GLD"), Open)!;
        Assert.Equal("The gold fund (GLD) is down 0.4% so far on 28 December 2026", gold.CommoditiesHeadline);
        Assert.Equal(new[] { "Prices as of 10:59 a.m. US Eastern (15:59 UTC) on 28 December 2026, from Twelve Data." }, gold.CommoditiesSentences);
        var none = MarketsStocks.Build(Quotes(day, LastQuote, x => x == "SPY"), Open)!;
        Assert.Null(none.CommoditiesHeadline);
        Assert.Empty(none.CommoditiesSentences);
        Assert.Empty(none.Commodities);
    }

    /// <summary>Twelve Data's answer for spot gold on the free plan, live 2026-12-28 (prices cut to the fields read).</summary>
    private const string LiveGold = """{"symbol":"XAU/USD","name":"Gold Spot / US Dollar","exchange":"Physical Currency","datetime":"2026-12-28","timestamp":1798401600,"last_quote_at":1798483080,"close":"3587.1736","percent_change":"-1.25878","is_market_open":true}""";

    [Fact]
    public void Spot_gold_follows_the_commodity_funds_at_its_own_time_and_day_and_never_from_an_older_day()
    {
        var day = new DateOnly(2026, 12, 28);
        var live = MarketsStocks.Read(LiveGold, "XAU/USD", out _)!;
        Assert.Equal((3587.1736, -1.25878, day), (live.Price, live.ChangePercent, live.Day));
        var funds = Quotes(day, LastQuote, x => x != "XAU/USD");
        var s = MarketsStocks.Build(funds.Append(live).ToList(), Open)!;
        Assert.Equal("Gold was $3,587.17 a troy ounce at 1:38 p.m. US Eastern (18:38 UTC), down 1.3% on the day.", s.CommoditiesSentences[^1]);
        Assert.Equal(3, s.CommoditiesSentences.Count);
        // After the funds close it is still "was ... at" its own time, never "closed".
        var after = MarketsStocks.Build(funds.Append(live).ToList(), new DateTime(2026, 12, 28, 21, 30, 0, DateTimeKind.Utc))!;
        Assert.Equal(s.CommoditiesSentences[^1], after.CommoditiesSentences[^1]);

        // Monday morning before the US open: the funds' day is Thursday's, gold's Monday's, and it says so.
        var thursday = new DateOnly(2026, 12, 24);
        var monday = MarketsStocks.Build(Quotes(thursday, AfterClose, x => x != "XAU/USD").Append(live).ToList(), new DateTime(2026, 12, 28, 13, 0, 0, DateTimeKind.Utc))!;
        Assert.Equal("Gold was $3,587.17 a troy ounce at 1:38 p.m. US Eastern (18:38 UTC) on 28 December 2026, down 1.3% on the day.", monday.CommoditiesSentences[^1]);

        // Gold kept from an older check than the funds' day is left out; with no answer at all there is no sentence.
        var old = MarketsStocks.Build(funds.Append(live with { Day = day.AddDays(-4) }).ToList(), Open)!;
        Assert.DoesNotContain(old.CommoditiesSentences, x => x.Contains("Gold was", StringComparison.Ordinal));
        Assert.Equal(2, old.CommoditiesSentences.Count);
        Assert.DoesNotContain(MarketsStocks.Build(funds, Open)!.CommoditiesSentences, x => x.Contains("Gold was", StringComparison.Ordinal));
    }

    [Fact]
    public void Without_the_SP_500_fund_there_is_nothing_and_a_row_from_another_day_is_left_out()
    {
        var day = new DateOnly(2026, 12, 28);
        Assert.Null(MarketsStocks.Build(Quotes(day, LastQuote, s => s != "SPY"), Open));

        var mixed = Quotes(day, LastQuote, s => s != "NVDA").Concat(Quotes(day.AddDays(-4), AfterClose, s => s == "NVDA")).ToList();
        var s = MarketsStocks.Build(mixed, Open)!;
        Assert.DoesNotContain(s.Companies, r => r.Symbol == "NVDA");
        Assert.Equal(11, s.Companies.Count);
    }

    // ---- The fetch ----

    private sealed class Answer(Func<HttpRequestMessage, string?> respond) : HttpMessageHandler
    {
        public readonly List<Uri> Asked = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (Asked) Asked.Add(request.RequestUri!);
            string? body = respond(request);
            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    private static string SymbolOf(HttpRequestMessage r) => System.Web.HttpUtility.ParseQueryString(r.RequestUri!.Query)["symbol"]!;

    private static string Today(HttpRequestMessage r)
    {
        string symbol = SymbolOf(r);
        return Quote(symbol, PriceOf(symbol), Moves.GetValueOrDefault(symbol, "0.1"), "2026-12-28", LastQuote);
    }

    [Fact]
    public async Task A_check_asks_for_each_symbol_once_a_quarter_minute_apart_with_the_key()
    {
        var answer = new Answer(Today);
        var pauses = new List<TimeSpan>();
        var (quotes, fresh, lead) = await MarketsStocksFetcher.FetchAsync(new HttpClient(answer), "k&e y", Array.Empty<MarketsStockQuote>(), null,
            CancellationToken.None, (t, _) => { pauses.Add(t); return Task.CompletedTask; });

        Assert.True(lead);
        Assert.Equal(34, fresh);
        Assert.Equal(MarketsStocks.Listings.Select(l => l.Symbol), quotes.Select(q => q.Symbol));
        Assert.Equal(MarketsStocks.Listings.Select(l => l.Symbol), answer.Asked.Select(u => System.Web.HttpUtility.ParseQueryString(u.Query)["symbol"]));
        Assert.All(answer.Asked, u => Assert.Equal("https://api.twelvedata.com/quote", u.GetLeftPart(UriPartial.Path)));
        Assert.All(answer.Asked, u => Assert.Equal("k&e y", System.Web.HttpUtility.ParseQueryString(u.Query)["apikey"]));
        // Four a minute at most: half of the free key's eight, the rest for the terminal's charts.
        Assert.Equal(Enumerable.Repeat(TimeSpan.FromSeconds(15), 33), pauses);
    }

    [Fact]
    public async Task Each_request_waits_on_the_shared_Twelve_Data_budget()
    {
        var answer = new Answer(Today);
        var budget = new AccessibleTrader.Sdk.Services.RateLimiter(2, TimeSpan.FromHours(1));   // the terminal has had the rest
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MarketsStocksFetcher.FetchAsync(new HttpClient(answer), "key",
            Array.Empty<MarketsStockQuote>(), budget, cts.Token, (_, _) => Task.CompletedTask));
        Assert.Equal(2, answer.Asked.Count);
    }

    [Fact]
    public async Task Out_of_credits_or_no_answer_stops_the_check_and_the_rest_keep_their_old_prices()
    {
        var old = Quotes(new DateOnly(2026, 12, 28), LastQuote).Select(q => q with { Price = 1 }).ToList();
        foreach (Func<HttpRequestMessage, string?> stop in new Func<HttpRequestMessage, string?>[] { _ => OutOfCredits, _ => null })
        {
            var answer = new Answer(r => SymbolOf(r) is "SPY" or "QQQ" ? Today(r) : stop(r));
            var (quotes, fresh, lead) = await MarketsStocksFetcher.FetchAsync(new HttpClient(answer), "key", old, null,
                CancellationToken.None, (_, _) => Task.CompletedTask);
            Assert.True(lead);
            Assert.Equal(2, fresh);
            Assert.Equal(3, answer.Asked.Count);                                         // SPY, QQQ, then DIA stopped it
            Assert.Equal(612.4, quotes.Single(q => q.Symbol == "SPY").Price);
            Assert.Equal(1, quotes.Single(q => q.Symbol == "DIA").Price);
            Assert.Equal(34, quotes.Count);
        }

        // A symbol Twelve Data does not know is passed over, not a reason to stop.
        var unknown = new Answer(r => SymbolOf(r) == "XLB" ? """{"code":404,"message":"not found","status":"error"}""" : Today(r));
        var all = await MarketsStocksFetcher.FetchAsync(new HttpClient(unknown), "key", Array.Empty<MarketsStockQuote>(), null,
            CancellationToken.None, (_, _) => Task.CompletedTask);
        Assert.Equal((33, 34), (all.Fresh, unknown.Asked.Count));

        // Without the S&P 500 fund the caller saves nothing.
        var noLead = await MarketsStocksFetcher.FetchAsync(new HttpClient(new Answer(r => SymbolOf(r) == "SPY" ? OutOfCredits : Today(r))), "key",
            Array.Empty<MarketsStockQuote>(), null, CancellationToken.None, (_, _) => Task.CompletedTask);
        Assert.False(noLead.LeadAnswered);
    }

    [Fact]
    public void Regular_trading_and_the_last_close_follow_the_exchange_clock_and_holidays()
    {
        Assert.True(MarketsMarketPages.StocksRegularOpen(Open));
        Assert.False(MarketsMarketPages.StocksRegularOpen(new DateTime(2026, 12, 28, 14, 29, 0, DateTimeKind.Utc)));   // 9:29 a.m.
        Assert.True(MarketsMarketPages.StocksRegularOpen(new DateTime(2026, 12, 28, 14, 30, 0, DateTimeKind.Utc)));
        Assert.False(MarketsMarketPages.StocksRegularOpen(new DateTime(2026, 12, 28, 21, 0, 0, DateTimeKind.Utc)));    // 4:00 p.m.
        Assert.False(MarketsMarketPages.StocksRegularOpen(new DateTime(2026, 12, 25, 16, 0, 0, DateTimeKind.Utc)));    // Christmas
        Assert.False(MarketsMarketPages.StocksRegularOpen(new DateTime(2026, 12, 27, 16, 0, 0, DateTimeKind.Utc)));    // Sunday

        // Monday morning before the open: the last close was Thursday 24 December (Friday was Christmas).
        Assert.Equal(new DateTime(2026, 12, 24, 21, 0, 0, DateTimeKind.Utc),
            MarketsMarketPages.LastRegularClose(new DateTime(2026, 12, 28, 13, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateTime(2026, 12, 28, 21, 0, 0, DateTimeKind.Utc),
            MarketsMarketPages.LastRegularClose(new DateTime(2026, 12, 28, 21, 0, 0, DateTimeKind.Utc)));
        // Summer time: the close is 20:00 UTC.
        Assert.Equal(new DateTime(2026, 7, 1, 20, 0, 0, DateTimeKind.Utc),
            MarketsMarketPages.LastRegularClose(new DateTime(2026, 7, 1, 23, 0, 0, DateTimeKind.Utc)));
    }
}
