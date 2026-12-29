using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Interfaces;

namespace AccessibleTrader.Core.Services
{
    public interface IAppStartupService
    {
        /// <summary>
        /// Resolves and initializes all self-wiring singleton services that subscribe
        /// to events or store state in their constructors. Must be called once at
        /// application startup before any user interaction.
        /// </summary>
        Task InitializeAsync();

        /// <summary>
        /// The exception that ended startup early, or null if it completed.
        ///
        /// <para>
        /// <b>A value anyone can ASK for, which is the whole point.</b> This method is launched
        /// through <see cref="SafeFireAndForget"/>, whose contract is "catch it and log it" — and
        /// on the desktop head in Release there were no logging providers at all until
        /// 2026-09-21, so a throw here produced an application that was HALF-BUILT and silent
        /// about it. The steps run in dependency order, so what survives depends on where it
        /// stopped: fail before step 4 and no accessibility coordinator is ever resolved, which
        /// means the terminal never speaks a word, while the provider dropdown still shows
        /// whatever was registered in step 1. That is a bug report about two unrelated features,
        /// and it is one fault.
        /// </para>
        /// </summary>
        Exception? StartupFault { get; }

        /// <summary>
        /// What startup has to say to the user, handed over once: the first-visit sentence and
        /// a guest's notice as ONE utterance, and whether to put focus on the chart first. The
        /// layout takes it after its first render, when the chart exists to be focused; said
        /// from here it came before the chart did and fell between "Ready." and the guest
        /// notice, three assertive lines inside 23 ms (accessibility lead 2026-12-26).
        /// </summary>
        StartupGreeting? TakeGreeting() => null;

        /// <summary>
        /// A shared chart's link the page was opened at (<c>/s/&lt;link&gt;</c>), set by the layout
        /// before startup runs. Startup opens it in place of the first-visit chart and says it first
        /// in the greeting (shared charts piece 6).
        /// </summary>
        string? ShareToOpen { get => null; set { } }

        /// <summary>Why the shared chart did not open, shown on the page as well as said; null when
        /// it opened or none was asked for.</summary>
        string? ShareRefusal => null;
    }

    /// <param name="Text">One utterance, or empty when there is nothing to say (a resumed session
    /// says its own "Resumed ..." and "Ready." lines).</param>
    /// <param name="FocusChart">True when a first visit opened the chart or a session was resumed:
    /// focus goes to it, so the arrows and the keys the greeting names work straight away, unless
    /// the user has focused something.</param>
    public sealed record StartupGreeting(string Text, bool FocusChart);

    /// <summary>
    /// Centralizes application startup sequencing. All singletons that self-wire via
    /// constructor subscriptions are resolved here in dependency order so their
    /// subscriptions are active before the first UI event is dispatched.
    /// </summary>
    public class AppStartupService : IAppStartupService
    {
        private readonly IServiceProvider _services;
        private readonly ILogger<AppStartupService> _logger;

        // Run the init body exactly once per instance, even under concurrent callers.
        // On the WebHost this service is Scoped, so "once per instance" == "once per
        // browser circuit". On the MAUI head it is a Singleton, so this makes the call
        // idempotent: MainPage.xaml.cs fires it at startup AND the shared MainLayout
        // awaits it on first render — both share this one Task and the body runs once.
        private readonly object _initLock = new();
        private Task? _initTask;

        public AppStartupService(IServiceProvider services, ILogger<AppStartupService> logger)
        {
            _services = services;
            _logger = logger;
        }

        public Exception? StartupFault { get; private set; }

        public string? ShareToOpen { get; set; }

        public string? ShareRefusal { get; private set; }

        public Task InitializeAsync()
        {
            lock (_initLock) { return _initTask ??= RunGuardedAsync(); }
        }

