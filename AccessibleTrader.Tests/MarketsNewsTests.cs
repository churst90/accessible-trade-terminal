using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The news page's official headlines (MarketsNews): RSS read safely, titles kept as published, links
/// only on the publisher's own host, newest first, and a failed feed keeping its old items. The feeds
/// here are hand-made in the shape the Fed's and the ECB's feeds had on 2026-12-28.
/// </summary>
public class MarketsNewsTests
{
    private static MarketsNewsSource Fed => MarketsNews.Sources.Single(s => s.Id == "fed");
    private static MarketsNewsSource Ecb => MarketsNews.Sources.Single(s => s.Id == "ecb");

    private static string Rss(params (string Title, string Link, string Date)[] items)
        => "<?xml version=\"1.0\" encoding=\"utf-8\"?><rss version=\"2.0\"><channel><title>Press</title>"
            + string.Concat(items.Select(i => $"<item><title>{i.Title}</title><link><![CDATA[{i.Link}]]></link><pubDate>{i.Date}</pubDate></item>"))
            + "</channel></rss>";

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
            new DateTime(2026, 12, 9, 19, 0, 0, DateTimeKind.Utc), "9 December 2026"), items[1]);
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
        Assert.Null(MarketsNews.Link(link, Fed.Host));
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
        Assert.Equal(MarketsNews.Sources.Select(s => s.FeedUrl), asked);
        Assert.Equal(new[] { TimeSpan.FromSeconds(1) }, pauses);
        Assert.Equal((1, 2), (result.Answered, result.Asked));
        Assert.Equal(new[] { "New Fed", "Old ECB" }, result.Items.Select(i => i.Title));
    }
}
