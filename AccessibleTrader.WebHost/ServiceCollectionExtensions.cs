using Microsoft.EntityFrameworkCore;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Rendering;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Core.Services.Drawing.Calculators;
using AccessibleTrader.Core.Services.AI;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Core.Services.Analysis;
using AccessibleTrader.Core.Services.MarketEvents;
using AccessibleTrader.Core.Services.Screening;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Core.Persistence;
using AccessibleTrader.BlazorClient.Services; // RCL services — BlazorInputService, BlazorSpeechManager, GlobalInputService, CanvasRegionProvider
using AccessibleTrader.WebHost.Services;       // WebHost shim services — WebHostAppLogger, WebHostPathService, etc.
using AccessibleTrader.Sdk.Logging;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Analysis;
using AccessibleTrader.Sdk.Alerts;

namespace AccessibleTrader.WebHost
{
    /// <summary>
    /// WebHost-side mirror of the MAUI head's
    /// <c>AccessibleTrader.BlazorClient.ServiceCollectionExtensions</c>.
    ///
    /// The two are intentionally duplicated rather than extracted to a
    /// shared helper — the MAUI head is not modified by the Linux/web port
    /// (explicit user rule). The only differences below are the eight
    /// platform-shim swaps: <c>Maui*</c> types become <c>WebHost*</c>
    /// types, and the audio driver is the L1 silent stub until phase L3
    /// wires up WebAudio.
    ///
    /// Plugin and ScriptWorker references from the MAUI csproj are NOT
    /// duplicated here for L1 — provider discovery happens at runtime via
    /// <see cref="IPluginLoaderService"/> walking the
    /// <c>Plugins/</c> directory of the host output. When the WebHost is
    /// run from this project's build output that directory is empty, so
    /// zero providers register. That's intentional: L1 only proves chrome,
    /// keyboard nav, and DI composition.
    /// </summary>
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddAccessibleTraderWebHostServices(this IServiceCollection services)
        {
            services.AddCoreInfrastructure();
            services.AddDataPipeline();
            services.AddIndicatorPipeline();
            services.AddRenderingServices();
            services.AddBusinessServices();
            services.AddInputRouting();
            services.AddAudioServices();
            services.AddAccessibilityServices();
            return services;
        }

        /// <summary>
        /// Sign-in to the website account from the desktop app (Settings, Account). Full mode only,
        /// so Program.cs calls it inside the Full block; it lives here so HostParityTests, which
        /// scans this file, sees the same services the MAUI head registers.
        /// </summary>
        public static IServiceCollection AddDesktopAccountSignIn(this IServiceCollection services)
        {
            services.AddSingleton<AccessibleTrader.WebHost.Services.WebHostLoopbackReceiver>();
            services.AddSingleton<AccessibleTrader.Core.Services.Account.ILoopbackReceiver>(sp =>
                sp.GetRequiredService<AccessibleTrader.WebHost.Services.WebHostLoopbackReceiver>());
            services.AddSingleton<AccessibleTrader.Core.Services.Account.IBrowserOpener, AccessibleTrader.Core.Services.Account.SystemBrowserOpener>();
            services.AddSingleton<AccessibleTrader.Core.Services.Account.DeviceSignIn>(sp => new AccessibleTrader.Core.Services.Account.DeviceSignIn(
                AccessibleTrader.Core.Services.Account.AccountSite.Default, new HttpClient(),
                sp.GetRequiredService<AccessibleTrader.Core.Services.ISecureStorageService>(),
                null,   // IEventBus is per browser window here; each window attaches a speaker, see DeviceSignIn.AttachSpeaker
                sp.GetRequiredService<AccessibleTrader.Core.Services.Account.IBrowserOpener>(),
                sp.GetRequiredService<AccessibleTrader.Core.Services.Account.ILoopbackReceiver>()));
            return services;
        }

        /// <summary>
        /// Sharing a chart from the desktop app: the app's one connection to the sharing service, and the
        /// per-window Share panel that feeds it. Full mode only (the website has its own in-process sharing,
        /// registered in Program.cs); it lives here so HostParityTests sees the same services the MAUI head
        /// registers. Needs <see cref="AddDesktopAccountSignIn"/>.
        /// </summary>
        public static IServiceCollection AddDesktopSharing(this IServiceCollection services)
        {
            services.AddScoped<AccessibleTrader.Core.Services.Sharing.LinkedTabApplier>();
            services.AddScoped<AccessibleTrader.Core.Services.Sharing.ILinkedTabSurface,
                AccessibleTrader.Core.Services.Sharing.WorkspaceLinkedTabSurface>();
            services.AddSingleton<AccessibleTrader.Core.Services.Sharing.Relay.IRelayAccount>(sp =>
                new AccessibleTrader.Core.Services.Sharing.Relay.DeviceSignInRelayAccount(
                    sp.GetRequiredService<AccessibleTrader.Core.Services.Account.DeviceSignIn>()));
            services.AddSingleton<AccessibleTrader.Core.Services.Sharing.Relay.RelayShareClient>(sp =>
            {
                var account = sp.GetRequiredService<AccessibleTrader.Core.Services.Sharing.Relay.IRelayAccount>();
                return new AccessibleTrader.Core.Services.Sharing.Relay.RelayShareClient(account,
                    AccessibleTrader.Core.Services.Sharing.Relay.RelayEndpoint.Resolve(account.Site));
            });
            services.AddScoped<AccessibleTrader.Core.Services.Sharing.Relay.RelayLinkedCharts>();
            services.AddScoped<AccessibleTrader.Core.Services.Sharing.ILinkedCharts>(sp =>
                sp.GetRequiredService<AccessibleTrader.Core.Services.Sharing.Relay.RelayLinkedCharts>());
            services.AddScoped<AccessibleTrader.Core.Services.Sharing.ILinkedChartsPanel>(sp =>
                sp.GetRequiredService<AccessibleTrader.Core.Services.Sharing.Relay.RelayLinkedCharts>());
            return services;
        }

        // ── Core Infrastructure ───────────────────────────────────────────────

