using System.Net;
using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The daily fetch with a fake network that serves the recorded files: every publisher asked once,
/// one that fails keeps its previous figures, and nothing is read past the size cap.
/// </summary>
public class MarketsBriefFetcherTests
{
    private static readonly DateOnly Today = new(2026, 12, 27);

    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "MarketsBrief", name));

    private sealed class FakeNetwork : HttpMessageHandler
    {
        public readonly List<Uri> Asked = new();
        public Func<Uri, HttpResponseMessage> Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request.RequestUri!);
            Assert.StartsWith("AccessibleTrader-markets/", request.Headers.UserAgent.ToString());
            return Task.FromResult(Respond(request.RequestUri!));
        }
    }

    private static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    private static HttpResponseMessage Recorded(Uri url)
    {
        string u = url.ToString();
        if (u.Contains("sofr")) return Ok(Fixture("nyfed_sofr.json"));
        if (u.Contains("effr")) return Ok(Fixture("nyfed_effr.json"));
        if (u.Contains("DFR")) return Ok(Fixture("ecb_dfr.csv"));
        if (u.Contains("EST/")) return Ok(Fixture("ecb_estr.csv"));
        if (u.Contains("SR_2Y")) return Ok(Fixture("ecb_yc_2y.csv"));
        if (u.Contains("EXR/")) return Ok(Fixture("ecb_exr_handmade.csv"));
        if (u.Contains("bankofengland")) return Ok(Fixture("boe_sonia_bankrate.csv"));
        if (u.Contains("bankofcanada")) return Ok(Fixture("boc_policy.json"));
        if (u.Contains("rba.gov.au")) return Ok(Fixture("rba_f1.csv"));
        if (u.Contains("rel=H10")) return Ok(Fixture("fed_h10.csv"));
        if (u.Contains("treasury.gov") && u.Contains("/2026/")) return Ok(Fixture("treasury_par_yields.csv"));
        if (u.EndsWith("/CUUR0000SA0L1E")) return Ok(Fixture("bls_cpi_core_handmade.json"));
        if (u.EndsWith("/CUUR0000SA0")) return Ok(Fixture("bls_cpi_handmade.json"));
        if (u.EndsWith("/LNS14000000")) return Ok(Fixture("bls_unemployment.json"));
        if (u.EndsWith("/CES0000000001")) return Ok(Fixture("bls_payrolls_handmade.json"));
        if (u.Contains("/prc_hicp_minr?")) return Ok(Fixture("eurostat_hicp_handmade.json"));
        if (u.Contains("/une_rt_m?")) return Ok(Fixture("eurostat_une_rt_m_handmade.json"));
        if (u.Contains("/namq_10_gdp?")) return Ok(Fixture("eurostat_gdp_handmade.json"));
        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Every_source_is_asked_once_and_the_snapshot_holds_what_came_back()
    {
        var net = new FakeNetwork { Respond = Recorded };
        var result = await MarketsFetcher.FetchAsync(new HttpClient(net), Today, previous: null, CancellationToken.None);

        Assert.Equal(MarketsSources.For(Today).Count, net.Asked.Count);
        Assert.Equal(net.Asked.Count, net.Asked.Distinct().Count());
        Assert.Equal(4.25, result.Snapshot.Get(MacroIds.FedUpper)!.Latest!.Value.Value);
        Assert.Equal(2.75, result.Snapshot.Get(MacroIds.Boc)!.Latest!.Value.Value);
        Assert.Equal(5.04, result.Snapshot.Get(MacroIds.Us10Y)!.Latest!.Value.Value);
        Assert.Equal(1.1736, result.Snapshot.Get(MacroIds.EurUsd)!.Latest!.Value.Value);
        Assert.Equal(4.0, result.Snapshot.Get(MacroIds.UsUnemployment)!.Latest!.Value.Value);
        Assert.Equal(332.748, result.Snapshot.Get(MacroIds.UsCpi)!.Latest!.Value.Value);
        Assert.Equal(339.57, result.Snapshot.Get(MacroIds.UsCoreCpi)!.Latest!.Value.Value);
        Assert.Equal(159764, result.Snapshot.Get(MacroIds.UsPayrolls)!.Latest!.Value.Value);
        Assert.Equal(6.4, result.Snapshot.Get(MacroIds.EaUnemployment)!.Latest!.Value.Value);
        Assert.Equal(2.1, result.Snapshot.Get(MacroIds.EaHicp)!.Latest!.Value.Value);
        Assert.Equal(new DateOnly(2026, 7, 1), result.Sources.Single(s => s.Id == "eurostat-gdp").Newest);

        var bis = result.Sources.Single(s => s.Id == "bis");
        Assert.False(bis.Ok);
        Assert.Equal("HTTP 503", bis.Error);
        Assert.Equal(new DateOnly(2026, 12, 23), result.Sources.Single(s => s.Id == "boe").Newest);
        // The ECB's 10-year file is not recorded: a 503 like BIS, and the rest still came through.
        Assert.Equal(new[] { "bis", "ecb-10y", "treasury-2025" }, result.Sources.Where(s => !s.Ok).Select(s => s.Id).OrderBy(i => i));
    }

    [Fact]
    public async Task A_publisher_that_fails_keeps_the_previous_figures_with_their_own_dates()
    {
        var oldBoj = new MacroSeries(MacroIds.Boj, new[] { new MacroPoint(new DateOnly(2026, 12, 19), 1.25) });
        var oldBoc = new MacroSeries(MacroIds.Boc, new[] { new MacroPoint(new DateOnly(2026, 12, 18), 2.5) });
        var previous = new MarketsFetchResult(new MarketsSnapshot(new DateOnly(2026, 12, 26), new[] { oldBoj, oldBoc }),
            new[] { new MarketsSourceStatus("bis", "BIS", "BIS credit as fetched then", true, null, new DateOnly(2026, 12, 19)) });

        var result = await MarketsFetcher.FetchAsync(new HttpClient(new FakeNetwork { Respond = Recorded }), Today, previous, CancellationToken.None);

        Assert.Equal(new MacroPoint(new DateOnly(2026, 12, 19), 1.25), result.Snapshot.Get(MacroIds.Boj)!.Latest);
        Assert.Equal(new MacroPoint(new DateOnly(2026, 12, 23), 2.75), result.Snapshot.Get(MacroIds.Boc)!.Latest);
        Assert.Equal(Today, result.Snapshot.Day);

        // BIS failed today (503), so the Bank of Japan's rate shown is the kept one: it keeps its date and
        // the credit it was fetched under, and the table credits BIS. Before this, the kept rate showed
        // with no credit at all (shown red on 2026-12-27 before the fix).
        var bis = result.Sources.Single(s => s.Id == "bis");
        Assert.False(bis.Ok);
        Assert.Equal("HTTP 503", bis.Error);
        Assert.Equal(new DateOnly(2026, 12, 19), bis.Newest);
        Assert.Equal("BIS credit as fetched then", bis.Credit);
        var model = MarketsBriefModel.Build(result, new DateTime(2026, 12, 27, 9, 0, 0, DateTimeKind.Utc));
        Assert.Equal("1.25%", model.CentralBankRates.Single(r => r.Id == "boj").Rate);
        Assert.Contains("BIS credit as fetched then", model.SectionCredits.CentralBankRates);
        // A source that failed with nothing kept (the ECB's 10-year, never fetched before) is still uncredited.
        Assert.Null(result.Sources.Single(s => s.Id == "ecb-10y").Newest);
    }

    [Fact]
    public async Task A_response_over_the_cap_is_refused_not_read_whole()
    {
        var only = MarketsSources.For(Today).Where(s => s.Id == "rba").ToList();
        var net = new FakeNetwork { Respond = _ => Ok(new byte[MarketsFetcher.MaxResponseBytes + 1]) };

        var result = await MarketsFetcher.FetchAsync(new HttpClient(net), Today, null, CancellationToken.None, only);

        var rba = Assert.Single(result.Sources);
        Assert.False(rba.Ok);
        Assert.Contains("larger than 32 MB", rba.Error);
        Assert.Empty(result.Snapshot.AllSeries);
    }

    [Fact]
    public void Requests_reach_back_far_enough_for_a_year_of_rate_moves()
    {
        var sources = MarketsSources.For(Today);
        Assert.Contains(sources, s => s.Url.ToString().Contains("startPeriod=2025-11-22"));
        Assert.Contains(sources, s => s.Url.ToString().Contains("Datefrom=22/Nov/2025"));
        Assert.Contains("lastNObservations=", sources.Single(s => s.Id == "ecb-dfr").Url.ToString());
        Assert.Equal(new[] { "treasury-2025", "treasury-2026" }, sources.Where(s => s.Id.StartsWith("treasury")).Select(s => s.Id));
        Assert.All(sources, s => Assert.Equal("https", s.Url.Scheme));
    }
}
