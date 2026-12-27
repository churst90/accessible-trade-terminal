using AccessibleTrader.Core.Services;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// Keeps the most-viewed charts on the hosted site fresh before anyone waits for them.
    ///
    /// <para>
    /// Every few seconds it asks <see cref="SharedBarCache"/> which live-edge charts visitors
    /// opened in the last half hour are about to go stale, and fetches the most-asked of them
    /// again. A visitor who then opens one gets it from the copy, at once, and costs the provider
    /// nothing. It goes through its own <see cref="IDataService"/> like a visitor would, so the
    /// fetch is configured, budgeted and shaped exactly as theirs.
    /// </para>
    ///
    /// <para>
    /// A provider with a server-wide budget (Twelve Data) is warmed at most
    /// <see cref="BudgetedWarmsPerMinute"/> times a minute, so visitors always have most of the
    /// budget left. Only what visitors actually opened is warmed: after a restart the first
    /// visitor to each chart pays, and nothing is fetched for charts nobody looks at.
    /// </para>
    /// </summary>
    public sealed class HostedBarWarmer : BackgroundService
    {
        public static readonly TimeSpan Tick = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan AskedWithin = TimeSpan.FromMinutes(30);
        public const int MaxPerTick = 12;
        public const int BudgetedWarmsPerMinute = 2;
        private static readonly TimeSpan CountsEvery = TimeSpan.FromMinutes(10);

        private readonly SharedBarCache _cache;
        private readonly IServiceProvider _services;
        private readonly IReadOnlySet<string> _budgeted;
        private readonly ILogger<HostedBarWarmer> _logger;
        private readonly Func<DateTime> _utcNow;
        private readonly Queue<DateTime> _budgetedWarms = new();

        public HostedBarWarmer(SharedBarCache cache, IServiceProvider services, IReadOnlySet<string> budgetedProviders,
            ILogger<HostedBarWarmer> logger, Func<DateTime>? utcNow = null)
        {
            _cache = cache;
            _services = services;
            _budgeted = budgetedProviders;
            _logger = logger;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Its own DataService, built the first time there is something to warm: loading the
            // provider plugins is not free, and a quiet site (or a test server) never needs them.
            IServiceScope? scope = null;
            IDataService? data = null;
            try
            {
                var lastCounts = _utcNow();
                using var timer = new PeriodicTimer(Tick);
                while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
                {
                    if (_utcNow() - lastCounts >= CountsEvery)
                    {
                        lastCounts = _utcNow();
                        var c = _cache.Counts;
                        _logger.LogInformation("Shared bars: {Entries} kept, {Hits} served from a copy, {Joins} joined a running fetch, {Fetches} fetched.",
                            c.Entries, c.Hits, c.Joins, c.Fetches);
                    }

                    if (data is null)
                    {
                        if (_cache.DueForWarming(Tick * 2, AskedWithin, 1).Count == 0) continue;
                        // Guarded: an exception out of a BackgroundService stops the whole host,
                        // and the site must never go down because the warmer could not start.
                        try
                        {
                            scope = _services.CreateScope();
                            var built = scope.ServiceProvider.GetRequiredService<IDataService>();
                            await built.InitializeAsync(scope.ServiceProvider.GetRequiredService<IPluginLoaderService>()).ConfigureAwait(false);
                            data = built;
                        }
                        catch (Exception ex) when (ex is not OperationCanceledException)
                        {
                            _logger.LogWarning(ex, "The chart warmer could not start; visitors fetch their own charts until it can.");
                            scope?.Dispose();
                            scope = null;
                            continue;
                        }
                    }
                    await WarmOnceAsync(data, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            finally
            {
                scope?.Dispose();
            }
        }

        /// <summary>One pass: refresh what is due, one at a time so the warmer never bursts.
        /// Returns how many it refreshed.</summary>
        public async Task<int> WarmOnceAsync(IDataService data, CancellationToken ct)
        {
            int warmed = 0;
            // Lead of two ticks: a copy that would run out before the pass after next is due now.
            foreach (var (provider, request) in _cache.DueForWarming(Tick * 2, AskedWithin, MaxPerTick))
            {
                // Analytics series have their own long-lived disk cache in DataService; asking
                // again would only read it back.
                if (DataService.AnalyticsCacheKey(provider, request) != null) continue;
                if (_budgeted.Contains(provider) && !TakeBudgetedWarm()) continue;
                try
                {
                    using (SharedBarCache.Refreshing())
                        await data.FetchOhlcvAsync(provider, request, ct).ConfigureAwait(false);
                    warmed++;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    // A failed warm costs nothing: the copy simply runs out and the next visitor
                    // fetches, with their own retries and their own "failed to load" if it fails.
                    _logger.LogDebug(ex, "Warming {Provider} {Symbol} {Timeframe} failed.", provider, request.Symbol, request.Timeframe);
                }
            }
            return warmed;
        }

        private bool TakeBudgetedWarm()
        {
            var now = _utcNow();
            while (_budgetedWarms.Count > 0 && now - _budgetedWarms.Peek() >= TimeSpan.FromMinutes(1))
                _budgetedWarms.Dequeue();
            if (_budgetedWarms.Count >= BudgetedWarmsPerMinute) return false;
            _budgetedWarms.Enqueue(now);
            return true;
        }
    }
}
