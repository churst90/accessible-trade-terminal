using System.Net;
using System.Text.Json;
using AccessibleTrader.Core.Services.MarketsBrief;
using AccessibleTrader.WebHost.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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
        {
            Assert.False(doc.RootElement.GetProperty("available").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("filings").GetArrayLength());
        }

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

        // Switched on, it runs; its requests go to a fake that refuses, never to the publishers. The
        // server's Markets:EiaKey reaches it, so oil prices are asked for.
        var asked = new List<Uri>();
        using var on = WebHostIntegration.HostedFactory(_dataRoot, configureTestServices: s =>
                s.AddKeyedSingleton(MarketsRefreshService.HttpClientKey,
                    new HttpClient(new Recording(asked, _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)))))
            .WithWebHostBuilder(b => b.UseSetting("Markets:Refresh", "true").UseSetting("Markets:EiaKey", "config-key"));
        var refresh = Assert.Single(on.Services.GetServices<IHostedService>().OfType<MarketsRefreshService>());
        Assert.Single(on.Services.GetServices<IHostedService>().OfType<MarketsFilingsService>());
        await refresh.RefreshOnceAsync(CancellationToken.None);
        lock (asked) Assert.Contains(asked, u => u.Host == "api.eia.gov" && u.Query.Contains("api_key=config-key"));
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

    [Fact]
    public async Task The_servers_EIA_key_fetches_oil_and_never_reaches_the_log()
    {
        const string key = "SECRET-eia-key-123";
        var store = new MarketsBriefStore(Path.Combine(_dataRoot, "Markets", "markets.json"));
        var now = new DateTime(2026, 12, 27, 22, 30, 0, DateTimeKind.Utc);
        var log = new ListLogger();
        var asked = new List<Uri>();
        string eia = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "MarketsBrief", "eia_spot_handmade.json"));
        var service = new MarketsRefreshService(store, new HttpClient(new Recording(asked, u => u.Host == "api.eia.gov"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(eia) }
            : throw new HttpRequestException("Refused " + u.AbsoluteUri))), log, () => now, eiaKey: key);

        Assert.True(await service.RefreshOnceAsync(CancellationToken.None));
        Assert.Contains(asked, u => u.Host == "api.eia.gov" && u.Query.Contains("api_key=" + key));
        Assert.Equal(71.40, store.Current!.Snapshot.Get(MacroIds.Wti)!.Latest!.Value.Value);
        Assert.NotEmpty(log.Lines);
        Assert.All(log.Lines, l => Assert.DoesNotContain(key, l));

        // The EIA failing too: its error is logged, and the key is hidden in it.
        log.Lines.Clear();
        var failing = new MarketsRefreshService(store, new HttpClient(new Recording(asked, u => throw new HttpRequestException("Refused " + u.AbsoluteUri))),
            log, () => now, eiaKey: key);
        Assert.False(await failing.RefreshOnceAsync(CancellationToken.None));
        Assert.Contains(log.Lines, l => l.Contains("eia-oil") && l.Contains("api_key=(hidden)"));
        Assert.All(log.Lines, l => Assert.DoesNotContain(key, l));

        // Without a key, the EIA is never asked.
        asked.Clear();
        var keyless = new MarketsRefreshService(store, new HttpClient(new Recording(asked, _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))),
            NullLogger<MarketsRefreshService>.Instance, () => now, eiaKey: " ");
        await keyless.RefreshOnceAsync(CancellationToken.None);
        Assert.NotEmpty(asked);
        Assert.DoesNotContain(asked, u => u.Host == "api.eia.gov");
    }

    private static MarketsFiling Line(string ticker, int day) => new(ticker, ticker, ticker + "'s quarterly report",
        "https://www.sec.gov/Archives/" + ticker, new DateTime(2026, 12, day, 21, 0, 0, DateTimeKind.Utc), $"2026-12-{day:D2}", $"{day} December");

    [Fact]
    public async Task The_company_filings_go_out_beside_the_figures_newest_five_and_before_the_first_fetch_too()
    {
        using var bridges = new PluginBridgeScope();
        using var hosted = WebHostIntegration.HostedFactory(_dataRoot);
        using var client = WebHostIntegration.NewClient(hosted);
        var filings = hosted.Services.GetRequiredService<MarketsFilingsStore>();
        Assert.StartsWith(Path.GetFullPath(_dataRoot), Path.GetFullPath(filings.Path));
        filings.Save(new MarketsFilingsStore.Saved(DateTime.UtcNow, Enumerable.Range(1, 7).Select(d => Line("T" + d, d)).ToList()));

        foreach (bool figures in new[] { false, true })
        {
            if (figures) hosted.Services.GetRequiredService<MarketsBriefStore>().Save(Saved(DateOnly.FromDateTime(DateTime.UtcNow)));
            using var doc = JsonDocument.Parse(await (await client.GetAsync(Url)).Content.ReadAsStringAsync());
            Assert.Equal(figures, doc.RootElement.GetProperty("available").GetBoolean());
            var lines = doc.RootElement.GetProperty("filings").EnumerateArray().ToList();
            Assert.Equal(new[] { "T7", "T6", "T5", "T4", "T3" }, lines.Select(l => l.GetProperty("ticker").GetString()));
            Assert.Equal("T7's quarterly report", lines[0].GetProperty("link").GetString());
            Assert.Equal("https://www.sec.gov/Archives/T7", lines[0].GetProperty("url").GetString());
            Assert.Equal("2026-12-07", lines[0].GetProperty("filed").GetString());
            Assert.Equal("7 December", lines[0].GetProperty("filedWords").GetString());
        }

        // A restart reads the saved list back; a damaged file is no list, not a crash.
        Assert.Equal(7, new MarketsFilingsStore(filings.Path).Current!.Filings.Count);
        File.WriteAllText(filings.Path, "{ not json");
        Assert.Null(new MarketsFilingsStore(filings.Path).Current);
        Assert.Empty(new MarketsFilingsStore(filings.Path).Shown);
    }

    [Fact]
    public async Task A_filings_check_in_which_EDGAR_answered_nothing_keeps_the_list_and_its_time()
    {
        var store = new MarketsFilingsStore(Path.Combine(_dataRoot, "Markets", "filings.json"));
        var then = new DateTime(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);
        store.Save(new MarketsFilingsStore.Saved(then, new[] { Line("AAPL", 23) }));
        var now = then.AddHours(2);
        var apple = new[] { MarketsFilings.Companies[0] };

        var down = new MarketsFilingsService(store, new HttpClient(new Answer(HttpStatusCode.ServiceUnavailable)),
            NullLogger<MarketsFilingsService>.Instance, () => now);
        Assert.False(await down.RefreshOnceAsync(CancellationToken.None, apple, (_, _) => Task.CompletedTask));
        Assert.Equal(then, store.Current!.CheckedUtc);
        Assert.Equal("AAPL's quarterly report", Assert.Single(store.Current.Filings).Link);

        // EDGAR answering with nothing new: the time moves on, the old line stays.
        var up = new MarketsFilingsService(store, new HttpClient(new Answer(HttpStatusCode.OK,
                File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "edgar_aapl_atom_2026-11-20.xml")))),
            NullLogger<MarketsFilingsService>.Instance, () => now);
        Assert.True(await up.RefreshOnceAsync(CancellationToken.None, apple, (_, _) => Task.CompletedTask));
        Assert.Equal(now, new MarketsFilingsStore(store.Path).Current!.CheckedUtc);
        Assert.Equal("AAPL's quarterly report", Assert.Single(store.Current!.Filings).Link);
    }

    private sealed class Recording(List<Uri> asked, Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            lock (asked) asked.Add(request.RequestUri!);
            return Task.FromResult(respond(request.RequestUri!));
        }
    }

    private sealed class ListLogger : ILogger<MarketsRefreshService>
    {
        public readonly List<string> Lines = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines) Lines.Add(formatter(state, exception) + (exception is null ? "" : " " + exception));
        }
    }

    private sealed class Answer(HttpStatusCode code, string body = "") : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
    }
}