        private static IServiceCollection AddCoreInfrastructure(this IServiceCollection services)
        {
            services.AddScoped<IAppLogger, WebHostAppLogger>();
            services.AddSingleton<IPlatformPathService, WebHostPathService>();
            services.AddSingleton<IRuntimePlatform, WebHostRuntimePlatform>();
            services.AddSingleton<IMainThreadService, WebHostMainThreadService>();
            services.AddScoped<IEventBus, EventBus>();

            services.AddScoped<ICanvasRegionProvider, CanvasRegionProvider>();

            services.AddScoped<IViewportRangeCalculator, ViewportRangeCalculator>();
            services.AddScoped<IViewportNavigationService, ViewportNavigationService>();
            services.AddScoped<IVolumeStateService, VolumeStateService>();
            services.AddScoped<IWorkspaceStore, WorkspaceStore>();

            // Shared OHLCV cache DB — public market data, one DB for everyone. Resolve the
            // path from a fixed shared location (not the per-user IPlatformPathService) so
            // this factory stays a Singleton even when hosted accounts route
            // IPlatformPathService per-circuit. Behaviour is unchanged when accounts are off
            // (same path the WebHostPathService used).
            var cacheDbDir = new WebHostPathService().AppDataDirectory;
            services.AddDbContextFactory<AppDbContext>(options =>
                options.UseSqlite($"Data Source={Path.Combine(cacheDbDir, "trader_local.db")}"));

            // Historical OHLCV store — shared, like the DB it sits on: public market data, one
            // copy for everyone. Singleton so the write lock inside it is process-wide.
            services.AddSingleton<IOhlcvStore, OhlcvStore>();

            services.AddScoped<IInputService, BlazorInputService>();

            // Speech: BlazorSpeechManager handles journaling + the ARIA live
            // region path; WebHostSpeechManager wraps it to ALSO publish a
            // BrowserSpeakRequest event so BrowserSpeechBridge can call
            // window.speechSynthesis. Without the JS-side speech, Orca on
            // Linux+Firefox does not reliably announce live-region updates.
            // The WebHost never speaks through NVDA directly — the whole surface is the DOM
            // there, so the live region reaches the reader — and the null client says so rather
            // than leaving a Windows-only P/Invoke on a server path.
            services.AddScoped<INvdaControllerClient, NullNvdaControllerClient>();
            // Nor JAWS: the WebHost's whole surface is the DOM, so the live region reaches the
            // reader and a COM call has no place on a server path.
            services.AddScoped<IJawsApiClient, NullJawsApiClient>();
            services.AddScoped<BlazorSpeechManager>();
            services.AddScoped<ISpeechManager>(sp =>
                new WebHostSpeechManager(
                    sp.GetRequiredService<BlazorSpeechManager>(),
                    sp.GetRequiredService<IEventBus>(),
                    sp.GetRequiredService<ILogger<WebHostSpeechManager>>()));
            // Same instance exposed as the optional speech-output capability so the
            // first-visit prompt + Settings control can gate browser TTS vs the
            // ARIA live region (the hosted double-speech fix).
            services.AddScoped<IBrowserSpeechOutput>(sp =>
                (WebHostSpeechManager)sp.GetRequiredService<ISpeechManager>());

            // Browser WebAudio fallback sink (L3-B). Constructed even when a
            // local PCM sink is present so DI is uniform; HasSubscribers will
            // simply stay false and the publish path is never exercised.
            services.AddScoped<WebHostBrowserAudioSink>();
            services.AddScoped<IAudioDriver, WebHostAudioDriver>();

            // Single instance backing both interfaces, mirroring the MAUI head's pattern.
            // Desktop head: the OS secret store when there is one, else the DataProtection files.
            // (The hosted head replaces this registration in AccountsServiceExtensions with files only.)
            services.AddSingleton<WebHostSecureStorageService>(sp =>
            {
                var paths = sp.GetRequiredService<IPlatformPathService>();
                var logger = sp.GetService<ILogger<WebHostSecureStorageService>>();
                return new WebHostSecureStorageService(
                    sp.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(), paths, logger,
                    AccessibleTrader.WebHost.Services.SecretStore.SecretStoreSelector.SelectForCurrentPlatform(
                        Path.Combine(paths.AppDataDirectory, "secrets"), logger));
            });
            services.AddSingleton<ISecureStorageService>(sp => sp.GetRequiredService<WebHostSecureStorageService>());
            services.AddScoped<AccessibleTrader.Sdk.Services.IPluginSecureStorage>(sp => sp.GetRequiredService<WebHostSecureStorageService>());

            services.AddScoped<AccessibleTrader.Core.Services.Diagnostics.CheckoutLatencyTracker>();
            services.AddScoped<AccessibleTrader.Sdk.Services.IApiKeyCheckout, WebHostApiKeyCheckoutAdapter>();

            // Singleton, unlike its per-user siblings above: WebHostPluginHttpClientFactory
            // is stateless (no ctor, no fields — it builds a fresh HttpClient per policy),
            // and PluginHostServices.HttpClientFactory is a process-wide static. Registering
            // it Scoped meant it could never be resolved from the root provider to fill that
            // static, so the bridge in Program.cs was impossible and the allow-list was never
            // installed on this head at all — every plugin fell through to a bare HttpClient
            // with no host check, on the one head that faces the public internet.
            // The error coordinator is per circuit here, so the server's clock is only logged and
            // reported by /healthz/deep, never spoken to a visitor.
            services.AddSingleton<AccessibleTrader.Core.Services.ClockSkewMonitor>(sp => new AccessibleTrader.Core.Services.ClockSkewMonitor(
                null, sp.GetService<ILogger<AccessibleTrader.Core.Services.ClockSkewMonitor>>()));
            services.AddSingleton<AccessibleTrader.Sdk.Services.IPluginHttpClientFactory, WebHostPluginHttpClientFactory>();

            // Security audit log + optional file sink. Identical environment-variable
            // contract as the MAUI head so operators can ignore the host they're on.
            services.AddScoped<AccessibleTrader.Core.Services.Security.SecurityEventLog>();
            services.AddScoped<AccessibleTrader.Sdk.Services.ISecurityEventLog>(sp =>
            {
                var ringBuffer = sp.GetRequiredService<AccessibleTrader.Core.Services.Security.SecurityEventLog>();
                bool persistEnabled = AccessibleTrader.Core.Services.Security.EnvironmentSwitches.SecurityEventsPersisted();
                if (!persistEnabled) return ringBuffer;

                // IPlatformPathService, not GetFolderPath: the latter returns an empty string on
                // Unix when the target does not exist, which wrote the audit log into whatever
                // directory the process was started from (the deployment directory a redeploy
                // replaces). An explicit *_DIR override still wins and stays deliberately
                // process-wide, for operators who ship this to a log collector.
                //
                // The directory is resolved PER EVENT, and that is the fix for two defects at
                // once. Every authentication event is recorded from a Razor Page; a Razor Page
                // request is not a Blazor circuit, and ICurrentUser was only ever populated by
                // the circuit handler — so DataKey was "anon" for all of them and every user's
                // sign-ins, lockouts, 2FA changes and email addresses pooled into ONE shared
                // users/anon/SecurityEvents/ file. CurrentUser now falls back to the ambient
                // HttpContext principal, but a captured path would still not be enough: a
                // sign-in request is anonymous right up until PasswordSignInAsync succeeds,
                // which happens long after this sink was constructed. Late binding is what
                // makes a successful sign-in land under the account that just signed in.
                //
                // And when there IS no user — a failed sign-in for an address that may not even
                // exist, a forgot-password POST — the event goes to the INSTANCE log rather than
                // to users/anon. Those events are not attributable to an account, and an
                // operator should not have to know to look in a directory whose name says it
                // holds no user's data.
                var instancePaths = sp.GetRequiredService<InstancePaths>();
                var explicitDir = AccessibleTrader.Core.Services.Security.EnvironmentSwitches.SecurityEventDirectory();
                var sinkLogger = sp.GetService<Microsoft.Extensions.Logging.ILogger<AccessibleTrader.Core.Services.Security.SecurityEventFileSink>>();

                return new AccessibleTrader.Core.Services.Security.SecurityEventFileSink(
                    ringBuffer,
                    () =>
                    {
                        if (!string.IsNullOrEmpty(explicitDir)) return explicitDir;

                        var key = sp.GetService<Account.ICurrentUser>()?.DataKey;
                        if (string.IsNullOrEmpty(key) || key == "anon")
                            return instancePaths.SecurityEventDirectory;

                        return Path.Combine(
                            sp.GetRequiredService<IPlatformPathService>().AppDataDirectory,
                            "SecurityEvents");
                    },
                    sinkLogger);
            });
            // ── The two bridges plugins reach through a process-wide static ─────
            // PluginHostServices.ApiKeys and .SecurityEvents were both left null on this
            // head while MauiProgram assigned them, so the credential-checkout migration
            // was inert and 22 audit call sites wrote to nothing. Both are registered as
            // SINGLETONS on purpose — the statics they fill are process-wide, and neither
            // of these carries per-user state (the credential store is a singleton; host
            // security events are instance-level by nature). See PluginHostBridges.
            services.AddSingleton<PluginHostApiKeyBridge>();

            // NOT the registered IPlatformPathService: on the hosted head that one is Scoped
            // and per-user, which is the whole thing an instance-level sink must not be.
            // AccountsServiceExtensions replaces this registration with one pinned to the
            // instance data root, exactly as it does for the shared secret store.
            services.AddSingleton(new InstancePaths(new WebHostPathService()));
            services.AddSingleton<PluginHostSecurityEventLog>();

            services.AddScoped<GlobalInputService>();
            services.AddScoped<ChartHoverTracker>();

            services.AddScoped<ISettingsManager, SettingsManager>();
            services.AddScoped<IAppSettings, AppSettings>(); // typed facade (debt item 3a)
            services.AddScoped<IPreferencePersistenceService, PreferencePersistenceService>(); // store prefs → settings.json (3b)
            services.AddScoped<Core.Services.Workspace.IMarketFeeds, Core.Services.Workspace.MarketFeeds>(); // data-access seam (debt item 7)
            services.AddScoped<ThemeService>();
            services.AddScoped<IThemeService>(sp => sp.GetRequiredService<ThemeService>());
            services.AddScoped<IComponentRoleMapper, ComponentRoleMapper>();
            services.AddScoped<ISonificationProfileProvider, SonificationProfileProvider>();
            services.AddScoped<IPaneAssignmentService, PaneAssignmentService>();
            services.AddScoped<IStylingService, StylingService>();

            services.AddScoped<ISoundPatchLibrary, SoundPatchLibrary>();
            // Wavetable/sample imports are process-global (static WavetableBank), so a
            // singleton on both hosts; the ctor loads persisted imports at startup.
            // Scoped (not Singleton): WavetableLibraryService depends on the per-user Scoped
            // IPlatformPathService, so a Singleton captured it and the accounts-path ValidateOnBuild
            // rejected the graph at startup (crash-loop). It's still effectively process-global —
            // the wavetable data lives in a static WavetableBank shared across instances — and it's
            // only ever resolved via GetService in per-circuit startup, so Scoped is safe (no
            // singleton constructor-injects it). Ideal follow-up: keep Singleton but give it a
            // non-scoped app-global path source.
            services.AddScoped<Core.Services.Audio.IWavetableLibrary, Core.Services.Audio.WavetableLibraryService>();
            services.AddScoped<IWorkspaceLibraryService, WorkspaceLibraryService>();
            services.AddScoped<IIndicatorTemplateService, IndicatorTemplateService>();
            services.AddScoped<IIndicatorPreferencesService, IndicatorPreferencesService>();
            services.AddScoped<IWorkspaceInitializer, WorkspaceInitializer>();
            services.AddScoped<IAppStartupService, AppStartupService>();

            return services;
        }