        /// <summary>
        /// Runs the startup body and, if it throws, makes the failure REACHABLE before rethrowing.
        ///
        /// <para>
        /// Rethrows rather than swallowing, so <see cref="SafeFireAndForget"/> still logs it and
        /// any caller awaiting the task still sees it — this adds channels, it does not replace
        /// the one that exists. The channels are chosen for a user who cannot see the screen and
        /// whose terminal may have just lost its ability to speak: the journal, which is ordinary
        /// DOM a screen reader can read at leisure, and the Error feedback channel, which is
        /// <c>SpeechChannel.Critical</c> and therefore cannot be muted — on the chance that
        /// speech came up before the failure point and can still carry a sentence.
        /// </para>
        /// </summary>
        private async Task RunGuardedAsync()
        {
            try
            {
                await InitializeCoreAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                StartupFault = ex;

                string message =
                    "The terminal did not finish starting up, so some of it is not working: "
                  + ex.GetType().Name + " — " + ex.Message
                  + ". Features initialised after the failure are absent rather than broken, which "
                  + "is why the symptoms may look unrelated. The full stack trace is in the log at "
                  + RollingFileLoggerProvider.DefaultLogPath() + ".";

                _logger.LogError(ex, "Application startup failed partway through. {Message}", message);

                try
                {
                    _services.GetService<IJournalService>()?.Add(new JournalEntry(
                        DateTime.UtcNow, JournalEntryKind.Error, "Startup", null, message));
                }
                catch { /* the report must not itself throw */ }

                try
                {
                    _services.GetService<IEventBus>()?.Publish(
                        new FeedbackRequestEvent(FeedbackType.Error, message));
                }
                catch { /* ditto */ }

                throw;
            }
        }

        /// <summary>
        /// Subscribes the order-update stream of every provider that has an ACTIVE stored
        /// trading key, so a fill, stop or take-profit on a resting order announces even
        /// though this session did not place it.
        ///
        /// <para>
        /// Withdrawal profiles are excluded for the same reason
        /// <c>ConfigureStoredKeyProvidersAsync</c> excludes them: that credential exists to
        /// move funds off the venue and must never become a session credential. Paper mode is
        /// deliberately NOT a gate — real money already resting on an exchange keeps
        /// announcing while the user practises, which is the rule
        /// <c>SubscribeOrderUpdatesAsync</c> itself documents.
        /// </para>
        /// </summary>
        private async Task ArmLiveOrderStreamsAsync()
        {
            var orders = _services.GetService<IOrderExecutionService>();
            var keys = _services.GetService<IApiKeyService>();
            if (orders == null || keys == null) return;

            List<ApiKeyConfig> stored;
            try { stored = await keys.GetAllKeysAsync().ConfigureAwait(false); }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not read stored keys to arm live order streams.");
                return;
            }

