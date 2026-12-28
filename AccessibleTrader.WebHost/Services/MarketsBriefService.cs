using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// The hosted site's markets figures (docs/MARKETS_SITE_DESIGN.md): the last good fetch, read from
    /// <c>Markets/markets.json</c> in the data folder at start, so a restart shows the last figures
    /// rather than nothing until the next refresh. One copy for every visitor.
    /// </summary>
    public sealed class MarketsBriefStore
    {
        private MarketsFetchResult? _current;

        public MarketsBriefStore(string path)
        {
            Path = path;
            _current = MarketsSnapshotFile.Load(path);
        }

        public string Path { get; }

        public MarketsFetchResult? Current => Volatile.Read(ref _current);

        /// <summary>When the saved fetch was written; null when there is none.</summary>
        public DateTime? SavedUtc => File.Exists(Path) && Current is not null ? File.GetLastWriteTimeUtc(Path) : null;

        public void Save(MarketsFetchResult result)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            MarketsSnapshotFile.Save(Path, result);
            Volatile.Write(ref _current, result);
        }
    }

    /// <summary>
    /// Asks the publishers once a day (<see cref="MarketsRefreshSchedule"/>), and at start when the saved
    /// fetch is older than the last refresh time. A fetch in which every request failed is not kept: the
    /// figures and their day stay as they were, so the pages go on saying when they were last updated,
    /// and it tries again in an hour. On only where <c>Markets:Refresh</c> is set (the hosted server),
    /// so no test or desktop ever asks the publishers.
    /// </summary>
    public sealed class MarketsRefreshService : BackgroundService
    {
        public static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(1);
        public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(60);

        /// <summary>A keyed HttpClient under this key replaces the real one (tests: never the publishers).</summary>
        public const string HttpClientKey = "markets";

        private readonly MarketsBriefStore _store;
        private readonly HttpClient _http;
        private readonly ILogger<MarketsRefreshService> _logger;
        private readonly Func<DateTime> _utcNow;
        private readonly string? _eiaKey;

        /// <param name="eiaKey">The EIA's API key (<c>Markets:EiaKey</c>): oil prices are asked for only with one. Never logged.</param>
        public MarketsRefreshService(MarketsBriefStore store, HttpClient http, ILogger<MarketsRefreshService> logger, Func<DateTime>? utcNow = null,
            string? eiaKey = null)
        {
            _eiaKey = string.IsNullOrWhiteSpace(eiaKey) ? null : eiaKey;
            _store = store;
            _http = http;
            _logger = logger;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Said at start so the journal shows it is on (Markets:Refresh), not only when a fetch runs.
            _logger.LogInformation("Markets: refreshing daily at {At} UTC; saved figures {Day}; oil prices {Oil}.",
                MarketsRefreshSchedule.DailyAtUtc, _store.Current?.Snapshot.Day.ToString() ?? "none",
                _eiaKey is null ? "off (no Markets:EiaKey)" : "on");
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    TimeSpan wait = MarketsRefreshSchedule.UntilNext(_utcNow());
                    if (MarketsRefreshSchedule.Due(_store.SavedUtc, _utcNow()) && !await RefreshOnceAsync(stoppingToken).ConfigureAwait(false))
                        wait = RetryAfterFailure;
                    await Task.Delay(wait, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }

        /// <summary>One fetch over the saved one. True when at least one publisher answered and it was saved.</summary>
        public async Task<bool> RefreshOnceAsync(CancellationToken ct, IReadOnlyList<MacroSource>? sources = null)
        {
            // Guarded: an exception out of a BackgroundService stops the whole host, and the site must
            // never go down because a publisher sent something odd.
            try
            {
                var now = _utcNow();
                var result = await MarketsFetcher.FetchAsync(_http, DateOnly.FromDateTime(now), _store.Current, ct, sources, _eiaKey).ConfigureAwait(false);
                foreach (var failed in result.Sources.Where(s => !s.Ok))
                    _logger.LogWarning("Markets: {Source} ({Publisher}) failed: {Error}", failed.Id, failed.Publisher, failed.Error);
                if (!result.Sources.Any(s => s.Ok))
                {
                    _logger.LogWarning("Markets: no publisher answered; keeping the figures of {Day}.", _store.Current?.Snapshot.Day);
                    return false;
                }
                _store.Save(result);
                _logger.LogInformation("Markets: {Ok} of {All} requests answered; figures as of {AsOf}.",
                    result.Sources.Count(s => s.Ok), result.Sources.Count, result.Snapshot.AsOf);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // As text through HideKeys, not the exception itself: its message can carry a request's address, and the EIA's has the key.
                _logger.LogWarning("Markets: the refresh failed; keeping the saved figures. {Error}", MarketsSources.HideKeys(ex.ToString()));
                return false;
            }
        }
    }

    /// <summary>
    /// The home page's "Latest company filings" (<see cref="MarketsFilings"/>): each company's newest line
    /// and when EDGAR was last asked, kept in <c>Markets/filings.json</c> so a restart shows the last list.
    /// </summary>
    public sealed class MarketsFilingsStore
    {
        public sealed record Saved(DateTime CheckedUtc, IReadOnlyList<MarketsFiling> Filings);

        private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);
        private Saved? _current;

        public MarketsFilingsStore(string path)
        {
            Path = path;
            try { _current = File.Exists(path) ? System.Text.Json.JsonSerializer.Deserialize<Saved>(File.ReadAllText(path), Json) : null; }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or NotSupportedException) { _current = null; }
        }

        public string Path { get; }

        public Saved? Current => Volatile.Read(ref _current);

        /// <summary>The lines the page shows: the newest five, one per company; empty before the first check.</summary>
        public IReadOnlyList<MarketsFiling> Shown => Current is { } c ? MarketsFilings.Latest(c.Filings) : Array.Empty<MarketsFiling>();

        public void Save(Saved saved)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            string temp = Path + ".tmp";
            File.WriteAllText(temp, System.Text.Json.JsonSerializer.Serialize(saved, Json));
            File.Move(temp, Path, overwrite: true);
            Volatile.Write(ref _current, saved);
        }
    }

    /// <summary>
    /// Asks EDGAR for the filings list every hour (and at start when the saved check is older than that),
    /// on the same <c>Markets:Refresh</c> switch as the daily figures. A check in which no request answered
    /// is not saved: the list stays as it was.
    /// </summary>
    public sealed class MarketsFilingsService : BackgroundService
    {
        public static readonly TimeSpan Every = TimeSpan.FromHours(1);

        private readonly MarketsFilingsStore _store;
        private readonly HttpClient _http;
        private readonly ILogger<MarketsFilingsService> _logger;
        private readonly Func<DateTime> _utcNow;

        public MarketsFilingsService(MarketsFilingsStore store, HttpClient http, ILogger<MarketsFilingsService> logger, Func<DateTime>? utcNow = null)
        {
            _store = store;
            _http = http;
            _logger = logger;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Markets: company filings checked every hour; last checked {At}.",
                _store.Current?.CheckedUtc.ToString("u") ?? "never");
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    // Waits out the rest of the hour after a saved check; after an attempt, saved or not, a full hour.
                    var since = _store.Current is { } saved ? _utcNow() - saved.CheckedUtc : Every;
                    if (since < Every)
                    {
                        await Task.Delay(Every - since, stoppingToken).ConfigureAwait(false);
                        continue;
                    }
                    await RefreshOnceAsync(stoppingToken).ConfigureAwait(false);
                    await Task.Delay(Every, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }

        /// <summary>One check over the saved list. True when at least one request answered and it was saved.</summary>
        public async Task<bool> RefreshOnceAsync(CancellationToken ct, IReadOnlyList<FilingCompany>? companies = null,
            Func<TimeSpan, CancellationToken, Task>? pause = null)
        {
            try
            {
                var previous = _store.Current?.Filings ?? Array.Empty<MarketsFiling>();
                var result = await MarketsFilingsFetcher.FetchAsync(_http, previous, ct, companies, pause).ConfigureAwait(false);
                if (result.Answered == 0)
                {
                    _logger.LogWarning("Markets: EDGAR answered none of {Asked} filing requests; keeping the list.", result.Asked);
                    return false;
                }
                _store.Save(new MarketsFilingsStore.Saved(_utcNow(), result.PerCompany));
                if (result.Answered < result.Asked)
                    _logger.LogWarning("Markets: EDGAR answered {Answered} of {Asked} filing requests.", result.Answered, result.Asked);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning("Markets: the filings check failed; keeping the list. {Error}", ex.Message);
                return false;
            }
        }
    }

    /// <summary>
    /// <c>GET /api/markets</c> (under the site's <c>/chart</c> base): the words and figures the public
    /// markets pages print, for the PHP site on the same machine. Anonymous: it holds nothing about any
    /// visitor. 503 with <c>available: false</c> before the first fetch, so each page can say the
    /// figures are not available right now and still show the rest.
    /// </summary>
    public static class MarketsEndpoint
    {
        public const string Path = "/api/markets";

        /// <remarks>The filings are beside the brief, and sent before the first fetch too: they come from EDGAR,
        /// not the daily figures.</remarks>
        public static IResult Handle(HttpContext ctx, MarketsBriefStore store, MarketsFilingsStore filings, TimeProvider clock)
        {
            ctx.Response.Headers.CacheControl = "public, max-age=300";
            if (store.Current is not { } current)
                return Results.Json(new { available = false, filings = filings.Shown }, statusCode: StatusCodes.Status503ServiceUnavailable);
            var model = MarketsBriefModel.Build(current, clock.GetUtcNow().UtcDateTime);
            return Results.Json(new { available = true, brief = model, filings = filings.Shown });
        }

        /// <summary>
        /// <c>GET /api/markets/calendar.ics</c>: the calendar as a file an app can follow, linked from
        /// the site's calendar page. Served before the first fetch too, as its dates ship with the app;
        /// only the central banks' current rates wait for a fetch ("Not available" until then).
        /// </summary>
        public const string CalendarPath = "/api/markets/calendar.ics";

        public static IResult HandleCalendar(HttpContext ctx, MarketsBriefStore store, TimeProvider clock)
        {
            ctx.Response.Headers.CacheControl = "public, max-age=3600";
            // Saved as a file when the address is opened in a browser; calendar apps that follow it ignore this.
            ctx.Response.Headers.ContentDisposition = "attachment; filename=\"economic-calendar.ics\"";
            var now = clock.GetUtcNow().UtcDateTime;
            var rates = store.Current is { } current ? MarketsTables.CentralBanks(current.Snapshot, now) : Array.Empty<CentralBankRow>();
            return Results.Text(MarketsCalendarIcs.Write(now, rates), "text/calendar; charset=utf-8");
        }
    }
}
