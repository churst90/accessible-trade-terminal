using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Enums;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services
{
    public class DataService : IDataService
    {
        private readonly List<IMarketDataProvider> _providers = new();
        private readonly List<IProviderPlugin> _plugins = new();
        private readonly ILogger<DataService> _logger;
        private readonly ICacheService _cacheService;
        private readonly IApiKeyService _apiKeyService;
        private readonly ICredentialInUseRegistry _credentialsInUse;
        private readonly SharedBarCache? _sharedBars;
        private bool _isInitialized;

        /// <param name="sharedBars">The hosted head's one-copy-for-every-visitor bar cache; null
        /// everywhere else (the desktop has nobody to share with). See <see cref="SharedBarCache"/>.</param>
        public DataService(IPluginLoaderService pluginLoader, ILogger<DataService> logger, ICacheService cacheService, IApiKeyService apiKeyService, ICredentialInUseRegistry credentialsInUse, SharedBarCache? sharedBars = null)
        {
            _logger = logger;
            _cacheService = cacheService;
            _apiKeyService = apiKeyService;
            _credentialsInUse = credentialsInUse;
            _sharedBars = sharedBars;
        }

        /// <inheritdoc />
        public ApiKeyConfig? CredentialInUse(string providerName) => _credentialsInUse.For(providerName);

        /// <summary>
        /// Push a credential into a provider and record it as the one in use — the single write
        /// path, so the record cannot drift from what <c>Configure</c> was actually given.
        /// </summary>
        private void ConfigureWith(IMarketDataProvider provider, ApiKeyConfig key)
        {
            provider.Configure(CredentialFor(key));
            _credentialsInUse.Record(provider.Name, key);
        }

        public async Task InitializeAsync(IPluginLoaderService pluginLoader)
        {
            if (_isInitialized) return;

            try 
            {
                _logger.LogInformation("Initializing DataService plugins...");
                
                // 1. Scan the base execution directory (where MAUI often flattens DLLs)
                var baseDir = AppDomain.CurrentDomain.BaseDirectory;
                LoadPluginsFromPath(pluginLoader, baseDir);

                // 2. Scan a specific Plugins subfolder if it exists
                var installPath = Path.Combine(baseDir, "Plugins");
                if (Directory.Exists(installPath)) LoadPluginsFromPath(pluginLoader, installPath);

                // 3. Load from Writable User Directory (User Drop-ins)
                // PlatformPaths, not GetFolderPath: an empty return on Unix would make this
                // RELATIVE and load DLLs out of the process's working directory. Machine-level by
                // design — plugin drop-ins are executable code, never per-user state.
                var userPath = Path.Combine(PlatformPaths.AppDataRoot(), "Plugins");
                if (!Directory.Exists(userPath)) Directory.CreateDirectory(userPath);
                LoadPluginsFromPath(pluginLoader, userPath);
                
                _logger.LogInformation("Total Unique Loaded Data Providers: {Count}.", _providers.Count);
                _isInitialized = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Plugin initialization failed");
            }
        }

        private void LoadPluginsFromPath(IPluginLoaderService pluginLoader, string path)
        {
            if (!Directory.Exists(path)) return;

            try 
            {
                var loadedPlugins = pluginLoader.LoadPlugins<IProviderPlugin>(path).ToList();
                foreach (var plugin in loadedPlugins)
                {
                    if (_plugins.Any(p => p.Name == plugin.Name)) continue;
                    _plugins.Add(plugin);
                    var dataProvider = plugin.GetCapability<IMarketDataProvider>();
                    if (dataProvider != null) _providers.Add(dataProvider);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during plugin loading from {Path}.", path);
            }
        }

        /// <summary>
        /// The single way this service turns a provider NAME into a provider object.
        ///
        /// <para>
        /// Exact (case-insensitive) match first. Only if nothing matches exactly does the
        /// spelling-tolerant comparison run, and only an UNAMBIGUOUS loose match counts —
        /// so a name typed with a space in the wrong place still finds its provider, while
        /// two providers with similar names can never be confused for one another. The
        /// caller that made this necessary was the API-keys dropdown, which offered
        /// "TwelveData" for a provider that calls itself "Twelve Data": the key saved fine,
        /// resolved to nothing here, and the symbol list went on demanding a key the user
        /// had already supplied.
        /// </para>
        /// </summary>
        private IMarketDataProvider? FindProvider(string? providerName)
        {
            if (string.IsNullOrWhiteSpace(providerName)) return null;

            var exact = _providers.FirstOrDefault(p => p.Name.Equals(providerName, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;

            var loose = _providers.Where(p => ProviderNames.Match(p.Name, providerName)).ToList();
            return loose.Count == 1 ? loose[0] : null;
        }

        private async Task EnsureProviderConfiguredAsync(string providerName, string marketType = "Spot")
        {
            var provider = FindProvider(providerName);
            if (provider == null) return;

            var key = await _apiKeyService.GetKeyForProviderAsync(providerName, marketType).ConfigureAwait(false);
            if (key != null) ConfigureWith(provider, key);
        }

        /// <summary>
        /// The session credential as a provider sees it.
        ///
        /// <para>
        /// <b><see cref="ApiKeyConfig.Environment"/> is part of the credential, not a label on
        /// it.</b> Five plugins read <c>"Environment"</c> out of this dictionary to choose which
        /// HOST they sign against — Gemini (<c>api.sandbox.gemini.com</c>), Kraken Futures (demo),
        /// Tradier (<c>sandbox.tradier.com</c>), Alpaca (live vs paper) and Oanda (practice vs
        /// live) — and until 2026-09-06 neither of the two places that build this dictionary put
        /// it in. Every one of those plugins therefore saw no Environment at all and fell to its
        /// default:
        /// </para>
        /// <list type="bullet">
        ///   <item>Gemini and Kraken Futures defaulted to LIVE, so a profile marked Paper signed
        ///   its sandbox key against the live venue. The venue does not know that key, so the
        ///   terminal reported "no key" and reconnected — the reported symptom, and one that
        ///   looks like a broken key rather than a wrong host.</item>
        ///   <item>Alpaca defaulted to paper, so a LIVE profile quietly traded on paper.</item>
        ///   <item><b>Tradier defaulted to LIVE, so a profile marked sandbox would have placed
        ///   real orders at a real broker.</b> That is the one that fails dangerous.</item>
        /// </list>
        /// <para>
        /// A field the user sets in the API-keys dialog and nothing downstream ever receives is
        /// the same defect as the provider-name drift of 2026-08-31, one field over. One builder,
        /// both call sites.
        /// </para>
        /// </summary>
        /// <remarks>Internal rather than private so the vocabulary and the POLARITY can be
        /// pinned as the pure function they are. The end-to-end "it reaches Configure" property
        /// needs a real DataService and is tested once; asserting the mapping through six of
        /// those made every case pay for a plugin scan and a real app-data directory, which is
        /// process-wide state and raced the bUnit tests.</remarks>
        internal static Dictionary<string, string> CredentialFor(ApiKeyConfig key)
        {
            // "Paper" is this app's word for "not the real venue". Plugins spell the same fact
            // differently — Gemini, Kraken Futures, Tradier, Alpaca and Oanda read "Environment";
            // BINANCE READS "Testnet" AND NOTHING ELSE. Only a unit test had ever supplied that
            // key, so a Binance profile marked Paper kept _isTestnet = false and signed against
            // LIVE BINANCE, which is the dangerous direction: the user believes they are on the
            // testnet and they are on the real exchange with real money.
            //
            // Both spellings are sent, derived from the one fact, for exactly the reason
            // GeneralOrderService.NormaliseTrigger sends both spellings of a stop trigger: a
            // field that means the same thing as another field will be filled in inconsistently
            // forever unless one place makes them agree.
            // ── The polarity is FAIL-SAFE, and it has to be ──────────────────────────
            // Anything that is not explicitly "Live" is treated as the practice environment,
            // rather than "anything that is not Paper is live". Legacy profiles stored before
            // this field existed carry an EMPTY environment, and under the other polarity every
            // one of them would have been handed to its plugin as a live-money credential. The
            // cost of being wrong is not symmetric: a live order placed on a practice account is
            // an inconvenience, and a practice order placed on a live account is money.
            bool live = ProviderConfigKeys.IsLive(key.Environment);

            return new()
            {
                { "ApiKey", key.ApiKey },
                { "ApiSecret", key.ApiSecret ?? "" },
                { "Passphrase", key.Passphrase ?? "" },
                // NORMALISED to exactly one of two words, never the empty string a legacy profile
                // holds: five plugins compare this against a literal and an unrecognised value
                // sends most of them live.
                { "Environment", live ? "Live" : "Paper" },
                { "Testnet", live ? "false" : "true" },
            };
        }


        /// <summary>
        /// Configure every provider that has an active stored key, directly from the
        /// key store. Provider configuration is otherwise lazy (first data fetch), but
        /// <see cref="MarketOrchestrator"/>.RefreshSymbolsAsync gates on
        /// <c>IsConfigured</c> *before* that fetch — so without this a key-required
        /// provider shows the "API key required" sentinel and never self-configures.
        /// Call once after <see cref="InitializeAsync"/>, and again after a key is saved.
        /// Idempotent: skips providers that are already configured. Configures from the
        /// key directly, so it is unaffected by the MarketType/sub-type lookup mismatch.
        /// </summary>
        public async Task ConfigureStoredKeyProvidersAsync()
        {
            if (!_isInitialized) return;

            List<ApiKeyConfig> keys;
            try { keys = await _apiKeyService.GetAllKeysAsync().ConfigureAwait(false); }
            catch (Exception ex) { _logger.LogWarning(ex, "Could not load stored keys for provider configuration."); return; }

            foreach (var k in keys)
            {
                // AllowsWithdrawal is checked even though such profiles are never
                // active through the UI: the flag predates its checkbox and was set
                // by editing storage, so an active withdrawal profile can exist —
                // and its key must never become a provider's session credential.
                if (!k.IsActive || k.AllowsWithdrawal || string.IsNullOrEmpty(k.ApiKey)) continue;
                var provider = FindProvider(k.Provider);
                if (provider == null)
                {
                    // This used to be a silent `continue`, and silence is what made the
                    // "TwelveData" vs "Twelve Data" mismatch undiagnosable: the key was
                    // stored, the modal said saved, and the only symptom anywhere was a
                    // dropdown that still read "API key required". A stored credential
                    // that names a provider nothing answers to is always a mistake worth
                    // printing — the name is a hand-typed string, and the fix is to say
                    // which one did not land.
                    _logger.LogWarning(
                        "Stored key '{Nickname}' names provider '{Provider}', which no loaded provider "
                      + "answers to — the key is stored but unused. Loaded providers: {Loaded}.",
                        k.Nickname, k.Provider, string.Join(", ", _providers.Select(p => p.Name)));
                    continue;
                }
                if (provider.IsConfigured) continue;
                try
                {
                    ConfigureWith(provider, k);
                    _logger.LogInformation("Configured provider {Provider} from stored key '{Nickname}'.", k.Provider, k.Nickname);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to configure provider {Provider} from stored key.", k.Provider);
                }
            }
        }

        /// <summary>
        /// <b>Point a provider at one specific stored key, unconditionally.</b>
        ///
        /// <para>
        /// <see cref="ConfigureStoredKeyProvidersAsync"/> skips any provider already reporting
        /// <c>IsConfigured</c>. That guard is right for startup — it stops a second pass undoing
        /// the first — and it is exactly wrong for a user CHOOSING a key: seven plugins report
        /// <c>IsConfigured</c> unconditionally, so for them the skip fires every time and the
        /// dashboard's key switcher changed nothing at all. This path has no skip.
        /// </para>
        ///
        /// <para>
        /// Returns the key that is now in use, or null when the provider or the nickname could
        /// not be found — the caller must SAY so rather than leaving the previous credential
        /// silently in place, because the user has just been told the key changed. A withdrawal
        /// profile is refused here as it is everywhere else on the trading path.
        /// </para>
        ///
        /// <para>Publishing <c>ApiKeysChangedEvent</c> is the caller's job: this service has no
        /// event bus, and the UI that made the change knows what else it needs to refresh.</para>
        /// </summary>
        public async Task<ApiKeyConfig?> ReconfigureProviderAsync(string providerName, string nickname)
        {
            if (!_isInitialized) return null;
            var provider = FindProvider(providerName);
            if (provider == null)
            {
                _logger.LogWarning("Cannot switch key: no loaded provider answers to '{Provider}'.", providerName);
                return null;
            }

            List<ApiKeyConfig> keys;
            try { keys = await _apiKeyService.GetKeysForProviderAsync(providerName).ConfigureAwait(false); }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not load stored keys while switching {Provider} to '{Nickname}'.", providerName, nickname);
                return null;
            }

            var key = keys.FirstOrDefault(k => k.Nickname == nickname);
            if (key == null || string.IsNullOrEmpty(key.ApiKey) || key.AllowsWithdrawal)
            {
                _logger.LogWarning("Cannot switch {Provider} to '{Nickname}': no such usable trading profile.", providerName, nickname);
                return null;
            }

            try
            {
                ConfigureWith(provider, key);
                _logger.LogInformation("Provider {Provider} now signs with stored key '{Nickname}' ({Environment}).",
                    provider.Name, key.Nickname, key.Environment);
                return key;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to configure {Provider} from stored key '{Nickname}'.", providerName, nickname);
                return null;
            }
        }

        public void RegisterProvider(IMarketDataProvider provider)
        {
            if (_providers.Any(p => p.Name.Equals(provider.Name, StringComparison.OrdinalIgnoreCase)))
                return;
            _providers.Add(provider);
        }

        public Task<List<string>> LoadAvailableMarketsAsync()
        {
            if (!_isInitialized) return Task.FromResult(new List<string>());
            var markets = new HashSet<MarketType>();
            foreach (var provider in _providers)
            {
                foreach (var m in provider.SupportedMarkets) markets.Add(m);
            }
            return Task.FromResult(markets.Select(m => m.ToString()).ToList());
        }

        public Task<List<string>> LoadProvidersAsync()
        {
            if (!_isInitialized) return Task.FromResult(new List<string>());
            return Task.FromResult(_providers.Select(p => p.Name).ToList());
        }

        public Task<List<string>> LoadProvidersByMarketTypeAsync(string marketType)
        {
            if (!_isInitialized) return Task.FromResult(new List<string>());
            if (Enum.TryParse<MarketType>(marketType, out var type))
            {
                // Defense-in-depth: an analytics market (OnChain / Economic / Derivatives /
                // Sentiment) is non-tradeable by definition, so only SingleValueLine providers
                // may appear there. Tradeable markets (Crypto / Stock / Forex / etc.) get Ohlcv
                // providers only. Even if a plugin mis-declares SupportedMarkets, the DataShape
                // check prevents an analytics provider from leaking into a tradeable dropdown.
                bool isAnalyticsMarket =
                    type == MarketType.OnChain    ||
                    type == MarketType.Economic   ||
                    type == MarketType.Derivatives ||
                    type == MarketType.Sentiment;

                // MyData is exempt: for imported CSVs the shape belongs to the SYMBOL, not the
                // provider (an OHLCV import is candles, a budget column is a line), and
                // MyDataProvider answers per symbol via GetDataShapeForSymbol. Reading its
                // class-level default as a verdict dropped the only provider this market has,
                // leaving My Data listed — LoadAvailableMarketsAsync applies no shape filter —
                // with an empty provider dropdown behind it. The rule above guards against a
                // plugin mis-declaring SupportedMarkets; MyData has nothing to guard against.
                bool shapeIsPerSymbol = type == MarketType.MyData;

                // Bonds takes either shape: Interactive Brokers sells bond OHLCV, and FRED
                // serves the Treasury yield curve as daily single-value lines.
                bool acceptsBothShapes = type == MarketType.Bonds;

                return Task.FromResult(_providers
                    .Where(p => p.SupportedMarkets.Contains(type))
                    .Where(p => shapeIsPerSymbol || acceptsBothShapes
                        || (isAnalyticsMarket
                            ? p.DataShape == ProviderDataShape.SingleValueLine
                            : p.DataShape == ProviderDataShape.Ohlcv))
                    .Select(p => p.Name)
                    .ToList());
            }
            return Task.FromResult(new List<string>());
        }

        public async Task<List<string>> GetSupportedSubTypesAsync(string providerName, string marketTypeStr)
        {
            if (!_isInitialized) return new List<string> { "Spot" };
            var provider = FindProvider(providerName);
            if (provider == null) return new List<string> { "Spot" };

            if (Enum.TryParse<MarketType>(marketTypeStr, out var marketType))
            {
                return await provider.GetSupportedSubTypesAsync(marketType).ConfigureAwait(false);
            }
            return new List<string> { "Spot" };
        }

        public async Task<List<string>> LoadSymbolsAsync(string marketInfo, string providerName)
        {
            if (!_isInitialized) return new List<string>();
            var provider = FindProvider(providerName);
            if (provider == null) return new List<string>();

            var parts = marketInfo.Split('|');
            string marketTypeStr = parts[0];
            string subType = parts.Length > 1 ? parts[1] : "Spot";

            await EnsureProviderConfiguredAsync(providerName, subType).ConfigureAwait(false);

            // My Data symbols change the moment the user imports a file — the
            // 24h cache below would hide new datasets until tomorrow.
            bool cacheable = !marketTypeStr.Equals(nameof(MarketType.MyData), StringComparison.OrdinalIgnoreCase);

            var cacheKey = $"symbols_{providerName}_{marketInfo}";
            if (cacheable)
            {
                var cached = await _cacheService.GetAsync<List<string>>(cacheKey).ConfigureAwait(false);
                if (cached != null) return cached;
            }

            try
            {
                if (Enum.TryParse<MarketType>(marketTypeStr, out var marketType))
                {
                    var symbols = await provider.GetAvailableSymbolsAsync(marketType, subType).ConfigureAwait(false);
                    if (cacheable && symbols != null && symbols.Any())
                    {
                        await _cacheService.SetAsync(cacheKey, symbols, TimeSpan.FromHours(24)).ConfigureAwait(false);
                    }
                    return symbols ?? new List<string>();
                }
                return new List<string>();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to load symbols for {Provider} ({Market}).", providerName, marketInfo);
                return new List<string>();
            }
        }

        /// <summary>
        /// Fetches bars from one provider.
        ///
        /// <para>
        /// <b>Throws.</b> This method is the innermost body of the pipeline's retry +
        /// circuit-breaker policy (<see cref="DataOrchestrator"/>), and it used to end
        /// in <c>catch (Exception) { return empty; }</c>. That one catch made the whole
        /// resilience layer decorative: no transport exception could reach the policy,
        /// so the retries never retried, the breakers never tripped,
        /// <c>onBreak</c>/<c>onReset</c> never fired, and neither
        /// <c>ConnectionStatusEvent(Error)</c> nor <c>DataTrigger.ErrorOccurred</c> was
        /// reachable from a network failure. The only symptom a user ever got was an
        /// empty chart — silence, on a terminal whose entire premise is that you cannot
        /// see the screen.
        /// </para>
        /// <para>
        /// A policy whose body cannot fail is not a policy. Every caller
        /// (<see cref="HistoricalDataFetcher"/> via the orchestrator's policy and
        /// <c>MarketFeeds</c>) has its own terminal handler, so
        /// letting the exception out costs nothing and is what makes the layer real.
        /// </para>
        /// </summary>
        public async Task<(List<Ohlcv> Ohlcv, List<(long Timestamp, double Volume)> Volume)> FetchOhlcvAsync(string providerName, MarketDataRequest request, CancellationToken ct = default)
        {
            if (!_isInitialized) return (new List<Ohlcv>(), new List<(long, double)>());
            var provider = FindProvider(providerName);
            if (provider == null) return (new List<Ohlcv>(), new List<(long, double)>());

            var parts = request.Market.Split('|');
            string subType = parts.Length > 1 ? parts[1] : "Spot";
            await EnsureProviderConfiguredAsync(providerName, subType).ConfigureAwait(false);

            // ── Analytics series cache ──────────────────────────────────────────────
            // Economic / on-chain / derivatives / sentiment series are published on a slow
            // schedule — FRED revises daily at best, most on-chain metrics are one point per
            // day — yet every chart load, asset switch and timeframe change re-fetched them
            // from scratch. That is wasted latency for the user and wasted quota against
            // providers that meter us (FRED allows 120 requests/minute; the free CoinGecko
            // tier is far tighter).
            //
            // Only analytics markets are cached. Live crypto/stock bars must NOT be: the last
            // bar changes on every tick, and serving a cached one would freeze the chart.
            //
            // Both halves are guarded on their own: a corrupt or unreadable cache file is a
            // LOCAL fault, and letting it out of here would count against the network circuit
            // breaker and be announced to the user as a connection problem. Falling through to
            // the provider is always the right answer.
            var cacheKey = AnalyticsCacheKey(providerName, request);
            if (cacheKey != null)
            {
                try
                {
                    var hit = await _cacheService.GetAsync<CachedSeries>(cacheKey).ConfigureAwait(false);
                    if (hit?.Bars is { Count: > 0 })
                    {
                        _logger.LogDebug("Analytics cache hit for {Provider} {Symbol} {Timeframe}.",
                            providerName, request.Symbol, request.Timeframe);
                        return (hit.Bars, hit.Volume.Select(v => (v.Timestamp, v.Volume)).ToList());
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Analytics cache read failed for {Key}; fetching from the provider.", cacheKey);
                }
            }

            // The CANCELLABLE overload. Providers that have not opted in get the default
            // interface implementation, which forwards to the uncancellable one — so this is
            // never worse than before, and is genuinely abortable wherever a provider threads
            // the token into its HttpClient calls.
            //
            // On the hosted head the fetch goes through the shared bar cache: one copy for every
            // visitor, one request for visitors asking at the same moment, and one budget for a
            // server-wide key. It lives a fraction of a bar on a live chart, so it never freezes one.
            ct.ThrowIfCancellationRequested();
            var fetched = _sharedBars is { } shared
                ? await shared.GetOrFetchAsync(provider.Name, request, token => provider.FetchOhlcvAsync(request, token), ct).ConfigureAwait(false)
                : await provider.FetchOhlcvAsync(request, ct).ConfigureAwait(false);

            if (cacheKey != null && fetched.Ohlcv is { Count: > 0 })
            {
                try
                {
                    var payload = new CachedSeries
                    {
                        Bars   = fetched.Ohlcv,
                        Volume = fetched.Volume.Select(v => new CachedVolumePoint
                        {
                            Timestamp = v.Timestamp,
                            Volume    = v.Volume
                        }).ToList()
                    };
                    await _cacheService.SetAsync(cacheKey, payload, AnalyticsCacheTtl(request.Timeframe))
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Analytics cache write failed for {Key}; the bars are still returned.", cacheKey);
                }
            }

            return fetched;
        }

        // ── Analytics series cache ───────────────────────────────────────────────────────
        //
        // Cached to disk via ICacheService, whose directory is deliberately SHARED across hosted
        // users (public market data, one copy for everyone). So the first person to chart CPI
        // warms it for the next — which is the point of caching a research dataset rather than a
        // per-user one.

        /// <summary>Analytics markets: published on a slow schedule, safe to serve from cache.
        /// Kept in step with MarketOrchestrator.AnalyticsCategories.</summary>
        private static readonly string[] CacheableMarkets =
            { "Economic", "OnChain", "Derivatives", "Sentiment" };

        /// <summary>
        /// The cache key for an analytics request, or <c>null</c> when this request must always hit
        /// the provider (any tradeable market — its last bar moves on every tick).
        /// </summary>
        // Internal (not private): the cache POLICY — which markets, and for how long — is the part
        // worth pinning in tests, and it is pure. See AnalyticsSeriesCacheTests.
        public static string? AnalyticsCacheKey(string providerName, MarketDataRequest request)
        {
            // "Economic|Standard" → "Economic".
            string category = (request.Market ?? "").Split('|')[0];
            if (!CacheableMarkets.Contains(category, StringComparer.OrdinalIgnoreCase)) return null;

            // Every field that changes the response is in the key. Since/Until included: a
            // historical window request must not be served the live-edge window.
            return $"series_{providerName}_{request.Market}_{request.Symbol}_{request.Timeframe}_" +
                   $"{request.Limit}_{request.Since?.ToString() ?? "-"}_{request.Until?.ToString() ?? "-"}";
        }

        /// <summary>
        /// How long an analytics series stays fresh: half its bar interval, clamped to 15 minutes
        /// … 12 hours. A daily series (FRED, most on-chain metrics) caches for 12 h — it cannot
        /// change more often than daily anyway — while hourly derivatives data (funding, open
        /// interest) refreshes every 30 minutes. The clamp is what keeps a bad or missing timeframe
        /// string from producing either a useless 0-second TTL or a week-long stale chart.
        /// </summary>
        internal static TimeSpan AnalyticsCacheTtl(string timeframe)
        {
            long barMs = TimeframeUtility.ToMilliseconds(timeframe ?? "");
            if (barMs <= 0) return TimeSpan.FromHours(1);
            var half = TimeSpan.FromMilliseconds(barMs / 2.0);
            if (half < TimeSpan.FromMinutes(15)) return TimeSpan.FromMinutes(15);
            if (half > TimeSpan.FromHours(12)) return TimeSpan.FromHours(12);
            return half;
        }

        /// <summary>Cache payload. A DTO rather than the raw
        /// <c>(List&lt;Ohlcv&gt;, List&lt;(long, double)&gt;)</c> tuple because System.Text.Json
        /// does not round-trip ValueTuple — its members are fields, not properties, so a tuple
        /// serialises to <c>{}</c> and every cache read would come back empty.</summary>
        private sealed class CachedSeries
        {
            public List<Ohlcv> Bars { get; set; } = new();
            public List<CachedVolumePoint> Volume { get; set; } = new();
        }

        private sealed class CachedVolumePoint
        {
            public long Timestamp { get; set; }
            public double Volume { get; set; }
        }

        public Task<List<MarketType>> GetSupportedMarketsForProviderAsync(string providerName)
        {
            if (!_isInitialized) return Task.FromResult(new List<MarketType>());
            var provider = FindProvider(providerName);
            return Task.FromResult(provider != null ? provider.SupportedMarkets : new List<MarketType>());
        }

        public async Task<List<string>> GetSupportedTimeframesAsync(string providerName)
        {
            if (!_isInitialized) return new List<string>();
            var provider = FindProvider(providerName);
            return provider != null ? await provider.GetSupportedTimeframesAsync().ConfigureAwait(false) : new List<string>();
        }

        public List<string> GetNativeTimeframes(string providerName)
        {
            if (!_isInitialized) return new List<string>();
            return FindProvider(providerName)?.NativelySupportedTimeframes?.ToList() ?? new List<string>();
        }

        public Task<bool> IsProviderConfiguredAsync(string providerName) =>
            Task.FromResult(IsProviderConfigured(providerName));

        public bool IsProviderConfigured(string providerName)
        {
            if (!_isInitialized) return false;
            var provider = FindProvider(providerName);
            return provider?.IsConfigured ?? false;
        }

        public Task<bool> ProviderRequiresApiKeyAsync(string providerName)
        {
            if (!_isInitialized) return Task.FromResult(false);
            var provider = FindProvider(providerName);
            return Task.FromResult(provider?.RequiresApiKey ?? false);
        }

        public async Task<(List<OrderBookEntry> Bids, List<OrderBookEntry> Asks)> GetOrderBookAsync(string providerName, string symbol, int limit = 10)
        {
            if (!_isInitialized) return (new List<OrderBookEntry>(), new List<OrderBookEntry>());
            var provider = FindProvider(providerName);
            if (provider == null) return (new List<OrderBookEntry>(), new List<OrderBookEntry>());
            
            await EnsureProviderConfiguredAsync(providerName, "Spot").ConfigureAwait(false);

            try
            {
                return await provider.GetOrderBookAsync(symbol, limit).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to get order book for {Symbol} from {Provider}.", symbol, providerName);
                return (new List<OrderBookEntry>(), new List<OrderBookEntry>());
            }
        }

        public Task<IMarketDataProvider?> GetProviderAsync(string name)
        {
            if (!_isInitialized) return Task.FromResult<IMarketDataProvider?>(null);
            return Task.FromResult<IMarketDataProvider?>(FindProvider(name));
        }

        public Task<IProviderPlugin?> GetPluginAsync(string name)
        {
            if (!_isInitialized) return Task.FromResult<IProviderPlugin?>(null);
            return Task.FromResult<IProviderPlugin?>(_plugins.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
        }
    }
}
