using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// Each market page's headlines (MarketsNews): RSS read safely, titles kept as published, links only on
/// the publisher's own hosts, summaries as short plain text, newest first, each story once per page, and
/// a failed feed keeping its old items. The feeds here are hand-made in the shape each publisher's feed
/// had on 2026-12-28 (the samples themselves are the publishers' and are not committed).
/// </summary>
public class MarketsNewsTests
{
    private static MarketsNewsSource Fed => MarketsNews.Sources.Single(s => s.Id == "fed");
    private static MarketsNewsSource Ecb => MarketsNews.Sources.Single(s => s.Id == "ecb");

    private static MarketsNewsSource Bea => MarketsNews.Sources.Single(s => s.Id == "bea");
    private static MarketsNewsSource CoinDesk => MarketsNews.Sources.Single(s => s.Id == "coindesk");

    private static string Rss(params (string Title, string Link, string Date)[] items)
        => "<?xml version=\"1.0\" encoding=\"utf-8\"?><rss version=\"2.0\"><channel><title>Press</title>"
            + string.Concat(items.Select(i => $"<item><title>{i.Title}</title><link><![CDATA[{i.Link}]]></link><pubDate>{i.Date}</pubDate></item>"))
            + "</channel></rss>";

    /// <summary>One item with a description, as CDATA the way BEA and Cointelegraph send HTML.</summary>
    private static string Described(string title, string description, string link = "https://www.coindesk.com/markets/2026/12/28/a", string date = "Mon, 28 Dec 2026 10:20:49 +0000")
        => "<?xml version=\"1.0\" encoding=\"utf-8\"?><rss version=\"2.0\"><channel><title>News</title>"
            + $"<item><title>{title}</title><link>{link}</link><description><![CDATA[{description}]]></description><pubDate>{date}</pubDate></item>"
            + "</channel></rss>";

    private static MarketsNewsItem Item(string source, string market, string title, string url, int hour)
        => new(source, title, url, new DateTime(2026, 12, 28, hour, 0, 0, DateTimeKind.Utc), "28 December 2026", "", market, source);

    [Fact]
    public void Headlines_are_newest_first_trimmed_dated_and_capped()
    {
        var items = MarketsNews.Parse(Fed, Rss(
            ("Federal Reserve issues FOMC statement", "https://www.federalreserve.gov/newsevents/pressreleases/monetary20261209a.htm", "Wed, 9 Dec 2026 19:00:00 GMT"),
            ("  Minutes of the Federal Open Market Committee,\n   November 3-4, 2026 ", "https://www.federalreserve.gov/newsevents/pressreleases/monetary20261124a.htm", "Tue, 24 Nov 2026 19:00:00 GMT"),
            ("Older 1", "https://www.federalreserve.gov/a.htm", "Mon, 2 Nov 2026 19:00:00 GMT"),
            ("Older 2", "https://www.federalreserve.gov/b.htm", "Sun, 1 Nov 2026 19:00:00 GMT"),
            ("Newest", "https://www.federalreserve.gov/c.htm", "Thu, 10 Dec 2026 01:30:00 GMT"),
            ("Oldest", "https://www.federalreserve.gov/d.htm", "Sat, 31 Oct 2026 19:00:00 GMT")))!;
        Assert.Equal(new[] { "Newest", "Federal Reserve issues FOMC statement", "Minutes of the Federal Open Market Committee, November 3-4, 2026", "Older 1", "Older 2" },
            items.Select(i => i.Title));
        Assert.Equal(MarketsNews.PerSource, items.Count);
        Assert.Equal(new MarketsNewsItem("fed", "Federal Reserve issues FOMC statement",
            "https://www.federalreserve.gov/newsevents/pressreleases/monetary20261209a.htm",
            new DateTime(2026, 12, 9, 19, 0, 0, DateTimeKind.Utc), "9 December 2026", "", "bonds", "Federal Reserve Board"), items[1]);
    }

