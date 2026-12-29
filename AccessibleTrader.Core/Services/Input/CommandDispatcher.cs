using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Charts;

namespace AccessibleTrader.Core.Services.Input
{
    public interface ICommandDispatcher
    {
        /// <summary>
        /// Dispatches a resolved <see cref="SystemCommand"/> through the appropriate handler.
        /// Priority order:
        ///   1. Global UI and state commands (settings, speech toggle, etc.) — always handled.
        ///   2. Chart-focus gate — navigation/drawing commands are suppressed when the chart div
        ///      is not active (e.g., a modal has focus). A 50 ms debounce prevents the race where
        ///      a keydown event arrives just before the Blazor onblur fires.
        ///   3. Data validation gate — navigation and playback commands are blocked when no chart is loaded.
        ///   4. Navigation and viewport commands — routed to <see cref="INavigationEngine"/>.
        ///   5. Playback engine commands — start/stop/pause/speed.
        ///   6. Volume and drawing tool commands — published via <see cref="IEventBus"/>.
        /// </summary>
        void Dispatch(SystemCommand command);

        /// <summary>
        /// Runs a command the user chose by name in the Go bar. It follows the same path as
        /// <see cref="Dispatch"/>, including the modal trap, but skips ONLY the chart-focus
        /// gate: naming the command is the intent that gate exists to infer, and the browser's
        /// focus event arrives asynchronously after the Go bar closes.
        /// </summary>
        void DispatchFromGoBar(SystemCommand command);

        /// <summary>Chooses Renko with an explicit box (the Go bar's RENKO 500 / RENKO ATR 20).
        /// The refusal is decided here, before any store action is dispatched.</summary>
        void ShowRenko(RenkoSettings settings);

        /// <summary>Shows a chart built off the clock with <paramref name="typed"/>'s own fields for
        /// that type (the tab's other settings are kept). Validated first; refusals are spoken.</summary>
        void ShowBuiltChart(PriceChartStyle style, RenkoSettings typed);

        /// <summary>Shows the Baseline chart with its base at <paramref name="basePrice"/>, or at
        /// the first close in view when it is 0 (the Go bar's BASELINE 95000 / BASELINE).</summary>
        void ShowBaseline(double basePrice);

        void SetChartActive(bool active);
    }

    public class CommandDispatcher : ICommandDispatcher, IDisposable
    {
        private readonly IEventBus _eventBus;
        private readonly INavigationEngine _navEngine;
        private readonly IWorkspaceStore _store;
        private readonly IBarDetailService _barDetailService;
        private readonly IndicatorCrossingEngine _crossingEngine;
        private readonly Analysis.ChartPatternNavigator? _patternNavigator;
        private readonly MarketEvents.MarketEventNavigator _marketEventNavigator;
        private readonly Headlines.HeadlineNavigator? _headlineNavigator;
        // The level a list had when Ctrl+Alt+Shift+period / apostrophe last turned it off, so the
        // same chord turns it back on as it was.
        private string _headlinesLevelBeforeOff = MarketEvents.MarketEventLevels.ImportantOnly;
        private string _marketEventsLevelBeforeOff = MarketEvents.MarketEventLevels.ImportantOnly;
        private readonly MarketPulse.MarketPulseService? _marketPulse;
        private readonly ChangeLog.ChangeLogCatchUpService? _changeLog;
        private readonly MarketPulse.MorningBriefService? _morningBrief;
        private readonly Feeds.FundingNowService? _fundingNow;
        private readonly DemoPolicy? _demo;
        private readonly Sharing.ILinkedCharts? _linkedCharts;
        // The last refusal on a linked tab and when, so a key held or pressed again says
        // "Read only" and not the whole sentence each time.
        private string? _lastLinkedRefusal;
        private DateTime _lastLinkedRefusalUtc;
        internal static readonly TimeSpan LinkedRefusalShortFor = TimeSpan.FromSeconds(10);
        internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

        /// <summary>What a website visitor hears for a window only the desktop app has.</summary>
        public static string NotOnTheWebsite(string window) => $"{window} is not on the website. Use the desktop app for it.";

        private string? NotOnThisHost(SystemCommand command) => command switch
        {
            SystemCommand.OpenStrategies when _demo is { AllowStrategies: false } => "The Strategies window",
            SystemCommand.OpenApiKeys when _demo is { AllowApiKeysModal: false } => "API Keys",
            SystemCommand.OpenAIAnalyst when _demo is { AllowAiAnalyst: false } => "The AI analyst",
            _ => null,
        };
        private readonly Trading.IQuickTradeService? _quickTrade;
        private readonly IDisposable _focusSub;
        private readonly IDisposable _blurSub;

        // Chart focus gate: every chart-scoped command (navigation, viewport, playback,
        // drawing, indicator toggle, properties, detail summary, etc.) requires the chart
        // element to actually have keyboard focus. Starts FALSE so commands don't fire
        // before the user has put focus into the chart — the app launches with focus on
        // the WebView's banner heading, not the chart. ChartArea publishes ChartFocusEvent
        // on @onfocus and DeactivateEvent on @onblur, which flip the flag. Debounce on
        // deactivate prevents the race where a JS keydown callback arrives milliseconds
        // before the Blazor @onblur fires (e.g. focus moves to a toolbar button via Tab).
        // Global commands (F-keys, modal opens, accessibility toggles, volume controls,
        // tab management, workspace management) are NOT gated — see IsChartScopedCommand.
        private volatile bool _isChartActive = false;
        private Timer? _deactivateDebounce;
        private const int DEACTIVATE_DEBOUNCE_MS = 50;

        // THE ordered modal stack — see ModalStack. It used to be a private counter plus a
        // private Stack<string?> here, while keyboard.js's Tab trap had its own, different idea
        // of "top" (DOM order). Now there is one stack, owned by DI, read here for Escape and
        // for the input trap, and pushed to the browser by MainLayout for the Tab trap.
        //
        // Without the trap, arrow keys pressed inside a modal leak through the global JS
        // keyboard bridge into chart navigation — the user reported this as "modals don't trap
        // input." Modals publish ModalStateChangedEvent on open/close; the stack subscribes.
        private readonly ModalStack _modalStack;
        private readonly bool _ownsModalStack;

        public CommandDispatcher(
            IEventBus eventBus,
            INavigationEngine navEngine,
            IWorkspaceStore store,
            IBarDetailService barDetailService,
            IndicatorCrossingEngine crossingEngine,
            Analysis.ChartPatternNavigator? patternNavigator = null,
            Trading.IQuickTradeService? quickTrade = null,
            ModalStack? modalStack = null,
            MarketEvents.MarketEventNavigator? marketEventNavigator = null,
            MarketPulse.MarketPulseService? marketPulse = null,
            ChangeLog.ChangeLogCatchUpService? changeLog = null,
            DemoPolicy? demo = null,
            Headlines.HeadlineNavigator? headlineNavigator = null,
            MarketPulse.MorningBriefService? morningBrief = null,
            Feeds.FundingNowService? fundingNow = null,
            Sharing.ILinkedCharts? linkedCharts = null)
        {
            _eventBus         = eventBus;
            _navEngine        = navEngine;
            _store            = store;
            _barDetailService = barDetailService;
            _crossingEngine   = crossingEngine;
            // Optional so the many five-argument constructions in the test suite keep working;
            // DI always supplies it. When absent the comma/period keys report that there is
            // nothing to navigate rather than throwing.
            _patternNavigator = patternNavigator;
            // The apostrophe keys work without DI: the navigator needs only the store and the
            // bus, both of which are already here. A caller may supply one (a test with a
            // seeded calendar) but the default is a working navigator, never a null that
            // silently drops the key.
            _marketEventNavigator = marketEventNavigator
                ?? new MarketEvents.MarketEventNavigator(store, eventBus);
            // Optional only so the dispatcher's many test constructions keep working; both
            // heads register the service. Without it the key is inert, which HostParity cannot
            // catch because the registration itself is present.
            _marketPulse = marketPulse;
            // Optional for the same reason; without it period says headlines are unavailable.
            _headlineNavigator = headlineNavigator;
            _changeLog = changeLog;
            _morningBrief = morningBrief;
            _fundingNow = fundingNow;
            _linkedCharts = linkedCharts;
            _demo = demo;
            _quickTrade = quickTrade;

            _focusSub = _eventBus.AsObservable<ChartFocusEvent>()
                .Subscribe(_ => SetChartActive(true));
            _blurSub = _eventBus.AsObservable<DeactivateEvent>()
                .Subscribe(_ =>
                {
                    // Debounce: let any in-flight keydown event finish processing before gating.
                    _deactivateDebounce?.Dispose();
                    _deactivateDebounce = new Timer(
                        _ => _isChartActive = false,
                        null, DEACTIVATE_DEBOUNCE_MS, Timeout.Infinite);
                });

            // Modal input trap: when ANY modal is open, suppress every chart command so the
            // user's keystrokes belong to the modal rather than leaking into chart navigation.
            //
            // DI supplies the one shared ModalStack (scoped per circuit on the web host, a
            // singleton in the MAUI head — the same lifetime as this dispatcher in each). The
            // five-argument constructions in the test suite get a private one fed by the same
            // bus, so their ModalStateChangedEvent publishes still drive Escape routing.
            _ownsModalStack = modalStack == null;
            _modalStack = modalStack ?? new ModalStack(eventBus);

            // Phase 5 keyboard scope: when the LAST modal closes, publish
            // RequestChartFocusEvent so focus returns to the chart automatically. Without
            // this, focus lands wherever Blazor / the browser default puts it (often the
            // body), which is bad UX for screen-reader users — they'd have to Tab to find
            // the chart again. The user's own modal-close speech ("X dialog closed") is
            // already in flight, so we don't add a separate announcement here.
            //
            // A close that leaves OTHER modals open is the browser's to handle: keyboard.js
            // puts focus back where it was in the dialog beneath (it recorded that element
            // when the closing modal opened). Listening to the stack's own Changed event, not
            // the bus, means the count read here is the count AFTER the stack applied the
            // event, whatever order the bus dispatches its subscribers in.
            _modalStack.Changed += OnModalStackChanged;
        }

        private void OnModalStackChanged(ModalStackChange change)
        {
            _spokenNudgeRefusal = null;   // a different dialog on top is a different refusal
            // The update window opens unasked; closing it puts focus back where the user was,
            // which keyboard.js does (ModalStack.ReturnsFocusItself).
            if (!change.IsOpen && change.Stack.Count == 0
                && !(change.ModalName != null && ModalStack.ReturnsFocusItself.Contains(change.ModalName)))
                _eventBus.Publish(new RequestChartFocusEvent());
        }

        /// <summary>
        /// True when at least one modal is currently open. Used by <see cref="Dispatch"/> to
        /// suppress every chart command so the modal owns the keyboard. The modal handles its
        /// own internal navigation (Tab between fields, Up/Down inside lists or trees, Escape
        /// to close) via standard Blazor / browser keydown semantics — none of which goes
        /// through this dispatcher.
        /// </summary>
        public bool IsAnyModalOpen => _modalStack.IsAnyOpen;