        // ── Data Pipeline ─────────────────────────────────────────────────────

        private static IServiceCollection AddDataPipeline(this IServiceCollection services)
        {
            // The user's own trust list (Settings, Plugins) exists only on a local install. The
            // hosted site is one server for many people: no visitor may decide what
            // code it runs, so they get no list and TrustByUser refuses.
            services.AddSingleton(sp => PluginTrustPolicy.ForInstall(
                AppContext.BaseDirectory,
                sp.GetService<DemoPolicy>()?.Mode is null or HostMode.Full ? PlatformPaths.AppDataRoot() : null,
                AccessibleTrader.Core.Services.Security.EnvironmentSwitches.UnverifiedPluginsAllowed()));

            services.AddSingleton<IPluginLoaderService, PluginLoaderService>();

            services.AddScoped<IMarketOrchestrator, MarketOrchestrator>();
            services.AddScoped<IProfileService, ProfileService>();

            services.AddScoped<IDataService, DataService>();
            services.AddScoped<AccessibleTrader.Core.Services.Feeds.IMarketFeedHub, AccessibleTrader.Core.Services.Feeds.MarketFeedHub>();
            services.AddScoped<IDataManager, DataManager>();
            services.AddScoped<IOrderBookHistoryService, OrderBookHistoryService>();
            services.AddSingleton<ICacheService, FileCacheService>();
            services.AddSingleton<IResamplerService, ResamplerService>();
            services.AddSingleton<IApiKeyService, ApiKeyService>();
            // Singleton in BOTH heads even though IDataService is Scoped here: the record
            // describes which credential a process-wide plugin object was configured with,
            // and the checkout that reads it (PluginHostServices.ApiKeys) is process-wide too.
            services.AddSingleton<ICredentialInUseRegistry, CredentialInUseRegistry>();

            services.AddScoped<HistoricalDataFetcher>();
            // Lazy hub + store so a reconnect can gap-fill the outage and record feed
            // freshness. Func<>, not the interface: MarketFeedHub -> IDataOrchestrator ->
            // LiveStreamManager -> IMarketFeedHub is a cycle, and deferring the lookup to
            // first use is what breaks it.
            services.AddScoped<LiveStreamManager>(sp => new LiveStreamManager(
                sp.GetRequiredService<IDataService>(),
                sp.GetRequiredService<IGlobalErrorCoordinator>(),
                sp.GetRequiredService<ILogger<LiveStreamManager>>(),
                () => sp.GetService<AccessibleTrader.Core.Services.Feeds.IMarketFeedHub>(),
                sp.GetService<IWorkspaceStore>()));

            services.AddScoped<IDataOrchestrator, DataOrchestrator>();
            services.AddScoped<IDataOrchestrationService, DataOrchestrationService>();

            // My Data: user-imported CSV datasets. Per-circuit store (per-user
            // directory on the hosted terminal via the user-scoped path service);
            // the provider registers into DataService at startup via the
            // IBuiltInDataProvider hook. Registered in every mode.
            services.AddScoped<AccessibleTrader.Core.Services.MyData.IMyDataStore,
                AccessibleTrader.Core.Services.MyData.MyDataStore>();
            services.AddScoped<AccessibleTrader.Core.Services.MyData.IBuiltInDataProvider,
                AccessibleTrader.Core.Services.MyData.MyDataProvider>();

            return services;
        }

        // ── Indicator Pipeline ────────────────────────────────────────────────

