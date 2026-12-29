using System.Reactive.Linq;
using System.Reactive.Subjects;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services
{
    public interface IMarketOrchestrator
    {
        string SelectedMarket { get; set; }
        string SelectedAnalyticsType { get; set; }
        string SelectedProvider { get; set; }
        string SelectedSubType { get; set; }
        string SelectedSymbol { get; set; }
        string SelectedTimeframe { get; set; }

        IReadOnlyList<string> AvailableMarkets { get; }
        IReadOnlyList<string> AvailableAnalyticsTypes { get; }
        IReadOnlyList<string> AvailableProviders { get; }
        IReadOnlyList<string> AvailableSubTypes { get; }
        IReadOnlyList<string> AvailableSymbols { get; }
        IReadOnlyList<string> AvailableTimeframes { get; }

        /// <summary>Fires after any list (markets, providers, symbols, timeframes) changes.</summary>
        IObservable<MarketOrchestrator.Unit> PipelineUpdated { get; }

        /// <summary>Full refresh: reloads markets, then cascades through providers → symbols → timeframes.</summary>
        Task RefreshPipelineAsync();

        /// <summary>Reload the provider list for the current market selection.</summary>
        Task RefreshProvidersAsync();

        /// <summary>Reload the symbol and timeframe lists for the current provider selection.</summary>
        Task RefreshSymbolsAsync();

        /// <summary>Load chart data for the currently selected symbol/timeframe/provider.</summary>
        Task LoadChartAsync();

        /// <summary>
        /// The Go bar's load: start from the chart ON SCREEN (not from a toolbar selection the
        /// user changed without pressing Load), apply only the parts given, refresh the
        /// provider's lists only when the provider changes, read the provider back so a
        /// hosted refusal becomes a spoken one, then load through the normal path. The public
        /// setters are used so the toolbar receives its <c>PipelineUpdated</c> pulses.
        /// </summary>
        Task<GoBar.GoBarLoadOutcome> LoadOnActiveTabAsync(
            string? provider, string? symbol, string? timeframe,
            MarketType? market, string? subType);

        /// <summary>
        /// Loads the workspace's ACTIVE tab from its restored identity — used after a session
        /// resume or workspace load, which restore tab config (identity/series) but not data.
        /// Without this the tab shows no live price until the user clicks Load Chart. Syncs the
        /// orchestrator's selection to the restored identity and runs the same snapshot
        /// catch-up the tab-switch path uses (a full fetch when the snapshot is empty).
        /// </summary>
        Task LoadRestoredActiveTabAsync();

        /// <summary>
        /// A first visit (no saved session): selects <see cref="FirstVisitDefaults"/> (Crypto,
        /// Bitstamp, BTC/USDT, 1d) and loads that chart, without its "Ready." (the startup
        /// greeting names it). Says nothing: the outcome is for the greeting. Does nothing when a
        /// chart is already open, and never falls back to some other first item when Bitstamp
        /// or the symbol is not on offer, so the Welcome screen stays.
        /// </summary>
        Task<FirstVisitOutcome> OpenFirstVisitChartAsync();

        /// <summary>
        /// On the website: providers the desktop app has that the website leaves out, in their
        /// own spelling, so the Go bar can say "Coinbase is not on the website" instead of "No
        /// provider called coinbase". Empty on the desktop, where nothing is left out.
        /// </summary>
        IReadOnlyList<string> ProvidersNotOffered => Array.Empty<string>();

        /// <summary>
        /// Peeks at the currently-selected provider's declared <see cref="Sdk.Plugins.ProviderDataShape"/>
        /// without triggering a data fetch. Used by the toolbar to pre-flight whether
        /// clicking Load Chart would cause a shape-change strip, so the user can be
        /// warned and offered the "Open in New Tab" alternative before losing work.
        /// Returns <see cref="Sdk.Plugins.ProviderDataShape.Ohlcv"/> if the provider lookup fails.
        /// </summary>
        Task<Sdk.Plugins.ProviderDataShape> GetSelectedProviderDataShapeAsync();

        /// <summary>
        /// Opens a new tab, sets the currently-selected market/provider/symbol/timeframe
        /// on it, and loads the chart — without touching the previously active tab. This
        /// is the "Open in New Tab" path from the shape-change warning dialog: the user
        /// can preview an analytics metric without losing their trading tab's indicators
        /// or drawings. Preserves all toolbar selections before returning.
        /// </summary>
        Task LoadChartInNewTabAsync();
    }

    public class MarketOrchestrator : IMarketOrchestrator, IDisposable
    {
        private readonly IDataService _dataService;
        private readonly IDataManager _dataManager;
        private readonly IWorkspaceStore _store;
        private readonly IWorkspaceInitializer _workspaceInitializer;
        private readonly IEventBus _eventBus;
        private readonly Subject<Unit> _pipelineUpdated = new();
        private readonly MarketStateMachine _stateMachine;
        private IDisposable? _tabSwitchedSub;
        private IDisposable? _apiKeysChangedSub;

        private string _selectedMarket = "";
        private string _selectedProvider = "";
        private string _selectedSubType = "Spot";
        private string _selectedSymbol = "";
        private string _selectedTimeframe = "1h";

        // True only while OpenFirstVisitChartAsync runs: the symbol step of the cascade then
        // prefers FirstVisitDefaults.Symbol over the provider's first listed symbol.
        private bool _firstVisitSymbolWanted;

        private List<string> _availableMarkets = new();
        private List<string> _availableProviders = new();
        private List<string> _availableSubTypes = new() { "Spot" };
        private List<string> _availableSymbols = new();
        private List<string> _availableTimeframes = new();
        private string _selectedAnalyticsType = "";
        private List<string> _availableAnalyticsTypes = new();

        /// <summary>
        /// Umbrella entry shown in the Market dropdown that groups every non-tradeable
        /// data category. Selecting it reveals the Analytics-type dropdown (Economic,
        /// OnChain, …). Replaces the old Trading/Analytics mode toggle: the market
        /// choice is now the single source of truth for trading-vs-analytics.
        /// </summary>
        public const string AnalyticsMarket = "Analytics";

        // The non-tradeable data categories. Each hosts analytics providers whose data is
        // SingleValueLine rather than OHLCV. New categories join here so they surface under
        // the Analytics umbrella instead of leaking into the tradeable market list.
        private static readonly string[] AnalyticsCategories =
            { "Economic", "OnChain", "Derivatives", "Sentiment" };

        private static bool IsAnalyticsCategory(string market) =>
            AnalyticsCategories.Contains(market, StringComparer.OrdinalIgnoreCase);

        // The real category key that drives provider/symbol loading and the chart identity:
        // the chosen analytics type when the umbrella is selected, otherwise the market itself.
        private string EffectiveMarket =>
            string.Equals(_selectedMarket, AnalyticsMarket, StringComparison.OrdinalIgnoreCase)
                ? _selectedAnalyticsType
                : _selectedMarket;

        public MarketState CurrentState => _stateMachine.CurrentState;
        public IObservable<MarketState> StateChanged => _stateMachine.StateChanged;

        // Simple properties — callers use the explicit Refresh* methods to trigger
        // the async cascade and surface exceptions rather than fire-and-forget setters.
        public string SelectedMarket
        {
            get => _selectedMarket;
            set { _selectedMarket = value; }
        }

        public string SelectedAnalyticsType
        {
            get => _selectedAnalyticsType;
            set { _selectedAnalyticsType = value; }
        }

        public string SelectedProvider
        {
            get => _selectedProvider;
            // Curated-data guard (hosted): reject a non-whitelisted provider so a
            // crafted request can't escape the server-keyed set even if the UI is bypassed.
            set { if (_demo.RestrictsData && !_demo.IsProviderAllowed(value)) return; _selectedProvider = value; }
        }

        public string SelectedSubType
        {
            get => _selectedSubType;
            set { _selectedSubType = value; _pipelineUpdated.OnNext(Unit.Default); }
        }

        public string SelectedSymbol
        {
            get => _selectedSymbol;
            set { _selectedSymbol = value; _pipelineUpdated.OnNext(Unit.Default); }
        }

        public string SelectedTimeframe
        {
            get => _selectedTimeframe;
            set { _selectedTimeframe = value; _pipelineUpdated.OnNext(Unit.Default); }
        }

        /// <summary>
        /// Point the toolbar's dropdowns at the chart currently on screen.
        ///
        /// <para>
        /// Getting this wrong is worse than cosmetic, and the dialog's own note says why:
        /// pressing Load would load the symbol named in the dropdown rather than the one being
        /// looked at. Only non-empty fields are adopted — a partially-populated identity must not
        /// blank a dropdown that is currently right.
        /// </para>
        /// </summary>
        private void AdoptIdentityIntoToolbar(Sdk.Models.ChartIdentity identity)
        {
            if (!string.IsNullOrEmpty(identity.Provider))  _selectedProvider  = identity.Provider;
            if (!string.IsNullOrEmpty(identity.Symbol))    _selectedSymbol    = identity.Symbol;
            if (!string.IsNullOrEmpty(identity.Timeframe)) _selectedTimeframe = identity.Timeframe;
            // The SUB-TYPE half only. Assigning the whole composite here is what grew
            // "Crypto|Spot" into "Crypto|Crypto|Crypto|Spot" one Load Chart at a time; a bare
            // category has no sub-type to adopt, so the current one stands. See MarketKey.
            var adoptedSubType = Sdk.Models.MarketKey.SubType(identity.Market);
            if (!string.IsNullOrEmpty(adoptedSubType))     _selectedSubType   = adoptedSubType;
            if (!string.IsNullOrEmpty(identity.Symbol))    _dataManager.Identity = identity;

            // Cheap, immediate correction so the toolbar stops lying before any await.
            _pipelineUpdated.OnNext(Unit.Default);
        }

        /// <summary>The identity the toolbar was last pointed at, so an unchanged one costs nothing.</summary>
        private Sdk.Models.ChartIdentity _lastAdoptedIdentity;
        private readonly IDisposable? _identitySub;

        public IReadOnlyList<string> AvailableMarkets => _availableMarkets;
        public IReadOnlyList<string> AvailableAnalyticsTypes => _availableAnalyticsTypes;
        public IReadOnlyList<string> AvailableProviders => _availableProviders;
        public IReadOnlyList<string> AvailableSubTypes => _availableSubTypes;
        public IReadOnlyList<string> AvailableSymbols => _availableSymbols;
        public IReadOnlyList<string> AvailableTimeframes => _availableTimeframes;

        public IObservable<Unit> PipelineUpdated => _pipelineUpdated.AsObservable();

        private CancellationTokenSource _tabSwitchCts = new();

        // Host policy. A no-op (everything allowed) in the Full build.
        private readonly DemoPolicy _demo;

        public MarketOrchestrator(
            IDataService dataService,
            IDataManager dataManager,
            IWorkspaceStore store,
            IWorkspaceInitializer workspaceInitializer,
            IEventBus eventBus,
            DemoPolicy demo)
        {
            _dataService           = dataService;
            _dataManager           = dataManager;
            _store                 = store;
            _workspaceInitializer  = workspaceInitializer;
            _eventBus              = eventBus;
            _demo                  = demo;
            _stateMachine          = new MarketStateMachine();

            // When the user switches to a tab that already has a chart loaded, refresh its data
            // so it catches up with any bars that arrived while it was inactive.
            // Tabs with no identity (blank new tabs) are skipped.
            //
            // Race-condition guard: each new tab switch cancels any in-flight refresh from the
            // previous switch. RefreshDataAsync checks the token after the network fetch so
            // stale dispatches never land on the wrong tab.
            // A key was added, activated or removed, so the symbol list may have been
            // wrong ever since. RefreshSymbolsAsync gates on IsConfigured and, when a
            // provider lacked a key, filled the list with the "API key required"
            // sentinel — a value nothing recomputed. The provider was reconfigured on
            // save, so it worked; the dropdown just went on demanding a key the user
            // had already supplied, and restarting the app was the only way out.
            //
            // Refreshed regardless of WHICH provider changed: the cascade only holds
            // one provider's symbols, and a key for a provider we are not looking at
            // cannot make the current list wrong — but a re-run is cheap and gets the
            // "activated a second profile for the provider I AM on" case right too.
            _apiKeysChangedSub = _eventBus.Subscribe<ApiKeysChangedEvent>(evt =>
            {
                _ = Task.Run(async () =>
                {
                    try { await RefreshSymbolsAsync().ConfigureAwait(false); }
                    catch
                    {
                        // Swallowed for the same reason the tab-switch sync below is:
                        // a cosmetic recovery must never take the app down. The worst
                        // case is the pre-existing behaviour — a stale dropdown.
                    }
                });
            });

            // ── The toolbar follows the CHART, not only the tab-switch action ────────────
            //
            // The sync below runs on TabSwitchedEvent, which WorkspaceStore publishes only for a
            // SwitchTabAction or AddTabAction that actually changed state. A restored session
            // reaches neither: a single-tab restore sets the identity with SetIdentityAction and
            // dispatches no switch at all, and a multi-tab restore whose saved active tab is
            // index 0 switches 0 -> 0, which is not a change. So the chart came back as the
            // symbol you had chosen and the dropdowns came back at their defaults — reported
            // 2026-09-07: "if I restore a tab with BTC/USDT on Bitstamp, the dropdowns should
            // remember the chart that was originally selected".
            //
            // Watching the IDENTITY instead covers both, and covers every other way a chart can
            // change underneath the toolbar (a workspace load, a watchlist jump). It is not
            // "every state emission": only a genuine identity change adopts, so a selection the
            // user is part-way through making — provider chosen, symbol not yet — is left alone,
            // because choosing in a dropdown does not move the chart until Load.
            _identitySub = _store.StateStream.Subscribe(st =>
            {
                var id = st.Identity;
                if (id.Equals(_lastAdoptedIdentity)) return;
                _lastAdoptedIdentity = id;
                // No symbol, no chart — and the toolbar keeps what it has. This returned only
                // when BOTH fields were empty, and the store's first state is ChartIdentity.Empty:
                // provider "Bitstamp", symbol "". So every boot ran the sync below on a background
                // task that wrote "" over the symbol the Toolbar's own cascade had just chosen,
                // and the first-visit auto-load (gated on a symbol) never fired.
                // See FirstVisitChartTests.
                if (string.IsNullOrEmpty(id.Symbol)) return;

                AdoptIdentityIntoToolbar(id);
                if (!string.IsNullOrEmpty(id.Provider))
                {
                    Task.Run(async () =>
                    {
                        try { await SyncMarketToProviderAsync(id).ConfigureAwait(false); }
                        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Toolbar identity sync failed: {ex.Message}"); }
                    });
                }
            });

            _tabSwitchedSub = _eventBus.Subscribe<TabSwitchedEvent>(e =>
            {
                var state = _store.State;
                int switchedToIndex = state.ActiveTabIndex;

                // ── Toolbar sync happens for EVERY switch, before anything else ──────
                //
                // This used to live inside the `if (symbol is not empty)` block below, together with
                // the data catch-up — so switching to a tab whose data had not loaded yet synced
                // nothing at all, and the dropdowns went on showing the previous tab's market,
                // provider and symbol. That is the state every tab is in immediately after launch,
                // which is exactly when a maintainer hit it.
                //
                // The two concerns are not the same. The catch-up genuinely needs a symbol to fetch.
                // Describing which chart you are looking at needs only an identity, and getting it
                // wrong is worse than cosmetic: pressing Load would have loaded the symbol named in
                // the dropdown rather than the one on screen.
                var switchIdentity = state.Identity;
                AdoptIdentityIntoToolbar(switchIdentity);

                // The market name and the option lists need a provider lookup, so they are async —
                // but still unconditional, because a list that cannot render the new symbol leaves
                // the dropdown blank even once the value is right. Failures are swallowed: a
                // cosmetic desync must never take down a tab switch.
                if (!string.IsNullOrEmpty(switchIdentity.Provider))
                {
                    Task.Run(async () =>
                    {
                        try { await SyncMarketToProviderAsync(switchIdentity).ConfigureAwait(false); }
                        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Toolbar sync failed: {ex.Message}"); }
                    });
                }

                if (!string.IsNullOrEmpty(state.Identity.Symbol))
                {
                    // Cancel any in-flight refresh from a previous switch.
                    _tabSwitchCts.Cancel();
                    _tabSwitchCts = new CancellationTokenSource();
                    var cts = _tabSwitchCts;
                    var capturedIdentity = state.Identity;
                    // Capture the snapshot data now — after SwitchTab ran, WorkspaceState.Data
                    // already holds the restored snapshot data. We pass it to CatchUpFromSnapshotAsync
                    // so the full scrollback history is preserved and only the gap is fetched.
                    var capturedSnapshotData = state.MarketBars;

                    Task.Run(async () =>
                    {
                        try
                        {
                            if (_store.State.ActiveTabIndex != switchedToIndex) return;

                            // Toolbar selection and the option lists were already synced above,
                            // unconditionally, before this task started.

                            // Browser-title readiness: this catch-up path (like the resume path)
                            // sets DataStatus=Ready but historically NOT InitStatus, so the
                            // switched-to tab showed no price (InitStatus stuck at Booting) — or,
                            // for a previously-loaded tab, the STALE restored snapshot shown as
                            // Ready. Mark Loading now (title shows "loading", not a stale price),
                            // then Ready once the catch-up lands with fresh data.
                            _store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Loading));

                            // The switched-TO tab is now the chart on screen, and the snapshot
                            // the reducer restored carries whatever SymbolDisplayName that tab
                            // had when it was last active — the empty string, for every tab of a
                            // resumed session. See ApplyProviderContextAsync.
                            await ApplyProviderContextAsync(capturedIdentity).ConfigureAwait(false);

                            // Use gap-fill instead of a full 200-bar re-fetch.
                            // CatchUpFromSnapshotAsync restores the snapshot then appends
                            // only the bars that arrived while the tab was inactive.
                            await _dataManager.CatchUpFromSnapshotAsync(capturedSnapshotData, cts.Token).ConfigureAwait(false);

                            // Only mark Ready if this switch still owns the active tab — a newer
                            // switch (which cancels our cts) will drive its own status.
                            if (_store.State.ActiveTabIndex == switchedToIndex)
                                _store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Ready));
                        }
                        catch (OperationCanceledException) { /* superseded by a newer switch — it owns the status */ }
                        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Tab catch-up failed: {ex.Message}"); }
                    });
                }
            });
        }


        /// <summary>
        /// Aligns the top-level market and the dependent option lists with a tab's identity.
        ///
        /// <para>
        /// The tab's own category wins when the identity carries one (a composite
        /// <c>"Stock|Spot"</c>) and the provider supports it. Only an identity without one — a bare
        /// sub-type, from before composites — falls back to keeping the current market when the
        /// provider supports it, and then to the provider's first.
        /// </para>
        /// <para>
        /// The tab's category used to be ignored outright: switching from a Crypto tab to an
        /// Alpaca DIA tab kept "Crypto" because Alpaca supports Crypto too, the symbol list
        /// reloaded as Alpaca's crypto pairs, and the DIA tab was saved back as AAVE/USD
        /// (Cody, 2026-10-21, the Camel cycles workspace).
        /// </para>
        /// </summary>
        private async Task SyncMarketToProviderAsync(ChartIdentity identity)
        {
            // A blank tab (a new one, or the store's first state) carries a provider and no
            // symbol. It names no chart, and the assignments at the bottom would write its ""
            // over the dropdown — AdoptIdentityIntoToolbar skips empty fields, this must too.
            if (string.IsNullOrEmpty(identity.Provider) || string.IsNullOrEmpty(identity.Symbol)) return;

            var markets = await _dataService.GetSupportedMarketsForProviderAsync(identity.Provider)
                                            .ConfigureAwait(false);
            if (markets == null || markets.Count == 0) return;

            var names = markets.Select(m => m.ToString()).ToList();
            var tabCategory = names.FirstOrDefault(m =>
                string.Equals(m, Sdk.Models.MarketKey.Category(identity.Market), StringComparison.OrdinalIgnoreCase));
            if (tabCategory != null)
                _selectedMarket = tabCategory;
            else if (!names.Any(m => string.Equals(m, _selectedMarket, StringComparison.OrdinalIgnoreCase)))
                _selectedMarket = names[0];

            // Repopulate the option lists so the dropdowns can actually display the new values.
            await RefreshProvidersAsync().ConfigureAwait(false);
            await RefreshSymbolsAsync().ConfigureAwait(false);

            // RefreshSymbols may have reset the selection to a list default; restore the tab's own.
            _selectedProvider  = identity.Provider;
            _selectedSymbol    = identity.Symbol;
            _selectedTimeframe = identity.Timeframe;
            // Sub-type half only — the second half of the growth loop. See AdoptIdentityIntoToolbar.
            var syncedSubType = Sdk.Models.MarketKey.SubType(identity.Market);
            if (!string.IsNullOrEmpty(syncedSubType)) _selectedSubType = syncedSubType;

            _pipelineUpdated.OnNext(Unit.Default);
        }

        /// <summary>
        /// Full cascade: loads all available markets, filters by terminal mode, then
        /// loads providers → symbols → timeframes for the current selection.
        /// </summary>
        public async Task RefreshPipelineAsync()
        {
            _stateMachine.Fire(MarketTrigger.RefreshRequested);
            try 
            {
                var allMarkets = await _dataService.LoadAvailableMarketsAsync().ConfigureAwait(false);

                // Split the raw category list into tradeable markets and non-tradeable
                // analytics categories. Both used to be gated behind the Trading/Analytics
                // mode toggle; now they coexist in one unified dropdown.
                var tradeable      = allMarkets.Where(m => !IsAnalyticsCategory(m)).ToList();
                var analyticsTypes = allMarkets.Where(IsAnalyticsCategory).ToList();

                // Fallbacks: ensure a minimal set if the data service returned nothing.
                if (tradeable.Count == 0)
                    tradeable.AddRange(new[] { "Crypto", "Forex", "Stock" });
                if (analyticsTypes.Count == 0)
                    analyticsTypes.AddRange(AnalyticsCategories);

                // Hosted whitelist: drop any category that has no whitelisted provider,
                // so a selection can never land on an empty provider list.
                if (_demo.RestrictsData)
                {
                    tradeable      = _demo.FilterMarkets(tradeable).ToList();
                    analyticsTypes = _demo.FilterMarkets(analyticsTypes).ToList();
                }

                _availableAnalyticsTypes = analyticsTypes;

                // Unified market list: every tradeable market, plus a single "Analytics"
                // umbrella entry when at least one analytics category survives. Picking it
                // exposes the Analytics-type dropdown that the mode toggle used to gate.
                _availableMarkets = new List<string>(tradeable);
                if (analyticsTypes.Count > 0)
                    _availableMarkets.Add(AnalyticsMarket);
                if (_availableMarkets.Count == 0)
                    _availableMarkets.Add("Crypto");   // absolute fallback

                if (string.IsNullOrEmpty(_selectedMarket) || !_availableMarkets.Contains(_selectedMarket))
                    _selectedMarket = _availableMarkets[0];

                // Keep the analytics-type selection valid so EffectiveMarket resolves the
                // moment the umbrella is (or becomes) the active market.
                if (_availableAnalyticsTypes.Count > 0
                    && (string.IsNullOrEmpty(_selectedAnalyticsType) || !_availableAnalyticsTypes.Contains(_selectedAnalyticsType)))
                    _selectedAnalyticsType = _availableAnalyticsTypes[0];

                await RefreshProvidersAsync().ConfigureAwait(false);
                _stateMachine.Fire(MarketTrigger.RefreshCompleted);
            }
            catch 
            {
                _stateMachine.Fire(MarketTrigger.ErrorOccurred);
                throw;
            }
        }

        /// <summary>
        /// Reload providers for the currently selected market, then cascade to symbols.
        /// Throws on network failure so callers can surface the error to the user.
        /// </summary>
        public IReadOnlyList<string> ProvidersNotOffered
        {
            get { lock (_providersNotOffered) return _providersNotOffered.ToList(); }
        }

        private readonly SortedSet<string> _providersNotOffered = new(StringComparer.OrdinalIgnoreCase);
        private bool _allProvidersNoted;

        /// <summary>
        /// Remembers what the website left out: this market's discovered providers the policy
        /// dropped, and once per session every provider the app knows (so a provider from
        /// another market, "Polygon" while on Crypto, is named too).
        /// </summary>
        private async Task NoteProvidersNotOfferedAsync(IReadOnlyList<string> discovered)
        {
            IEnumerable<string> known = discovered;
            if (!_allProvidersNoted)
            {
                _allProvidersNoted = true;
                try { known = known.Concat(await _dataService.LoadProvidersAsync().ConfigureAwait(false) ?? new List<string>()); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Listing every provider failed: {ex.Message}"); }
            }
            lock (_providersNotOffered)
                foreach (var name in known)
                    if (!string.IsNullOrWhiteSpace(name) && !_demo.IsProviderAllowed(name))
                        _providersNotOffered.Add(name);
        }

        public async Task RefreshProvidersAsync()
        {
            if (string.IsNullOrEmpty(_selectedMarket))
            {
                _availableProviders = new List<string>();
                _pipelineUpdated.OnNext(Unit.Default);
                return;
            }

            // Resolve the umbrella "Analytics" selection to its concrete category before
            // loading providers, and keep the persisted TerminalMode in step so saved
            // workspaces round-trip. The market choice is now the single source of truth
            // for trading-vs-analytics (the manual mode toggle is gone).
            string market = EffectiveMarket;
            var desiredMode = IsAnalyticsCategory(market) ? TerminalMode.Analytics : TerminalMode.Trading;
            if (_store.State.Mode != desiredMode)
                _store.Dispatch(new ChangeModeAction(desiredMode));

            _availableProviders = await _dataService.LoadProvidersByMarketTypeAsync(market).ConfigureAwait(false);

            // Ensure well-known providers appear in their canonical market even if the
            // data service returned an empty list (e.g., providers not yet configured).
            switch (market)
            {
                case "Crypto":
                    EnsureContains(_availableProviders, "Binance", "Bitstamp", "Coinbase", "FMP");
                    break;
                case "Economic":
                    EnsureContains(_availableProviders, "FRED", "FMP Analytics", "SEC EDGAR");
                    break;
                case "OnChain":
                    EnsureContains(_availableProviders, "Glassnode", "CoinGecko", "BGeometrics", "DefiLlama", "CoinMetrics", "Mempool", "Etherscan");
                    break;
                case "Derivatives":
                    EnsureContains(_availableProviders, "OkxDerivatives", "BinanceDerivatives");
                    break;
                case "Sentiment":
                    EnsureContains(_availableProviders, "AlternativeMe", "Wikipedia");
                    break;
                case "Stock":
                    EnsureContains(_availableProviders, "Twelve Data", "Alpaca", "Polygon", "FMP");
                    break;
                case "Forex":
                    EnsureContains(_availableProviders, "Twelve Data", "Alpaca", "Polygon", "FMP");
                    break;
                case "Commodity":
                case "Index":
                    EnsureContains(_availableProviders, "FMP");
                    break;
            }

            // HOSTED: keep every provider that works without a user key — the logged-in tier is the
            // full app, so the choice between Bitstamp, Binance, Kraken and MEXC is the user's.
            // Key-required providers are still dropped: the API-keys modal is off in hosted, so
            // offering them could only ever render as "API key required".
            if (_demo.RestrictsData)
            {
                var discovered = _availableProviders;
                _availableProviders = _demo.FilterProviders(discovered).ToList();
                await NoteProvidersNotOfferedAsync(discovered).ConfigureAwait(false);
            }

            if (string.IsNullOrEmpty(_selectedProvider) || !_availableProviders.Contains(_selectedProvider))
                _selectedProvider = _availableProviders.FirstOrDefault() ?? "";

            await RefreshSymbolsAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// Reload symbols and timeframes for the currently selected provider.
        /// Throws on network failure so callers can surface the error to the user.
        /// </summary>
        // Sentinel value placed in the symbol list when a provider requires an API key that has
        // not been configured. The Toolbar disables the Load button for this value.
        //
        // DELIBERATELY SHORT. This string sits inside the symbol dropdown, and a <select> sizes
        // itself to its widest option — the previous
        // "⚠ API key required — open API Keys (Alt+K)" widened the control enough to reflow the
        // whole toolbar, pushing Pan and Zoom up into the row above. A control layout that
        // rearranges itself depending on which provider you picked is worse than a terse label.
        // The full guidance lives in ApiKeyRequiredHelp, which the Toolbar puts in the tooltip
        // and the spoken announcement — where it is more useful anyway, since a screen-reader
        // user hears it rather than reading a truncated option.
        public const string ApiKeyRequiredSentinel = "API key required";

        /// <summary>
        /// The full explanation behind <see cref="ApiKeyRequiredSentinel"/> — tooltip text and
        /// spoken guidance, kept out of the dropdown itself.
        /// </summary>
        public const string ApiKeyRequiredHelp =
            "This provider needs an API key before it can list symbols. Open API Keys with Alt+K to add one.";

        /// <summary>
        /// Curated starter symbols for Twelve Data, whose free-tier symbol-list endpoints return
        /// empty even though its time_series charts these fine. Keyed by market. Used only when the
        /// provider returns no list; symbol search still lets the user chart any other ticker.
        /// </summary>
        private static List<string> TwelveDataStarterSymbols(string market) => (market ?? "").ToLowerInvariant() switch
        {
            "stock" => new List<string>
            {
                "AAPL", "MSFT", "GOOGL", "AMZN", "NVDA", "META", "TSLA", "NFLX", "AMD", "INTC",
                "JPM", "BAC", "V", "MA", "DIS", "KO", "PEP", "WMT", "XOM", "CVX", "BA", "PFE",
                "SPY", "QQQ", "DIA", "IWM"
            },
            "forex" => new List<string>
            {
                "EUR/USD", "GBP/USD", "USD/JPY", "USD/CHF", "AUD/USD", "USD/CAD", "NZD/USD",
                "EUR/GBP", "EUR/JPY", "GBP/JPY", "AUD/JPY", "EUR/CHF"
            },
            _ => new List<string>()
        };

        public async Task RefreshSymbolsAsync()
        {
            if (string.IsNullOrEmpty(_selectedProvider))
            {
                _availableSymbols = new List<string>();
                _availableTimeframes = new List<string> { "1m", "5m", "15m", "1h", "4h", "1d" };
                _pipelineUpdated.OnNext(Unit.Default);
                return;
            }

            // Pre-flight: if the provider requires an API key and none is configured,
            // show a descriptive sentinel in the symbol dropdown instead of silently
            // falling back to a hardcoded list that would mislead the user.
            bool requiresKey = await _dataService.ProviderRequiresApiKeyAsync(_selectedProvider).ConfigureAwait(false);
            bool isConfigured = await _dataService.IsProviderConfiguredAsync(_selectedProvider).ConfigureAwait(false);

            if (requiresKey && !isConfigured)
            {
                _availableSubTypes   = new List<string> { "Spot" };
                _availableSymbols    = new List<string> { ApiKeyRequiredSentinel };
                _selectedSymbol      = ApiKeyRequiredSentinel;
                _availableTimeframes = new List<string> { "1h" };

                // Say WHY there are no symbols. The sentinel in the dropdown is deliberately terse
                // so it cannot reflow the toolbar, which leaves this as the only place the reason
                // is stated in full — and speaking it is better than making the user go and read
                // a dropdown to find out why the chart will not load.
                // Not an interrupt. Nobody asked for it at the moment it comes: it is said when the
                // terminal opens, where it cut off whatever the page had just said (an update's
                // "Accessible Trader 2.19.1 is installed.", in tools/update-e2e), and after a
                // provider is chosen, where it would cut off the screen reader reading the choice.
                _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.StateChange,
                    $"{_selectedProvider}: {ApiKeyRequiredHelp}", Interrupt: false, Channel: AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface));

                _pipelineUpdated.OnNext(Unit.Default);
                return;
            }

            // Resolve the umbrella "Analytics" selection to its concrete category for all
            // data-service keys below (sub-types, symbols, curated fallbacks).
            string market = EffectiveMarket;

            // Load sub-types (Spot/Futures/etc.) — only shown in the toolbar when count > 1.
            _availableSubTypes = await _dataService.GetSupportedSubTypesAsync(_selectedProvider, market).ConfigureAwait(false);
            if (_availableSubTypes.Count == 0) _availableSubTypes = new List<string> { "Spot" };
            if (!_availableSubTypes.Contains(_selectedSubType)) _selectedSubType = _availableSubTypes[0];

            // Pass the sub-type as "Market|SubType" so DataService routes symbol fetch correctly.
            string marketKey = _availableSubTypes.Count > 1
                ? Sdk.Models.MarketKey.Compose(market, _selectedSubType)
                : market;

            _availableSymbols = await _dataService.LoadSymbolsAsync(marketKey, _selectedProvider).ConfigureAwait(false);
            _availableTimeframes = await _dataService.GetSupportedTimeframesAsync(_selectedProvider).ConfigureAwait(false);

            // Only fall back to a minimal hardcoded set for providers that genuinely have
            // no server-side symbol list (e.g. FRED uses well-known series codes).
            if (_availableSymbols.Count == 0)
            {
                _availableSymbols = _selectedProvider.ToLowerInvariant() switch
                {
                    "fred" => new List<string> { "UNRATE", "CPIAUCSL", "GDP", "FEDFUNDS", "DEXUSEU", "DGS10" },
                    _      => new List<string>()
                };
            }

            if (_availableTimeframes.Count == 0)
                _availableTimeframes = new List<string> { "1m", "5m", "15m", "1h", "4h", "1d" };

            // Curated-data mode (hosted, no user keys): Twelve Data's free-tier symbol
            // lists are unusable — /stocks comes back empty and /forex_pairs returns 1000+ obscure
            // pairs — so substitute a curated major-symbol list per market. These chart fine via
            // time_series, and symbol search still lets the user pull up any other valid ticker.
            if (_demo.RestrictsData
                && string.Equals(_selectedProvider, "Twelve Data", StringComparison.OrdinalIgnoreCase))
            {
                var curatedTd = TwelveDataStarterSymbols(market);
                if (curatedTd.Count > 0) _availableSymbols = curatedTd;
            }

            if (string.IsNullOrEmpty(_selectedSymbol)
                || _selectedSymbol == ApiKeyRequiredSentinel
                || !_availableSymbols.Contains(_selectedSymbol))
            {
                _selectedSymbol = (_firstVisitSymbolWanted
                                      ? FirstVisitDefaults.SymbolIn(_selectedProvider, _availableSymbols)
                                      : null)
                               ?? _availableSymbols.FirstOrDefault() ?? "";
            }

            // A timeframe the venue does not list is still kept when it can be BUILT from one it
            // serves: HistoricalDataFetcher (and BackgroundBarFetch, browser closed) resample it
            // from the largest native timeframe that divides it. Until 2026-11-04 only the listed
            // ones passed here, so a saved 8h tab on Bitstamp heard "Bitstamp does not offer 8h;
            // timeframe set to 1h" on every tab switch, though the fetch would have built 8h
            // from 4h. Cody: "I calculate custom timeframe candles, why are they not being used".
            // The quick-pick list stays the venue's own.
            //
            // Built only from a timeframe the venue both LISTS and serves natively. My Data
            // declares every timeframe native (1m to 1y) so the fetch passes requests straight
            // through, and then refuses any but the file's own spacing: trusting the native list
            // alone kept a 1h selection on a daily import and charted nothing (the browser suite
            // went red on 85b9afc7). The listed set is the file's spacing, so the two together
            // say what can really be served.
            var servable = (_dataService.GetNativeTimeframes(_selectedProvider) ?? new List<string>())
                .Where(_availableTimeframes.Contains);
            bool buildable = TimeframeUtility.CanBuildFrom(_selectedTimeframe, servable);
            if (!_availableTimeframes.Contains(_selectedTimeframe) && !buildable)
            {
                // Coerce to a timeframe the provider ACTUALLY offers. The old fallback
                // hardcoded "1h", which a daily-only analytics provider doesn't have —
                // the fetch then silently returned nothing. Prefer familiar defaults,
                // else take the provider's first. Announce the change: a provider
                // switch must never silently alter granularity on a blind user.
                string coerced = _availableTimeframes.Contains("1h") ? "1h"
                               : _availableTimeframes.Contains("1d") ? "1d"
                               : _availableTimeframes.FirstOrDefault() ?? "1d";
                if (!string.IsNullOrEmpty(_selectedTimeframe) && coerced != _selectedTimeframe)
                {
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.StateChange,
                        _availableTimeframes.Count == 1
                            ? $"{_selectedProvider} provides {coerced} data only; timeframe set to {coerced}."
                            : $"{_selectedProvider} does not offer {_selectedTimeframe}; timeframe set to {coerced}.",
                        Interrupt: false, IsUserInitiated: false, Channel: AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface));
                }
                _selectedTimeframe = coerced;
            }

            _pipelineUpdated.OnNext(Unit.Default);
        }

        /// <summary>
        /// Tell the store WHAT SYMBOL IS ON SCREEN, without touching the series stack.
        ///
        /// <para>
        /// Every path that puts a chart in front of the user has to do this, and until
        /// 2026-09-11 only one of them did — <c>LoadChartAsync</c>, through
        /// <c>InitializeDefaultSeries</c>. A resumed session and a tab switch both reached the
        /// data (their own catch-up) and neither reached this, so
        /// <c>WorkspaceState.SymbolDisplayName</c> stayed the empty string until the user
        /// pressed Load Chart. Four things read that field and all four were wrong about a
        /// resumed session: the circuit's coverage claim (so the background monitor announced
        /// the focused chart's every bar close — Cody, 2026-09-11), the in-session alert symbol
        /// gate (so symbol-scoped alerts never fired), the strategy gate, and the symbol stamped
        /// on an "any symbol" alert for webhook routing.
        /// </para>
        ///
        /// <para>
        /// It dispatches <see cref="SetProviderContextAction"/> alone rather than calling
        /// <c>InitializeDefaultSeries</c>: a restored or switched-to tab has already brought its
        /// own series back, and re-seeding them is exactly what must not happen here. The
        /// reducer for this action sets two fields and nothing else.
        /// </para>
        /// </summary>
        private async Task ApplyProviderContextAsync(ChartIdentity identity)
        {
            if (string.IsNullOrEmpty(identity.Symbol)) return;
            try
            {
                var provider = await _dataService.GetProviderAsync(identity.Provider).ConfigureAwait(false);
                var shape = provider?.GetDataShapeForSymbol(identity.Symbol) ?? Sdk.Plugins.ProviderDataShape.Ohlcv;
                // Never blank: blank IS the defect. A provider that cannot be resolved (a plugin
                // that failed to load) still leaves the terminal knowing its own symbol.
                var displayName = provider?.GetSymbolDisplayName(identity.Symbol);
                if (string.IsNullOrWhiteSpace(displayName)) displayName = identity.Symbol;
                _store.Dispatch(new SetProviderContextAction(shape, displayName));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Provider context for {identity.Symbol} failed: {ex.Message}");
                _store.Dispatch(new SetProviderContextAction(
                    Sdk.Plugins.ProviderDataShape.Ohlcv, identity.Symbol));
            }
        }

        public async Task<FirstVisitOutcome> OpenFirstVisitChartAsync()
        {
            // Never over a chart that is already open (a resumed session, a workspace).
            if (!string.IsNullOrEmpty(_store.State.Identity.Symbol)) return FirstVisitOutcome.None;

            _firstVisitSymbolWanted = true;
            try
            {
                // The ordinary cascade, started from the defaults instead of from nothing:
                // market and provider are kept when on offer, the symbol is matched ignoring
                // separators, and the timeframe is kept when the venue lists it.
                _selectedMarket    = FirstVisitDefaults.Market;
                _selectedProvider  = FirstVisitDefaults.Provider;
                _selectedSymbol    = "";
                _selectedTimeframe = FirstVisitDefaults.Timeframe;
                await RefreshPipelineAsync().ConfigureAwait(false);

                // Anything else means the default is not on offer here. Do not load some other
                // first item in its place.
                if (!string.Equals(EffectiveMarket, FirstVisitDefaults.Market, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(_selectedProvider, FirstVisitDefaults.Provider, StringComparison.OrdinalIgnoreCase)
                    || FirstVisitDefaults.SymbolIn(_selectedProvider, _availableSymbols) is not { } symbol
                    || !string.Equals(_selectedSymbol, symbol, StringComparison.Ordinal)
                    || !string.Equals(_selectedTimeframe, FirstVisitDefaults.Timeframe, StringComparison.OrdinalIgnoreCase))
                {
                    // The greeting says so: otherwise this would be silent, and the Welcome
                    // screen gives no key.
                    return FirstVisitOutcome.NotOffered;
                }

                // A restored or loaded chart may have arrived while the lists were loading.
                if (!string.IsNullOrEmpty(_store.State.Identity.Symbol)) return FirstVisitOutcome.None;

                // Quietly: the greeting names the chart, so its "Ready." would be a second line
                // over the first. A failed load is reported by the data path itself.
                using (FirstVisitDefaults.QuietLoad())
                    await LoadChartAsync().ConfigureAwait(false);
                return _store.State.MarketBars.Count > 0 ? FirstVisitOutcome.Opened : FirstVisitOutcome.None;
            }
            finally
            {
                _firstVisitSymbolWanted = false;
            }
        }

        public async Task LoadRestoredActiveTabAsync()
        {
            var identity = _store.State.Identity;
            if (string.IsNullOrEmpty(identity.Symbol)) return;

            // Mirror the tab-switch handler: sync the private selection to the restored
            // identity (bypassing the cascade that the public setters trigger), point the
            // data manager at it, and run the snapshot catch-up (a resumed tab's snapshot is
            // empty, so it falls through to a full RefreshDataAsync). CRUCIAL: also drive
            // InitStatus Loading→Ready as LoadChartAsync does — RefreshDataAsync only sets
            // DataStatus=Ready, and the browser title needs InitStatus==Ready too, so without
            // this the resumed tab loads its data but shows no price until a manual Load Chart.
            _selectedProvider  = identity.Provider;
            _selectedSymbol    = identity.Symbol;
            _selectedTimeframe = identity.Timeframe;
            _dataManager.Identity = identity;

            // ── WHAT SYMBOL IS ON SCREEN — the field a resume used to leave blank ──────
            //
            // WorkspaceState.SymbolDisplayName is written by exactly one action, and until
            // 2026-09-11 that action was dispatched from exactly one place: InitializeDefaultSeries,
            // on the LOAD CHART path. A resumed session reached neither, so the terminal did not
            // know what it was showing until the user pressed Load Chart — and four things read
            // that field:
            //
            //   • the circuit's coverage claim (WebHostBrowserCircuitHandler.CoveredSymbols), so
            //     the background monitor concluded no browser was watching the focused chart and
            //     announced its bar closes itself — Cody, 2026-09-11: a MATE notification and its
            //     sound, once a minute, on the chart he was looking at;
            //   • AlertOrchestrator's symbol gate, so a symbol-scoped alert on the focused chart
            //     matched nothing and never fired in-session;
            //   • StrategyEngine's equivalent gate;
            //   • the firing symbol stamped onto an "any symbol" alert for webhook routing.
            //
            // SetProviderContextAction is dispatched here on its own — NOT through
            // InitializeDefaultSeries, which would re-seed the series stack a restored tab has
            // already brought back with it. The reducer touches two fields and nothing else.
            await ApplyProviderContextAsync(identity).ConfigureAwait(false);

            _store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Loading));
            try
            {
                await _dataManager.CatchUpFromSnapshotAsync(_store.State.MarketBars).ConfigureAwait(false);
                _store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Ready));
            }
            catch
            {
                _store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Error));
                throw;
            }
        }

        /// <summary>
        /// Stage 6b's one load path for the Go bar. It starts from the ACTIVE TAB's identity,
        /// because the toolbar's dropdowns can hold a selection the user never loaded: "TF 4h"
        /// must change the timeframe of the chart on screen, not whatever the toolbar happens
        /// to say. Only the parts given are applied; a provider change refreshes that provider's
        /// symbol list, and nothing is held in the toolbar's own private selection beyond what
        /// the user asked for.
        ///
        /// <para><b>The hosted build refuses a provider silently in the setter.</b> The value is
        /// therefore read back; a refusal becomes
        /// <see cref="GoBar.GoBarLoadOutcomeKind.ProviderNotOffered"/> rather than a load of
        /// something else.</para>
        ///
        /// <para><b>The shape-change check lives here, not in the box.</b> The toolbar warns
        /// before a symbol load that would strip a tab's indicators. The Go bar cannot show that
        /// dialog, so it refuses in the same words' spirit and tells the user to load it from
        /// the toolbar in a new tab.</para>
        /// </summary>
        public async Task<GoBar.GoBarLoadOutcome> LoadOnActiveTabAsync(
            string? provider, string? symbol, string? timeframe,
            MarketType? market, string? subType)
        {
            var identity = _store.State.Identity;

            string targetProvider = FirstNonEmpty(provider, identity.Provider, _selectedProvider);
            string targetSymbol = FirstNonEmpty(symbol, identity.Symbol, _selectedSymbol);
            string targetTimeframe = FirstNonEmpty(timeframe, identity.Timeframe, _selectedTimeframe);

            if (string.IsNullOrEmpty(targetSymbol))
                return new(GoBar.GoBarLoadOutcomeKind.NoChart, targetProvider, "", targetTimeframe);

            // A symbol load that changes the tab's data shape is the one load the toolbar would
            // have stopped to warn about. Refuse before touching the toolbar, so a refused load
            // leaves the user looking at exactly the chart they were looking at; the toolbar's
            // own Load button can still open it in a new tab.
            if (symbol != null)
            {
                var targetShape = Sdk.Plugins.ProviderDataShape.Ohlcv;
                try
                {
                    var target = await _dataService.GetProviderAsync(targetProvider).ConfigureAwait(false);
                    targetShape = target?.GetDataShapeForSymbol(targetSymbol)
                                  ?? Sdk.Plugins.ProviderDataShape.Ohlcv;
                }
                catch
                {
                    // A provider lookup failure is not a shape change; the load will say what
                    // went wrong through DataManager's own speech.
                }

                int nonCore = CountNonCoreSeries();
                if (targetShape != _store.State.CurrentDataShape
                    && targetShape == Sdk.Plugins.ProviderDataShape.SingleValueLine
                    && nonCore > 0)
                {
                    return new(GoBar.GoBarLoadOutcomeKind.ShapeChange,
                        targetProvider, targetSymbol, targetTimeframe, nonCore);
                }
            }

            // Refresh the provider's lists only when the provider itself changes. The identity
            // is the chart on screen, so a stray toolbar provider is corrected here too.
            bool providerChanging = !string.Equals(
                targetProvider, _selectedProvider, StringComparison.OrdinalIgnoreCase);

            if (providerChanging)
            {
                SelectedProvider = targetProvider;
                if (!string.Equals(_selectedProvider, targetProvider, StringComparison.Ordinal))
                {
                    return new(GoBar.GoBarLoadOutcomeKind.ProviderNotOffered,
                        targetProvider, targetSymbol, targetTimeframe);
                }

                if (market is MarketType wantedMarket)
                {
                    _selectedMarket = wantedMarket.ToString();
                    if (!string.IsNullOrEmpty(subType)) _selectedSubType = subType;
                }
                else if (!string.IsNullOrEmpty(subType))
                {
                    _selectedSubType = subType;
                }

                await RefreshSymbolsAsync().ConfigureAwait(false);
            }

            // Assigning through the public setters keeps the toolbar's PipelineUpdated pulses.
            SelectedSymbol = targetSymbol;
            SelectedTimeframe = targetTimeframe;

            await LoadChartAsync().ConfigureAwait(false);

            var kind = _store.State.MarketBars.Count == 0
                ? GoBar.GoBarLoadOutcomeKind.Failed
                : GoBar.GoBarLoadOutcomeKind.Loaded;

            return new(kind, targetProvider, targetSymbol, targetTimeframe);
        }

        private int CountNonCoreSeries()
        {
            var core = new HashSet<string>(StringComparer.Ordinal)
            {
                CoreSeriesIds.Candles, CoreSeriesIds.Volume, CoreSeriesIds.Price,
                CoreSeriesIds.Heatmap, CoreSeriesIds.VolumeProfile, CoreSeriesIds.MarketProfile,
            };
            return _store.State.ActiveSeries.Count(s => !core.Contains(s.Id));
        }

        private static string FirstNonEmpty(params string?[] values)
            => values.FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";

        public async Task LoadChartAsync()
        {
            if (string.IsNullOrEmpty(_selectedSymbol))
                throw new InvalidOperationException("No symbol selected.");

            // Resolve the selected provider so we can pass its declared data shape AND
            // its symbol display name to the reconciler. Shape drives which core series
            // get seeded (Candles+Volume+Price vs Price-only); the display name labels
            // the Price series on analytics tabs so speech reads "Fear and Greed Index"
            // instead of "Price". Falls back to OHLCV / raw symbol if the provider
            // lookup fails (e.g. plugin DLL missing); a stale lookup never crashes the
            // load path.
            var providerForShape = await _dataService.GetProviderAsync(_selectedProvider).ConfigureAwait(false);
            var dataShape = providerForShape?.GetDataShapeForSymbol(_selectedSymbol) ?? Sdk.Plugins.ProviderDataShape.Ohlcv;
            var symbolDisplayName = providerForShape?.GetSymbolDisplayName(_selectedSymbol) ?? _selectedSymbol;
            // Q3: per-symbol render hints for analytics metrics (range/zones/display/speech).
            // Null = provider declared no hints → Price series renders as plain line. See
            // SymbolRenderHints for the full field documentation.
            var renderHints = providerForShape?.GetSymbolRenderHints(_selectedSymbol);

            // Reconcile the core series stack against the new shape, relabel the Price
            // series on analytics tabs, and apply any render hints. See WorkspaceInitializer
            // for the full shape-change / same-shape / first-load matrix.
            _workspaceInitializer.InitializeDefaultSeries(dataShape, symbolDisplayName, renderHints);

            _store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Loading));
            _stateMachine.Fire(MarketTrigger.ConnectionStarted);

            string marketForIdentity = _availableSubTypes.Count > 1
                ? Sdk.Models.MarketKey.Compose(EffectiveMarket, _selectedSubType)
                : EffectiveMarket;

            var identity = new ChartIdentity
            {
                Provider = _selectedProvider,
                Symbol = _selectedSymbol,
                Timeframe = _selectedTimeframe,
                Market = marketForIdentity
            };

            _store.Dispatch(new SetIdentityAction(identity));
            _dataManager.Identity = identity;
            try
            {
                await _dataManager.RefreshDataAsync().ConfigureAwait(false);

                // Ready is a claim about the chart, not about the call returning. A refresh
                // that produced no bars used to land here and be announced as Ready anyway —
                // the one status a user takes as "your chart is up". Every empty-result door
                // (open circuit, 200-OK-with-no-bars, uninitialised orchestrator) returns from
                // RefreshDataAsync normally, so the only honest test is whether there are bars.
                // DataManager has already SAID what went wrong; this decides what the chart IS.
                if (_store.State.MarketBars.Count == 0)
                {
                    _store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Error));
                    _stateMachine.Fire(MarketTrigger.ErrorOccurred);
                    return;
                }

                _store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Ready));
                _stateMachine.Fire(MarketTrigger.ConnectionEstablished);
            }
            catch
            {
                _store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Error));
                _stateMachine.Fire(MarketTrigger.ErrorOccurred);
                throw;
            }
        }

        public async Task<Sdk.Plugins.ProviderDataShape> GetSelectedProviderDataShapeAsync()
        {
            if (string.IsNullOrEmpty(_selectedProvider)) return Sdk.Plugins.ProviderDataShape.Ohlcv;
            try
            {
                var provider = await _dataService.GetProviderAsync(_selectedProvider).ConfigureAwait(false);
                return provider?.GetDataShapeForSymbol(_selectedSymbol ?? "") ?? Sdk.Plugins.ProviderDataShape.Ohlcv;
            }
            catch
            {
                return Sdk.Plugins.ProviderDataShape.Ohlcv;
            }
        }

        public async Task LoadChartInNewTabAsync()
        {
            // Capture the currently-selected market/provider/symbol/timeframe before we
            // add the new tab. AddTabAction is synchronous but the snapshot/restore dance
            // happens inside the reducer and may race with MarketOrchestrator's own state
            // if we're not careful. Capturing first keeps all selections stable.
            var targetMarket        = _selectedMarket;
            var targetAnalyticsType = _selectedAnalyticsType;
            var targetSubType       = _selectedSubType;
            var targetProvider      = _selectedProvider;
            var targetSymbol        = _selectedSymbol;
            var targetTimeframe     = _selectedTimeframe;

            // AddTabAction creates a blank tab and makes it active. The previous tab's
            // state is saved into a TabSnapshot and will be restored if the user switches
            // back — so the trading tab's indicators and drawings are never lost.
            int tabsBefore = _store.State.TabCount;
            _store.Dispatch(new AddTabAction());
            // Refused (a guest at the tab limit, which the store has already said): loading now
            // would replace the chart in the tab the visitor is on.
            if (_store.State.TabCount == tabsBefore) return;

            // The new tab starts empty; re-apply the toolbar selections (the orchestrator's
            // fields are global, not per-tab, so they already match what the user picked).
            _selectedMarket        = targetMarket;
            _selectedAnalyticsType = targetAnalyticsType;
            _selectedSubType       = targetSubType;
            _selectedProvider      = targetProvider;
            _selectedSymbol        = targetSymbol;
            _selectedTimeframe     = targetTimeframe;

            // Normal load — InitializeDefaultSeries will seed the correct core stack for
            // the new tab based on the target provider's shape.
            await LoadChartAsync().ConfigureAwait(false);
        }

        public void Dispose()
        {
            _tabSwitchedSub?.Dispose();
            _identitySub?.Dispose();
            _apiKeysChangedSub?.Dispose();
            _tabSwitchCts.Cancel();
            _tabSwitchCts.Dispose();
            _pipelineUpdated.Dispose();
            _stateMachine.Dispose();
        }

        /// <summary>
        /// Adds each well-known provider that the data service did not already return.
        ///
        /// Case-INSENSITIVE, because the literals below are hand-written and the provider's own
        /// <c>Name</c> is the truth: the Economic list says "Fred" while the plugin calls itself
        /// "FRED". Under an ordinal Contains those are different strings, so the dropdown gained a
        /// second, dead entry that no provider lookup could ever resolve. Invisible while hosted
        /// collapsed every market to one provider; visible the moment it stopped.
        /// </summary>
        private static void EnsureContains(List<string> list, params string[] items)
        {
            foreach (var item in items)
                if (!list.Contains(item, StringComparer.OrdinalIgnoreCase))
                    list.Add(item);
        }

        public enum MarketState
        {
            Idle,
            RefreshingMetadata,
            Connecting,
            Connected,
            Disconnected,
            Reconnecting,
            Faulted
        }

        public enum MarketTrigger
        {
            RefreshRequested,
            RefreshCompleted,
            ConnectionStarted,
            ConnectionEstablished,
            ConnectionLost,
            ReconnectAttempt,
            ErrorOccurred,
            Reset
        }

        private class MarketStateMachine : AccessibleTrader.Sdk.Services.StateMachine<MarketState, MarketTrigger>
        {
            public MarketStateMachine() : base(MarketState.Idle) { }

            protected override MarketState Transition(MarketState currentState, MarketTrigger trigger)
            {
                return (currentState, trigger) switch
                {
                    (MarketState.Idle, MarketTrigger.RefreshRequested) => MarketState.RefreshingMetadata,
                    (MarketState.RefreshingMetadata, MarketTrigger.RefreshCompleted) => MarketState.Idle,
                    
                    (MarketState.Idle, MarketTrigger.ConnectionStarted) => MarketState.Connecting,
                    (MarketState.Connecting, MarketTrigger.ConnectionEstablished) => MarketState.Connected,
                    
                    (MarketState.Connected, MarketTrigger.ConnectionLost) => MarketState.Reconnecting,
                    (MarketState.Reconnecting, MarketTrigger.ConnectionEstablished) => MarketState.Connected,
                    (MarketState.Reconnecting, MarketTrigger.ReconnectAttempt) => MarketState.Reconnecting,
                    
                    (_, MarketTrigger.ErrorOccurred) => MarketState.Faulted,
                    (_, MarketTrigger.Reset) => MarketState.Idle,
                    
                    _ => currentState
                };
            }
        }

        /// <summary>Unit type used in the PipelineUpdated observable.</summary>
        public struct Unit
        {
            public static Unit Default => default;
        }
    }
}