        public void SetChartActive(bool active)
        {
            _deactivateDebounce?.Dispose();
            _deactivateDebounce = null;
            if (_isChartActive != active) _spokenNudgeRefusal = null;
            _isChartActive = active;
        }

        public void Dispose()
        {
            _focusSub.Dispose();
            _blurSub.Dispose();
            _modalStack.Changed -= OnModalStackChanged;
            if (_ownsModalStack) _modalStack.Dispose();
            _deactivateDebounce?.Dispose();
        }

        public void Dispatch(SystemCommand command) => DispatchCore(command, fromGoBar: false);

        public void DispatchFromGoBar(SystemCommand command) => DispatchCore(command, fromGoBar: true);

        public void ShowRenko(RenkoSettings settings) => ShowBuiltChart(PriceChartStyle.Renko, settings);

        public void ShowBuiltChart(PriceChartStyle style, RenkoSettings typed)
        {
            if (RefuseChartTypeOnSingleLine()) return;
            var settings = BuiltCharts.Merge(style, _store.State.Renko, typed);
            RenkoChoice.TryApply(_store, _eventBus, style, settings);
        }

        public void ShowBaseline(double basePrice)
        {
            if (RefuseChartTypeOnSingleLine()) return;
            var state = _store.State;
            double price = basePrice > 0 && double.IsFinite(basePrice) ? basePrice : 0;
            if (state.ChartStyle == PriceChartStyle.Baseline && !state.IsHeikinAshi
                && state.Renko.BaselinePrice == price)
            {
                _eventBus.Publish(new FeedbackRequestEvent(
                    FeedbackType.Info, $"Already a baseline chart, {ChartTypeWords.BaseWords(price)}.", true,
                    Channel: SpeechChannel.Interface));
                return;
            }
            // The base first, then the type, so the change is said once with the base it has.
            if (state.Renko.BaselinePrice != price)
                _store.Dispatch(new SetRenkoSettingsAction(state.Renko with { BaselinePrice = price }));
            if (_store.State.ChartStyle != PriceChartStyle.Baseline || _store.State.IsHeikinAshi)
                _store.Dispatch(new SetChartStyleAction(PriceChartStyle.Baseline, HeikinAshi: false));
        }

        /// <summary>Says why a key did nothing on a linked tab: the whole sentence the first time,
        /// "Read only" for the same refusal again within <see cref="LinkedRefusalShortFor"/>.
        /// On the Interface channel, which neither F2 nor Shift+F2 mutes.</summary>
        private void RefuseOnLinkedTab(string why)
        {
            var now = UtcNow();
            bool repeat = why == _lastLinkedRefusal && now - _lastLinkedRefusalUtc < LinkedRefusalShortFor;
            _lastLinkedRefusal = why;
            _lastLinkedRefusalUtc = now;
            string said = !repeat ? why : why.StartsWith("Read only", StringComparison.Ordinal) ? "Read only." : "Not on this tab.";
            _eventBus.Publish(new AnnouncementEvent(said, true, Channel: SpeechChannel.Interface));
        }

        private void DispatchCore(SystemCommand command, bool fromGoBar)
        {
            if (command == SystemCommand.None) return;

            // Modal input trap: when any modal is open, every chart command is suppressed so
            // the user's keystrokes are owned by the modal. Tab / Shift+Tab / arrow keys inside
            // forms are handled by Blazor and the browser without going through this dispatcher.
            // The few global commands that should still work while a modal is open are
            // explicitly allowlisted below.
            //
            // Escape special case: the keyboard binding `Escape → CancelDrawing` is still in
            // place, but when a modal is open we re-route Escape to CloseModal (publishes
            // CloseTopModalEvent) so every modal closes by Escape via a single dispatcher path.
            // Closes the audit gap where each modal had to re-implement its own Escape
            // handler — and HelpModal's silently failed on 2026-04-27 e18.
            // The six anchor-nudge chords are allowed under the OBJECT TREE and nowhere else
            // modal. The tree is where a drawing is focused, so refusing the nudge there would
            // block the natural sequence — find it in the tree, then move it — and describe the
            // app's model inside-out. Under an EDITING dialog (Properties holds the very same
            // anchor coordinates in its fields) the nudge is refused, aloud, so the dialog never
            // shows a number the chart has already moved away from. The chart-focus gate is
            // skipped for the same command in the same situation: focus is in the tree by
            // construction, and that is the point.
            bool nudgeUnderObjectTree = IsAnchorNudgeCommand(command) && _modalStack.IsAnyOpen
                && NudgeAllowedUnder(_modalStack.Top);

            // Under the tree, the manager's own "no drawing focused" refusal would name Page Up
            // and Page Down — chart keys the tree does not honour, and a remedy naming the wrong
            // key is worse than no remedy. Since 2026-09-03 the tree is selection-follows-focus
            // (the APG default for a single-select tree): arrowing onto a series row focuses that
            // series on the chart, so the remedy is the arrow key.
            if (nudgeUnderObjectTree && !(FocusedSeries()?.IsDrawing ?? false))
            {
                RefuseNudge("tree:no-drawing", "Focus a drawing first. Arrow to its row in the tree.");
                return;
            }

            if (_modalStack.IsAnyOpen && !nudgeUnderObjectTree)
            {
                if (command == SystemCommand.CancelDrawing)
                    command = SystemCommand.CloseModal;

                bool allowedWhileModalOpen =
                    command == SystemCommand.CloseModal         ||  // Escape — close topmost modal
                    command == SystemCommand.ToggleSpeech       ||  // F2 — global accessibility toggle
                    command == SystemCommand.ToggleSonification ||  // F3 — same
                    command == SystemCommand.ToggleEventSpeech  ||  // Shift+F2 — same family
                    command == SystemCommand.ToggleEarcons      ||  // Shift+F3 — same family
                    command == SystemCommand.ToggleBraille      ||  // F4 — same family
                    command == SystemCommand.OpenHelp           ||  // F1 — help is always reachable
                    command == SystemCommand.RemoteAssist;          // Ctrl+Alt+R ends remote assistance from anywhere
                if (!allowedWhileModalOpen)
                {
                    if (IsAnchorNudgeCommand(command))
                        RefuseNudge("modal:" + _modalStack.Top,
                            $"Not while {SpokenModalName(_modalStack.Top)} is open. Escape closes it.");
                    return;
                }
            }

            // The Go bar is the one path that reaches a chart command by NAME. The user said
            // what they want, which is the intent the focus gate exists to infer; and the
            // browser's focus event arrives asynchronously after the box closes, so checking it
            // here would drop a command the user just chose. Ask for chart focus as well so the
            // next key press lands on the chart. The modal trap above still applies, and the
            // service refuses before calling when another dialog is underneath.
            if (fromGoBar && IsChartScopedCommand(command))
                _eventBus.Publish(new RequestChartFocusEvent());

            // Chart-focus gate: chart-scoped commands (navigation, viewport, playback,
            // drawing, indicator toggle, OpenProperties, detail summary, etc.) only fire
            // when the chart element actually has keyboard focus. Global commands (F-keys,
            // modal opens, accessibility toggles, volume controls, tab/workspace management)
            // bypass this gate so the user can drive the app from any focus location.
            //
            // Silent for every command but the nudge, and that silence is deliberate: an arrow
            // key with focus on a toolbar button belongs to the button. The nudge chords are
            // different — nothing else answers to Shift+Arrow on a button or the page body, so
            // dropping them without a sound made the whole feature read as "the commands don't
            // work" (reported from real use). keyboard.js releases a shifted arrow to any form
            // control before it gets here, so a text field never reaches this refusal.
            if (!fromGoBar && !_isChartActive && IsChartScopedCommand(command) && !nudgeUnderObjectTree)
            {
                if (IsAnchorNudgeCommand(command))
                    RefuseNudge("focus", "The chart does not have focus. Control Alt Shift C returns to the chart.");
                return;
            }

            // A shared chart followed read only, or a helper's copy of someone else's chart
            // (docs/SHARED_CHARTS_DESIGN.md). What may cross to the other person is enforced by
            // the server's hub; this is where the person hears why a key did nothing, and where
            // next/previous tab on a remote tab moves among the other person's tabs.
            if (_store.State.ActiveTabLink is { } link)
            {
                if (link.Role == TabLinkRole.RemoteHelper && _linkedCharts != null
                    && command is SystemCommand.SwitchTabNext or SystemCommand.SwitchTabPrev)
                {
                    _linkedCharts.RemoteTabStep(command == SystemCommand.SwitchTabNext ? 1 : -1);
                    return;
                }
                if (Sharing.LinkedTabCommands.Refusal(command, link) is { } why)
                {
                    RefuseOnLinkedTab(why);
                    return;
                }
            }

            // Pane navigation — needs chart data; focus gate already handled above.
            if (command == SystemCommand.NavPaneNext || command == SystemCommand.NavPanePrev)
            {
                if (_store.State.Data == null || !_store.State.Data.Any())
                {
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Error, "No chart loaded.", true));
                    return;
                }
                HandlePaneNavigation(command == SystemCommand.NavPaneNext ? 1 : -1);
                return;
            }