        private static IServiceCollection AddIndicatorPipeline(this IServiceCollection services)
        {
            services.AddScoped<IIndicatorProvider, CoreIndicatorProvider>();
            services.AddScoped<IIndicatorProvider, MyDataEventsProvider>();
            services.AddScoped<IIndicatorProvider, MyDataSeriesProvider>();
            services.AddScoped<IIndicatorProvider, SymbolCompareProvider>();
            services.AddScoped<IIndicatorProvider, SkenderBoundedOscillatorProvider>();
            services.AddScoped<IIndicatorProvider, SkenderZeroCrossProvider>();
            services.AddScoped<IIndicatorProvider, SkenderBandProvider>();
            services.AddScoped<IIndicatorProvider, SkenderTrendProvider>();
            services.AddScoped<IIndicatorProvider, SkenderVolatilityProvider>();
            services.AddScoped<IIndicatorProvider, SkenderVolumeProvider>();
            services.AddScoped<IIndicatorProvider, ProfileIndicatorProvider>();
            services.AddScoped<IIndicatorProvider, CipherBProvider>();
            services.AddScoped<IIndicatorProvider, CipherAProvider>();
            services.AddScoped<IIndicatorProvider, CipherSrProvider>();
            services.AddScoped<IIndicatorProvider, MACloudProvider>();
            services.AddScoped<IIndicatorProvider, IchimokuProvider>();
            services.AddScoped<IIndicatorProvider, CipherCProvider>();
            services.AddScoped<IIndicatorProvider, CyclePositionProvider>();
            services.AddScoped<IIndicatorProvider, CipherSProvider>();
            services.AddScoped<ICrossSeriesCache, CrossSeriesCache>();
            services.AddScoped<IIndicatorProvider, FundingRateProvider>();
            services.AddScoped<IIndicatorProvider, CotPositioningProvider>();
            services.AddScoped<IIndicatorProvider, OpenInterestProvider>();
            services.AddScoped<IIndicatorProvider, FearGreedProvider>();
            services.AddScoped<IIndicatorProvider, CrowdingIndexProvider>();
            services.AddScoped<IIndicatorProvider, PulseProvider>();
            services.AddScoped<IIndicatorProvider, RegimeProvider>();
            services.AddScoped<IIndicatorProvider, VolRegimeProvider>();
            services.AddScoped<IIndicatorProvider, SwingStructureProvider>();
            services.AddScoped<IIndicatorProvider, ValueDeviationProvider>();
            services.AddScoped<IIndicatorProvider, CoinMetricsProvider>();
            services.AddScoped<IIndicatorProvider, TopBottomDetectorProvider>();
            services.AddScoped<IIndicatorProvider, Sequential913Provider>();
            services.AddScoped<IIndicatorProvider, AnchoredVwapProvider>();
            services.AddScoped<IIndicatorProvider, HurstExponentProvider>();
            services.AddScoped<IIndicatorProvider, PivotLevelsProvider>();
            services.AddScoped<IIndicatorProvider, DssBressertProvider>();
            services.AddScoped<IIndicatorProvider, SupertrendProvider>();
            services.AddScoped<IIndicatorProvider, ZigZagProvider>();
            services.AddScoped<IIndicatorProvider, PineIndicatorProvider>();
            services.AddScoped<IIndicatorProvider, CSharpIndicatorProvider>();
            services.AddScoped<IIndicatorProvider, WilliamsFractalsProvider>();
            services.AddScoped<IIndicatorProvider, PivotPointsHighLowProvider>();
            services.AddScoped<IIndicatorProvider, FairValueGapsProvider>();
            services.AddScoped<IIndicatorProvider, OrderBlocksProvider>();
            services.AddScoped<IIndicatorProvider, LiquidityProvider>();
            services.AddScoped<IIndicatorProvider, PremiumDiscountProvider>();
            services.AddScoped<IIndicatorProvider, CumulativeVolumeDeltaProvider>();
            services.AddScoped<IIndicatorProvider, KlingerOscillatorProvider>();
            services.AddScoped<IIndicatorProvider, PriceVolumeTrendProvider>();
            services.AddScoped<IIndicatorProvider, RelativeVolumeAtTimeProvider>();
            // True buy/sell volume from the venue's trade stream (2026-11-23). The service owns the sockets.
            services.AddScoped<AccessibleTrader.Core.Services.Feeds.ITradeFlowService, AccessibleTrader.Core.Services.Feeds.TradeFlowService>();
            services.AddScoped<IIndicatorProvider, TradeFlowProvider>();
            services.AddScoped<IIndicatorProvider, ElderRayProvider>();
            services.AddScoped<IIndicatorProvider, FisherTransformProvider>();
            services.AddScoped<IIndicatorProvider, CoppockCurveProvider>();
            services.AddScoped<IIndicatorProvider, KnowSureThingProvider>();
            services.AddScoped<IIndicatorProvider, RelativeVigorIndexProvider>();
            services.AddScoped<IIndicatorProvider, SmiErgodicProvider>();
            services.AddScoped<IIndicatorProvider, AwesomeOscillatorProvider>();
            services.AddScoped<IIndicatorProvider, AcceleratorOscillatorProvider>();
            services.AddScoped<IIndicatorProvider, LinearRegressionChannelProvider>();
            services.AddScoped<IIndicatorProvider, ChandeKrollStopProvider>();
            services.AddScoped<IIndicatorProvider, McGinleyDynamicProvider>();
            services.AddScoped<IIndicatorProvider, EnvelopesProvider>();
            services.AddScoped<IIndicatorProvider, PreviousPeriodLevelsProvider>();
            services.AddScoped<IIndicatorProvider, SessionRangeProvider>();
            services.AddScoped<IIndicatorProvider, AutoFibProvider>();
            services.AddScoped<IIndicatorProvider, AutoTrendLinesProvider>();
            services.AddScoped<IIndicatorProvider, MovingAverageRibbonProvider>();
            services.AddScoped<IIndicatorProvider, DbsiStyleProvider>();
            services.AddScoped<IIndicatorProvider, BtcStrengthProvider>();

            services.AddScoped<ICustomIndicatorRegistry, CustomIndicatorRegistry>();
            services.AddScoped<IRuntimeIndicatorRegistry, RuntimeIndicatorRegistry>();
            // Imported Pine scripts: same lifetime as the registry they fill, loaded by
            // AppStartupService before the workspace restores.
            services.AddScoped<AccessibleTrader.Core.PineScript.Host.PineScriptStore>();
            services.AddScoped<AccessibleTrader.Core.PineScript.Host.PineScriptLibrary>();
            services.AddScoped<AccessibleTrader.Core.PineScript.Host.PineStrategyLibrary>();
            services.AddScoped<AccessibleTrader.Core.Services.CSharpIndicatorLibrary>();

            services.AddScoped<IIndicatorService, IndicatorService>();
            services.AddScoped<IIndicatorEngine, IndicatorEngine>();
            services.AddScoped<IIndicatorStateMapper, IndicatorStateMapper>();
            services.AddScoped<IIndicatorRegistry, IndicatorRegistry>();
            services.AddScoped<IIndicatorModelFactory, IndicatorModelFactory>();
            services.AddScoped<IHeatmapService, HeatmapService>();
            services.AddScoped<IIndicatorOrchestrator, IndicatorOrchestrator>();
            services.AddScoped<ISeriesManagementService, SeriesManagementService>();

            return services;
        }

        // ── Rendering ─────────────────────────────────────────────────────────

        private static IServiceCollection AddRenderingServices(this IServiceCollection services)
        {
            services.AddScoped<ChartRenderer>();
            services.AddScoped<IPaneLayoutService, PaneLayoutService>();

            services.AddScoped<IDrawingCalculator, HorizontalLineCalculator>();
            services.AddScoped<IDrawingCalculator, VerticalLineCalculator>();
            services.AddScoped<IDrawingCalculator, TrendLineCalculator>();
            services.AddScoped<IDrawingCalculator, ChannelCalculator>();
            services.AddScoped<IDrawingCalculator, FibRetracementCalculator>();
            services.AddScoped<IDrawingCalculator, TextLabelCalculator>();
            services.AddScoped<IDrawingCalculator, FibExtensionCalculator>();
            services.AddScoped<IDrawingCalculator, GannFanCalculator>();
            services.AddScoped<IDrawingCalculator, RectangleCalculator>();
            services.AddScoped<IDrawingCalculator, RiskRewardCalculator>();
            services.AddScoped<IDrawingCalculator, AnchoredVwapCalculator>();
            services.AddScoped<IDrawingCalculator, MeasureToolCalculator>();
            services.AddScoped<IDrawingCalculator, GannBoxCalculator>();
            services.AddScoped<IDrawingCalculator, AndrewsPitchforkCalculator>();
            services.AddScoped<IDrawingCalculator, AngleFibCalculator>();
            services.AddScoped<IDrawingCalculator, FibTimeZoneCalculator>();
            services.AddScoped<IDrawingCalculator, AbcdPatternCalculator>();
            services.AddScoped<IDrawingCalculator, XabcdPatternCalculator>();
            services.AddScoped<IDrawingCalculator, HeadAndShouldersCalculator>();
            services.AddScoped<IDrawingCalculator, TrianglePatternCalculator>();
            services.AddScoped<IDrawingCalculator, ElliottImpulseCalculator>();
            services.AddScoped<IDrawingService, DrawingService>();

            return services;
        }

        // ── Business Services ─────────────────────────────────────────────────

