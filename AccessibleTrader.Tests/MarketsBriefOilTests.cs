using System.Net;
using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// Oil prices from the US Energy Information Administration: asked for only with the server's key,
/// read from its API version 2 answer, credited only when shown, and the key never in error text.
/// The answer file is hand-made in the documented shape until the first live answer replaces it.
/// </summary>
public class MarketsBriefOilTests
{
    private static readonly DateOnly Today = new(2026, 12, 27);
    private const string Key = "TEST-key/with+odd=chars";

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "MarketsBrief", name));

    private sealed class FakeNetwork(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public readonly List<Uri> Asked = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request.RequestUri!);
            return Task.FromResult(respond(request.RequestUri!));
        }
    }

    [Fact]
    public void The_reader_takes_WTI_and_Brent_as_text_or_number_and_skips_blanks_and_other_series()
    {
        var series = MacroReaders.Eia(Fixture("eia_spot_handmade.json")).ToDictionary(s => s.Id);
        Assert.Equal(new[] { MacroIds.Brent, MacroIds.Wti }, series.Keys.OrderBy(k => k));
        Assert.Equal(new MacroPoint(new DateOnly(2026, 12, 22), 71.40), series[MacroIds.Wti].Latest);
        // 19 December came as a number; 18 December's null and empty values are no figure, never zero.
        Assert.Equal(new MacroPoint(new DateOnly(2026, 12, 19), 68.00), series[MacroIds.Wti].BeforeLatest);
        Assert.Equal(3, series[MacroIds.Wti].Points.Count);
        Assert.Equal(3, series[MacroIds.Brent].Points.Count);
        Assert.Empty(MacroReaders.Eia("""{"response":{"data":[]}}"""));
        Assert.Empty(MacroReaders.Eia("""{"error":"API_KEY_INVALID"}"""));
    }

    [Fact]
    public void Oil_is_asked_for_only_with_a_key_which_is_escaped_into_the_address()
    {
        Assert.DoesNotContain(MarketsSources.For(Today), s => s.Id == "eia-oil");
        Assert.DoesNotContain(MarketsSources.For(Today, "  "), s => s.Id == "eia-oil");

        var eia = MarketsSources.For(Today, Key).Single(s => s.Id == "eia-oil");
        string url = eia.Url.AbsoluteUri;
        Assert.StartsWith("https://api.eia.gov/v2/petroleum/pri/spt/data/?", url);
        Assert.Contains("api_key=" + Uri.EscapeDataString(Key) + "&", url);
        Assert.Contains("facets%5Bseries%5D%5B%5D=RWTC", url);
        Assert.Contains("facets%5Bseries%5D%5B%5D=RBRTE", url);
        Assert.Contains("start=2025-11-22", url);
        Assert.Equal("EIA", eia.Publisher);
        Assert.Equal(MarketsSources.EiaCredit, eia.Credit);
    }

    [Fact]
    public async Task A_failed_request_never_carries_the_key_into_its_error()
    {
        string escaped = Uri.EscapeDataString(Key);
        var only = MarketsSources.For(Today, Key).Where(s => s.Id == "eia-oil").ToList();
        var net = new FakeNetwork(u => throw new HttpRequestException("Could not reach " + u.AbsoluteUri));

        var result = await MarketsFetcher.FetchAsync(new HttpClient(net), Today, null, CancellationToken.None, only);

        var status = Assert.Single(result.Sources);
        Assert.False(status.Ok);
        Assert.Contains("api_key=(hidden)", status.Error);
        Assert.DoesNotContain(escaped, status.Error);
        Assert.DoesNotContain("TEST-key", status.Error);
        Assert.Equal("Could not reach https://x/?api_key=(hidden)&b=1 and api_key=(hidden)",
            MarketsSources.HideKeys("Could not reach https://x/?api_key=abc123&b=1 and api_key=def"));
    }

    [Fact]
    public async Task With_the_key_the_dollar_and_oil_table_shows_both_benchmarks_credits_the_EIA_and_a_5_percent_move_is_news()
    {
        var net = new FakeNetwork(u => u.Host == "api.eia.gov"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Fixture("eia_spot_handmade.json")) }
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var result = await MarketsFetcher.FetchAsync(new HttpClient(net), Today, null, CancellationToken.None, eiaKey: Key);

        Assert.Single(net.Asked, u => u.Host == "api.eia.gov");
        var model = MarketsBriefModel.Build(result, new DateTime(2026, 12, 27, 9, 0, 0, DateTimeKind.Utc));
        var wti = model.DollarAndOil.Single(r => r.Id == MacroIds.Wti);
        Assert.Equal("WTI crude oil", wti.Name);
        Assert.Equal("71.40 dollars a barrel", wti.Latest);
        Assert.Equal("Up 5.0%", wti.DayChange);
        Assert.Equal("Up 9.8%", wti.MonthChange);
        Assert.Equal("2026-12-22", wti.AsOf);
        Assert.Equal("74.85 dollars a barrel", model.DollarAndOil.Single(r => r.Id == MacroIds.Brent).Latest);
        Assert.Equal(new[] { MarketsSources.EiaCredit }, model.SectionCredits.DollarAndOil);
        Assert.Contains(model.Credits, c => c.Id == "source-eia" && c.TermsUrl == "https://www.eia.gov/about/copyrights_reuse.php");
        // WTI rose 5.0% in a day (68.00 to 71.40): "What changed" says so; Brent's 1.0% is not news.
        var oil = Assert.Single(model.WhatChanged, c => c.LinkText.Contains("crude oil"));
        Assert.Equal("WTI crude oil", oil.LinkText);
        Assert.StartsWith(" rose 5.0% to 71.40 dollars a barrel on ", oil.Rest);
        Assert.Equal("big-picture#dollar-and-oil", oil.Anchor);
    }

    [Fact]
    public void Without_oil_prices_the_EIA_is_not_credited()
    {
        var fetch = new MarketsFetchResult(new MarketsSnapshot(Today, new[]
        {
            new MacroSeries(MacroIds.DollarBroad, new[] { new MacroPoint(new DateOnly(2026, 12, 18), 120.3) }),
        }), new[] { new MarketsSourceStatus("fed-h10", "Federal Reserve Board", MarketsSources.FedBoardCredit, true, null, new DateOnly(2026, 12, 18)) });
        var model = MarketsBriefModel.Build(fetch, new DateTime(2026, 12, 27, 9, 0, 0, DateTimeKind.Utc));
        Assert.DoesNotContain(model.DollarAndOil, r => r.Id.StartsWith("oil."));
        Assert.Equal(new[] { MarketsSources.FedBoardCredit }, model.SectionCredits.DollarAndOil);
        Assert.DoesNotContain(model.Credits, c => c.Id == "source-eia");
    }
}