            // Intra-pane component navigation — walks the current pane across every series in it.
            if (command == SystemCommand.NavComponentInPaneNext || command == SystemCommand.NavComponentInPanePrev)
            {
                if (_store.State.Data == null || !_store.State.Data.Any())
                {
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Error, "No chart loaded.", true));
                    return;
                }
                HandleIntraPaneNavigation(command == SystemCommand.NavComponentInPaneNext ? 1 : -1);
                return;
            }

            // A window the website leaves out (DemoPolicy) would open nothing; say why, in the Go bar's
            // words for a desktop-only venue.
            if (NotOnThisHost(command) is { } window)
            {
                _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Error, NotOnTheWebsite(window), true));
                return;
            }

            // 1. GLOBAL UI & STATE (Always work)
            switch (command)
            {
                case SystemCommand.OpenSettings: _eventBus.Publish(new OpenSettingsEvent()); return;
                case SystemCommand.RemoteAssist:
                case SystemCommand.RemoteSwitch:
                case SystemCommand.ShareChart:
                case SystemCommand.SharedChartLog:
                case SystemCommand.CopySharedChart:
                case SystemCommand.ReportSharedChart:
                    if (_linkedCharts is null)
                    {
                        _eventBus.Publish(new AnnouncementEvent(
                            "Sharing charts and remote assistance are on the website only.", true,
                            Channel: SpeechChannel.Interface));
                        return;
                    }
                    switch (command)
                    {
                        case SystemCommand.RemoteAssist: _linkedCharts.RemoteAssist(); break;
                        case SystemCommand.RemoteSwitch: _linkedCharts.RemoteSwitch(); break;
                        case SystemCommand.ShareChart: _linkedCharts.Share(); break;
                        case SystemCommand.SharedChartLog: _linkedCharts.ShowLog(); break;
                        case SystemCommand.ReportSharedChart: _linkedCharts.Report(); break;
                        default: _linkedCharts.CopyToMyCharts(); break;
                    }
                    return;
                case SystemCommand.OpenObjectTree: _eventBus.Publish(new OpenObjectTreeEvent()); return;
                case SystemCommand.OpenAssetDossier: _eventBus.Publish(new OpenAssetDossierEvent()); return;
                case SystemCommand.OpenTradingDashboard: _eventBus.Publish(new OpenTradingDashboardEvent()); return;
                case SystemCommand.OpenOrderBook: _eventBus.Publish(new OpenOrderBookEvent()); return;
                case SystemCommand.OpenHelp: _eventBus.Publish(new OpenHelpEvent()); return;
                case SystemCommand.OpenApiKeys: _eventBus.Publish(new OpenApiKeysEvent()); return;
                case SystemCommand.OpenAlerts: _eventBus.Publish(new OpenAlertsEvent()); return;
                case SystemCommand.OpenIndicators: _eventBus.Publish(new OpenAddIndicatorEvent()); return;
                case SystemCommand.OpenDrawingTools: _eventBus.Publish(new OpenDrawingToolsEvent()); return;
                case SystemCommand.OpenStrategies: _eventBus.Publish(new OpenStrategiesEvent()); return;
                case SystemCommand.OpenCustomScripts: _eventBus.Publish(new OpenCustomScriptsEvent()); return;
                case SystemCommand.OpenPineScript: _eventBus.Publish(new OpenCustomScriptsEvent("pine")); return;
                case SystemCommand.OpenSoundDesigner: _eventBus.Publish(new OpenSoundDesignerEvent()); return;
                case SystemCommand.OpenAIAnalyst: _eventBus.Publish(new OpenAIAnalystEvent()); return;
                case SystemCommand.OpenJournal: _eventBus.Publish(new OpenJournalEvent()); return;
                case SystemCommand.OpenMyData: _eventBus.Publish(new OpenMyDataEvent()); return;
                case SystemCommand.OpenWatchlist: _eventBus.Publish(new OpenWatchlistEvent()); return;
                case SystemCommand.OpenLevelReport: _eventBus.Publish(new OpenLevelReportEvent()); return;
                case SystemCommand.OpenScriptDrawings: _eventBus.Publish(new OpenScriptDrawingsEvent()); return;
                case SystemCommand.OpenScriptTables: _eventBus.Publish(new OpenScriptDrawingsEvent(Tables: true)); return;
                case SystemCommand.OpenMarketEventCalendar: _eventBus.Publish(new OpenMarketEventCalendarEvent()); return;
                case SystemCommand.OpenGoBar: _eventBus.Publish(new OpenGoBarEvent()); return;
                case SystemCommand.OpenNewsList: _eventBus.Publish(new OpenGoBarEvent("NEWS")); return;
                case SystemCommand.MarketPulse:
                    // One sentence, gathered off the dispatcher's thread. A second press while
                    // it gathers is the service's to answer.
                    if (_marketPulse != null) _ = _marketPulse.SpeakAsync(_store.State);
                    return;

                case SystemCommand.MarketPulseDetail:
                    // The newest reading again, item by item; never a fetch.
                    _marketPulse?.SpeakDetail();
                    return;

                case SystemCommand.WhatChanged:
                    // What happened while you were not listening. The catch-up owns the plan,
                    // the words and the caught-up mark; this only starts the press.
                    if (_changeLog != null) _ = _changeLog.SpeakAsync();
                    return;

                case SystemCommand.SpeakFundingNow:
                    // Read from the chart's venue off the dispatcher's thread, like the pulse.
                    if (_fundingNow != null) _ = _fundingNow.SpeakAsync(_store.State);
                    else _eventBus.Publish(new AnnouncementEvent(
                        "Funding now is unavailable.", true, Channel: SpeechChannel.Interface));
                    return;

                case SystemCommand.MorningBrief:
                    // What changed, the pulse and today's events in one sentence; the brief
                    // gathers off the dispatcher's thread like the pulse.
                    if (_morningBrief != null) _ = _morningBrief.SpeakAsync();
                    else _eventBus.Publish(new AnnouncementEvent(
                        "The brief is unavailable.", true, Channel: SpeechChannel.Interface));
                    return;

                // ── Orientation and recovery ──────────────────────────────
                // "What am I looking at?" — the question a sighted user answers by glancing at
                // the screen, and the one every other spoken message assumes you already have.
                case SystemCommand.SpeakChartLayout:
                    _eventBus.Publish(new AnnouncementEvent(
                        ChartLayoutDescriber.Describe(_store.State, _store.State.SymbolDisplayName), true));
                    return;

                // "What scale am I reading against?" — the question a sighted user answers by
                // glancing at an axis, and the one every spoken VALUE assumes has been answered.
                // Per pane, because each pane has its own Y axis; that is what makes it a pane.
                case SystemCommand.SpeakPaneInfo:
                    _eventBus.Publish(new AnnouncementEvent(
                        ChartLayoutDescriber.DescribePane(
                            _store.State, _store.State.Identity.Timeframe), true));
                    return;

                // The escape hatch for the single-key H and M toggles: hide a few components
                // across a few indicators and there is otherwise no practical way to find them
                // again, which makes those toggles a one-way door.
                case SystemCommand.ShowAllComponents:
                    _store.Dispatch(new RestoreAllComponentsAction(Unhide: true));
                    return;
                case SystemCommand.UnmuteAllComponents:
                    _store.Dispatch(new RestoreAllComponentsAction(Unhide: false));
                    return;
                case SystemCommand.ClearAllNarration:
                    _store.Dispatch(new ClearAllNarrationAction());
                    return;
                case SystemCommand.ReplayToggle: _eventBus.Publish(new ReplayCommandEvent(ReplayCommand.Toggle)); return;
                case SystemCommand.ReplayStepForward: _eventBus.Publish(new ReplayCommandEvent(ReplayCommand.StepForward)); return;
                case SystemCommand.ReplayStepBack: _eventBus.Publish(new ReplayCommandEvent(ReplayCommand.StepBack)); return;
                case SystemCommand.ReplayPlayPause: _eventBus.Publish(new ReplayCommandEvent(ReplayCommand.PlayPause)); return;

                // Application/Menu key + Shift+F10: open the right-click context menu on
                // the focused drawing — keyboard parity with mouse right-click. Sentinel
                // NaN coordinates tell DrawingContextMenu to self-position rather than
                // anchor at a cursor location. Lives in the GLOBAL section because the
                // command operates on existing series state, not bar data — placing it
                // below the data-validation gate would block it on empty workspaces.
                // Chart-focus is still required (categorised as ChartScoped above).
                case SystemCommand.OpenDrawingContextMenu:
                {
                    // A focused drawing gets the drawing menu; anything else gets the
                    // chart-level menu (the same one mouse right-click opens on empty
                    // chart space), carrying the current cursor bar for "Play from here".
                    var focusedId = _store.State.FocusedSeriesId;
                    var focused = string.IsNullOrEmpty(focusedId)
                        ? null
                        : _store.State.ActiveSeries.FirstOrDefault(s => s.Id == focusedId);
                    if (focused != null && focused.IsDrawing)
                    {
                        _eventBus.Publish(new OpenDrawingContextMenuEvent(focused.Id, double.NaN, double.NaN));
                        return;
                    }
                    _eventBus.Publish(new OpenChartContextMenuEvent(
                        double.NaN, double.NaN, _store.State.CurrentDataIndex));
                    return;
                }
                case SystemCommand.CloseModal:
                {
                    // Peek the topmost modal name from the stack and target only that one.
                    // Each modal subscribes to CloseTopModalEvent and self-closes when the
                    // ModalName matches its own — stacked modals close one-at-a-time.
                    _eventBus.Publish(new CloseTopModalEvent(_modalStack.Top));
                    return;
                }
                case SystemCommand.SaveWorkspace: _eventBus.Publish(new OpenSaveWorkspaceEvent()); return;
                case SystemCommand.LoadWorkspace: _eventBus.Publish(new OpenLoadWorkspaceEvent()); return;
                case SystemCommand.SaveIndicatorTemplate:
                case SystemCommand.ApplyIndicatorTemplate:
                {
                    if (command == SystemCommand.SaveIndicatorTemplate)
                        _eventBus.Publish(new OpenSaveIndicatorTemplateEvent());
                    else
                        _eventBus.Publish(new OpenApplyIndicatorTemplateEvent());
                    return;
                }
                case SystemCommand.LoadChart: _eventBus.Publish(new LoadChartRequestedEvent()); return;
                case SystemCommand.OpenProperties:
                {
                    // With nothing focused the dialog has nothing to show and used to return
                    // without a word, which sounds the same as a key that is not bound.
                    var focusedId = _store.State.FocusedSeriesId ?? string.Empty;
                    if (!_store.State.ActiveSeries.Any(s => s.Id == focusedId))
                    {
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary,
                            "No series focused. Properties open for the focused series.", true, Channel: SpeechChannel.Interface));
                        return;
                    }
                    _eventBus.Publish(new OpenPropertiesEvent());
                    return;
                }
                case SystemCommand.AddReferenceLevel:
                {
                    // Add a reference level to the focused indicator series (not a freehand drawing).
                    // Drawings are for price-anchored objects; reference levels belong on the series itself.
                    //
                    // WHERE the level goes depends on the pane, and getting that wrong is not cosmetic:
                    // this used to add a level at literal zero regardless, and on the price series that
                    // dragged the whole y-axis down to the origin — permanently, because levels persist
                    // in the workspace. See ReferenceLevelPlacement for the full account.
                    var focusedId = _store.State.FocusedSeriesId ?? string.Empty;
                    var focused = _store.State.ActiveSeries.FirstOrDefault(s => s.Id == focusedId);
                    if (focused == null)
                    {
                        // Never silently: to a screen-reader user this is indistinguishable from an
                        // unbound key.
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Error,
                            "Focus a series first — a reference level belongs to a series.", true));
                        return;
                    }

                    // ONLY WHERE A REFERENCE LEVEL APPLIES (Cody, 2026-10-09): "the 0 key should
                    // simply not work on series that they don't apply to." The candles, the price
                    // line, every price-pane overlay, a drawing, and a pane that declares no
                    // neutral: nothing is added, nothing removed, nothing switched. Before this
                    // the price pane got a "Level" at the cursor's close — a horizontal line by
                    // another name — and a second press removed one of yours. Levels already saved
                    // on the price pane are left alone; Properties still removes them.
                    //
                    // Boundary, as the no-neutral refusal below already was: the key was understood
                    // and has nowhere to go. A drawing used to get the Error above, which is the one
                    // earcon Shift+F3 cannot mute, for a keypress that failed nothing.
                    if (!ReferenceLevelPlacement.Applies(focused))
                    {
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary,
                            ReferenceLevelPlacement.NotApplicableReason(focused), true, Channel: SpeechChannel.Interface));
                        return;
                    }

                    var bars = _store.State.Data;
                    int cursor = _store.State.CurrentDataIndex;
                    double cursorPrice = bars != null && cursor >= 0 && cursor < bars.Count
                        ? (double)bars[cursor].Close
                        : double.NaN;

                    // WHAT the pane's neutral is comes from the components, not from a guess.
                    // ComponentConfig.ReferenceLevel is the value a component swings about — the
                    // same field the audio layer splits its above/below waveforms on — and every
                    // component in the fleet DECLARES it (DeclaredNeutralTests).
                    //
                    // This comment used to end "0 for oscillator and zero-area types", which was
                    // true of the code and was the rule that produced the defect: MFI, the
                    // Ultimate Oscillator, Choppiness and STC declared nothing, took that default,
                    // and this key offered to put a line called "Zero" on the floor of their
                    // 0–100 panes. A stated fallback is a stated wrong answer whenever it fires.
                    //
                    // Prefer the component the cursor is actually on; a Cipher B pane holds
                    // components with different neutrals and the one in focus is the one being
                    // asked about.
                    double? paneNeutral = null;
                    int compIdx = _store.State.FocusedComponentIndex;
                    if (compIdx >= 0 && compIdx < focused.Components.Count)
                        paneNeutral = focused.Components[compIdx].ReferenceLevel;
                    paneNeutral ??= focused.Components
                        .FirstOrDefault(c => c.ReferenceLevel.HasValue)?.ReferenceLevel;

                    // The key toggles. Pressing it where one of your own levels already sits removes
                    // that level — which is the only way to remove one from the keyboard, and until
                    // 2026-08-04 there was no way to remove one at all. The removal target follows
                    // the same rule as the placement target, or the key would stop being able to
                    // take back what it had just added on a pane whose neutral is not zero.
                    var doomed = ReferenceLevelPlacement.FindRemovable(
                        focused.Levels, focused.Pane, cursorPrice, paneNeutral ?? 0);
                    if (doomed != null)
                    {
                        _store.Dispatch(new RemoveLevelAction(focusedId, doomed.Name));
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Info,
                            $"{doomed.Name} removed.", true, Channel: SpeechChannel.Interface));
                        return;
                    }

                    // The pane's own midline, if it declares one, is what the key OPERATES —
                    // not a reason for it to decline. Before 2026-09-12 this was the outcome on
                    // every indicator that declares a midline, which is most of the ones anyone
                    // presses 0 on: "Midpoint already marks 50.00 on this pane", and nothing
                    // happened. Cody: "pressing it now doesn't seem to do much of anything."
                    //
                    // Now it switches the line off and on — the dashed line and its crossing
                    // earcon together, because from the keyboard they are one idea. It comes
                    // after FindRemovable so that a line you added yourself is still removed by
                    // a second press rather than being left behind switched off.
                    var toggleable = ReferenceLevelPlacement.FindToggleable(focused.Levels, focused.Pane);
                    if (toggleable != null)
                    {
                        bool nowAudible = !ReferenceLevelPlacement.IsAudible(toggleable);
                        _store.Dispatch(new SetLevelAudibleAction(focusedId, toggleable.Name, nowAudible));
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Info,
                            ReferenceLevelPlacement.ToggleReason(toggleable, nowAudible), true, Channel: SpeechChannel.Interface));
                        return;
                    }

                    var level = ReferenceLevelPlacement.For(
                        focused.Pane, cursorPrice, focused.Levels, paneNeutral,
                        out string levelReason, out bool levelRefused);
                    if (level == null)
                    {
                        // BOTH outcomes are information, and the refusal is NOT an error.
                        //
                        // "Already marked" was reclassified first; the refusal ("nothing on this
                        // pane declares a neutral line") stayed an Error until 2026-09-11, and
                        // that was wrong for a reason bigger than tone. Error earcons are the one
                        // sound that deliberately ignores Shift+F3 — the silent-failure rule, so a
                        // FAILURE can never be inaudible. Pressing 0 on a pane with no neutral is
                        // not a failure: nothing broke, nothing was lost, and the sentence that
                        // follows explains it completely. Making it an error meant the only thing
                        // that could pierce a mute the user had deliberately set was a routine
                        // "not applicable here" — and exploring a chart with several panes buzzed
                        // on every one of them. Cody reported exactly that.
                        //
                        // Boundary for the refusal, matching this file's own precedent twenty
                        // lines up for the anchor nudge: "the key was understood and has nowhere
                        // to go. Error would play the failure earcon and speak on the channel F2
                        // cannot mute, for a keypress that failed nothing." The 0 key was the
                        // one refusal that had not been brought into line with it.
                        // Info for "already marked" — a fact about today that changes when the
                        // level is removed, not a wall.
                        _eventBus.Publish(new FeedbackRequestEvent(
                            levelRefused ? FeedbackType.Boundary : FeedbackType.Info, levelReason, true, Channel: SpeechChannel.Interface));
                        return;
                    }

                    _store.Dispatch(new AddLevelAction(focusedId, level));
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Info, levelReason, true, Channel: SpeechChannel.Interface));
                    return;
                }
                case SystemCommand.ToggleSpeech: _store.Dispatch(new ToggleSpeechAction()); return;
                case SystemCommand.ToggleSonification: _store.Dispatch(new ToggleSonificationAction()); return;
                case SystemCommand.ToggleEventSpeech: _store.Dispatch(new ToggleEventSpeechAction()); return;
                case SystemCommand.ToggleEarcons: _store.Dispatch(new ToggleEarconsAction()); return;
                case SystemCommand.ToggleChartPatterns:
                {
                    bool on = !_store.State.DescribeChartPatterns;
                    _store.Dispatch(new UpdateSettingsAction(s => s with { DescribeChartPatterns = on }));
                    Say(on ? "Describe chart patterns on." : "Describe chart patterns off.");
                    return;
                }
                case SystemCommand.ToggleHeadlines:
                {
                    var next = NextLevel(_store.State.HeadlinesLevel, ref _headlinesLevelBeforeOff);
                    _store.Dispatch(new UpdateSettingsAction(s => s with { HeadlinesLevel = next }));
                    Say("Headlines " + LevelWords(next));
                    return;
                }
                case SystemCommand.ToggleMarketEvents:
                {
                    var next = NextLevel(_store.State.MarketEventsLevel, ref _marketEventsLevelBeforeOff);
                    _store.Dispatch(new UpdateSettingsAction(s => s with { MarketEventsLevel = next }));
                    Say("Market events " + LevelWords(next));
                    return;
                }
                case SystemCommand.ToggleBraille: _eventBus.Publish(new BrailleToggleRequestedEvent()); return;
                // Braille device settings live on their own tab in the Settings dialog, and this
                // key opens the dialog ON that tab. A dedicated picker modal stays TODO until
                // there is more than one device to pick between.
                case SystemCommand.OpenBrailleSettings: _eventBus.Publish(new OpenSettingsEvent("Braille")); return;

                // Multi-tab — always available regardless of chart focus
                case SystemCommand.AddTab:
                    _store.Dispatch(new AddTabAction());
                    return;
                case SystemCommand.CloseTab:
                    _store.Dispatch(new CloseTabAction(_store.State.ActiveTabIndex));
                    return;
                case SystemCommand.SwitchTabNext:
                {
                    int next = (_store.State.ActiveTabIndex + 1) % _store.State.TabCount;
                    _store.Dispatch(new SwitchTabAction(next));
                    return;
                }
                case SystemCommand.SwitchTabPrev:
                {
                    int prev = (_store.State.ActiveTabIndex - 1 + _store.State.TabCount) % _store.State.TabCount;
                    _store.Dispatch(new SwitchTabAction(prev));
                    return;
                }
                // Alt+C / Alt+L: onto the Chart type / Price scale list on the toolbar. The
                // toolbar owns the ids and says why when the list is not on screen.
                case SystemCommand.FocusChartTypeSelect:
                    _eventBus.Publish(new FocusToolbarControlEvent("chart-type-select", "Chart type"));
                    return;
                case SystemCommand.FocusPriceScaleSelect:
                    _eventBus.Publish(new FocusToolbarControlEvent("price-scale-select", "Price scale"));
                    return;
                case SystemCommand.FocusTabBar:
                    // Ctrl+Tab/Ctrl+Number are browser-reserved on the web; this asks the
                    // TabBar to move keyboard focus onto the switcher bar so the user can
                    // drive it with arrows/Home/End/number row, Delete (close), and Insert
                    // (new tab). The bar always renders (even with one tab), so this is
                    // always actionable — e.g. press Insert to open a second tab.
                    _eventBus.Publish(new FocusTabBarEvent());
                    return;
                case SystemCommand.ContextSummary:
                    // Its own event, not FeedbackRequestEvent with a "CONTEXT_SUMMARY" token in
                    // the message field. The coordinator understood the token; the status bar,
                    // which mirrors every feedback message, did not — so Shift+F1 displayed and
                    // (while that strip was live) spoke the sentinel. See ContextSummaryRequestEvent.
                    _eventBus.Publish(new ContextSummaryRequestEvent());
                    return;
                case SystemCommand.MonitoringStatus: _eventBus.Publish(new AnnounceMonitoringStatusEvent()); return;
                case SystemCommand.ToggleFocusMode:
                    // MainLayout owns the shell and flips the class; it announces the result
                    // and puts focus on the chart, since the control that had focus may have
                    // just been hidden.
                    _eventBus.Publish(new ToggleFocusModeEvent());
                    return;
                case SystemCommand.ChartFocus:
                    // Ask ChartArea to programmatically focus the chart element. The
                    // resulting native focus event will fire ChartFocusEvent as a side
                    // effect, which flips _isChartActive. Don't publish ChartFocusEvent
                    // here — that would mark the gate active even if the focus call
                    // failed (e.g. JS bridge not yet initialised).
                    _eventBus.Publish(new RequestChartFocusEvent());
                    _eventBus.Publish(new FeedbackRequestEvent(
                        FeedbackType.Info,
                        "Focus on trading chart area.",
                        Interrupt: true, Channel: SpeechChannel.Interface));
                    return;
                // Series focus cycling — works regardless of chart data so the user can
                // always navigate to a series and then use H/M/volume keys on it.
                case SystemCommand.SelectNextSeries:
                {
                    var series = NavigableSeries();
                    if (series.Count > 0)
                    {
                        int cur = series.IndexOf(series.FirstOrDefault(s => s.Id == _store.State.FocusedSeriesId)!);
                        int next = (cur + 1) % series.Count;
                        _store.Dispatch(new SelectSeriesAction(series[next].Id));
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Navigation, series[next].FriendlyName, true));
                    }
                    return;
                }
                case SystemCommand.SelectPrevSeries:
                {
                    var series = NavigableSeries();
                    if (series.Count > 0)
                    {
                        int cur = series.IndexOf(series.FirstOrDefault(s => s.Id == _store.State.FocusedSeriesId)!);
                        int prev = (cur - 1 + series.Count) % series.Count;
                        _store.Dispatch(new SelectSeriesAction(series[prev].Id));
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Navigation, series[prev].FriendlyName, true));
                    }
                    return;
                }
                // Volume controls always work regardless of whether chart data is loaded.
                case SystemCommand.VolCompUp:   _eventBus.Publish(new VolumeChangeEvent("COMPONENT",  0.1f)); return;
                case SystemCommand.VolCompDown: _eventBus.Publish(new VolumeChangeEvent("COMPONENT", -0.1f)); return;
                case SystemCommand.VolSeriesUp:   _eventBus.Publish(new VolumeChangeEvent("SERIES",  0.1f)); return;
                case SystemCommand.VolSeriesDown: _eventBus.Publish(new VolumeChangeEvent("SERIES", -0.1f)); return;
                case SystemCommand.VolChartUp:   _eventBus.Publish(new VolumeChangeEvent("CHART",  0.1f)); return;
                case SystemCommand.VolChartDown: _eventBus.Publish(new VolumeChangeEvent("CHART", -0.1f)); return;
            }

            // 2. DATA VALIDATION (Chart commands require a loaded chart).
            //    Chart-focus gate already ran at the top — anything that reaches this
            //    point either has chart focus or is a global command.
            if (_store.State.Data == null || !_store.State.Data.Any())
            {
                // If the user tries to navigate or interact with an empty chart, announce it.
                if (IsNavigationCommand(command) || IsPlaybackCommand(command))
                {
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Error, "No chart loaded.", true));
                }
                else if (IsAnchorNudgeCommand(command))
                {
                    // Boundary, like every other refusal of a nudge: the key was understood
                    // and has nowhere to go. Error would play the failure earcon and speak on
                    // the channel F2 cannot mute, for a keypress that failed nothing.
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary, "No chart loaded.", true, Channel: SpeechChannel.Interface));
                }
                else if (command is SystemCommand.ToggleIndicatorVisibility
                                 or SystemCommand.ToggleIndicatorAudio
                                 or SystemCommand.ToggleNarration)
                {
                    // The three switches on a chart object — H, M, N — all fell silently through
                    // this gate. A single letter that does nothing and says nothing is
                    // indistinguishable, to this user, from a key that stopped working; the
                    // earlier Ctrl+Alt+Shift+N handler answered ("No series to toggle
                    // narration") precisely because it ran before this gate, and moving N here
                    // to sit beside its siblings would otherwise have taken that away.
                    // Boundary, not Error: the key was understood, there is simply no chart.
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary, "No chart loaded.", true, Channel: SpeechChannel.Interface));
                }
                else if (fromGoBar)
                {
                    // Everything else here (zoom, drawing, quick trade, ...) is a key on an empty
                    // chart from the keyboard; typed by name in the Go bar, silence would read as
                    // "the command is broken". Boundary on the Interface tier, as above.
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary, "No chart loaded.", true, Channel: SpeechChannel.Interface));
                }
                return;
            }

            // 3. NAVIGATION & VIEWPORT
            if (IsNavigationCommand(command))
            {
                // NavLeftJump and NavRightJump require custom crossing-detection logic.
                if (command == SystemCommand.NavLeftJump || command == SystemCommand.NavRightJump)
                {
                    _crossingEngine.HandleCrossJump(command);
                    return;
                }

                // ── Quick trade ──────────────────────────────────────────────
                //
                // Enter is the delicate one. Shift+Enter and Ctrl+Enter are ordinary chords a
                // user may well press for other reasons, so when nothing is armed they are
                // passed straight through as if unbound rather than answered. Announcing
                // "nothing armed" on every stray Ctrl+Enter would be its own kind of noise.
                if (command is SystemCommand.QuickArmRisk1 or SystemCommand.QuickArmRisk2
                            or SystemCommand.QuickArmRisk3 or SystemCommand.QuickSetStop
                            or SystemCommand.QuickPlaceLimit or SystemCommand.QuickPlaceMarket
                            or SystemCommand.QuickDisarm or SystemCommand.QuickArmStatus)
                {
                    if (_quickTrade == null) return;

                    bool isEnter = command is SystemCommand.QuickPlaceLimit or SystemCommand.QuickPlaceMarket;
                    if (isEnter && _quickTrade.State.Stage == Trading.QuickTradeStage.Idle)
                    {
                        // From the Go bar the user typed this command's name, so passing it
                        // through unanswered would read as "it did nothing". Say what is armed.
                        if (fromGoBar) _quickTrade.Announce();
                        return;
                    }

                    switch (command)
                    {
                        case SystemCommand.QuickArmRisk1: _quickTrade.Arm(0.5); break;
                        case SystemCommand.QuickArmRisk2: _quickTrade.Arm(1.0); break;
                        case SystemCommand.QuickArmRisk3: _quickTrade.Arm(2.0); break;
                        case SystemCommand.QuickSetStop:  _quickTrade.SetStopAtCursor(); break;
                        case SystemCommand.QuickPlaceLimit:  _quickTrade.Place(market: false); break;
                        case SystemCommand.QuickPlaceMarket: _quickTrade.Place(market: true); break;
                        case SystemCommand.QuickDisarm:   _quickTrade.Disarm(); break;
                        case SystemCommand.QuickArmStatus: _quickTrade.Announce(); break;
                    }
                    return;
                }

                // Comma / period: step between chart-formation edges.
                // Semicolon / Shift+semicolon: the next / previous overlapping formation leads the readout.
                if (command is SystemCommand.NavPatternPrev or SystemCommand.NavPatternNext
                            or SystemCommand.CyclePatternFocus or SystemCommand.ClearPatternFocus)
                {
                    if (_patternNavigator == null)
                    {
                        _eventBus.Publish(new FeedbackRequestEvent(
                            FeedbackType.Boundary, "Chart formation navigation is unavailable."));
                    }
                    else if (command == SystemCommand.CyclePatternFocus) _patternNavigator.CycleFocus();
                    else if (command == SystemCommand.ClearPatternFocus) _patternNavigator.CycleFocus(forward: false);
                    else _patternNavigator.Jump(command);
                    return;
                }

                // Apostrophe / Shift+apostrophe: the next / previous bar with a market event.
                if (command is SystemCommand.NavEventNext or SystemCommand.NavEventPrev)
                {
                    _marketEventNavigator.Jump(command == SystemCommand.NavEventNext);
                    return;
                }

                // Period / Shift+period: the next / previous bar with a headline.
                if (command is SystemCommand.NavHeadlineNext or SystemCommand.NavHeadlinePrev)
                {
                    if (_headlineNavigator == null)
                        _eventBus.Publish(new FeedbackRequestEvent(
                            FeedbackType.Boundary, "Headline navigation is unavailable."));
                    else
                        _headlineNavigator.Jump(command == SystemCommand.NavHeadlineNext);
                    return;
                }

                string navTarget = MapCommandToNavString(command);
                if (!string.IsNullOrEmpty(navTarget))
                {
                    _navEngine.ProcessNavigation(navTarget);
                }
                return;
            }

            // 4. PLAYBACK ENGINE
            if (IsPlaybackCommand(command))
            {
                HandlePlayback(command);
                return;
            }

            // 5. SETTINGS & VISUAL TOGGLES
            switch (command)
            {
                case SystemCommand.ToggleHeikinAshi:
                    if (!RefuseChartTypeOnSingleLine()) _store.Dispatch(new ToggleHeikinAshiAction());
                    break;
                case SystemCommand.ShowCandleChart:
                    ShowChartType(PriceChartStyle.Candles, heikinAshi: false);
                    break;
                case SystemCommand.ShowHeikinAshiChart:
                    ShowChartType(PriceChartStyle.Candles, heikinAshi: true);
                    break;
                case SystemCommand.ShowLineChart:
                    ShowChartType(PriceChartStyle.Line, heikinAshi: false);
                    break;
                case SystemCommand.ShowAreaChart:
                    ShowChartType(PriceChartStyle.Area, heikinAshi: false);
                    break;
                case SystemCommand.ShowRenkoChart:
                    // The bare command means the tab's own settings; RENKO 500 / RENKO ATR 20
                    // arrive through ShowRenko with the argument parsed.
                    ShowRenko(_store.State.Renko);
                    break;
                case SystemCommand.ShowRangeBarsChart:
                    ShowBuiltChart(PriceChartStyle.RangeBars, _store.State.Renko);
                    break;
                case SystemCommand.ShowLineBreakChart:
                    ShowBuiltChart(PriceChartStyle.LineBreak, _store.State.Renko);
                    break;
                case SystemCommand.ShowKagiChart:
                    ShowBuiltChart(PriceChartStyle.Kagi, _store.State.Renko);
                    break;
                case SystemCommand.ShowPointFigureChart:
                    ShowBuiltChart(PriceChartStyle.PointAndFigure, _store.State.Renko);
                    break;
                case SystemCommand.ShowBarsChart:
                    ShowChartType(PriceChartStyle.Bars, heikinAshi: false);
                    break;
                case SystemCommand.ShowHollowCandleChart:
                    ShowChartType(PriceChartStyle.HollowCandles, heikinAshi: false);
                    break;
                case SystemCommand.ShowBaselineChart:
                    // The bare command keeps the tab's base; BASELINE 95000 arrives through ShowBaseline.
                    ShowBaseline(_store.State.Renko.BaselinePrice);
                    break;
                case SystemCommand.ShowHighLowChart:
                    ShowChartType(PriceChartStyle.HighLow, heikinAshi: false);
                    break;
                case SystemCommand.ShowHlcAreaChart:
                    ShowChartType(PriceChartStyle.HlcArea, heikinAshi: false);
                    break;
                case SystemCommand.ShowVolumeCandleChart:
                    ShowChartType(PriceChartStyle.VolumeCandles, heikinAshi: false);
                    break;
                case SystemCommand.ShowBrickSettings:
                    if (!_store.State.ChartStyle.IsBrickStyle())
                    {
                        _eventBus.Publish(new FeedbackRequestEvent(
                            FeedbackType.Error, BrickChartSpeech.SettingsOnlyOnRenko, true,
                            Channel: SpeechChannel.Interface));
                    }
                    else
                    {
                        _eventBus.Publish(new OpenChartTypeSettingsEvent());
                    }
                    break;
                case SystemCommand.ShowRegularScale:
                    ShowPriceScale(PriceScaleMode.Regular, log: false);
                    break;
                case SystemCommand.ShowPercentScale:
                    ShowPriceScale(PriceScaleMode.Percent, log: false);
                    break;
                case SystemCommand.ShowIndexedScale:
                    ShowPriceScale(PriceScaleMode.IndexedTo100, log: false);
                    break;
                case SystemCommand.ToggleLogScale: _store.Dispatch(new ToggleLogScaleAction()); break;
                case SystemCommand.TogglePriceInvert: TogglePriceInvert(); break;
                case SystemCommand.ToggleHeatmap:
                    _eventBus.Publish(new ToggleToolEvent(ToolType.Heatmap));
                    break;
                
                // Route through EventBus so ChartCommandManager handles speech + redraw.
                // We resolve the scope based on the last interaction context (Navigation)
                case SystemCommand.ToggleIndicatorVisibility: // H
                    _eventBus.Publish(new ToggleHideEvent(_store.State.LastInteractionContext == InteractionContext.Component ? "COMPONENT" : "SERIES")); 
                    break;
                case SystemCommand.ToggleIndicatorAudio: // M
                    _eventBus.Publish(new ToggleMuteEvent(_store.State.LastInteractionContext == InteractionContext.Component ? "COMPONENT" : "SERIES"));
                    break;
                // N — the third switch on a chart object, beside its two siblings and resolved by
                // the same rule. It used to sit above the no-data gate with a comment calling it
                // "global, no focus gate", which contradicted IsChartScopedCommand — where it has
                // been listed as chart-scoped all along — and gave it a resolution rule of its own:
                // always the SERIES, never the component under the cursor. So "M muted the
                // component but N narrated the whole series" was the shipped behaviour.
                case SystemCommand.ToggleNarration: // N
                    _eventBus.Publish(new ToggleNarrationEvent(_store.State.LastInteractionContext == InteractionContext.Component ? "COMPONENT" : "SERIES"));
                    break;
                // Delete key: remove focused indicator series (ChartCommandManager guards against "candles").
                case SystemCommand.RemoveSelectedSeries: _eventBus.Publish(new DeleteSeriesEvent()); break;
                case SystemCommand.UndoChartEdit: _eventBus.Publish(new UndoChartEditEvent()); break;
                case SystemCommand.RedoChartEdit: _eventBus.Publish(new RedoChartEditEvent()); break;

                // Keyboard nudge for drawing anchors. Chart-scoped, so a modal or an unfocused
                // chart drops them here like every other chart edit; DrawingInteractionManager
                // owns the target, the step sizes, the readback and the undo coalescing.
                case SystemCommand.NudgeAnchorEarlier: _eventBus.Publish(new NudgeDrawingAnchorEvent(AnchorNudgeDirection.Earlier)); break;
                case SystemCommand.NudgeAnchorLater:   _eventBus.Publish(new NudgeDrawingAnchorEvent(AnchorNudgeDirection.Later)); break;
                case SystemCommand.NudgeAnchorUp:      _eventBus.Publish(new NudgeDrawingAnchorEvent(AnchorNudgeDirection.Up)); break;
                case SystemCommand.NudgeAnchorDown:    _eventBus.Publish(new NudgeDrawingAnchorEvent(AnchorNudgeDirection.Down)); break;
                case SystemCommand.CycleDrawingAnchor: _eventBus.Publish(new CycleDrawingAnchorEvent()); break;
                case SystemCommand.SnapAnchorToBar:    _eventBus.Publish(new SnapDrawingAnchorEvent()); break;

                // Escape: cancel whatever placement is in progress.
                //
                // An armed quick trade takes precedence over a half-placed drawing, because it is
                // the one that can cost money if it is forgotten. Escape is the key everyone
                // reaches for to mean "stop", so it has to reach the most consequential pending
                // thing first.
                case SystemCommand.CancelDrawing:
                    if (_quickTrade != null && _quickTrade.State.Stage != Trading.QuickTradeStage.Idle)
                    {
                        _quickTrade.Disarm();
                        break;
                    }
                    _eventBus.Publish(new CancelDrawingEvent());
                    break;

                // Enter on the chart: place the next point of the drawing in progress, at the
                // cursor's bar. Before 2026-11-01 a point was placed only by pressing the tool's
                // own shortcut again, which the tools chosen from Drawing Tools (Alt+D) do not
                // have — so the pattern tools could be chosen and never placed by keyboard.
                // Chart-scoped, and keyboard.js only forwards a bare Enter while the chart has
                // focus, so Enter on a button or in a field is untouched.
                case SystemCommand.ConfirmCoordinateEntry:
                    _eventBus.Publish(new PlaceDrawingAnchorEvent());
                    break;

                // Alt+Shift+D: detailed candle pattern analysis at the current cursor position.
                case SystemCommand.DetailedPointSummary:
                {
                    var state = _store.State;
                    if (state.Data == null || !state.Data.Any()) break;
                    _barDetailService.AnnounceDetails(state);
                    break;
                }

                // Drawing shortcuts: press once to set anchor 1, press again for anchor 2
                // (and a third time for three-point tools: FibExtension, RiskReward, Pitchfork).
                // DrawingInteractionManager owns the per-tool anchor state machine.
                case SystemCommand.DrawTrend:
                case SystemCommand.DrawHorizontal:
                case SystemCommand.DrawVertical:
                case SystemCommand.DrawChannel:
                case SystemCommand.DrawFibonacci:
                case SystemCommand.DrawLabel:
                case SystemCommand.DrawFibExtension:
                case SystemCommand.DrawRectangle:
                case SystemCommand.DrawGannFan:
                case SystemCommand.DrawRiskReward:
                case SystemCommand.DrawAnchoredVwap:
                case SystemCommand.DrawMeasure:
                case SystemCommand.DrawGannBox:
                case SystemCommand.DrawPitchfork:
                case SystemCommand.DrawAngleFib:
                {
                    string typeName = MapDrawingTypeToString(MapDrawCommandToType(command));
                    if (!string.IsNullOrEmpty(typeName))
                        _eventBus.Publish(new AddDrawingEvent(typeName));
                    break;
                }
            }
        }

        /// <summary>
        /// Alt+PageUp / Alt+PageDown — move to the next top-level PANE, which is to say the next
        /// Y axis down (or up) the chart.
        ///
        /// <para>
        /// This replaces a sub-pane jump that was scoped to ONE series, and the difference is the
        /// bug it fixes: the old walk built its pane list from <c>series.Components</c>, so with
        /// the cursor on the candles it announced "No sub-panes in Candles" and went nowhere,
        /// while the chart in front of the user had a volume pane and an oscillator pane below.
        /// The renderer groups by <see cref="ChartSeries.Pane"/> across the whole series list;
        /// navigation now reads the same structure from <see cref="ChartPaneModel"/>.
        /// </para>
        ///
        /// <para>
        /// CLAMPS at the ends, with a boundary earcon — it does not wrap. The five traversal keys
        /// disagreed about this: series navigation clamped while both pane walks wrapped, so the
        /// same press at the bottom of the chart either stopped or teleported you to the top
        /// depending on which key you had used to get there. Clamping is the half that is
        /// defensible without sight: "there is nothing below this" is orientation, and a silent
        /// jump from the bottom of the chart back to price is the opposite of it.
        /// </para>
        /// </summary>
        private void HandlePaneNavigation(int direction)
        {
            var state = _store.State;
            var panes = ChartPaneModel.Panes(state.ActiveSeries);
            if (panes.Count == 0) return;

            if (panes.Count == 1)
            {
                // One pane is not a boundary the user walked into, it is a chart with nothing to
                // move between — and the name of the only pane is the useful half of saying so.
                _eventBus.Publish(new FeedbackRequestEvent(
                    FeedbackType.Info,
                    $"{panes[0].DisplayName} pane only. No other panes on this chart.", true));
                return;
            }

            var focusedId = state.FocusedSeriesId ?? CoreSeriesIds.Candles;
            var focused = state.ActiveSeries.FirstOrDefault(x => x.Id == focusedId);
            string currentKey = focused != null ? ChartPaneModel.KeyOf(focused) : panes[0].Key;

            int currentIdx = 0;
            for (int i = 0; i < panes.Count; i++)
                if (string.Equals(panes[i].Key, currentKey, StringComparison.Ordinal)) { currentIdx = i; break; }

            int targetIdx = currentIdx + direction;
            if (targetIdx < 0 || targetIdx >= panes.Count)
            {
                // Same shape as NavigateY's boundary: an earcon, no words. The user pressed a key
                // that had nowhere to go, which is a different fact from the key not working.
                _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary, null, false));
                return;
            }

            var target = panes[targetIdx];
            if (target.Series.Count == 0) return;

            _store.Dispatch(new SelectSeriesAction(target.Series[0].Id));
            _store.Dispatch(new SelectComponentAction(0));
            _store.Dispatch(new SetInteractionContextAction(InteractionContext.Series));

            // The pane's NAME is carried by NavigationFeedbackManager's trailing orientation
            // clause, which is the only place that can tell a transition from a move inside a
            // pane. Announcing it here as well is the double-announcement bug this file has
            // already fixed once (see the note on the old sub-pane walk in git history).
            _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Navigation, null, true));
        }

        /// <summary>
        /// Ctrl+Up / Ctrl+Down — walk the components of the pane the cursor is in, ACROSS
        /// EVERY SERIES IN THE PANE.
        ///
        /// <para>
        /// Across series is the whole point: a walk scoped to one series was walking a
        /// structure that does not exist. On the Main pane it could reach the candles' components
        /// and never Price's, though both are drawn against the same axis, in the same band, one
        /// on top of the other.
        /// </para>
        ///
        /// <para>
        /// Clamps at both ends with a boundary earcon, matching pane and series navigation. It
        /// used to wrap, which meant three of the traversal keys wrapped and two clamped.
        /// </para>
        /// </summary>
        private void HandleIntraPaneNavigation(int direction)
        {
            var state = _store.State;
            var seriesId = state.FocusedSeriesId ?? CoreSeriesIds.Candles;
            var series = state.ActiveSeries.FirstOrDefault(s => s.Id == seriesId);
            if (series == null || series.Components.Count == 0) return;

            var pane = ChartPaneModel.Panes(state.ActiveSeries)
                .FirstOrDefault(p => string.Equals(p.Key, ChartPaneModel.KeyOf(series), StringComparison.Ordinal));
            if (pane == null) return;

            int focusedIdx = series.ClampComponent(state.FocusedComponentIndex);

            // (series id, component index) in visual order: series down the pane, components
            // down each series.
            var walk = new List<(string SeriesId, int Component)>();
            foreach (var s in pane.Series)
            {
                for (int i = 0; i < s.Components.Count; i++)
                {
                    walk.Add((s.Id, i));
                }
            }
            if (walk.Count == 0) return;

            int pos = walk.IndexOf((series.Id, focusedIdx));
            if (pos < 0) pos = 0;

            int newPos = pos + direction;
            if (newPos < 0 || newPos >= walk.Count)
            {
                _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary, null, false));
                return;
            }

            var (targetSeriesId, targetComponent) = walk[newPos];
            if (!string.Equals(targetSeriesId, series.Id, StringComparison.Ordinal))
                _store.Dispatch(new SelectSeriesAction(targetSeriesId));
            _store.Dispatch(new SelectComponentAction(targetComponent));
            _store.Dispatch(new SetInteractionContextAction(InteractionContext.Component));
            _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Navigation, "", true, IsYMove: true));
        }

        /// <summary>
        /// A chart type is a choice about price BARS. On a single-value analytics chart the
        /// price is already one line and there is nothing to restyle, so say why and change
        /// nothing — the same answer the hidden toolbar controls imply. Returns true when it
        /// refused, so the caller can skip its dispatch.
        /// </summary>
        private bool RefuseChartTypeOnSingleLine()
        {
            if (_store.State.CurrentDataShape == ProviderDataShape.Ohlcv) return false;
            _eventBus.Publish(new FeedbackRequestEvent(
                FeedbackType.Error,
                "This chart is already a single line; chart types are for price bars.",
                true, Channel: SpeechChannel.Interface));
            return true;
        }

        /// <summary>
        /// Choose a chart type by name (Go bar CANDLE / LINE / AREA and the Heikin-Ashi chart
        /// entry), including an honest "already" answer rather than a silent no-op when the
        /// requested type is the one on screen.
        /// </summary>
        /// <summary>The series the focus cycle visits: not candles a Line or Area chart does not draw.</summary>
        private List<ChartSeries> NavigableSeries()
        {
            var state = _store.State;
            return state.ActiveSeries.Where(s => ChartTypeFocus.IsNavigable(state, s)).ToList();
        }

        private void ShowChartType(PriceChartStyle style, bool heikinAshi)
        {
            if (RefuseChartTypeOnSingleLine()) return;

            var state = _store.State;
            bool already = heikinAshi
                ? state.IsHeikinAshi
                : !state.IsHeikinAshi && state.ChartStyle == style;
            if (already)
            {
                string what = heikinAshi ? "Heikin Ashi" : ChartTypeWords.Noun(style);
                string article = what is "area" or "HLC area" ? "an" : "a";
                _eventBus.Publish(new FeedbackRequestEvent(
                    FeedbackType.Info, $"Already {article} {what} chart.", true, Channel: SpeechChannel.Interface));
                return;
            }

            _store.Dispatch(new SetChartStyleAction(style, heikinAshi));
        }

        /// <summary>
        /// Choose one of the price-scale menu's rulers by name (Go bar REG / PCT / IDX),
        /// including an honest "already" answer and the unusable-base refusal. The log entry is
        /// still the ToggleLogScale toggle, and the store's single action keeps the pair
        /// (mode + log) consistent.
        ///
        /// <para>
        /// Percent and Indexed need a positive base — the first visible close. When there is no
        /// usable one the state stays Regular and the refusal says why, because an axis that
        /// silently relabels a zero base is arithmetic, not a reading. Analytics charts are NOT
        /// refused here: the select is gated like the log button, but the ruler applies to any
        /// series the way TradingView's does.
        /// </para>
        /// </summary>
        /// <summary>
        /// I: the price pane upside down, or back. Spoken here, at the key, and not from the
        /// state change: a restored tab and a tab switch set the same flag, and neither is the
        /// user turning the chart over. The sentence says what changes for the ear, because the
        /// pitch turns over with the picture and that is the part nobody can see.
        /// </summary>
        private void TogglePriceInvert()
        {
            bool inverted = !_store.State.IsPriceInverted;
            _store.Dispatch(new TogglePriceInvertAction());
            _eventBus.Publish(new FeedbackRequestEvent(
                FeedbackType.Info,
                inverted ? InvertedSentence : UprightSentence,
                true, Channel: SpeechChannel.Interface));
        }

        internal const string InvertedSentence =
            "Price pane inverted. Higher prices are drawn lower and sound lower; prices and directions are read as they are.";
        internal const string UprightSentence = "Price pane upright.";

        private void ShowPriceScale(PriceScaleMode mode, bool log)
        {
            var state = _store.State;

            bool already = log
                ? state.IsLogScale && state.ScaleMode == PriceScaleMode.Regular
                : !state.IsLogScale && state.ScaleMode == mode;
            if (already)
            {
                string sentence = log ? "Already a log scale." : mode switch
                {
                    PriceScaleMode.Percent => "Already a percent scale.",
                    PriceScaleMode.IndexedTo100 => "Already indexed to 100.",
                    _ => "Already a regular scale.",
                };
                _eventBus.Publish(new FeedbackRequestEvent(
                    FeedbackType.Info, sentence, true, Channel: SpeechChannel.Interface));
                return;
            }

            if (mode != PriceScaleMode.Regular)
            {
                double baseValue = ChartMath.ScaleBase(state);
                if (!ChartMath.BaseUsable(baseValue))
                {
                    string what = mode == PriceScaleMode.Percent ? "Percent scale" : "Indexed to 100";
                    _eventBus.Publish(new FeedbackRequestEvent(
                        FeedbackType.Error,
                        $"{what} needs a positive first close; showing the regular scale.",
                        true, Channel: SpeechChannel.Interface));
                    return;
                }
            }

            _store.Dispatch(new SetPriceScaleAction(mode, log));
        }

        /// <summary>
        /// Returns true for commands that should only fire while the chart element has
        /// keyboard focus. The complementary set — global commands — fire regardless of
        /// focus location so the user can drive the app from anywhere (open modals,
        /// toggle speech, change volume, switch tabs, save workspace, focus the chart
        /// itself via Ctrl+Alt+Shift+C, etc.).
        ///
        /// Per the Phase 5 keyboard-scope rule: F-keys are global EXCEPT Shift+F12 which
        /// binds to OpenProperties (chart-scoped because it operates on the focused
        /// series). Everything not bound to an F-key is chart-scoped.
        /// </summary>
        internal static bool IsChartScopedCommand(SystemCommand c)
        {
            // Navigation, viewport, playback, drawing — already covered by the existing
            // category helpers; reuse them directly.
            switch (c)
            {
                case SystemCommand.NavLeft:
                case SystemCommand.NavRight:
                case SystemCommand.NavUp:
                case SystemCommand.NavDown:
                case SystemCommand.NavHome:
                case SystemCommand.NavEnd:
                case SystemCommand.NavPageUp:
                case SystemCommand.NavPageDown:
                case SystemCommand.NavLeftJump:
                case SystemCommand.NavRightJump:
                // Bare comma and period MUST be chart-scoped: they are ordinary printable
                // characters, and a global binding would swallow them inside every text box in
                // the application.
                case SystemCommand.NavPatternPrev:
                case SystemCommand.NavPatternNext:
                case SystemCommand.CyclePatternFocus:
                case SystemCommand.ClearPatternFocus:
                // Apostrophe / Shift+apostrophe are printable characters too, and mean nothing
                // without the chart's own bars; global bindings would swallow them in every
                // text box.
                case SystemCommand.NavEventNext:
                case SystemCommand.NavEventPrev:
                // Period / Shift+period, for the same reason.
                case SystemCommand.NavHeadlineNext:
                case SystemCommand.NavHeadlinePrev:
                // Quick trade is chart-scoped: the stop and the limit both come from the bar
                // under the cursor, so these mean nothing without chart focus — and Shift+Enter
                // must stay available to every form control in the application.
                case SystemCommand.QuickArmRisk1:
                case SystemCommand.QuickArmRisk2:
                case SystemCommand.QuickArmRisk3:
                case SystemCommand.QuickSetStop:
                case SystemCommand.QuickPlaceLimit:
                case SystemCommand.QuickPlaceMarket:
                case SystemCommand.QuickDisarm:
                case SystemCommand.QuickArmStatus:
                case SystemCommand.JumpToLatest:
                case SystemCommand.NavPaneNext:
                case SystemCommand.NavPanePrev:
                case SystemCommand.NavComponentInPaneNext:
                case SystemCommand.NavComponentInPanePrev:
                case SystemCommand.SelectNextSeries:
                case SystemCommand.SelectPrevSeries:
                case SystemCommand.ZoomIn:
                case SystemCommand.ZoomOut:
                case SystemCommand.PanLeft:
                case SystemCommand.PanRight:
                case SystemCommand.GranularityUp:
                case SystemCommand.GranularityDown:
                case SystemCommand.PlayChart:
                case SystemCommand.PlaySeries:
                case SystemCommand.PlayComponent:
                case SystemCommand.PlayPause:
                case SystemCommand.PlayStop:
                case SystemCommand.PlaySpeedUp:
                case SystemCommand.PlaySpeedDown:
                case SystemCommand.ToggleHeikinAshi:
                case SystemCommand.ShowCandleChart:
                case SystemCommand.ShowHeikinAshiChart:
                case SystemCommand.ShowLineChart:
                case SystemCommand.ShowAreaChart:
                case SystemCommand.ShowRenkoChart:
                case SystemCommand.ShowBrickSettings:
                case SystemCommand.ShowRangeBarsChart:
                case SystemCommand.ShowLineBreakChart:
                case SystemCommand.ShowKagiChart:
                case SystemCommand.ShowPointFigureChart:
                case SystemCommand.ShowBarsChart:
                case SystemCommand.ShowHollowCandleChart:
                case SystemCommand.ShowBaselineChart:
                case SystemCommand.ShowHighLowChart:
                case SystemCommand.ShowHlcAreaChart:
                case SystemCommand.ShowVolumeCandleChart:
                case SystemCommand.ShowRegularScale:
                case SystemCommand.ShowPercentScale:
                case SystemCommand.ShowIndexedScale:
                case SystemCommand.ToggleLogScale:
                case SystemCommand.TogglePriceInvert:
                case SystemCommand.ToggleHeatmap:
                case SystemCommand.ToggleIndicatorVisibility:
                case SystemCommand.ToggleIndicatorAudio:
                case SystemCommand.ToggleNarration:
                case SystemCommand.AddReferenceLevel:
                case SystemCommand.OpenProperties:        // Shift+F12 — the F-key exception
                case SystemCommand.RemoveSelectedSeries:
                // Undo/redo are chart-scoped for the same reason Delete is: they act on the
                // chart's own edits, and Ctrl+Z must stay available to every text box in the
                // application when the chart does not have focus.
                case SystemCommand.UndoChartEdit:
                case SystemCommand.RedoChartEdit:
                case SystemCommand.NudgeAnchorEarlier:
                case SystemCommand.NudgeAnchorLater:
                case SystemCommand.NudgeAnchorUp:
                case SystemCommand.NudgeAnchorDown:
                case SystemCommand.CycleDrawingAnchor:
                case SystemCommand.SnapAnchorToBar:
                case SystemCommand.DetailedPointSummary:
                case SystemCommand.CancelDrawing:
                case SystemCommand.ConfirmCoordinateEntry:
                case SystemCommand.OpenDrawingContextMenu:
                case SystemCommand.DrawTrend:
                case SystemCommand.DrawHorizontal:
                case SystemCommand.DrawVertical:
                case SystemCommand.DrawChannel:
                case SystemCommand.DrawFibonacci:
                case SystemCommand.DrawLabel:
                case SystemCommand.DrawFibExtension:
                case SystemCommand.DrawRectangle:
                case SystemCommand.DrawGannFan:
                case SystemCommand.DrawRiskReward:
                case SystemCommand.DrawAnchoredVwap:
                case SystemCommand.DrawMeasure:
                case SystemCommand.DrawGannBox:
                case SystemCommand.DrawPitchfork:
                case SystemCommand.DrawAngleFib:
                    return true;

                // Everything else (modal opens, accessibility toggles, volume, tabs,
                // workspace, ContextSummary, ChartFocus, data-source changes, None)
                // is global.
                default:
                    return false;
            }
        }

        /// <summary>The six keyboard-nudge chords. Listed so an empty chart answers them with
        /// "No chart loaded." like a navigation key, rather than the silence every other chart
        /// edit gets — to a speech user silence and an unbound key are the same thing.</summary>
        private static bool IsAnchorNudgeCommand(SystemCommand c) => c is
            SystemCommand.NudgeAnchorEarlier or SystemCommand.NudgeAnchorLater or
            SystemCommand.NudgeAnchorUp or SystemCommand.NudgeAnchorDown or
            SystemCommand.CycleDrawingAnchor or SystemCommand.SnapAnchorToBar;

        /// <summary>The <c>data-modal-name</c> of the one dialog the nudge works under.</summary>
        internal const string ObjectTreeModalName = "Object tree";

        /// <summary>
        /// Whether the nudge may run with this modal on top of the stack. A decision on the top
        /// modal's NAME, not a blanket flag — the first use of the ordered modal stack to draw a
        /// distinction rather than to close things in order. The tree is a focus-and-inspection
        /// dialog: nudging the chart under it changes nothing the tree shows as an editable value.
        /// </summary>
        internal static bool NudgeAllowedUnder(string? topModalName) =>
            string.Equals(topModalName, ObjectTreeModalName, StringComparison.OrdinalIgnoreCase);

        // Which refusal has already been SPOKEN for the current situation. A held chord
        // arrives at ~15 accepted presses a second; the boundary earcon answers every one of
        // them and the sentence is spoken once, then not again until the situation changes —
        // the chart gains or loses focus, or the modal stack changes. Without this the refusal
        // would be the narrator's eight-utterances-per-scan flood in a new place.
        private string? _spokenNudgeRefusal;

        /// <summary>
        /// Boundary tier, never Error. The key was understood and cannot act right now, which is
        /// the definition of a boundary; Error would speak on the channel F2 cannot mute, and a
        /// user working in silence who leans on the chord with focus in the toolbar would get an
        /// unmutable sentence fifteen times a second. Boundary rides Manual, which F2 silences.
        /// </summary>
        private void RefuseNudge(string situation, string sentence)
        {
            bool first = _spokenNudgeRefusal != situation;
            _spokenNudgeRefusal = situation;
            // A Boundary with a message speaks it and plays the earcon; with null it is the
            // earcon alone — the viewport-edge idiom the feedback coordinator already has.
            _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary, first ? sentence : null, true));
        }

        private ChartSeries? FocusedSeries()
        {
            var state = _store.State;
            return state.ActiveSeries.FirstOrDefault(s => s.Id == state.FocusedSeriesId);
        }

        /// <summary>"LabelText" → "Label Text": a CamelCase modal name is one word to a
        /// synthesiser. Names that already contain spaces pass through unchanged.</summary>
        internal static string SpokenModalName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "a dialog";
            return System.Text.RegularExpressions.Regex.Replace(name, @"(?<=[a-z])(?=[A-Z])", " ");
        }

        private bool IsNavigationCommand(SystemCommand c)
        {
            return c >= SystemCommand.NavLeft && c <= SystemCommand.GranularityDown;
        }

        private bool IsPlaybackCommand(SystemCommand c)
        {
            return c >= SystemCommand.PlayChart && c <= SystemCommand.PlaySpeedDown;
        }

        private static DrawingType MapDrawCommandToType(SystemCommand c) => c switch
        {
            SystemCommand.DrawTrend        => DrawingType.TrendLine,
            SystemCommand.DrawHorizontal   => DrawingType.HorizontalLine,
            SystemCommand.DrawVertical     => DrawingType.VerticalLine,
            SystemCommand.DrawChannel      => DrawingType.Channel,
            SystemCommand.DrawFibonacci    => DrawingType.FibRetracement,
            SystemCommand.DrawLabel        => DrawingType.TextLabel,
            SystemCommand.DrawFibExtension => DrawingType.FibExtension,
            SystemCommand.DrawRectangle    => DrawingType.Rectangle,
            SystemCommand.DrawGannFan      => DrawingType.GannFan,
            SystemCommand.DrawRiskReward   => DrawingType.RiskReward,
            SystemCommand.DrawAnchoredVwap => DrawingType.AnchoredVwap,
            SystemCommand.DrawMeasure      => DrawingType.MeasureTool,
            SystemCommand.DrawGannBox      => DrawingType.GannBox,
            SystemCommand.DrawPitchfork    => DrawingType.AndrewsPitchfork,
            SystemCommand.DrawAngleFib     => DrawingType.AngleFib,
            _                              => DrawingType.None
        };

        private static string MapDrawingTypeToString(DrawingType t) => t switch
        {
            DrawingType.TrendLine        => "TrendLine",
            DrawingType.HorizontalLine   => "Horizontal",
            DrawingType.VerticalLine     => "Vertical",
            DrawingType.Channel          => "Channel",
            DrawingType.FibRetracement   => "FibRetracement",
            DrawingType.TextLabel        => "TextLabel",
            DrawingType.FibExtension     => "FibExtension",
            DrawingType.Rectangle        => "Rectangle",
            DrawingType.GannFan          => "GannFan",
            DrawingType.RiskReward       => "RiskReward",
            DrawingType.AnchoredVwap     => "AnchoredVwap",
            DrawingType.MeasureTool      => "Measure",
            DrawingType.GannBox          => "GannBox",
            DrawingType.AndrewsPitchfork => "Pitchfork",
            DrawingType.AngleFib         => "AngleFib",
            _                            => string.Empty
        };

        private string MapCommandToNavString(SystemCommand c)
        {
            return c switch
            {
                SystemCommand.NavLeft => "NAV_LEFT",
                SystemCommand.NavRight => "NAV_RIGHT",
                SystemCommand.NavUp => "NAV_COMP_UP",
                SystemCommand.NavDown => "NAV_COMP_DOWN",
                SystemCommand.NavHome => "NAV_HOME",
                SystemCommand.NavEnd => "NAV_END",
                SystemCommand.NavPageUp => "NAV_SERIES_PREV",
                SystemCommand.NavPageDown => "NAV_SERIES_NEXT",
                SystemCommand.ZoomIn => "VIEW_ZOOM_IN",
                SystemCommand.ZoomOut => "VIEW_ZOOM_OUT",
                SystemCommand.PanLeft => "VIEW_PAN_LEFT",
                SystemCommand.PanRight => "VIEW_PAN_RIGHT",
                SystemCommand.JumpToLatest => "NAV_LIVE",
                SystemCommand.GranularityUp => "VIEW_GRAN_UP",
                SystemCommand.GranularityDown => "VIEW_GRAN_DOWN",
                _ => string.Empty
            };
        }

        private void HandlePlayback(SystemCommand command)
        {
            switch (command)
            {
                case SystemCommand.PlayChart:
                    TogglePlayback(PlaybackScope.Chart);
                    break;
                case SystemCommand.PlaySeries:
                    TogglePlayback(PlaybackScope.Series);
                    break;
                case SystemCommand.PlayComponent:
                    TogglePlayback(PlaybackScope.Component);
                    break;
                // Ctrl+Space and Shift+Escape with nothing playing used to be silent keys —
                // and Ctrl+Space was worse than silent: TogglePauseAction flipped IsPaused with
                // IsPlaying false, so the NEXT Space read as a stop and was silent too. Two dead
                // presses in a row on the feature that had just learned to speak.
                case SystemCommand.PlayPause:
                    if (!_store.State.IsPlaying)
                    {
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary, NothingIsPlaying, true));
                        break;
                    }
                    _store.Dispatch(new TogglePauseAction());
                    break;
                case SystemCommand.PlayStop:
                    if (!_store.State.IsPlaying)
                    {
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary, NothingIsPlaying, true));
                        break;
                    }
                    _store.Dispatch(new SetPlaybackAction(false, _store.State.PlaybackScope));
                    break;
                case SystemCommand.PlaySpeedUp:
                    _store.Dispatch(new AdjustPlaybackSpeedAction(0.1f));
                    break;
                case SystemCommand.PlaySpeedDown:
                    _store.Dispatch(new AdjustPlaybackSpeedAction(-0.1f));
                    break;
            }
        }

        internal const string NothingIsPlaying = "Nothing is playing.";

        private void Say(string text)
            => _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Info, text, true, Channel: SpeechChannel.Interface));

        /// <summary>
        /// Off when on (remembering the level), else back to the remembered level. The Settings
        /// dialog keeps its four levels; the chord only switches between Off and the last one.
        /// </summary>
        private static string NextLevel(string current, ref string beforeOff)
        {
            var level = MarketEvents.MarketEventLevels.Parse(current);
            if (level == MarketEvents.MarketEventLevel.Off) return beforeOff;
            beforeOff = MarketEvents.MarketEventLevels.ToSetting(level);
            return MarketEvents.MarketEventLevels.Off;
        }

        private static string LevelWords(string setting)
        {
            var level = MarketEvents.MarketEventLevels.Parse(setting);
            return level == MarketEvents.MarketEventLevel.Off
                ? "off."
                : "on, " + MarketEvents.MarketEventLevels.Label(level).ToLowerInvariant() + ".";
        }

        private void TogglePlayback(PlaybackScope scope)
        {
            // Second press always stops, regardless of scope match or pause state.
            // Ctrl+Space is the explicit pause/resume key; plain Space/Shift+Space/Ctrl+Shift+Space
            // are start-or-stop toggles with no intermediate hanging state.
            if (_store.State.IsPlaying || _store.State.IsPaused)
            {
                _store.Dispatch(new SetPlaybackAction(false, scope));
                return;
            }

            // Refuse BEFORE dispatching when nothing would play. The orchestrator used to
            // discover this on its own and return without a sound, leaving IsPlaying true in
            // the store: the coordinator's playback gate stayed engaged, every navigation key
            // went quiet, and the next Space "stopped" a playback that had never started. Now
            // that a start is announced, dispatching first would also say "Playing chart"
            // over silence. Boundary, like the other "why did that key do nothing" messages.
            var plan = Audio.PlaybackPlan.Resolve(_store.State, scope);
            if (!plan.IsPlayable)
            {
                _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Boundary,
                    plan.RefusalReason ?? Audio.PlaybackPlan.NoSeriesReason, true));
                return;
            }

            _store.Dispatch(new SetPlaybackAction(true, scope));
        }
    }
}