        private static IServiceCollection AddBusinessServices(this IServiceCollection services)
        {
            services.AddScoped<IDataExportService, DataExportService>();

            // ONE paper account per user, not per browser tab. Registered scoped so each circuit
            // still resolves normally, but the instance comes from the process-wide hub and the
            // per-circuit PaperAccountAttachment owns the chart binding. AddScoped<..., Paper-
            // TradingProvider> gave every tab its own account object over one file, and the last
            // tab to persist silently erased the others' trades — see PaperAccountHub.
            services.AddSingleton<PaperAccountHub>();
            services.AddScoped<Services.PaperAccountAttachment>();
            services.AddScoped<IPaperTradingProvider>(sp =>
                sp.GetRequiredService<Services.PaperAccountAttachment>().Account);
            // Portfolio valuation: the Balances tab showed quantities with no value,
            // total, allocation or day change. The price source is separate so the
            // arithmetic that decides the number a user reads is testable offline.
            services.AddScoped<AccessibleTrader.Core.Services.Trading.IAssetPriceSource,
                             AccessibleTrader.Core.Services.Trading.MarketDataPriceSource>();
            services.AddScoped<AccessibleTrader.Core.Services.Trading.PortfolioValuationService>();
            services.AddScoped<AccessibleTrader.Core.Services.Trading.WalletService>();
            services.AddScoped<AccessibleTrader.Core.Services.Trading.WithdrawalService>();
            // Quick-trade equity: one cache per USER (hub), resolved per circuit. Scoping the
            // cache itself would give one user a stale copy per browser tab; the static it
            // replaced leaked one user's balance into another's position sizing.
            services.AddSingleton<AccessibleTrader.Core.Services.Trading.QuickTradeEquityHub>();
            services.AddScoped<AccessibleTrader.Core.Services.Trading.QuickTradeEquity>(sp =>
                sp.GetRequiredService<AccessibleTrader.Core.Services.Trading.QuickTradeEquityHub>()
                  .ForUser(sp.GetService<Account.ICurrentUser>()?.DataKey));
            // Per user, like the paper account: IPlatformPathService is per circuit when accounts are on.
            services.AddScoped<AccessibleTrader.Core.Services.Trading.OrderAuditLog>();
            services.AddScoped<IOrderExecutionService, GeneralOrderService>();
            services.AddScoped<IStrategyIndicatorCache, StrategyIndicatorCache>();
            // Per-circuit, like the engine it serves: the positions file it persists is
            // per-user, and its path resolves on first use so the hosted head reads it after
            // ICurrentUser is set rather than under users/anon.
            services.AddScoped<AccessibleTrader.Core.Services.Strategies.IStrategyPositionManager,
                               AccessibleTrader.Core.Services.Strategies.StrategyPositionManager>();
            services.AddScoped<IStrategyEngine, StrategyEngine>();
            services.AddScoped<IStrategyBacktester, StrategyBacktester>();

            services.AddScoped<ISignalCatalog, SignalCatalog>();
            services.AddScoped<IConditionEvaluator, ConditionEvaluator>();
            services.AddScoped<ILabRunner, LabRunner>(); // in-app Lab tab (walk-windows + battery comparison)
            services.AddScoped<IRiskPlanResolver, RiskPlanResolver>();
            services.AddScoped<IConfigurableStrategyFactory, ConfigurableStrategyFactory>();
            services.AddScoped<JsonStrategyLibrary>();
            services.AddScoped<IStrategyLibrary>(sp => sp.GetRequiredService<JsonStrategyLibrary>());
            services.AddScoped<IOutlineLibrary>(sp => sp.GetRequiredService<JsonStrategyLibrary>());
            services.AddScoped<IStrategyLibraryFacade, StrategyLibraryFacade>();
            services.AddScoped<IStrategyModalCoordinator, StrategyModalCoordinator>();
            services.AddScoped<SetupSonifier>();

            // Screening — see the MAUI head's registration block for the rationale.
            services.AddScoped<IOfflineWorkspaceBuilder, OfflineWorkspaceBuilder>();
            services.AddScoped<AccessibleTrader.Core.Services.Theming.IThemeLibrary, AccessibleTrader.Core.Services.Theming.JsonThemeLibrary>();  // user-made themes
            services.AddScoped<ITerminalResetService, TerminalResetService>();  // Settings → General → factory reset
            services.AddScoped<IWatchlistLibrary, JsonWatchlistLibrary>();
            services.AddScoped<IScreenerLibrary, JsonScreenerLibrary>();
            services.AddScoped<IScreenerService, ScreenerService>();

            // Respect analysis — see the MAUI head's registration block for the rationale.
            services.AddScoped<ILevelRespectAnalyzer, LevelRespectAnalyzer>();
            services.AddScoped<IMaRespectRanker, MaRespectRanker>();

            // Chart-pattern description — see the MAUI head's registration block for the rationale.
            services.AddScoped<ISwingStructureAnalyzer, SwingStructureAnalyzer>();
            services.AddScoped<IChartPatternDetector, ChartPatternDetector>();
            // One detection result shared by navigation speech, the detail summary and the
            // comma/period jump keys — three caches of the same derived value is three chances
            // for them to disagree about what is on the chart.
            services.AddScoped<IChartPatternCache, ChartPatternCache>();
            services.AddScoped<IChartPatternFocus, ChartPatternFocus>();
            // One bar-to-event map shared by navigation speech, the detail summary and the
            // apostrophe jumps, for the same reason as the pattern cache above.
            services.AddScoped<IMarketEventBarMapCache, MarketEventBarMapCache>();
            services.AddScoped<MarketEventNavigator>();
            // One live FRED feed per process: the map, the status line and the update button
            // must see the same cache and the same version. A key is optional; with none the
            // seed alone is complete.
            services.AddSingleton<MarketEventFredFeed>();
            // The same instance through the narrow surface the live notice service needs.
            services.AddSingleton<AccessibleTrader.Core.Services.MarketEvents.IMarketEventFigureFeed>(
                sp => sp.GetRequiredService<MarketEventFredFeed>());
            // One keyless Kalshi feed per process for the expected figures; the calendar and
            // the bar-map key watch its version beside FRED's.
            services.AddSingleton<MarketEventKalshiFeed>();
            services.AddSingleton<AccessibleTrader.Core.Services.MarketEvents.IMarketEventExpectedFeed>(
                sp => sp.GetRequiredService<MarketEventKalshiFeed>());
            // Quick trade. Equity is supplied as a delegate so the service can never reach a
            // broker itself — sizing is arithmetic and must stay unit-testable.
            services.AddScoped<AccessibleTrader.Core.Services.Trading.IQuickTradeService>(sp =>
                new AccessibleTrader.Core.Services.Trading.QuickTradeService(
                    sp.GetRequiredService<IWorkspaceStore>(),
                    sp.GetRequiredService<IEventBus>(),
                    equitySource: () => sp.GetRequiredService<AccessibleTrader.Core.Services.Trading.QuickTradeEquity>().Latest,
                    // Lets arming ASK for a balance when none has been cached yet. Without this the
                    // cache was only ever filled as a side effect of opening the trading dashboard,
                    // so anyone who ticked paper trading and went straight to the chart hit "connect
                    // a trading provider first" with one already connected.
                    //
                    // Reading the balance of the provider on screen — which, in paper mode, the order
                    // service reroutes to the paper broker, so practising works on any chart.
                    // GetService rather than GetRequiredService: a missing registration should
                    // degrade to a spoken refusal, not throw inside a keystroke.
                    equityRefresh: async () =>
                    {
                        var orders = sp.GetService<IOrderExecutionService>();
                        if (orders == null) return;
                        var store = sp.GetRequiredService<IWorkspaceStore>();
                        await orders.GetBalancesAsync(store.State.Identity.Provider ?? string.Empty);
                    },
                    // Read live rather than captured, so changing it in settings takes effect on the
                    // next keypress instead of the next restart.
                    sizingMode: () =>
                    {
                        var settings = sp.GetService<ISettingsManager>();
                        int raw = settings?.GetSetting(SettingsKeys.QuickTradeSizingMode)?.ToObject<int>() ?? 0;
                        return System.Enum.IsDefined(typeof(AccessibleTrader.Core.Services.Trading.QuickTradeSizingMode), raw)
                            ? (AccessibleTrader.Core.Services.Trading.QuickTradeSizingMode)raw
                            : AccessibleTrader.Core.Services.Trading.QuickTradeSizingMode.PositionValue;
                    }));

            // The half of quick trade that actually places the order.
            //
            // It was never registered. QuickTradeService published QuickTradeRequestedEvent, nothing
            // was subscribed, and the order was never sent — so the feature announced "sent",
            // produced no fill, no rejection and no position, and had never placed a single order in
            // its life. Registering is only half of it: this subscribes in its constructor, so it
            // also has to be RESOLVED for that constructor to run. MainLayout injects it.
            services.AddScoped<AccessibleTrader.Core.Services.Trading.QuickTradeExecutor>();

            // Asset dossier (Alt+I). The two remote sources get their own capped, allow-listed
            // HttpClients: SEC requires a contact email in the User-Agent or www.sec.gov 403s, and
            // GitHub rejects requests with no agent at all. Both are registered even when unused --
            // a missing source degrades one section rather than failing the dossier.
            services.AddScoped<ICryptoProfileSource>(_ => new CoinGeckoCryptoProfileSource(
                AccessibleTrader.Sdk.Services.PluginHostServices.CreateHttpClient(
                    "AssetDossier.Crypto",
                    new[] { "api.coingecko.com", "api.github.com" },
                    userAgent: "AccessibleTrader/2.2 (accessible-trade-terminal)")));
            services.AddScoped<ICompanyProfileSource>(_ => new EdgarCompanyProfileSource(
                AccessibleTrader.Sdk.Services.PluginHostServices.CreateHttpClient(
                    "AssetDossier.Company",
                    new[] { "data.sec.gov", "www.sec.gov" },
                    userAgent: "AccessibleTrader/2.2 (codythurst@gmail.com)")));
            // Headlines, stage 3: the dossier's "Recent news" reads Finnhub with the key from API
            // Keys (Alpaca's news was taken out 2026-11-22). No key, no requests: the section says
            // how to add one.
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.IFinnhubNewsClient>(sp =>
                new AccessibleTrader.Core.Services.Headlines.FinnhubNewsHttpClient(
                    AccessibleTrader.Sdk.Services.PluginHostServices.CreateHttpClient(
                        "Headlines.FinnhubNews",
                        new[] { "finnhub.io" },
                        userAgent: "AccessibleTrader/2.2 (accessible-trade-terminal)"),
                    sp.GetRequiredService<AccessibleTrader.Sdk.Services.IApiKeyCheckout>()));
            services.AddScoped<ICompanyNameSource>(sp =>
                (ICompanyNameSource)sp.GetRequiredService<ICompanyProfileSource>());
            // Market events, stage 4b: a company's earnings on its own charts, from Finnhub's
            // calendar and EPS history with the user's own Finnhub key (Finnhub's terms allow no
            // shared key), timed to the minute by EDGAR's results filing.
            services.AddScoped<AccessibleTrader.Core.Services.MarketEvents.IFinnhubEarningsClient>(sp =>
                new AccessibleTrader.Core.Services.MarketEvents.FinnhubEarningsHttpClient(
                    AccessibleTrader.Sdk.Services.PluginHostServices.CreateHttpClient(
                        "MarketEvents.FinnhubEarnings",
                        new[] { "finnhub.io" },
                        userAgent: "AccessibleTrader/2.2 (accessible-trade-terminal)"),
                    sp.GetRequiredService<AccessibleTrader.Sdk.Services.IApiKeyCheckout>()));
            services.AddScoped<AccessibleTrader.Core.Services.MarketEvents.MarketEventEarningsFeed>(sp =>
                new AccessibleTrader.Core.Services.MarketEvents.MarketEventEarningsFeed(
                    sp.GetRequiredService<AccessibleTrader.Core.Services.MarketEvents.IFinnhubEarningsClient>(),
                    (ICompanyFilingSource)sp.GetRequiredService<ICompanyProfileSource>()));
            services.AddScoped<AccessibleTrader.Core.Services.MarketEvents.IMarketEventEarningsFeed>(sp =>
                sp.GetRequiredService<AccessibleTrader.Core.Services.MarketEvents.MarketEventEarningsFeed>());
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.INewsSource>(sp =>
                new AccessibleTrader.Core.Services.Headlines.CombinedNewsSource(
                    new AccessibleTrader.Core.Services.Headlines.FinnhubNewsRestSource(
                        sp.GetRequiredService<AccessibleTrader.Core.Services.Headlines.IFinnhubNewsClient>(),
                        sp.GetRequiredService<ICompanyNameSource>())));
            services.AddScoped<IAssetDossierService, AssetDossierService>();
            services.AddScoped<ILevelProvenanceService, LevelProvenanceService>();
            services.AddScoped<IReplayService, ReplayService>();
            services.AddScoped<IChartFrameRenderer, ChartFrameRenderer>();

            // Alert channels connect to USER-supplied targets (webhook URL, SMTP
            // host/port), so their HttpClient comes from AlertChannelHttpClient —
            // no redirects, and on non-Full hosts a public-internet-only connect
            // guard. The provider allow-list factory cannot serve here: its whole
            // model is a fixed host list, and these targets are chosen by the user.
            services.AddScoped<AccessibleTrader.Sdk.Alerts.IAlertChannel>(sp =>
                new AccessibleTrader.Core.Services.Alerts.EmailAlertChannel(
                    () => LoadEmailAlertConfig(sp.GetRequiredService<ISettingsManager>()),
                    sp.GetRequiredService<AccessibleTrader.Core.Services.DemoPolicy>()));
            services.AddScoped<AccessibleTrader.Sdk.Alerts.IAlertChannel>(sp =>
                new AccessibleTrader.Core.Services.Alerts.TelegramAlertChannel(
                    BuildAlertChannelHttpClient(sp),
                    () => LoadTelegramAlertConfig(sp.GetRequiredService<ISettingsManager>())));
            services.AddScoped<AccessibleTrader.Sdk.Alerts.IAlertChannel>(sp =>
                new AccessibleTrader.Core.Services.Alerts.WebhookAlertChannel(
                    BuildAlertChannelHttpClient(sp),
                    () => LoadWebhookAlertConfig(sp.GetRequiredService<ISettingsManager>()),
                    // Wire diagnostics so missing-target and delivery failures reach the
                    // log and (when a circuit is open) the user's speech — null before.
                    sp.GetService<Microsoft.Extensions.Logging.ILogger<AccessibleTrader.Core.Services.Alerts.WebhookAlertChannel>>(),
                    sp.GetRequiredService<AccessibleTrader.Core.Services.IEventBus>()));
            // Whether this circuit can still reach its user. Scoped, so the delivery service and
            // the toaster below share the circuit's one instance; WebHostBrowserCircuitHandler
            // flips it on connection down/up. See CircuitPresence for the doubling it closes.
            services.AddScoped<AccessibleTrader.WebHost.Services.CircuitPresence>();
            services.AddScoped<AccessibleTrader.Core.Services.Notifications.IUserPresence>(
                sp => sp.GetRequiredService<AccessibleTrader.WebHost.Services.CircuitPresence>());
            services.AddScoped<AccessibleTrader.Core.Services.Alerts.AlertDeliveryService>();
            // Desktop toasts for alerts / fills / new bars, per circuit like the delivery
            // service; the IDesktopNotifier it speaks through is registered in Program.cs.
            services.AddScoped<AccessibleTrader.Core.Services.Notifications.DesktopNotificationService>();
            // The null notifier is the default for every host mode; Program.cs REPLACES it with
            // the notify-send one on HostMode.Full only (a later AddSingleton wins for a single
            // resolve). Registered here rather than only there so HostParityTests sees both
            // heads register the seam.
            services.AddSingleton<AccessibleTrader.Core.Services.Notifications.IDesktopNotifier,
                                  AccessibleTrader.Core.Services.Notifications.NullDesktopNotifier>();
            // Part C — strategy-setup → AlertFiredEvent bridge (default-off; see SetupAlertBridge).
            services.AddScoped<AccessibleTrader.Core.Services.Alerts.SetupAlertBridge>();

            services.AddScoped<IMultiTimeframeDataService, MultiTimeframeDataService>();
            services.AddScoped<IBacktestWarmupAnalyzer, BacktestWarmupAnalyzer>();

            services.AddScoped<ILevelProvider, AccessibleTrader.Core.Services.Strategies.Levels.DrawnHorizontalLevelProvider>();
            services.AddScoped<ILevelProvider, AccessibleTrader.Core.Services.Strategies.Levels.SwingPivotLevelProvider>();
            services.AddScoped<ILevelProvider, AccessibleTrader.Core.Services.Strategies.Levels.IchimokuLevelProvider>();
            services.AddScoped<ILevelProvider, AccessibleTrader.Core.Services.Strategies.Levels.CipherSrLevelProvider>();
            services.AddScoped<ILevelProvider, AccessibleTrader.Core.Services.Strategies.Levels.VolumeProfileLevelProvider>();
            services.AddScoped<ILevelService, LevelService>();
            services.AddScoped<IBacktestProfileCache, BacktestProfileCache>();
            services.AddScoped<StrategyAutoLoader>();

            services.AddScoped<IStrategyPluginRegistry>(sp =>
                new StrategyPluginRegistry(
                    sp.GetRequiredService<ILogger<StrategyPluginRegistry>>(),
                    sp.GetRequiredService<AccessibleTrader.Core.Services.PluginTrustPolicy>(),
                    AccessibleTrader.Core.Services.Strategies.StrategyPluginDirectories.Default()));
            services.AddScoped<IStrategyRegistry, StrategyRegistry>();

            // Use Core's default launcher selector. On Linux this is the
            // LinuxBwrapLauncher (L5), which sandboxes the worker under bubblewrap
            // when bwrap is installed and falls back to an unsandboxed
            // DefaultProcessLauncher only if it isn't.
            services.AddScoped<AccessibleTrader.Core.Services.Scripting.IScriptWorkerLauncher>(_ =>
                RoslynScriptingService.CreateDefaultLauncher());
            services.AddScoped<IRoslynScriptingService>(sp =>
                new RoslynScriptingService(
                    sp.GetRequiredService<AccessibleTrader.Core.Services.Scripting.IScriptWorkerLauncher>(),
                    RoslynScriptingService.DefaultWorkerPathResolver,
                    // Service-layer enforcement of AllowCustomScripts: on Hosted the
                    // compile entry points throw — the Razor @if that hides the modal is
                    // presentation, not a security boundary.
                    sp.GetRequiredService<AccessibleTrader.Core.Services.DemoPolicy>()));

            services.AddScoped<CandlePatternThresholds>();
            services.AddScoped<ISdkCandlePatternAnalyzer, SdkCandlePatternAnalyzer>();
            services.AddScoped<IIndicatorContextAnalyzer, IndicatorContextAnalyzer>();
            // The narration ladder with the browser closed: rebuilds a saved tab's narrated
            // series and runs the same scan the focused chart runs, from the headless scope
            // (LocalBackgroundMonitor). Scoped so it shares the headless session's indicator
            // stack and plugin registry.
            services.AddScoped<AccessibleTrader.Core.Services.Accessibility.HeadlessChartFactory>();

            services.AddScoped<IBarDetailService, BarDetailService>();
            services.AddScoped<IAlertEvaluator, AlertEvaluator>();
            services.AddScoped<IAlertOrchestrator, AlertOrchestrator>();
            services.AddScoped<AccessibleTrader.Core.Services.Workspace.ISessionAutosaveService,
                AccessibleTrader.Core.Services.Workspace.SessionAutosaveService>();
            services.AddScoped<AccessibleTrader.Core.Services.Feeds.IBackgroundTabFeedService,
                AccessibleTrader.Core.Services.Feeds.BackgroundTabFeedService>();
            // Bars closing on those live background tabs. Registered next to the service that
            // makes them live, because it is the only reason this class has anything to say.
            // MUST be force-created (see AppStartupService): a subscriber nobody resolves is a
            // subscriber that never subscribes.
            services.AddScoped<AccessibleTrader.Core.Services.Feeds.BackgroundBarAnnouncer>();
            services.AddScoped<AccessibleTrader.Core.Services.Feeds.UnusualMoveWatcher>();
            services.AddScoped<AccessibleTrader.Core.Services.Workspace.IBackgroundMonitoringService,
                               AccessibleTrader.Core.Services.Workspace.BackgroundMonitoringService>();

            services.AddScoped<ILLMProvider, ClaudeProvider>();
            services.AddScoped<ILLMProvider, OpenAIProvider>();
            services.AddScoped<ILLMProvider, OllamaProvider>();
            services.AddScoped<IAIAnalystService, AIAnalystService>();

            return services;
        }

