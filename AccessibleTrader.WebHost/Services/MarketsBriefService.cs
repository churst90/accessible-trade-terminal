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
    /// A saved answer kept in one JSON file under <c>Markets/</c> (the crypto summary, the news
    /// headlines), so a restart shows the last one at once; null before the first save or when the file
    /// cannot be read.
    /// </summary>
    public sealed class MarketsSavedStore<T> where T : class
    {
        private static readonly System.Text.Json.JsonSerializerOptions Json = new(System.Text.Json.JsonSerializerDefaults.Web);
        private T? _current;

        public MarketsSavedStore(string path)
        {
            Path = path;
            try { _current = File.Exists(path) ? System.Text.Json.JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) : null; }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or NotSupportedException) { _current = null; }
        }

        public string Path { get; }

        public T? Current => Volatile.Read(ref _current);

        public void Save(T saved)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            string temp = Path + ".tmp";
            File.WriteAllText(temp, System.Text.Json.JsonSerializer.Serialize(saved, Json));
            File.Move(temp, Path, overwrite: true);
            Volatile.Write(ref _current, saved);
        }
    }

    /// <summary>The crypto page's summary and when CoinLore was last asked.</summary>
    public sealed record MarketsCryptoSaved(DateTime CheckedUtc, MarketsCryptoSummary Summary);

    /// <summary>The market pages' headlines and when the feeds were last asked.</summary>
    public sealed record MarketsNewsSaved(DateTime CheckedUtc, IReadOnlyList<MarketsNewsItem> Items);

    /// <summary>
    /// A check every <see cref="Every"/>, on the <c>Markets:Refresh</c> switch: waits out the rest of the
    /// period after a saved check (so a restart does not ask again at once), then checks, then waits a
    /// full period whether or not the check saved anything.
    /// </summary>
    public abstract class MarketsPollingService : BackgroundService
    {
        private readonly ILogger _logger;
        private readonly Func<DateTime> _utcNow;

        protected MarketsPollingService(ILogger logger, Func<DateTime>? utcNow)
        {
            _logger = logger;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        public abstract TimeSpan Every { get; }

        protected abstract string What { get; }

        protected abstract DateTime? LastChecked { get; }

        protected DateTime UtcNow => _utcNow();

        /// <summary>One check. True when something was saved.</summary>
        public abstract Task<bool> RefreshOnceAsync(CancellationToken ct, Func<TimeSpan, CancellationToken, Task>? pause = null);

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Markets: {What} checked every {Minutes} minutes; last checked {At}.",
                What, Every.TotalMinutes, LastChecked?.ToString("u") ?? "never");
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    var since = LastChecked is { } at ? _utcNow() - at : Every;
                    if (since < Every)
                    {
                        await Task.Delay(Every - since, stoppingToken).ConfigureAwait(false);
                        continue;
                    }
                    try { await RefreshOnceAsync(stoppingToken).ConfigureAwait(false); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogWarning("Markets: the {What} check failed; keeping what was saved. {Error}", What, ex.Message);
                    }
                    await Task.Delay(Every, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }
    }

    /// <summary>
    /// The crypto summary from CoinLore and alternative.me every 10 minutes: three requests a check.
    /// CoinLore updates prices every few minutes and asks for no more than about one request a second.
    /// </summary>
    public sealed class MarketsCryptoService : MarketsPollingService
    {
        private readonly MarketsSavedStore<MarketsCryptoSaved> _store;
        private readonly HttpClient _http;
        private readonly ILogger<MarketsCryptoService> _logger;

        public MarketsCryptoService(MarketsSavedStore<MarketsCryptoSaved> store, HttpClient http, ILogger<MarketsCryptoService> logger,
            Func<DateTime>? utcNow = null) : base(logger, utcNow)
        {
            _store = store;
            _http = http;
            _logger = logger;
        }

        public override TimeSpan Every => TimeSpan.FromMinutes(10);
        protected override string What => "crypto summary";
        protected override DateTime? LastChecked => _store.Current?.CheckedUtc;

        public override async Task<bool> RefreshOnceAsync(CancellationToken ct, Func<TimeSpan, CancellationToken, Task>? pause = null)
        {
            var now = UtcNow;
            if (await MarketsCryptoFetcher.FetchAsync(_http, now, ct, pause).ConfigureAwait(false) is not { } summary)
            {
                _logger.LogWarning("Markets: CoinLore gave no usable answer; keeping the crypto summary.");
                return false;
            }
            _store.Save(new MarketsCryptoSaved(now, summary));
            return true;
        }
    }

    /// <summary>Each market page's headlines (<see cref="MarketsNews.Sources"/>) every hour; a check no feed answered is not saved.</summary>
    public sealed class MarketsNewsService : MarketsPollingService
    {
        private readonly MarketsSavedStore<MarketsNewsSaved> _store;
        private readonly HttpClient _http;
        private readonly ILogger<MarketsNewsService> _logger;

        public MarketsNewsService(MarketsSavedStore<MarketsNewsSaved> store, HttpClient http, ILogger<MarketsNewsService> logger,
            Func<DateTime>? utcNow = null) : base(logger, utcNow)
        {
            _store = store;
            _http = http;
            _logger = logger;
        }

        public override TimeSpan Every => TimeSpan.FromHours(1);
        protected override string What => "news headlines";
        protected override DateTime? LastChecked => _store.Current?.CheckedUtc;

        public override async Task<bool> RefreshOnceAsync(CancellationToken ct, Func<TimeSpan, CancellationToken, Task>? pause = null)
        {
            var previous = _store.Current?.Items ?? Array.Empty<MarketsNewsItem>();
            var result = await MarketsNewsFetcher.FetchAsync(_http, previous, ct, pause: pause).ConfigureAwait(false);
            if (result.Answered == 0)
            {
                _logger.LogWarning("Markets: none of {Asked} news feeds answered; keeping the headlines.", result.Asked);
                return false;
            }
            _store.Save(new MarketsNewsSaved(UtcNow, result.Items));
            return true;
        }
    }

    /// <summary>
    /// <c>GET /api/markets</c> (under the site's <c>/terminal</c> base): the words and figures the public
    /// markets pages print, for the PHP site on the same machine. Anonymous: it holds nothing about any
    /// visitor. 503 with <c>available: false</c> before the first fetch, so each page can say the
    /// figures are not available right now and still show the rest.
    /// </summary>
    /// <summary>The stocks pages' last prices: every quote (so a symbol that fails next time keeps its row) and the words.</summary>
    public sealed record MarketsStocksSaved(DateTime CheckedUtc, IReadOnlyList<MarketsStockQuote> Quotes, MarketsStocksSummary Summary);

    /// <summary>
    /// When <c>/api/markets</c> was last read. The stocks prices cost Twelve Data credits that the hosted
    /// terminal's charts share, so they are asked for only while someone is reading the pages.
    /// </summary>
    public sealed class MarketsDemand
    {
        private long _lastTicks;

        public DateTime? LastAskedUtc => Interlocked.Read(ref _lastTicks) is var t && t > 0 ? new DateTime(t, DateTimeKind.Utc) : null;

        public void Asked(DateTime utc) => Interlocked.Exchange(ref _lastTicks, DateTime.SpecifyKind(utc, DateTimeKind.Utc).Ticks);
    }

    /// <summary>
    /// The stocks and indices pages' prices from Twelve Data (MarketsStocksFetcher): looks every five
    /// minutes and asks only when the pages were read in the last hour and the saved prices are due: none
    /// yet; older than <see cref="EveryOpen"/> while regular trading is on; or from before the last close
    /// (20 minutes after it, for the closing prices to settle). About 34 credits a check, so a busy trading
    /// day costs some 230 to 270 of the key's 800 and a quiet one none. Never logs a request: its address holds the key.
    /// </summary>
    public sealed class MarketsStocksService : MarketsPollingService
    {
        public const string BudgetKey = "Twelve Data";

        /// <summary>How long after a read of the pages the prices stay worth asking for.</summary>
        public static readonly TimeSpan Demand = TimeSpan.FromHours(1);

        /// <summary>How long after the 4:00 p.m. close the closing prices are asked for.</summary>
        public static readonly TimeSpan Settle = TimeSpan.FromMinutes(20);

        private readonly MarketsSavedStore<MarketsStocksSaved> _store;
        private readonly MarketsDemand _demand;
        private readonly HttpClient _http;
        private readonly string? _apiKey;
        private readonly AccessibleTrader.Sdk.Services.RateLimiter? _budget;
        private readonly ILogger<MarketsStocksService> _logger;
        private DateTime? _looked;

        public MarketsStocksService(MarketsSavedStore<MarketsStocksSaved> store, MarketsDemand demand, HttpClient http, string? apiKey,
            AccessibleTrader.Sdk.Services.RateLimiter? budget, TimeSpan everyOpen, ILogger<MarketsStocksService> logger,
            Func<DateTime>? utcNow = null) : base(logger, utcNow)
        {
            _store = store;
            _demand = demand;
            _http = http;
            _apiKey = string.IsNullOrWhiteSpace(apiKey) ? null : apiKey.Trim();
            _budget = budget;
            EveryOpen = everyOpen;
            _logger = logger;
        }

        public TimeSpan EveryOpen { get; }

        public override TimeSpan Every => TimeSpan.FromMinutes(5);
        protected override string What => "stocks prices";
        protected override DateTime? LastChecked => _looked;

        /// <summary>Whether the prices are worth asking for at <paramref name="now"/>.</summary>
        public static bool Due(DateTime now, DateTime? savedUtc, DateTime? askedUtc, TimeSpan everyOpen)
        {
            if (askedUtc is not { } asked || now - asked > Demand) return false;
            if (savedUtc is not { } saved) return true;
            if (MarketsMarketPages.StocksRegularOpen(now)) return now - saved >= everyOpen;
            var settled = MarketsMarketPages.LastRegularClose(now) + Settle;
            if (now < settled) settled = MarketsMarketPages.LastRegularClose(MarketsMarketPages.LastRegularClose(now).AddMinutes(-1)) + Settle;
            return saved < settled;
        }

        public override async Task<bool> RefreshOnceAsync(CancellationToken ct, Func<TimeSpan, CancellationToken, Task>? pause = null)
        {
            var now = UtcNow;
            _looked = now;
            if (_apiKey is null)
            {
                _logger.LogWarning("Markets: no TWELVEDATA_APIKEY, so the stocks and indices pages show their hours only.");
                return false;
            }
            var saved = _store.Current;
            if (!Due(now, saved?.CheckedUtc, _demand.LastAskedUtc, EveryOpen)) return false;
            var (quotes, fresh, leadAnswered) = await MarketsStocksFetcher.FetchAsync(
                _http, _apiKey, saved?.Quotes ?? Array.Empty<MarketsStockQuote>(), _budget, ct, pause).ConfigureAwait(false);
            if (!leadAnswered || MarketsStocks.Build(quotes, UtcNow) is not { } summary)
            {
                _logger.LogWarning("Markets: Twelve Data gave no price for {Lead} ({Fresh} of {Count} answered); keeping the stocks prices.",
                    MarketsStocks.Lead, fresh, MarketsStocks.Listings.Count);
                return false;
            }
            _store.Save(new MarketsStocksSaved(now, quotes, summary));
            return true;
        }
    }

    public static class MarketsEndpoint
    {
        public const string Path = "/api/markets";

        /// <remarks>The filings, the crypto summary and the news headlines are beside the brief, and sent before
        /// the first fetch too: they come from their own sources, not the daily figures.</remarks>
        public static IResult Handle(HttpContext ctx, MarketsBriefStore store, MarketsFilingsStore filings,
            MarketsSavedStore<MarketsCryptoSaved> crypto, MarketsSavedStore<MarketsNewsSaved> news,
            MarketsSavedStore<MarketsStocksSaved> stocks, MarketsDemand demand, TimeProvider clock)
        {
            ctx.Response.Headers.CacheControl = "public, max-age=300";
            var now = clock.GetUtcNow().UtcDateTime;
            demand.Asked(now);
            var cryptoSummary = crypto.Current?.Summary;
            var headlines = news.Current?.Items ?? Array.Empty<MarketsNewsItem>();
            // Each market page's own headlines, picked here so the pages only print them.
            var newsByMarket = MarketsNews.ByMarket(headlines);
            var stocksSummary = stocks.Current?.Summary;
            if (store.Current is not { } current)
                return Results.Json(new { available = false, filings = filings.Shown, crypto = cryptoSummary, news = headlines, newsByMarket, stocks = stocksSummary },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            var model = MarketsBriefModel.Build(current, now);
            return Results.Json(new { available = true, brief = model, filings = filings.Shown, crypto = cryptoSummary, news = headlines, newsByMarket, stocks = stocksSummary });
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