    [Fact]
    public void The_ECBs_doubled_slash_is_mended_and_its_time_zone_read()
    {
        var item = MarketsNews.Parse(Ecb, Rss((" Monetary policy decisions", "https://www.ecb.europa.eu//press/pr/date/2026/html/ecb.mp261217.en.html", "Thu, 17 Dec 2026 14:15:00 +0100")))!.Single();
        Assert.Equal("Monetary policy decisions", item.Title);
        Assert.Equal("https://www.ecb.europa.eu/press/pr/date/2026/html/ecb.mp261217.en.html", item.Url);
        Assert.Equal(new DateTime(2026, 12, 17, 13, 15, 0, DateTimeKind.Utc), item.PublishedUtc);
    }

    [Theory]
    [InlineData("https://evil.example/press.html")]
    [InlineData("http://www.federalreserve.gov/press.html")]
    [InlineData("https://www.federalreserve.gov.evil.example/press.html")]
    [InlineData("https://user@www.federalreserve.gov/press.html")]
    [InlineData("https://www.federalreserve.gov:8443/press.html")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/press.html")]
    public void A_link_off_the_publishers_own_host_is_never_shown(string link)
    {
        Assert.Null(MarketsNews.Link(link, Fed.Hosts));
        Assert.Empty(MarketsNews.Parse(Fed, Rss(("Title", link, "Wed, 9 Dec 2026 19:00:00 GMT")))!);
    }

    [Fact]
    public void A_feed_that_is_not_RSS_or_carries_a_DTD_gives_nothing()
    {
        Assert.Null(MarketsNews.Parse(Fed, "<html><body>Down for maintenance</body></html>"));
        Assert.Null(MarketsNews.Parse(Fed, "not xml"));
        Assert.Null(MarketsNews.Parse(Fed, "<?xml version=\"1.0\"?><!DOCTYPE rss [<!ENTITY x \"boom\">]><rss><channel><item><title>&x;</title></item></channel></rss>"));
        // An item without a title or a date is skipped, not the feed.
        Assert.Empty(MarketsNews.Parse(Fed, Rss(("", "https://www.federalreserve.gov/a.htm", "Wed, 9 Dec 2026 19:00:00 GMT"), ("T", "https://www.federalreserve.gov/a.htm", "someday")))!);
    }

    [Fact]
    public async Task A_check_asks_each_feed_a_second_apart_and_a_failed_feed_keeps_its_old_items()
    {
        var old = new[]
        {
            new MarketsNewsItem("fed", "Old Fed", "https://www.federalreserve.gov/old.htm", new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), "1 November 2026"),
            new MarketsNewsItem("ecb", "Old ECB", "https://www.ecb.europa.eu/old.html", new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), "1 November 2026"),
        };
        var asked = new List<string>();
        var pauses = new List<TimeSpan>();
        var http = new HttpClient(new MarketsCryptoTests.Answer(r =>
        {
            asked.Add(r.RequestUri!.ToString());
            Assert.Contains("support@accessibletrader.com", r.Headers.UserAgent.ToString());
            return r.RequestUri.Host == "www.federalreserve.gov"
                ? Rss(("New Fed", "https://www.federalreserve.gov/new.htm", "Wed, 9 Dec 2026 19:00:00 GMT"))
                : null;
        }));
        var result = await MarketsNewsFetcher.FetchAsync(http, old, CancellationToken.None, pause: (t, _) => { pauses.Add(t); return Task.CompletedTask; });
        int count = MarketsNews.Sources.Count;
        Assert.Equal(MarketsNews.Sources.Select(s => s.FeedUrl), asked);
        Assert.Equal(Enumerable.Repeat(TimeSpan.FromSeconds(1), count - 1), pauses);
        Assert.Equal((1, count), (result.Answered, result.Asked));
        Assert.Equal(new[] { "New Fed", "Old ECB" }, result.Items.Select(i => i.Title));
        // An item saved before its source had a market takes the source's market and name.
        Assert.Equal(("bonds", "European Central Bank"), (result.Items[1].Market, result.Items[1].SourceName));
    }

    [Fact]
    public async Task FXStreets_gold_silver_and_oil_stories_go_to_commodities_by_whole_words_in_the_title_five_for_each_market()
    {
        var fx = MarketsNews.Sources.Single(s => s.Id == "fxstreet-news");
        string Link(int i) => $"https://www.fxstreet.com/news/story-{i}";
        string Day(int hour) => $"Mon, 28 Dec 2026 {hour:00}:00:00 +0000";
        // Titles as FXStreet wrote them on 2026-12-28, and ones the words must not catch.
        var items = MarketsNews.Parse(fx, Rss(
            ("Gold Price Forecast: XAU/USD holds near record high", Link(1), Day(20)),
            ("Silver Price Forecast: XAG/USD slips", Link(2), Day(19)),
            ("WTI rallies as crude stocks fall", Link(3), Day(18)),
            ("Natural gas jumps on cold weather", Link(4), Day(17)),
            ("OPEC+ keeps output steady", Link(5), Day(16)),
            ("Copper climbs", Link(6), Day(15)),
            ("Goldman Sachs sees EUR/USD higher", Link(7), Day(14)),
            ("USD/JPY: markets boil over yen", Link(8), Day(13)),
            ("EUR/USD steady ahead of US data", Link(9), Day(12))))!;
        Assert.Equal(new[] { "Gold Price Forecast: XAU/USD holds near record high", "Silver Price Forecast: XAG/USD slips", "WTI rallies as crude stocks fall",
                "Natural gas jumps on cold weather", "OPEC+ keeps output steady" },
            items.Where(i => i.Market == "commodities").Select(i => i.Title));
        Assert.Equal(new[] { "Goldman Sachs sees EUR/USD higher", "USD/JPY: markets boil over yen", "EUR/USD steady ahead of US data" },
            items.Where(i => i.Market == "forex").Select(i => i.Title));
        Assert.All(items, i => Assert.Equal("FXStreet", i.SourceName));
        // Five for each market: the sixth commodities story (copper, the oldest) is left out, not a forex one.
        Assert.DoesNotContain(items, i => i.Title == "Copper climbs");
        // Only the title decides: a currency story whose summary names oil stays on forex.
        Assert.Equal("forex", MarketsNews.Parse(fx, Described("USD/CAD edges lower", "Oil prices weigh on the Canadian dollar.", Link(12)))!.Single().Market);
        // Each word on its own is enough: gold, silver and oil with no symbol beside them.
        Assert.Equal("commodities", MarketsNews.MarketOf(fx, "Gold slips as the dollar firms"));
        Assert.Equal("commodities", MarketsNews.MarketOf(fx, "Silver lags"));
        Assert.Equal("commodities", MarketsNews.MarketOf(fx, "Oil steadies"));
        // A source with no split keeps its own market.
        Assert.Equal("crypto", MarketsNews.MarketOf(CoinDesk, "Gold-backed tokens grow"));

        // A failed FXStreet feed keeps its old items, each in the market its title puts it in.
        var old = new[]
        {
            Item("fxstreet-news", "forex", "Gold Price Forecast: XAU/USD falls", Link(10), 9),
            Item("fxstreet-news", "forex", "EUR/USD falls", Link(11), 8),
        };
        var http = new HttpClient(new MarketsCryptoTests.Answer(_ => null));
        var kept = (await MarketsNewsFetcher.FetchAsync(http, old, CancellationToken.None, pause: (_, _) => Task.CompletedTask)).Items;
        Assert.Equal(new[] { ("Gold Price Forecast: XAU/USD falls", "commodities"), ("EUR/USD falls", "forex") }, kept.Select(i => (i.Title, i.Market)));
        Assert.Equal(new[] { "Gold Price Forecast: XAU/USD falls" }, MarketsNews.ByMarket(kept)["commodities"].Select(i => i.Title));
    }

    [Fact]
    public void Every_market_page_has_feeds_and_stocks_reads_one_for_each_company_it_prices()
    {
        Assert.Equal(new[] { "stocks", "crypto", "forex", "commodities", "bonds", "indices", "macro" }, MarketsNews.Markets);
        Assert.All(MarketsNews.Markets, m => Assert.Contains(MarketsNews.Sources, s => s.Market == m || s.Split?.Market == m));
        Assert.All(MarketsNews.Sources, s => Assert.Contains(s.Market, MarketsNews.Markets));
        Assert.All(MarketsNews.Sources.Where(s => s.Split is not null), s => Assert.Contains(s.Split!.Value.Market, MarketsNews.Markets));
        // Commodities are FXStreet's gold, silver and oil stories.
        Assert.Equal(new[] { "fxstreet-news", "fxstreet-analysis" }, MarketsNews.Sources.Where(s => s.Split?.Market == "commodities").Select(s => s.Id));
        Assert.Equal(MarketsNews.Sources.Count, MarketsNews.Sources.Select(s => s.Id).Distinct().Count());
        Assert.All(MarketsNews.Sources, s => Assert.All(s.Hosts, h => Assert.Equal(h, new Uri("https://" + h).Host)));
        var yahoo = MarketsNews.Sources.Where(s => s.Market == "stocks").ToList();
        Assert.Equal(MarketsStocks.Listings.Where(l => l.Group == MarketsStocks.Company).Select(l => l.Symbol),
            yahoo.Select(s => System.Web.HttpUtility.ParseQueryString(new Uri(s.FeedUrl).Query)["s"]));
        Assert.All(yahoo, s => Assert.Equal(new[] { "finance.yahoo.com" }, s.Hosts));
    }

    [Fact]
    public void A_summary_is_plain_text_without_the_footer_and_never_just_the_title()
    {
        var item = MarketsNews.Parse(CoinDesk, Described("Bitcoin &amp; ether fall",
            "<p>Bitcoin fell <strong>3%</strong> &amp; ether 5%.</p><script>alert(1)</script>\n  <img src=\"x.png\"/>"
            + "<p>The post <a href=\"https://www.coindesk.com/a\">Bitcoin falls</a> appeared first on CoinDesk.</p>"))!.Single();
        Assert.Equal("Bitcoin & ether fall", item.Title);
        Assert.Equal("Bitcoin fell 3% & ether 5%.", item.Summary);
        Assert.Equal(("crypto", "CoinDesk"), (item.Market, item.SourceName));

        Assert.Equal("", MarketsNews.Parse(CoinDesk, Described("Bitcoin falls", " Bitcoin falls. "))!.Single().Summary);
        Assert.Equal("", MarketsNews.Parse(CoinDesk, Described("Bitcoin falls", "<p> </p>"))!.Single().Summary);
        Assert.Equal("", MarketsNews.Parse(CoinDesk, Rss(("Bitcoin falls", "https://www.coindesk.com/a", "Mon, 28 Dec 2026 10:20:49 +0000")))!.Single().Summary);
    }

    [Fact]
    public void A_long_summary_ends_at_its_last_whole_sentence_or_else_at_a_word_with_an_ellipsis()
    {
        string first = "Personal income increased $94.3 billion (0.3 percent at a monthly rate) in November, according to estimates released today by the U.S. Bureau of Economic Analysis.";
        string second = "Disposable personal income increased $80.1 billion and personal consumption expenditures increased $110.2 billion, the bureau said in its release on Wednesday morning in Washington.";
        Assert.True(first.Length > MarketsNews.SummaryLength / 2 && first.Length + 1 + second.Length > MarketsNews.SummaryLength);
        Assert.Equal(first, MarketsNews.Summary($"<p>{first} {second}</p>", "Personal Income and Outlays, November 2026"));

        // No full stop to end at: cut at a word, a comma before it dropped.
        string words = string.Join(" ", Enumerable.Repeat("bitcoin rallied, then", 30));
        string cut = MarketsNews.Summary(words, "Bitcoin");
        Assert.Matches(@"(bitcoin|rallied|then)\u2026$", cut);
        Assert.InRange(cut.Length, MarketsNews.SummaryLength / 2, MarketsNews.SummaryLength + 1);
        Assert.StartsWith(cut[..^1], words);

        string shortOne = "Short and whole.";
        Assert.Equal(shortOne, MarketsNews.Summary(shortOne, "Title"));
    }

    [Fact]
    public void A_publishers_credits_and_links_are_dropped_and_a_summary_it_cut_short_says_so()
    {
        // Wording from the 2026-12-28 feeds.
        Assert.Equal("Personal income increased 0.3 percent in November.", MarketsNews.Summary("<p>Personal income increased 0.3 percent in November.</p> <a href=\"https://www.bea.gov/x\">Full Text</a>", "Personal Income"));
        Assert.Equal("Strategy Inc. ended an eight-week streak of Bitcoin purchases on Monday.",
            MarketsNews.Summary("Investing.com -- Strategy Inc. ended an eight-week streak of Bitcoin purchases on Monday.", "Strategy pauses"));
        Assert.Equal("Defiance ETFs today announced a new fund.",
            MarketsNews.Summary("CHICAGO, MILWAUKEE and NEW YORK, Dec. 28, 2026 /PRNewswire/ -- Defiance ETFs today announced a new fund.", "Defiance"));
        Assert.Equal("Strategy sold shares last week.", MarketsNews.Summary("<p>Key Takeaways</p>Strategy sold shares last week.", "Strategy"));
        Assert.Equal("How could the new capital mix reshape the…", MarketsNews.Summary("How could the new capital mix reshape the...", "Strategy"));
        Assert.Equal("Strategy is one of the stocks hit by what the markets…", MarketsNews.Summary("Strategy is one of the stocks hit by what the markets [&#8230;]", "Strategy"));
        // A credit is only a domain or a newswire: an ordinary dash stays.
        Assert.Equal("Apple rose -- and Tesla fell.", MarketsNews.Summary("Apple rose -- and Tesla fell.", "Stocks"));

        // Yahoo stops its summaries part way: back to the last whole word, or sentence if that keeps half.
        var yahoo = MarketsNews.Sources.Single(s => s.Id == "yahoo-avgo");
        Assert.True(yahoo.CutsSummaries);
        string Parsed(MarketsNewsSource source, string summary) => MarketsNews.Parse(source,
            Described("Broadcom growth potential", summary, "https://finance.yahoo.com/a", "Mon, 28 Dec 2026 15:51:16 +0000"))!.Single().Summary;
        Assert.Equal("Broadcom (AVGO) has \"transformational\" growth potential as increasing spending on artificial…",
            Parsed(yahoo, "Broadcom (AVGO) has \"transformational\" growth potential as increasing spending on artificial intelli"));
        Assert.Equal("Most people who own Apple stock see the price every day and little else. The record since 2000 tells more.",
            Parsed(yahoo, "Most people who own Apple stock see the price every day and little else. The record since 2000 tells more. Apple's record since 2000"));
        Assert.Equal("Shares fell. Broadcom has growth potential as increasing spending on artificial…",
            Parsed(yahoo, "Shares fell. Broadcom has growth potential as increasing spending on artificial intelli"));
        Assert.Equal("Time to think more about geopolitical risks to the stock.", Parsed(yahoo,"Time to think more about geopolitical risks to the stock."));
        // Other publishers end some summaries without a full stop on purpose: left whole.
        var fed = MarketsNews.Sources.Single(s => s.Id == "fed");
        Assert.False(fed.CutsSummaries);
        Assert.Equal("Minutes of the Federal Open Market Committee, October 27-28, 2026",
            MarketsNews.Summary("Minutes of the Federal Open Market Committee, October 27-28, 2026", "Minutes", fed.CutsSummaries));
    }

    [Fact]
    public void A_broad_feed_keeps_only_the_stories_about_its_market()
    {
        var marketWatch = MarketsNews.Sources.Single(s => s.Id == "marketwatch");
        string Feed(string title, string summary) => Described(title, summary, "https://www.marketwatch.com/story/a", "Mon, 28 Dec 2026 15:39:00 GMT");
        Assert.Single(MarketsNews.Parse(marketWatch, Feed("Markets face two new threats as a wild year draws to a close", "New export controls on chips rattled investors on Monday."))!);
        Assert.Single(MarketsNews.Parse(marketWatch, Feed("The S&amp;P 500 ends lower", ""))!);
        Assert.Empty(MarketsNews.Parse(marketWatch, Feed("These are the affordable places with strong job markets", "Go West? Maybe."))!);
        Assert.Empty(MarketsNews.Parse(marketWatch, Feed("Should I retire to become a babysitting grandma?", "One woman's daughter asked her to leave her job."))!);

        // Whole words only: "corporate" is not "rate", "Federal" is not "Fed".
        var bonds = MarketsNews.Sources.Single(s => s.Id == "cnbc-finance").Topic!;
        Assert.False(MarketsNews.OnTopic("Corporate cybersecurity budgets and Federal Express", bonds));
        Assert.True(MarketsNews.OnTopic("Treasury yields climb as the Fed signals a rate hike", bonds));
        Assert.Null(MarketsNews.Sources.Single(s => s.Id == "coindesk").Topic);
        var economy = MarketsNews.Sources.Single(s => s.Id == "cnbc-economy").Topic!;
        Assert.True(MarketsNews.OnTopic("Core inflation accelerated to a three-year high", economy));
        Assert.False(MarketsNews.OnTopic("From a Kospi boom to K-pop AI: How the technology reshaped South Korea", economy));
    }

    [Fact]
    public void The_BEAs_US_zone_dates_are_read_and_both_its_hosts_allowed()
    {
        var items = MarketsNews.Parse(Bea, Described("Personal Income and Outlays, November 2026", "<p>Personal income increased.</p>",
            "https://www.bea.gov/news/2026/personal-income-and-outlays-november-2026", "Wed, 23 Dec 2026 08:30:00 EST")
            .Replace("</channel>", "<item><title>GDP by State</title><link>https://apps.bea.gov/regional/a.htm</link><pubDate>Thu, 2 Jul 2026 10:00:00 EDT</pubDate></item>"
                + "<item><title>Elsewhere</title><link>https://bea.gov.example/a</link><pubDate>Thu, 2 Jul 2026 10:00:00 EDT</pubDate></item></channel>"))!;
        Assert.Equal(new[] { "Personal Income and Outlays, November 2026", "GDP by State" }, items.Select(i => i.Title));
        Assert.Equal(new DateTime(2026, 12, 23, 13, 30, 0, DateTimeKind.Utc), items[0].PublishedUtc);
        Assert.Equal(new DateTime(2026, 7, 2, 14, 0, 0, DateTimeKind.Utc), items[1].PublishedUtc);
        Assert.Equal("Personal income increased.", items[0].Summary);
        Assert.Equal(new DateTime(2026, 12, 28, 15, 58, 0, DateTimeKind.Utc), MarketsNews.Date("Mon, 28 Dec 2026 15:58:00 GMT"));
        Assert.Null(MarketsNews.Date("Mon, 28 Dec 2026 15:58:00 XYZ"));
    }

    [Fact]
    public void A_market_page_shows_its_own_newest_stories_once_each_up_to_six()
    {
        var items = new List<MarketsNewsItem>
        {
            Item("yahoo-aapl", "stocks", "Apple rises", "https://finance.yahoo.com/a", 9),
            // Yahoo lists one story under each company it names: the same link, or the same title, once.
            Item("yahoo-msft", "stocks", "Apple rises", "https://finance.yahoo.com/a", 9),
            Item("yahoo-msft", "stocks", "apple rises", "https://finance.yahoo.com/a2", 8),
            Item("yahoo-amzn", "stocks", "Apple shares rise", "https://finance.yahoo.com/a", 9),
            Item("coindesk", "crypto", "Bitcoin falls", "https://www.coindesk.com/b", 12),
        };
        for (int h = 1; h <= 7; h++) items.Add(Item("yahoo-tsla", "stocks", $"Tesla {h}", $"https://finance.yahoo.com/t{h}", h));
        var stocks = MarketsNews.ForMarket(items, "stocks");
        Assert.Equal(new[] { "Apple rises", "Tesla 7", "Tesla 6", "Tesla 5", "Tesla 4", "Tesla 3" }, stocks.Select(i => i.Title));
        Assert.Equal(MarketsNews.Shown, stocks.Count);
        Assert.Equal("Bitcoin falls", Assert.Single(MarketsNews.ForMarket(items, "crypto")).Title);
        var all = MarketsNews.ByMarket(items);
        Assert.Equal(MarketsNews.Markets, all.Keys);
        Assert.Empty(all["macro"]);
    }
}