        // ── Input Routing ─────────────────────────────────────────────────────

        private static IServiceCollection AddInputRouting(this IServiceCollection services)
        {
            services.AddScoped<IKeyNormalizationService, KeyNormalizationService>();
            services.AddScoped<IShortcutManager, ShortcutManager>();
            services.AddScoped<IndicatorCrossingEngine>();
            services.AddScoped<AccessibleTrader.Core.Services.Analysis.ChartPatternNavigator>();
            // The one ordered modal stack. Same lifetime as the dispatcher that aims Escape by
            // it and the layout that pushes it to the browser's Tab trap — see ModalStack.
            services.AddScoped<AccessibleTrader.Core.Services.Input.ModalStack>();
            services.AddScoped<ICommandDispatcher, CommandDispatcher>();
            services.AddScoped<IInputRouter, InputRouter>();
            // Chart undo/redo. Same lifetime as the two managers that write to it, so
            // the stack a drag pushes onto is the stack Ctrl+Z reads.
            services.AddScoped<AccessibleTrader.Core.Services.Accessibility.IChartUndoStack,
                             AccessibleTrader.Core.Services.Accessibility.ChartUndoStack>();
            services.AddScoped<IDrawingInteractionManager, DrawingInteractionManager>();
            services.AddScoped<IChartCommandManager, ChartCommandManager>();

            return services;
        }

