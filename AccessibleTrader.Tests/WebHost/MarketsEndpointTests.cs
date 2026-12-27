using System.Net;
using System.Text.Json;
using AccessibleTrader.Core.Services.MarketsBrief;
using AccessibleTrader.WebHost.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// <c>/chart/api/markets</c>, which the public markets pages read (docs/MARKETS_SITE_DESIGN.md): hosted
/// only, anonymous, 503 before the first fetch, the saved fetch's words after; and the daily refresh,
/// which is off unless <c>Markets:Refresh</c> is set and never replaces good figures with a fetch in
/// which every publisher failed.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class MarketsEndpointTests : IDisposable
{
    private const string Url = "/chart/api/markets";
    private readonly string _dataRoot = TestTemp.NewDir("att-markets-");

    public void Dispose()
    {
        try { Directory.Delete(_dataRoot, recursive: true); } catch { /* best effort */ }
    }

    private static MarketsFetchResult Saved(DateOnly day) => new(
        new MarketsSnapshot(day, new[] { new MacroSeries(MacroIds.Sofr, new[] { new MacroPoint(day.AddDays(-1), 3.9) }) }),
        new[] { new MarketsSourceStatus("nyfed-sofr", "New York Fed", MarketsSources.NewYorkFedCredit, true, null, day.AddDays(-1)) });

    [Fact]
    public async Task A_stranger_gets_503_before_the_first_fetch_and_the_words_after()
    {
        using var bridges = new PluginBridgeScope();
        using var hosted = WebHostIntegration.HostedFactory(_dataRoot);
        using var client = WebHostIntegration.NewClient(hosted);

        var before = await client.GetAsync(Url);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, before.StatusCode);
        using (var doc = JsonDocument.Parse(await before.Content.ReadAsStringAsync()))
            Assert.False(doc.RootElement.GetProperty("available").GetBoolean());

        var store = hosted.Services.GetRequiredService<MarketsBriefStore>();
        Assert.StartsWith(Path.GetFullPath(_dataRoot), Path.GetFullPath(store.Path));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        store.Save(Saved(today));

        var after = await client.GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        Assert.Equal("application/json", after.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await after.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("available").GetBoolean());
        var brief = body.RootElement.GetProperty("brief");
        Assert.False(brief.GetProperty("stale").GetBoolean());
        Assert.Equal(today.AddDays(-1).ToString("yyyy-MM-dd"), brief.GetProperty("asOf").GetString());
        Assert.Equal(MarketsSources.NewYorkFedCredit, brief.GetProperty("credits")[0].GetProperty("credit").GetString());
        Assert.Equal(ComingUp.HomeCount, brief.GetProperty("comingUp").GetArrayLength());
        // Nothing about a visitor or the fetch's errors goes out: only the page's words.
        Assert.False(brief.TryGetProperty("sources", out _));
        Assert.Equal(4, brief.GetProperty("calendar").GetArrayLength());
        Assert.Equal(MarketsMarketPages.Ids, brief.GetProperty("markets").EnumerateArray().Select(m => m.GetProperty("id").GetString()!).ToArray());
    }

    [Fact]
    public async Task The_calendar_file_is_served_to_a_stranger_before_the_first_fetch_too()
    {
        using var bridges = new PluginBridgeScope();
        using var hosted = WebHostIntegration.HostedFactory(_dataRoot);
        using var client = WebHostIntegration.NewClient(hosted);

        var resp = await client.GetAsync(Url + "/calendar.ics");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("text/calendar", resp.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", resp.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("economic-calendar.ics", resp.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        string ics = await resp.Content.ReadAsStringAsync();
        Assert.StartsWith("BEGIN:VCALENDAR\r\n", ics);
        Assert.Contains("BEGIN:VEVENT\r\n", ics);
    }

    [Fact]
    public async Task A_restart_serves_the_saved_figures_and_the_refresh_is_off_unless_switched_on()
    {
        using var bridges = new PluginBridgeScope();
        string path;
        using (var first = WebHostIntegration.HostedFactory(_dataRoot))
        {
            var store = first.Services.GetRequiredService<MarketsBriefStore>();
            store.Save(Saved(DateOnly.FromDateTime(DateTime.UtcNow)));
            path = store.Path;
            Assert.DoesNotContain(first.Services.GetServices<IHostedService>(), s => s is MarketsRefreshService);
        }

        using var second = WebHostIntegration.HostedFactory(_dataRoot);
        using var client = WebHostIntegration.NewClient(second);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Url)).StatusCode);
        Assert.Equal(path, second.Services.GetRequiredService<MarketsBriefStore>().Path);

        // Switched on, it runs; its requests go to a fake that refuses, never to the publishers.
        using var on = WebHostIntegration.HostedFactory(_dataRoot, configureTestServices: s =>
                s.AddKeyedSingleton(MarketsRefreshService.HttpClientKey, new HttpClient(new Answer(HttpStatusCode.ServiceUnavailable))))
            .WithWebHostBuilder(b => b.UseSetting("Markets:Refresh", "true"));
        Assert.Contains(on.Services.GetServices<IHostedService>(), s => s is MarketsRefreshService);
    }

    [Fact]
    public async Task The_local_head_has_no_markets_endpoint()
    {
        using var bridges = new PluginBridgeScope();
        using var full = WebHostIntegration.FullFactory();
        using var client = WebHostIntegration.NewClient(full);

        Assert.Null(full.Services.GetService<MarketsBriefStore>());
        var resp = await client.GetAsync("/api/markets");
        Assert.NotEqual("application/json", resp.Content.Headers.ContentType?.MediaType);
        var ics = await client.GetAsync("/api/markets/calendar.ics");
        Assert.NotEqual("text/calendar", ics.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_fetch_in_which_every_publisher_failed_keeps_the_saved_figures_and_their_day()
    {
        var store = new MarketsBriefStore(Path.Combine(_dataRoot, "Markets", "markets.json"));
        var old = Saved(new DateOnly(2026, 12, 20));
        store.Save(old);
        var now = new DateTime(2026, 12, 27, 22, 30, 0, DateTimeKind.Utc);
        var service = new MarketsRefreshService(store, new HttpClient(new Answer(HttpStatusCode.ServiceUnavailable)),
            NullLogger<MarketsRefreshService>.Instance, () => now);
        var sources = new[]
        {
            new MacroSource("nyfed-sofr", "New York Fed", MarketsSources.NewYorkFedCredit,
                new Uri("https://markets.newyorkfed.org/api/rates/secured/sofr/last/300.json"), s => MacroReaders.NewYorkFed(new StreamReader(s).ReadToEnd())),
        };

        Assert.False(await service.RefreshOnceAsync(CancellationToken.None, sources));
        Assert.Equal(new DateOnly(2026, 12, 20), store.Current!.Snapshot.Day);
        Assert.Equal(new DateOnly(2026, 12, 20), MarketsSnapshotFile.Load(store.Path)!.Snapshot.Day);
        Assert.True(MarketsBriefModel.Build(store.Current, now).Stale);

        // One publisher answering is enough: the day moves on and the file is rewritten.
        var good = new MarketsRefreshService(store, new HttpClient(new Answer(HttpStatusCode.OK,
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "MarketsBrief", "nyfed_sofr.json")))),
            NullLogger<MarketsRefreshService>.Instance, () => now);
        Assert.True(await good.RefreshOnceAsync(CancellationToken.None, sources));
        Assert.Equal(new DateOnly(2026, 12, 27), MarketsSnapshotFile.Load(store.Path)!.Snapshot.Day);
    }

    private sealed class Answer(HttpStatusCode code, string body = "") : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
    }
}