            foreach (var name in stored
                .Where(k => k.IsActive && !k.AllowsWithdrawal && !string.IsNullOrEmpty(k.ApiKey))
                .Select(k => k.Provider)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try { await orders.SubscribeOrderUpdatesAsync(name).ConfigureAwait(false); }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex,
                        "Could not hook the live order stream for {Provider}; fills there will not announce "
                      + "until it reconnects.", name);
                }
            }
        }

        private async Task InitializeCoreAsync()
        {
            // Resolve in dependency order: data pipeline first, then input routing,
            // then accessibility coordinators that depend on both.

            // 1. Plugins & Data Services
            var dataService = _services.GetRequiredService<IDataService>();
            var pluginLoader = _services.GetRequiredService<IPluginLoaderService>();
            await dataService.InitializeAsync(pluginLoader).ConfigureAwait(false);

            // Built-in (non-plugin) providers — e.g. the My Data CSV provider.
            // Registered after plugin init so name collisions resolve in favor of
            // what the user actually installed. Optional: heads that don't
            // register any IBuiltInDataProvider simply skip this.
            foreach (var builtIn in _services.GetServices<Core.Services.MyData.IBuiltInDataProvider>())
                dataService.RegisterProvider(builtIn);

            // Configure providers that already have an active stored key, so a
            // key-required provider is usable the moment it is selected. (Provider
            // configuration is otherwise lazy and gated behind the IsConfigured
            // sentinel in RefreshSymbolsAsync, which would never clear on its own.)
            await dataService.ConfigureStoredKeyProvidersAsync().ConfigureAwait(false);

            // 1a. Arm the live order streams for every venue the user has a working key on.
            //
            // ── The defect this closes ────────────────────────────────────────────────
            // GeneralOrderService.SubscribeOrderUpdatesAsync had exactly one production
            // caller: its own ConnectionStatusEvent(Connected) subscription. And the ONLY
            // publisher of that event is DataOrchestrator's circuit-breaker onReset — i.e.
            // a provider that failed ten times in a row and then recovered. So on an
            // ordinary session no live broker stream was ever subscribed, and the only
            // fills that announced were the ones this terminal placed itself and then
            // polled. A stop-loss triggering on an order resting since yesterday said
            // NOTHING, on every head, in every mode.
            //
            // It is armed here because this is where the provider list and the stored keys
            // are both known, and because this method's lifetime is right on both heads —
            // singleton on MAUI, per browser circuit on the WebHost. Each venue is wrapped
            // on its own: one provider that throws while hooking its stream must not stop
            // the others, and must not stop startup.
            await ArmLiveOrderStreamsAsync().ConfigureAwait(false);

            // 1a'. The dead-man's switch renews from here on (it does nothing while its setting
            //      is off). Resolved here or never run, like the live notices below.
            _services.GetService<Trading.DeadMansSwitchService>()?.Start();

            // The providers are known from here on; anything that asked a provider-shaped
            // question earlier (the toolbar's Deposit / Withdraw / Order book gates) asks again.
            _services.GetService<IEventBus>()?.Publish(new Models.ProvidersReadyEvent());

            // 1b. Indicator Plugins — scan Plugins/Indicators/ for drop-in indicator DLLs.
            var indicatorService = _services.GetRequiredService<IIndicatorService>();
            indicatorService.LoadIndicatorPlugins(pluginLoader);

            // 1c. User audio material — resolve the wavetable library so persisted
            //     wavetable/sample imports register with the audio engine before the
            //     first patch that references them can play.
            _services.GetService<Audio.IWavetableLibrary>();

            // 1d. Global preferences — seed the store's speech/audio/viewport
            //     preferences from settings.json and arm the write-back subscription
            //     (they were session-only before debt item 3b: every launch reset them).
            _services.GetService<IPreferencePersistenceService>()?.Initialize();

            // 2. Data Orchestration
            _services.GetRequiredService<IDataOrchestrationService>();

            // 3. Input & Navigation
            _services.GetRequiredService<IInputRouter>();
            _services.GetRequiredService<IChartCommandManager>();

            // 4. Accessibility Feedback System
            _services.GetRequiredService<IHistoryBufferCoordinator>();
            _services.GetRequiredService<IAccessibilityFeedbackCoordinator>();

            // 4c. Live market-event countdowns, read-outs and figures. It subscribes to the
            //     focused chart's live events and starts its own one-second timer in the
            //     constructor, so a service nobody resolves is a feature that never runs — the
            //     QuickTradeExecutor lesson. GetService, not GetRequiredService: an older host
            //     composition without it should lose the notices, not fail to start.
            _services.GetService<MarketEvents.MarketEventLiveNotices>();
            //     Headlines (SEC filings) poll on the same terms: resolved here or never run.
            _services.GetService<Headlines.EdgarHeadlineLiveNotices>();
            //     And Finnhub's news (stage 3, the only news wire), which sends no request until
            //     it is wanted.
            _services.GetService<Headlines.FinnhubNewsLiveNotices>();

            // 4d. Alt+U's change log. The recorder subscribes in its constructor; on the desktop
            //     it is a singleton nothing else resolves, so without this line the desktop log
            //     stays empty forever. (The WebHost also force-creates it per circuit, earlier.)
            _services.GetService<ChangeLog.ChangeLogRecorder>();

            // 4a. Bars closing on a LIVE BACKGROUND TAB — a chart the user has open but is not
            //     looking at. Resolved here for the same reason 4b below is Start()ed here: the
            //     class subscribes in its constructor, so a subscriber nobody resolves is a
            //     subscriber that never subscribes. Until 2026-09-08 nothing announced these at
            //     all — the only NewBarEvent publisher is the store's live path, and that binds
            //     the FOCUSED feed, so a user with four charts open heard bar closes on one.
            //     GetService, not GetRequiredService: an older host composition that never
            //     registered it should lose this announcement, not fail to start.
            _services.GetService<Feeds.BackgroundBarAnnouncer>();

            // 4a'. Alt+U's "Unusual moves": the focused chart and live background tabs, checked at
            //      every bar close. Subscribes in its constructor, so it is resolved here too.
            _services.GetService<Feeds.UnusualMoveWatcher>();

            // 4b. In-session alerts. Start() is what creates the StateStream subscription
            //     that evaluates alerts as the chart ticks — without it the alert pipeline
            //     is fully built, fully tested, and never armed: a price alert set while
            //     watching a chart could never fire, and only the opt-in background
            //     monitors (which run only while NO browser/session is attached) delivered
            //     anything at all. Resolved here because AppStartupService's lifetime
            //     matches IAlertOrchestrator's on both heads — singleton on MAUI,
            //     per-circuit on the WebHost.
            //
            //     Placed after step 4 so IAccessibilityFeedbackCoordinator is already
            //     subscribed to AlertFiredEvent (an alert that fires into no subscriber is
            //     the same silence one layer down), and before the session resume in step
            //     10 so a restored chart's first Ready tick is the orchestrator's warm-up
            //     tick rather than a missed one.
            _services.GetService<IAlertOrchestrator>()?.Start();

            // Bar replay listens for its transport keys on the EventBus, so it must be
            // constructed at startup — nothing else resolves it until the user presses a key,
            // and by then the subscription would not exist to handle that very key.
            _services.GetService<Analysis.IReplayService>();

            // 5. Workspace Initializer — resolve so it's available for chart load and
            //    workspace restore, but do NOT seed default series on boot.
            //    The app launches with a blank workspace; series are created when the
            //    user loads a chart or restores a saved workspace.
            _services.GetRequiredService<IWorkspaceInitializer>();

            // 6. Strategy Auto-Loader — activate any library specs marked IsAutoActivate.
            //    Must run after data services are ready (steps 1-2) so strategies can
            //    resolve their indicator references. Idempotent — safe if MainLayout also
            //    calls LoadAllAsync(). Awaited so Roslyn recompiles happen off the
            //    blocking path instead of via task.Wait().
            var autoLoader = _services.GetService<Strategies.StrategyAutoLoader>();
            if (autoLoader != null)
                await autoLoader.LoadAllAsync().ConfigureAwait(false);

            // 7. Announce any platform features that are stubbed on the current target.
            // This converts silent no-ops into audible warnings so users and testers can
            // identify missing capabilities without needing to read source code.
            WarnAboutUnimplementedPlatformFeatures();

            // 8. Surface persistence-file quarantines. Stores (config, settings,
            //    strategy library, indicator prefs) load before any speech pipeline
            //    exists, so corrupt-file events are collected in CorruptFileQuarantine
            //    and announced here — a silent settings "reset" with no explanation is
            //    exactly the kind of invisible failure this app must never have.
            AnnounceQuarantinedFiles();

            // 8b. Plugin trust: refused plugins, and the allow-everything switch with what it let
            //     through. Steps 1 and 1b scanned the plugin folders, so the policy knows by now.
            AnnouncePluginTrust();

            // 9. Trading reconciliation — resolve so live-provider connections get
            //    a first-connect exposure announcement, and speak any persisted
            //    paper positions/orders now. A user who restarted with open
            //    exposure must hear about it without opening the dashboard.
            var reconciliation = _services.GetService<ITradingReconciliationCoordinator>();
            if (reconciliation != null)
                await reconciliation.AnnounceAtStartupAsync().ConfigureAwait(false);

            // 9b. "You were away 47 minutes, 3 things changed, Alt+U to hear them." Here and not
            //     at circuit open or window creation, because only from step 4 on is anything
            //     listening for speech — a prompt published earlier is spoken to no one. It only
            //     offers; nothing is read or marked heard until Alt+U.
            var catchUp = _services.GetService<ChangeLog.ChangeLogCatchUpService>();
            if (catchUp != null)
            {
                try { await catchUp.OfferOnReturnAsync(DateTime.UtcNow).ConfigureAwait(false); }
                catch (Exception ex)
                {
                    _logger?.LogDebug(ex, "Change-log return prompt skipped.");
                }
            }

            // 9b2. The updater, in the desktop app only (it registers DesktopUpdateRunner; the
            //      WebHost runs UpdateBackgroundService once per process instead of per tab).
            //      After step 4, so the update window and its speech have somewhere to go.
            _services.GetService<Updates.DesktopUpdateRunner>()?.Start();

            // 9c. Imported Pine scripts, registered before the session resumes so a restored
            //     series finds its script. One that no longer loads is said once here and kept.
            try
            {
                _services.GetService<AccessibleTrader.Core.PineScript.Host.PineScriptLibrary>()?.LoadAtStartup();
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Imported Pine scripts did not load.");
            }

            // 9d. Saved C# indicators, compiled and registered before the session resumes so a
            //     restored series finds its indicator. One that fails is kept and said once.
            try
            {
                var demo = _services.GetService<DemoPolicy>();
                if ((demo == null || demo.AllowCustomScripts) && !OperatingSystem.IsIOS())
                {
                    var csharpLibrary = _services.GetService<CSharpIndicatorLibrary>();
                    if (csharpLibrary != null)
                        await csharpLibrary.LoadAtStartupAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Saved C# indicators did not load.");
            }

            // 10. Session resume — restore the autosaved last session (opt-out via
            //     workspace.resumeLastSession) BEFORE the monitors reconcile so the
            //     restored tabs are covered. Resolving the service also arms the
            //     periodic autosave sampling.
            bool resumed = _services.GetService<Workspace.ISessionAutosaveService>()?.TryResumeAtStartup() ?? false;

            // Resume/RestoreWorkspace restores tab CONFIG only (identity, series, layout), not
            // data — so a resumed tab shows the hollow "△" title with no live price until a
            // manual Load Chart. Load the active tab now so its price/title populate on resume;
            // the other tabs load on first switch (the tab-switch catch-up path handles them).
            if (resumed)
            {
                try
                {
                    var orchestrator = _services.GetService<IMarketOrchestrator>();
                    if (orchestrator != null)
                        await orchestrator.LoadRestoredActiveTabAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Loading the resumed active tab failed; the chart can still be loaded manually.");
                }
            }

            // 10. (cont.) The restored tabs carry their shares again; a share whose tab did not
            //     come back stops (docs/SHARED_CHARTS_DESIGN.md, "A share belongs to its tab").
            try { _services.GetService<Sharing.ILinkedChartsPanel>()?.TabsRestored(); }
            catch (Exception ex) { _logger?.LogWarning(ex, "Checking the restored shared tabs failed."); }

            // 10a. A shared chart's link: open it in a read-only tab of its own. When it does not
            //      open, a first visit still gets the default chart, so focus has somewhere to go.
            string? shareSaid = null;
            bool shareOpened = false;
            if (ShareToOpen is { } shareId)
            {
                if (_services.GetService<Sharing.ILinkedChartsPanel>() is { } panel)
                {
                    try
                    {
                        var opened = await panel.OpenShareAsync(shareId).ConfigureAwait(false);
                        shareSaid = opened.Said;
                        shareOpened = opened.Opened;
                    }
                    catch (Exception ex)
                    {
                        _logger?.LogWarning(ex, "Opening a shared chart failed.");
                        shareSaid = "The shared chart could not be opened. No tab was opened.";
                    }
                }
                else shareSaid = "Shared charts open on the website only.";
                if (!shareOpened) ShareRefusal = shareSaid;
            }

            // 10b. A first visit: nothing was resumed and nothing is open, so open the default
            //      chart (FirstVisitDefaults) rather than leave the Welcome screen. A user who
            //      has turned session resume off asked for a fresh start and gets the Welcome
            //      screen. If Bitstamp or the symbol is not on offer, nothing is loaded.
            var firstVisit = FirstVisitOutcome.None;
            if (!resumed && !shareOpened)
            {
                try
                {
                    bool resumeOn = _services.GetService<Workspace.ISessionAutosaveService>()?.IsEnabled ?? true;
                    var orchestrator = _services.GetService<IMarketOrchestrator>();
                    if (resumeOn && orchestrator != null)
                        firstVisit = await orchestrator.OpenFirstVisitChartAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger?.LogWarning(ex, "Opening the first-visit chart failed; the chart can still be loaded manually.");
                }
            }

            // 11. Background workspace monitoring — resolve so its tab/settings
            //     subscriptions are live, then reconcile once for tabs restored
            //     from a saved workspace profile or the resumed session.
            _services.GetService<Workspace.IBackgroundMonitoringService>()?.Reconcile();

            // 12. Live background tab feeds (keyed feeds Phase C) — same pattern:
            //     resolving wires the tab/settings subscriptions; one reconcile
            //     covers tabs restored from a saved workspace profile.
            _services.GetService<Feeds.IBackgroundTabFeedService>()?.Reconcile();

            // 13. The greeting: the first-visit sentence, then a guest's notice (once per browser
            //     session: not on a reload, never for a signed-in user), composed into one
            //     utterance for the layout to say after its first render.
            ComposeGreeting(firstVisit, resumed, shareSaid, shareOpened);
        }

        private StartupGreeting? _greeting;

        public StartupGreeting? TakeGreeting() => Interlocked.Exchange(ref _greeting, null);

        private void ComposeGreeting(FirstVisitOutcome firstVisit, bool resumed, string? shareSaid = null, bool shareOpened = false)
        {
            // The shared chart first: it is what the link was opened for (accessibility lead).
            var parts = new List<string>(3);
            if (shareSaid != null) parts.Add(shareSaid);
            if (FirstVisitDefaults.SentenceFor(firstVisit) is { } sentence) parts.Add(sentence);
            if (_services.GetService<VisitorSession>() is { AnnounceGuestSession: true } guest)
                parts.Add(guest.StartupNotice);
            bool focusChart = shareSaid != null || firstVisit == FirstVisitOutcome.Opened || resumed;
            if (parts.Count > 0 || focusChart)
                _greeting = new StartupGreeting(string.Join(" ", parts), focusChart);
        }

        private void AnnounceQuarantinedFiles()
        {
            var reports = CorruptFileQuarantine.SessionReports;
            if (reports.Count == 0) return;

            foreach (var report in reports)
                _logger.LogWarning("Persistence quarantine: {Report}", report);

            var eventBus = _services.GetService<IEventBus>();
            eventBus?.Publish(new FeedbackRequestEvent(
                FeedbackType.Error,
                reports.Count == 1
                    ? $"Warning: {reports[0]} Defaults are in use."
                    : $"Warning: {reports.Count} settings files were unreadable and have been reset. " +
                      "Backups were saved next to the originals with a corrupt extension. Defaults are in use.",
                IsUserInitiated: false));
        }

        private void AnnouncePluginTrust()
        {
            var policy = _services.GetService<PluginTrustPolicy>();
            if (policy == null) return;
            var demo = _services.GetService<DemoPolicy>();
            var message = PluginTrustAnnouncement.Compose(policy, userCanTrust: demo == null || demo.Mode == HostMode.Full);
            if (message == null) return;

            _logger.LogWarning("Plugin trust: {Message}", message);
            // The Interface channel, not the Error type's default Critical: Critical holds priority
            // for up to four seconds, and this is said at every start, so the user's first keys
            // after launch were queued behind it (the browser test Moving_focus_to_the_chart_interrupts
            // caught it: its host refuses all 35 Debug-built plugins). Interface is never muted,
            // still plays the error earcon, and still waits for the quarantine warning above,
            // which is Critical. The Error arm always asks to interrupt (it ignores Interrupt: false,
            // kept here only as the intent); at priority 0 that can cut off only Chart or Interface
            // speech, and later Critical or Event startup speech can cut it off in turn.
            _services.GetService<IEventBus>()?.Publish(new FeedbackRequestEvent(
                FeedbackType.Error, message, Interrupt: false, IsUserInitiated: false,
                Channel: SpeechChannel.Interface));
        }

        private void WarnAboutUnimplementedPlatformFeatures()
        {
            // Mac Catalyst keyboard, Android audio, and iOS audio are now implemented (Phase 7).
            // No platform-specific startup warnings required.
        }
    }
}