        // ── Audio Services ────────────────────────────────────────────────────

        private static IServiceCollection AddAudioServices(this IServiceCollection services)
        {
            services.AddScoped<ISoundPatchRegistry, SoundPatchRegistry>();
            services.AddScoped<IAudioSequencer, AudioSequencer>();
            services.AddScoped<ISonificationStrategy, DefaultSonificationStrategy>();
            services.AddScoped<IPlaybackOrchestrator, PlaybackOrchestrator>();
            services.AddScoped<INavigationSonifier, NavigationSonifier>();
            services.AddScoped<ILevelCrossingMonitor, LevelCrossingMonitor>();
            services.AddScoped<ISonificationManager, SonificationManager>();

            return services;
        }

        // ── Accessibility Services ────────────────────────────────────────────

        private static IServiceCollection AddAccessibilityServices(this IServiceCollection services)
        {
            services.AddScoped<PointNavigationStrategy>();
            services.AddScoped<BinnedNavigationStrategy>();
            services.AddScoped<ISeriesNavigationRegistry, SeriesNavigationRegistry>();
            services.AddScoped<IViewportManager, ViewportManager>();
            services.AddScoped<INavigationEngine, NavigationEngine>();

            services.AddScoped<ISpeechFormatter, SpeechFormatter>();
            services.AddScoped<IAccessibilityFeedbackCoordinator, AccessibilityFeedbackCoordinator>();
            // One per circuit: its countdowns belong to this browser session, and its timer
            // stops when the circuit is disposed. AppStartupService resolves it on start.
            services.AddScoped<AccessibleTrader.Core.Services.MarketEvents.MarketEventLiveNotices>();
            // Headlines, stage 1: SEC filings for touched stocks, one poller per circuit like the
            // market-event notices. The filing source is the dossier's EDGAR source.
            services.AddScoped<AccessibleTrader.Core.Services.MarketEvents.IHeldPositionReader>(sp =>
                sp.GetRequiredService<AccessibleTrader.Core.Services.MarketEvents.MarketEventLiveNotices>());
            services.AddScoped<ICompanyFilingSource>(sp =>
                (ICompanyFilingSource)sp.GetRequiredService<ICompanyProfileSource>());
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.EdgarHeadlineLiveNotices>();
            // One gate for the news, so the same story from two publishers is said once.
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.NewsHeadlineGate>();
            // Headlines, stage 3: Finnhub's news, polled (its news socket is paid-only).
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.FinnhubNewsLiveNotices>();
            // Headlines on the bars they arrived in (period jumps, the arrow clause, Alt+Shift+D) and
            // the Go bar's NEWS list: one history the three wires and the chart's backfill fill.
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.HeadlineHistory>();
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.HeadlineHistoryStore>();
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.HeadlineBackfill>();
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.IHeadlineBarMap,
                AccessibleTrader.Core.Services.Headlines.HeadlineBarMap>();
            services.AddScoped<AccessibleTrader.Core.Services.Headlines.HeadlineNavigator>();
            // Alt+P. Scoped here because IWatchlistLibrary is scoped per signed-in user.
            services.AddScoped<AccessibleTrader.Core.Services.MarketPulse.MarketPulseService>();
            services.AddScoped<AccessibleTrader.Core.Services.MarketPulse.IMarketPulseReader>(sp =>
                sp.GetRequiredService<AccessibleTrader.Core.Services.MarketPulse.MarketPulseService>());
            services.AddScoped<AccessibleTrader.Core.Services.MarketPulse.MorningBriefService>();
            // Go bar FUND: reads the chart's venue each time, keeps nothing.
            services.AddScoped<AccessibleTrader.Core.Services.Feeds.FundingNowService>();
            // The dead-man's switch: per circuit, like the order streams it sits beside. The
            // circuit's scope disposing (tab closed, server stopped normally) clears it.
            services.AddScoped<AccessibleTrader.Core.Services.Trading.DeadMansSwitchService>();
            // Alt+G. Scoped with the rest of one circuit's accessibility pipeline; the modal
            // stack and the shortcut profile it reads are scoped per signed-in user too.
            services.AddScoped<AccessibleTrader.Core.Services.GoBar.GoBarService>();
            // Alt+U's change log. Scoped per circuit because the path service and settings are
            // per signed-in user; the store's per-FULL-PATH lock is what makes the circuit, the
            // headless session and the hosted monitor agree about one user's file.
            services.AddScoped<AccessibleTrader.Core.Services.ChangeLog.ChangeLogStore>();
            services.AddScoped<AccessibleTrader.Core.Services.ChangeLog.ChangeLogRecorder>();
            services.AddScoped<AccessibleTrader.Core.Services.ChangeLog.IHeldPositionsReader, AccessibleTrader.Core.Services.ChangeLog.HeldPositionsReader>();
            services.AddScoped<AccessibleTrader.Core.Services.ChangeLog.ChangeLogCatchUpService>();
            // The live-notice timer's clock. Tests inject a hand-written fake instead.
            services.AddSingleton<TimeProvider>(_ => TimeProvider.System);
            services.AddScoped<IEarconService, EarconService>();
            services.AddScoped<ISpeechFeedbackRouter, SpeechFeedbackRouter>();
            services.AddScoped<IAudioFeedbackRouter, AudioFeedbackRouter>();
            services.AddScoped<INavigationFeedbackManager, NavigationFeedbackManager>();
            services.AddScoped<IAutoNarrationService, AutoNarrationService>();
            services.AddScoped<INotificationHub, NotificationHub>();
            services.AddScoped<IGlobalErrorCoordinator, GlobalErrorCoordinator>();
            services.AddScoped<IHistoryBufferCoordinator, HistoryBufferCoordinator>();
            services.AddScoped<ITradingReconciliationCoordinator, TradingReconciliationCoordinator>();

            // Tactile output. Windows uses Dot Inc's SDK. Everything else gets
            // NullDotPadNative here; Program.cs swaps in our own serial driver on
            // Linux in Full mode only (the device must be plugged into the
            // machine the server runs on, which is the user's only in Full mode).
            if (OperatingSystem.IsWindows())
            {
                services.AddScoped<AccessibleTrader.Core.Services.Accessibility.Dotpad.IDotPadNative,
                                       AccessibleTrader.Core.Services.Accessibility.Dotpad.WindowsDotPadNative>();
            }
            else
            {
                services.AddScoped<AccessibleTrader.Core.Services.Accessibility.Dotpad.IDotPadNative,
                                       AccessibleTrader.Core.Services.Accessibility.Dotpad.NullDotPadNative>();
            }
            services.AddScoped<ITactileDriver, AccessibleTrader.Core.Services.Accessibility.Dotpad.DotpadTactileDriver>();
            services.AddScoped<ITactileCanvasCoordinator, TactileCanvasCoordinator>();

            // The journal is per-circuit (it is the visitor's own spoken transcript), but
            // /diag/journal is a plain HTTP request and so resolves a DIFFERENT scope —
            // which is why that endpoint could only ever return an empty array. Mirror
            // each circuit's entries into a process-wide, per-owner ring so the endpoint
            // has something to read, keyed so it can only ever hand back the caller's own.
            // See JournalMirror.
            services.AddSingleton<JournalMirror>();
            services.AddScoped<IJournalService>(sp =>
            {
                var journal = new JournalService(
                    sp.GetRequiredService<IEventBus>(),
                    sp.GetRequiredService<IWorkspaceStore>());
                var mirror = sp.GetRequiredService<JournalMirror>();
                // Owner resolved per ENTRY, not captured at construction: on the hosted
                // head the circuit handler sets ICurrentUser after the DI graph is built,
                // so a key captured here would be "anon" for the whole circuit.
                journal.EntryAdded += entry => mirror.Record(
                    sp.GetService<Account.ICurrentUser>()?.DataKey ?? JournalMirror.LocalOwner,
                    entry);
                return journal;
            });

            return services;
        }

