using System.Net;
using AccessibleTrader.Core.Services.Headlines;
using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The home page's "Latest company filings" (docs/MARKETS_SITE_DESIGN.md): which filings get a line and in
/// what words, one line per company, New York's date, and a fetch that never asks EDGAR in a test, never
/// trusts a feed under another company's name, and keeps a company's old line when its requests fail.
/// </summary>
public sealed class MarketsFilingsTests
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static readonly FilingCompany Apple = MarketsFilings.Companies.Single(c => c.Ticker == "AAPL");
    private static readonly FilingCompany Visa = MarketsFilings.Companies.Single(c => c.Ticker == "V");

    private static EdgarFiling Filing(string form, DateTime acceptedUtc, params string[] items)
        => new("AAPL", "Apple Inc.", form, items, acceptedUtc, "0000-" + acceptedUtc.Ticks, "https://www.sec.gov/Archives/edgar/data/320193/x-index.htm");

    [Theory]
    [InlineData("10-Q", "", "quarterly report")]
    [InlineData("10-K", "", "annual report")]
    [InlineData("8-K", "2.02,9.01", "earnings results")]
    [InlineData("8-K", "5.02,2.02", "earnings results")]
    [InlineData("8-K", "5.02,9.01", "leadership change")]
    [InlineData("8-K", "4.02", "restatement notice")]
    [InlineData("8-K", "8.01,9.01", null)]
    [InlineData("8-K", "", null)]
    [InlineData("10-Q/A", "", null)]
    [InlineData("4", "", null)]
    [InlineData("424B2", "", null)]
    public void Only_reports_and_news_8Ks_get_a_line(string form, string items, string? words)
        => Assert.Equal(words, MarketsFilings.What(form, items.Length == 0 ? Array.Empty<string>() : items.Split(',')));

    [Fact]
    public void Apples_november_feed_had_no_line_insider_trades_prospectuses_and_an_other_events_8K()
    {
        var parsed = EdgarFilingParser.ParseAtom(Fixture("edgar_aapl_atom_2026-11-20.xml"), "AAPL");
        Assert.Contains(parsed, f => f.Form == "8-K");
        Assert.Null(MarketsFilings.Newest(Apple, parsed));
    }

    [Fact]
    public void An_earnings_8K_in_the_feed_reads_as_the_companys_earnings_results_with_New_Yorks_date()
    {
        string xml = Fixture("edgar_aapl_atom_2026-11-20.xml").Replace("items 8.01 and 9.01", "items 2.02 and 9.01");
        var parsed = EdgarFilingParser.ParseAtom(xml, "AAPL");
        var eightK = parsed.Single(f => f.Form == "8-K");

        var line = MarketsFilings.Newest(Apple, parsed)!;
        Assert.Equal("Apple's earnings results", line.Link);
        Assert.Equal(eightK.Url, line.Url);
        Assert.StartsWith("https://www.sec.gov/Archives/", line.Url);
        Assert.Equal("Apple", line.Company);
        Assert.Equal("AAPL", line.Ticker);
        Assert.Equal("2026-11-09", line.Filed);
        Assert.Equal("9 November", line.FiledWords);
        Assert.Equal("Apple Inc.", EdgarFilingParser.CompanyName(xml));
    }

    [Fact]
    public void The_date_is_New_Yorks_so_an_evening_filing_is_not_moved_to_the_next_day()
    {
        // 9:30 PM in New York on 23 December is 02:30 UTC on the 24th.
        var line = MarketsFilings.Newest(Apple, new[] { Filing("10-Q", new DateTime(2026, 12, 24, 2, 30, 0, DateTimeKind.Utc)) })!;
        Assert.Equal("2026-12-23", line.Filed);
        Assert.Equal("23 December", line.FiledWords);
        Assert.Equal("Apple's quarterly report", line.Link);
    }

    [Fact]
    public void The_newest_filing_that_gets_a_line_is_used_and_a_link_off_sec_gov_never()
    {
        var at = new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);
        var offSite = Filing("10-K", at.AddDays(3)) with { Url = "https://example.test/10-k" };
        var list = new[] { Filing("10-Q", at), Filing("4", at.AddDays(1)), Filing("8-K", at.AddDays(2), "8.01"), offSite };
        Assert.Equal("Apple's quarterly report", MarketsFilings.Newest(Apple, list)!.Link);
    }

    [Fact]
    public void Five_lines_newest_first_one_per_company()
    {
        var at = new DateTime(2026, 12, 1, 15, 0, 0, DateTimeKind.Utc);
        MarketsFiling Line(string ticker, int day) => new(ticker, ticker, ticker + " line", "https://www.sec.gov/" + ticker + day, at.AddDays(day), "", "");
        // A's older line is second newest of all: kept, it would push E off the list.
        var all = new[] { Line("A", 9), Line("A", 8), Line("B", 7), Line("C", 6), Line("D", 5), Line("E", 4), Line("F", 3) };
        var shown = MarketsFilings.Latest(all);
        Assert.Equal(new[] { "A", "B", "C", "D", "E" }, shown.Select(s => s.Ticker));
        Assert.Equal(at.AddDays(9), shown[0].AcceptedUtc);
        Assert.Equal(MarketsFilings.Shown, shown.Count);
        Assert.Empty(MarketsFilings.Latest(Array.Empty<MarketsFiling>()));
    }

    [Theory]
    [InlineData("Apple", "Apple's")]
    [InlineData("Johnson & Johnson", "Johnson & Johnson's")]
    [InlineData("Wells Fargo & Co", "Wells Fargo & Co's")]
    [InlineData("Ross Stores", "Ross Stores'")]
    public void Possessives(string name, string expected) => Assert.Equal(expected, MarketsFilings.Possessive(name));

    [Theory]
    [InlineData("KO", "COCA COLA CO", true)]
    [InlineData("KO", "Coca-Cola Co", true)]
    [InlineData("JNJ", "JOHNSON & JOHNSON", true)]
    [InlineData("XOM", "ExxonMobil Holdings Corp", true)]
    [InlineData("AAPL", "Apple Inc.", true)]
    [InlineData("AAPL", "Pineapple Inc.", false)]
    [InlineData("AAPL", "", false)]
    [InlineData("V", "VERIZON COMMUNICATIONS INC", false)]
    public void A_feed_is_used_only_under_the_companys_own_name(string ticker, string edgarName, bool same)
        => Assert.Equal(same, MarketsFilings.IsCompany(MarketsFilings.Companies.Single(c => c.Ticker == ticker), edgarName));

    [Fact]
    public void The_company_list_has_no_repeats_and_every_name_matches_its_own_EDGAR_name()
    {
        Assert.Equal(25, MarketsFilings.Companies.Count);
        Assert.Equal(MarketsFilings.Companies.Count, MarketsFilings.Companies.Select(c => c.Ticker).Distinct().Count());
        Assert.Equal(MarketsFilings.Companies.Count, MarketsFilings.Companies.Select(c => c.Cik).Distinct().Count());
        Assert.All(MarketsFilings.Companies, c => Assert.True(MarketsFilings.IsCompany(c, c.EdgarName + " Inc.")));
    }

    [Fact]
    public void Each_feed_asks_for_one_form_without_insider_trades()
    {
        string url = MarketsFilings.AtomUrl(Apple, "10-Q");
        Assert.StartsWith("https://www.sec.gov/cgi-bin/browse-edgar?action=getcompany&CIK=0000320193&type=10-Q&", url);
        Assert.Contains("&owner=exclude&", url);
        Assert.EndsWith("&output=atom", url);
        Assert.Equal(new[] { "10-K", "10-Q", "8-K" }, MarketsFilings.Forms);
    }

    private sealed class FakeEdgar(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Asked { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    [Fact]
    public async Task A_check_asks_each_form_once_with_a_contact_pauses_between_and_keeps_old_lines_for_a_failed_company()
    {
        string appleEarnings = Fixture("edgar_aapl_atom_2026-11-20.xml").Replace("items 8.01 and 9.01", "items 2.02 and 9.01");
        var network = new FakeEdgar(r => r.RequestUri!.Query.Contains("CIK=0000320193")
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(appleEarnings) }
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var oldVisa = new MarketsFiling("V", "Visa", "Visa's quarterly report", "https://www.sec.gov/v", new DateTime(2026, 10, 30, 20, 0, 0, DateTimeKind.Utc), "2026-10-30", "30 October");
        var pauses = new List<TimeSpan>();

        var result = await MarketsFilingsFetcher.FetchAsync(new HttpClient(network), new[] { oldVisa }, CancellationToken.None,
            new[] { Apple, Visa }, (t, _) => { pauses.Add(t); return Task.CompletedTask; });

        Assert.Equal(6, result.Asked);
        Assert.Equal(3, result.Answered);
        Assert.Equal(5, pauses.Count);
        Assert.All(pauses, p => Assert.True(p >= TimeSpan.FromMilliseconds(100)));
        Assert.All(network.Asked, r => Assert.Contains("@", string.Join(" ", r.Headers.UserAgent)));
        Assert.All(network.Asked, r => Assert.Equal("www.sec.gov", r.RequestUri!.Host));
        Assert.Equal(new[] { "Apple's earnings results", "Visa's quarterly report" }, result.PerCompany.Select(l => l.Link));
    }

    [Fact]
    public async Task A_feed_under_another_name_is_not_used()
    {
        string other = Fixture("edgar_aapl_atom_2026-11-20.xml").Replace("items 8.01 and 9.01", "items 2.02 and 9.01")
            .Replace("<conformed-name>Apple Inc.</conformed-name>", "<conformed-name>Some Other Co</conformed-name>");
        var network = new FakeEdgar(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(other) });
        var result = await MarketsFilingsFetcher.FetchAsync(new HttpClient(network), Array.Empty<MarketsFiling>(), CancellationToken.None,
            new[] { Apple }, (_, _) => Task.CompletedTask);
        Assert.Equal(0, result.Answered);
        Assert.Empty(result.PerCompany);
    }
}