        // ── Alert delivery helpers (config loaders shared with the MAUI head) ──

        private static System.Net.Http.HttpClient BuildAlertChannelHttpClient(IServiceProvider sp)
            => AccessibleTrader.Core.Services.Alerts.AlertChannelHttpClient.Create(
                sp.GetRequiredService<AccessibleTrader.Core.Services.DemoPolicy>().BlockPrivateNetworkTargets);

        private static AccessibleTrader.Core.Services.Alerts.EmailAlertChannelConfig? LoadEmailAlertConfig(ISettingsManager settings)
        {
            var host = settings.GetSetting(SettingsKeys.EmailHost)?.ToString();
            var port = settings.GetSetting(SettingsKeys.EmailPort)?.ToObject<int>() ?? 587;
            var useTls = settings.GetSetting(SettingsKeys.EmailUseTls)?.ToObject<bool>() ?? true;
            var username = settings.GetSetting(SettingsKeys.EmailUsername)?.ToString();
            var password = settings.GetSetting(SettingsKeys.EmailPassword)?.ToString();
            var from = settings.GetSetting(SettingsKeys.EmailFromAddress)?.ToString();
            var to = settings.GetSetting(SettingsKeys.EmailToAddress)?.ToString();
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to))
                return null;
            return new AccessibleTrader.Core.Services.Alerts.EmailAlertChannelConfig
            {
                Host = host, Port = port, UseTls = useTls,
                Username = username, Password = password,
                FromAddress = from, ToAddress = to,
            };
        }

        private static AccessibleTrader.Core.Services.Alerts.TelegramAlertChannelConfig? LoadTelegramAlertConfig(ISettingsManager settings)
        {
            var token = settings.GetSetting(SettingsKeys.TelegramBotToken)?.ToString();
            var chat = settings.GetSetting(SettingsKeys.TelegramChatId)?.ToString();
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(chat))
                return null;
            return new AccessibleTrader.Core.Services.Alerts.TelegramAlertChannelConfig
            {
                BotToken = token,
                ChatId = chat,
            };
        }

        private static AccessibleTrader.Core.Services.Alerts.WebhookAlertChannelConfig? LoadWebhookAlertConfig(ISettingsManager settings)
            => AccessibleTrader.Core.Services.Alerts.WebhookAlertConfigLoader.Load(settings);
    }
}
