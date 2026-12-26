using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Trading;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Core.Services.MarketEvents;

namespace AccessibleTrader.Core.Models
{
    // ── Playback ─────────────────────────────────────────────────────────────
    public record PlaybackCommand(string Command, string Scope = "CHART", int StartIndex = -1); // "Play", "Stop", "Toggle"

    // ── Audio / Sonification ──────────────────────────────────────────────────
    public record VolumeChangeEvent(string Scope, float Delta); // Scope: "CHART", "SERIES", "COMPONENT"
    public record ToggleMuteEvent(string Scope = "AUTO", string? SeriesId = null);
    public record ToggleHideEvent(string Scope = "AUTO", string? SeriesId = null);

    /// <summary>
    /// N — narrate this, where "this" is the focused component or the focused series depending
    /// on which the user last moved through. Same shape and the same resolution rule as
    /// <see cref="ToggleMuteEvent"/> and <see cref="ToggleHideEvent"/>, which is the point:
    /// hide, mute and narrate are the three switches on a chart object, and before 2026-09-04
    /// two of them were a letter and the third was a four-key chord and series-only.
    /// </summary>
    public record ToggleNarrationEvent(string Scope = "AUTO", string? SeriesId = null);

    // ── Tools ─────────────────────────────────────────────────────────────────
    public enum ToolType { Heatmap, VolumeProfile, MarketProfile }
    public record ToggleToolEvent(ToolType Tool);

    // ── Data / State ──────────────────────────────────────────────────────────
    public record RequestHistoryEvent();
    public record DeactivateEvent();
    public record SeriesStateChangedEvent(string Name, bool IsVisible, bool IsMuted);
    /// <summary>A sentence to speak. <paramref name="Channel"/> names its mute tier; null means
    /// <see cref="Services.Accessibility.SpeechChannel.Chart"/>, which F2 silences, so anything
    /// said OUTSIDE the chart names <see cref="Services.Accessibility.SpeechChannel.Interface"/>.</summary>
    public record AnnouncementEvent(string Message, bool Interrupt = true,
        Services.Accessibility.SpeechChannel? Channel = null);

    public enum FeedbackType { Navigation, SeriesSelection, ComponentSelection, PointFocus, Error, Alert, Info, StateChange, VolumeChange, ViewportChange, Boundary }
    public record FeedbackRequestEvent(
        FeedbackType Type,
        string? Message = null,
        bool Interrupt = true,
        bool IsUserInitiated = true,
        bool IncludeSonification = true,
        bool IsXMove = false,
        bool IsYMove = false,
        bool IsJump = false,
        // Overrides the mute tier this message's Type would otherwise get.
        //
        // Every publisher used to inherit its channel from its FeedbackType, and for the
        // chart that is right: a zoom readout is Manual because zooming is something you
        // asked for. It is wrong for the one dialog that spends money. The live-order
        // review and the placement outcome were published as StateChange and Info, both
        // of which land on Manual — the tier F2 silences — while a REJECTION rode Error
        // to Critical and could not be silenced. So with speech off the terminal spoke
        // every refusal and no confirmation, and the pre-submit readback for a real-money
        // order said nothing at all.
        //
        // SpeechChannel.OrderEvent already exists for exactly this ("the one feedback you
        // never miss", FeedbackRouters.cs) and every ASYNCHRONOUS order outcome — fill,
        // partial, stop, take-profit, reject, cancel, expiry, replace — already uses it.
        // The synchronous ones could not reach it because this record had no way to say so.
        // Null keeps the Type's own default, so nothing that does not opt in changes.
        Services.Accessibility.SpeechChannel? Channel = null);

    /// <summary>
    /// Shift+F1 — "where am I?". Published by <see cref="Services.Input.CommandDispatcher"/>;
    /// <c>AccessibilityFeedbackCoordinator</c> composes the sentence and speaks it.
    ///
    /// <para><b>Why this is its own event.</b> It used to be
    /// <c>FeedbackRequestEvent(FeedbackType.Info, "CONTEXT_SUMMARY")</c> — a machine sentinel
    /// travelling in the field every other publisher fills with a sentence meant for a human.
    /// The coordinator recognised the token and swapped it for the real summary, but it was not
    /// the only subscriber: <c>StatusBar</c> mirrors <c>ev.Message</c> into the visible strip,
    /// so Shift+F1 PRINTED "CONTEXT_SUMMARY" and — while that strip was still a live region —
    /// a screen reader SPOKE it, which is what Cody heard as "feedback, context summary".
    ///
    /// A sentinel in a message field is only safe while exactly one subscriber exists, and a
    /// bus does not work that way. The rule this record exists to enforce:
    /// <b><see cref="FeedbackRequestEvent.Message"/> is always prose that may be spoken and
    /// displayed verbatim</b> — anything else is a different event.
    /// <c>FeedbackMessageIsProseTests</c> scans for regressions.</para>
    /// </summary>
    public record ContextSummaryRequestEvent();

    public record ChartFocusEvent();

    /// <summary>
    /// Asks <c>ChartArea</c> to programmatically move
    /// keyboard focus to the chart element. Published by <see cref="Services.Input.CommandDispatcher"/>
    /// when the user presses Ctrl+Alt+Shift+C, and by <c>ModalBase.CloseModal</c>
    /// to return focus to the chart after every modal closes. ChartArea responds by
    /// invoking <c>accessibleTrader.focusElement("chart-interact-zone")</c> via JS;
    /// the resulting native focus event then fires <see cref="ChartFocusEvent"/> as a
    /// side effect, which is what flips the chart-active gate in CommandDispatcher.
    /// </summary>
    public record RequestChartFocusEvent();

    /// <summary>Alt+Z, or the Focus mode button: hide every band but the chart and the status line, or bring them back.</summary>
    public record ToggleFocusModeEvent();
    /// <summary>Published by the shell after it flips, so the status bar can show the way back.</summary>
    public record FocusModeChangedEvent(bool On);

    /// <summary>
    /// Published when the user presses Ctrl+Alt+Shift+T (FocusTabBar). Asks the
    /// workspace <c>TabBar</c> to move keyboard focus onto the tab switcher bar so
    /// it can be operated with the arrow keys / Home / End / number row / Delete.
    /// Web-safe because Ctrl+Tab and Ctrl+Number are reserved by the browser; this
    /// three-modifier chord is not. The TabBar responds by JS-focusing its
    /// <c>workspace-tabbar</c> container (a no-op when only one tab is open).
    /// </summary>
    public record FocusTabBarEvent();

    /// <summary>
    /// Asks the toolbar to put keyboard focus on one of its controls: Alt+C the Chart type
    /// list, Alt+L the Price scale list. <paramref name="ElementId"/> is the control's id;
    /// <paramref name="Name"/> is what to say when the control is not there to focus.
    /// </summary>
    public record FocusToolbarControlEvent(string ElementId, string Name);

    public record RedrawEvent();

    /// <summary>
    /// Paint the chart again, and nothing else. <see cref="RedrawEvent"/> also means "the
    /// indicators were recalculated": AutoNarrationService scans on it and speaks a bar close it
    /// was holding, so publishing it for a mere picture change (a headline marker arriving) could
    /// speak a close before its indicators had caught up. Only the two canvases listen to this.
    /// </summary>
    public record ChartRepaintEvent();
    public record ConnectionStatusEvent(string Provider, ConnectionState State, string Message);

    /// <summary>Fired when a navigation key (arrow) is released so the audio engine can stop the sustaining voice.</summary>
    public record NavKeyReleasedEvent();

    // ── UI Commands ───────────────────────────────────────────────────────────
    /// <summary>
    /// Opens the Settings dialog, optionally on a named tab.
    ///
    /// <para>
    /// The tab exists because Shift+F4 is documented as "open braille display settings" and
    /// published a bare open, landing on General — which happened to be right only because the
    /// braille checkbox lived there, and told the user nothing about where it had put them. A
    /// shortcut that names a destination should reach it.
    /// </para>
    ///
    /// <para>
    /// Null means "wherever the dialog opens by default". An unknown or unavailable tab name is
    /// not an error: the dialog falls back to General rather than showing an empty panel.
    /// </para>
    /// </summary>
    public record OpenSettingsEvent(string? Tab = null, string? ControlId = null);
    /// <summary>Alt+T, a chart-menu limit order with the ticket prefilled, or a typed money
    /// command. Every form only FILLS IN the ticket: it never places, closes or arms anything.
    /// <paramref name="Quantity"/> and <paramref name="Market"/> are the typed BUY/SELL ticket
    /// fields; <paramref name="Flat"/> asks the dashboard to find the chart symbol's open
    /// position and focus its row.</summary>
    public record OpenTradingDashboardEvent(
        string? Side = null,
        double? LimitPrice = null,
        double? Quantity = null,
        bool Market = false,
        bool Flat = false);
    public record OpenObjectTreeEvent();

    /// <summary>Alt+I. Carries nothing: the dossier reads the ACTIVE chart's identity, so there is
    /// no second symbol selection to drift out of sync with what the user is looking at.</summary>
    public record OpenAssetDossierEvent();
    public record OpenHelpEvent();
    public record OpenApiKeysEvent();

    /// <summary>
    /// An API key was saved, activated or removed.
    ///
    /// <para>
    /// Raised so the market cascade can recompute. Adding a key configures the
    /// provider, but the symbol list had already been filled with the "API key
    /// required" sentinel and nothing recomputed it — so the dropdown went on
    /// telling the user to add a key they had just added, and the only way out was
    /// to restart the app.
    /// </para>
    /// </summary>
    public record ApiKeysChangedEvent(string Provider);

    /// <summary>
    /// The data service has loaded its plugins and configured stored keys, so
    /// <c>IDataService.GetProviderAsync</c> answers for real from now on. Before this it
    /// answers null for every name. Published once per app start by <c>AppStartupService</c>;
    /// anything that asked a provider-shaped question earlier (the toolbar's Deposit, Withdraw
    /// and Order book gates) should ask again on it.
    /// </summary>
    public record ProvidersReadyEvent();

    /// <summary>
    /// Open the deposit-address dialog. Only ever raised for a provider that
    /// implements <c>IWalletProvider</c>; equity brokers have no wallet and the
    /// button that raises this is absent for them.
    /// </summary>
    public record OpenWalletEvent();

    /// <summary>
    /// Open the withdrawal dialog. Only ever raised when
    /// <c>WithdrawalService.CanWithdrawAsync</c> is true — the provider implements
    /// <c>IWithdrawalProvider</c> AND a withdrawal-enabled key profile exists. The
    /// button that raises this is absent otherwise, so the dialog never opens onto
    /// a refusal it could have predicted.
    /// </summary>
    public record OpenWithdrawEvent();
    public record OpenOrderBookEvent();
    public record OpenAddIndicatorEvent();
    public record OpenDrawingToolsEvent();
    public record OpenPropertiesEvent(string? SeriesId = null);
    public record DeleteSeriesEvent(string? SeriesId = null);
    /// <summary>Remove every drawing on the active chart as one undoable edit. Drawings only;
    /// indicators, the price series and annotations that are not drawings stay.</summary>
    public record RemoveAllDrawingsEvent();
    /// <summary>Ctrl+Z — reverse the last recorded chart edit.</summary>
    public record UndoChartEditEvent();
    /// <summary>Ctrl+Y — re-apply the last undone chart edit.</summary>
    public record RedoChartEditEvent();
    public record AddDrawingEvent(string DrawingType);
    public record CancelDrawingEvent();

    /// <summary>Which way a drawing anchor is being nudged from the keyboard.</summary>
    public enum AnchorNudgeDirection { Earlier, Later, Up, Down }
    /// <summary>Shift+Arrow — move the focused drawing's selected anchor one step.
    /// Handled by <see cref="Services.Accessibility.DrawingInteractionManager"/>.</summary>
    public record NudgeDrawingAnchorEvent(AnchorNudgeDirection Direction);
    /// <summary>Ctrl+Alt+Shift+G — select the next anchor of the focused drawing.</summary>
    public record CycleDrawingAnchorEvent();
    /// <summary>Ctrl+Alt+Shift+B — snap the selected anchor's price to its bar's OHLC.</summary>
    public record SnapDrawingAnchorEvent();
    /// <summary>Place the next anchor of the in-progress drawing at the current cursor
    /// bar — lets a touch-only user complete a multi-point drawing without a keyboard.</summary>
    public record PlaceDrawingAnchorEvent();
    /// <summary>
    /// Fired by <see cref="Services.Accessibility.DrawingInteractionManager"/> when a right-click lands
    /// on an existing drawing's anchor handle. <c>DrawingContextMenu</c>
    /// subscribes and shows a floating menu anchored at <paramref name="ViewportX"/> /
    /// <paramref name="ViewportY"/> (CSS pixels, relative to the chart-interact-zone element).
    /// </summary>
    public record OpenDrawingContextMenuEvent(string SeriesId, double ViewportX, double ViewportY);
    /// <summary>
    /// Fired when a right-click on the chart does NOT land on a drawing anchor: the
    /// chart-level context menu (play from here, jump to latest, crosshair toggle, and
    /// a per-series action list — deliberately requiring no pixel-precise pointing).
    /// <paramref name="ViewportX"/>/<paramref name="ViewportY"/> are CSS pixels relative
    /// to the chart-interact-zone (NaN/NaN = keyboard origin, self-positions centrally);
    /// <paramref name="BarIndex"/> is the bar under the cursor, or -1 in the empty
    /// right margin (keyboard origin passes the current cursor index).
    /// </summary>
    public record OpenChartContextMenuEvent(
        double ViewportX, double ViewportY, int BarIndex,
        string? HitSeriesId = null, int HitComponentIndex = -1,
        double ViewportHeight = double.NaN);
    /// <summary>
    /// Published by <see cref="Services.Accessibility.EarconService"/> whenever an earcon
    /// actually plays (after the enable + throttle gates), so a visual channel can
    /// mirror the audio one for deaf/hard-of-hearing users.
    /// <c>VisualEarconOverlay</c> subscribes and — only
    /// when the opt-in "visual earcons" setting is on — shows a brief, single-fade
    /// badge (no strobing; WCAG 2.3.1 stays satisfied by design).
    /// <paramref name="Label"/> is the human-readable event name ("Order filled");
    /// <paramref name="Tone"/> is "positive" | "negative" | "alert" | "neutral" and
    /// drives the badge accent (blue/orange — colorblind-safe by default).
    /// </summary>
    public record EarconVisualEvent(string Label, string Tone);
    /// <summary>Settings changed the touch-bar visibility mode ("auto"/"show"/"hide") —
    /// TouchNavBar re-evaluates immediately, no modal close or restart needed.</summary>
    public record TouchNavBarModeChangedEvent(string Mode);
    /// <summary>A series was added or changed and needs a full recalculation. AnnounceAs, when set,
    /// is the name to speak once that recalculation is in ("{name} recalculated.", or the stop
    /// sentence if the script stopped): Apply on a Pine Script's inputs sets it.</summary>
    public record IndicatorUpdatedEvent(string? SeriesId = null, string? AnnounceAs = null);

    public record AppErrorEvent(
        ErrorSeverity Severity,
        ErrorCategory Category,
        string Message,
        string Source,
        Exception? Exception = null,
        bool IsDuplicate = false
    );

    /// <summary>
    /// A Pine script called <c>alert()</c> on a live chart and its frequency let it through
    /// (<c>PineIndicatorProvider</c>). <see cref="IndicatorCode"/> is the script's indicator code,
    /// <see cref="Identity"/> the chart it ran on. Nothing is said until an alert on
    /// <see cref="AccessibleTrader.Sdk.Alerts.AlertCondition.CallsAlert"/> picks it up.
    /// </summary>
    /// <summary>A Pine script's alert() call that reaches the user. <paramref name="Repeats"/>: the
    /// calls with the same message that were not said since it was last said (freq_all spacing).</summary>
    public record PineAlertCallEvent(string IndicatorCode, ChartIdentity Identity, string Message, DateTime BarTimeUtc, int Repeats = 0);

    public record AlertFiredEvent(AlertFired Alert)
    {
        /// <summary>The symbol the alert fired against (from <see cref="AlertFired.Symbol"/>),
        /// surfaced on the event for delivery payloads + per-asset webhook routing.</summary>
        public string? Symbol => Alert.Symbol;
    }

    /// <summary>
    /// One live market-event notice — "CPI in 15 minutes", "CPI out. ...", or the figure.
    /// Published by <c>MarketEventLiveNotices</c>; spoken on the Event tier (Shift+F2 mutes it)
    /// by <c>AccessibilityFeedbackCoordinator</c>, with the same bell, and toasted by the desktop
    /// head only when its window is hidden. <see cref="EventId"/> is the event's own id, so a
    /// subscriber can find the record again without parsing the sentence.
    /// </summary>
    public record MarketEventNoticeEvent(
        string Text,
        MarketEventImportance Importance,
        string EventId,
        // Countdowns are not changes; a read-out and a figure are. The default keeps every
        // existing construction (and every test that builds one by hand) meaning read-out.
        Services.MarketEvents.MarketEventNoticeKind Kind = Services.MarketEvents.MarketEventNoticeKind.ReadOut);

    /// <summary>
    /// One live headline about a symbol the trader touches — an open chart or a held position.
    /// Stage 1 publishes SEC filings only (<c>EdgarHeadlineLiveNotices</c>). Spoken on the Event
    /// tier like a market-event notice (Shift+F2 mutes it) with its own sound, toasted only while
    /// the window is hidden, and kept in the change log under News. <see cref="Id"/> is stable
    /// per headline ("edgar|accession") so two producers make one change-log entry.
    /// </summary>
    public record HeadlineEvent(
        string Text,
        MarketEventImportance Importance,
        string Id,
        string Symbol);

    // ── UI Modal Events ───────────────────────────────────────────────────────
    /// <summary>Alt+J opens the empty form. Optional fields let the chart menu open it with a
    /// price alert at the clicked value, or an indicator alert on a named series/component.</summary>
    public record OpenAlertsEvent(
        AlertTarget? Target = null,
        string? SeriesId = null,
        string? ComponentName = null,
        double? Value = null);
    public record OpenStrategiesEvent();
    /// <summary>Alt+Comma opens the custom scripts panel. Tab "pine" selects the Pine tab and
    /// focuses the Pine source field; null opens the first or last-used tab.</summary>
    public record OpenCustomScriptsEvent(string? Tab = null);
    public record OpenSoundDesignerEvent();
    public record OpenAIAnalystEvent();
    public record OpenSaveWorkspaceEvent();
    public record OpenLoadWorkspaceEvent();
    public record OpenSaveIndicatorTemplateEvent();
    public record OpenApplyIndicatorTemplateEvent();
    /// <summary>Opens the chart-type settings dialog (Renko's box, today).</summary>
    public record OpenChartTypeSettingsEvent();
    public record OpenMyDataEvent();
    /// <summary>Alt+M — open the market-watch modal (watchlist management + screener).</summary>
    public record OpenWatchlistEvent();
    /// <summary>Alt+R — open the respect report (ranked levels and moving averages).</summary>
    public record OpenLevelReportEvent();

    /// <summary>Opens Script drawings (Alt+Y): the Pine scripts' labels, lines, boxes, polylines and tables. Tables
    /// true (Ctrl+Alt+T) opens it on its Tables tab.</summary>
    public record OpenScriptDrawingsEvent(bool Tables = false);

    /// <summary>
    /// How the theme editor opens. Three verbs, decided by Cody for the 2026-09-03 settings
    /// restructure, because "New theme" and "Customise…" had left it unclear whether a change
    /// edited the theme in use or made a copy of it.
    /// </summary>
    public enum ThemeEditorMode
    {
        /// <summary>A raw theme from a safe scheme — black chart, green rising, red falling.</summary>
        New,
        /// <summary>A copy of the selected theme (built-in or custom) as a new, renameable user theme.</summary>
        Clone,
        /// <summary>The selected CUSTOM theme, in place: same id, Save replaces it.</summary>
        Edit,
    }

    /// <summary>
    /// Opens the theme editor. <see cref="Mode"/> says what the editor is for; <see cref="PresetId"/>
    /// names the custom theme being edited or cloned, and <see cref="BaseTheme"/> the built-in being
    /// cloned (null means the one in use). With no arguments — the modal catalog's cold open — it
    /// clones the theme on screen, which is what "Customise" used to do.
    /// </summary>
    public record OpenThemeEditorEvent(
        string? PresetId = null,
        ThemeEditorMode Mode = ThemeEditorMode.Clone,
        AccessibleTrader.Sdk.Enums.ThemeType? BaseTheme = null);

    /// <summary>Asks the UI to collect the text for a Text Label that has just been placed.</summary>
    public record PromptForLabelTextEvent(string SeriesId);

    /// <summary>Carries the text back, or an empty string when the user cancelled.</summary>
    public record LabelTextEnteredEvent(string SeriesId, string Text);

    /// <summary>Bar-replay transport verbs.</summary>
    public enum ReplayCommand { Toggle, StepForward, StepBack, PlayPause }

    /// <summary>
    /// One-shot replay transport command. Goes over the EventBus rather than a direct call so
    /// <c>CommandDispatcher</c> keeps no dependency on the replay service — the same routing
    /// rule every other keyboard-driven feature follows.
    /// </summary>
    public record ReplayCommandEvent(ReplayCommand Command);

    /// <summary>Keyboard-driven "Load chart" (Ctrl+Alt+Shift+L) — the Toolbar owns the
    /// selection state and pre-flight warning, so the dispatcher just asks it to load.</summary>
    public record LoadChartRequestedEvent();
    public record OpenJournalEvent();

    /// <summary>Alt+E — the market event calendar: days, filters, alerts and release history.</summary>
    public record OpenMarketEventCalendarEvent();

    /// <summary>Alt+G — the Go bar: one text box that reaches every action by typing.</summary>
    /// <param name="Text">Typed into the box as it opens (NEWS), or nothing.</param>
    public record OpenGoBarEvent(string? Text = null);

    /// <summary>
    /// The Go bar has chosen an entry and asks its box to close. The service dispatches the
    /// command only once the modal stack is empty, so the dispatcher's modal trap does not
    /// swallow the command the user just named.
    /// </summary>
    public record CloseGoBarRequestEvent();

    /// <summary>
    /// A bare verb needs its value: complete the box's text to this (the verb and a space)
    /// and leave the box open. Stage 6b's fix for the four commands that closed the box and
    /// reached nothing.
    /// </summary>
    public record GoBarCompleteRequestEvent(string Text);

    /// <summary>Ctrl+Alt+Shift+M — ask the background monitoring service to speak its
    /// status summary ("Monitoring 3 workspaces: KAS current, 1 strategy. ...").</summary>
    public record AnnounceMonitoringStatusEvent();
    /// <summary>
    /// Fired by any modal when it opens (IsOpen=true) or closes (IsOpen=false).
    /// MainPage subscribes to hide/restore the native SkiaSharp canvas so modals
    /// are visually accessible even when the Skia layer is rendered on top.
    /// <para>
    /// <paramref name="ModalName"/>, when non-null, is announced via the ARIA
    /// live region so blind users hear which modal opened (e.g. "Help modal
    /// opened") rather than only the focus-moved heading. Legacy call sites
    /// that haven't been updated yet use the one-arg constructor and pass null.
    /// </para>
    /// <para>
    /// <paramref name="SpokenName"/>, when set, is what MainLayout says instead of
    /// <paramref name="ModalName"/>. ModalName is a key that the modal stack, Escape and the
    /// Go bar match on ("GoBar", "ShapeChangeWarning", "Brick settings"), so it cannot change;
    /// the spoken name is the dialog's heading, so the user hears "Go dialog opened", not
    /// "GoBar dialog opened" (accessibility review 2026-11-27).
    /// </para>
    /// <para>
    /// <paramref name="Kind"/> says whether the surface is a dialog or a context menu, so a
    /// menu is announced as "{name} menu opened" rather than "{name} dialog opened". It is the
    /// last parameter with a default, so existing callers stay dialogs unchanged.
    /// </para>
    /// </summary>
    public record ModalStateChangedEvent(bool IsOpen, string? ModalName = null, string? SpokenName = null,
        ModalKind Kind = ModalKind.Dialog);

    public enum ModalKind { Dialog, Menu }

    /// <summary>
    /// Published by <see cref="Services.Input.CommandDispatcher"/> when the user presses Escape with
    /// at least one modal open. <see cref="ModalName"/> identifies the topmost open
    /// modal — the dispatcher maintains a stack of <see cref="ModalStateChangedEvent"/>
    /// names and peeks the top on Escape. Each modal subscribes once at OnInitialized
    /// and self-closes only when both <c>_isVisible == true</c> and
    /// <c>e.ModalName == thisModalName</c>, so stacked modals close one-at-a-time.
    ///
    /// Without a single dispatcher case, every modal would have to re-implement Escape
    /// handling on its own keydown surface — error-prone and inconsistent (the audit
    /// found HelpModal's Escape silently failed on 2026-04-27 e18).
    /// </summary>
    public record CloseTopModalEvent(string? ModalName);

    // ── Tab Events ────────────────────────────────────────────────────────────
    /// <summary>Fired after a tab switch completes so audio/sonification services can stop playback.</summary>
    public record TabSwitchedEvent(int NewTabIndex, string Label);

    // ── Live Bar Events ───────────────────────────────────────────────────────
    /// <summary>Fired when a live bar finalizes and a new one opens. ClosedBar = completed candle.</summary>
    public record NewBarEvent(Ohlcv ClosedBar, Ohlcv NewBar);

    /// <summary>
    /// A bar closed on a chart the user has open but is NOT looking at — a live background tab.
    ///
    /// <para>Distinct from <see cref="NewBarEvent"/> on purpose, and the difference is not
    /// cosmetic. <see cref="NewBarEvent"/> carries no identity because it is always about the
    /// focused chart, and its subscribers read the rest of the story out of
    /// <c>WorkspaceStore.State</c> — Heikin-Ashi, candle patterns, chart formations. None of
    /// that is true here: the state describes a different chart entirely, so this event carries
    /// its own <see cref="ChartIdentity"/> and its consumers must name the symbol they are
    /// talking about.</para>
    ///
    /// <para>Publishing <see cref="NewBarEvent"/> for a background tab instead would have been
    /// the smaller diff and the wrong one: every existing subscriber would have described the
    /// focused chart's state while announcing another chart's bar, and the speech route would
    /// have fired unconditionally — a bar close on a chart you are not looking at interrupting
    /// the one you are. Cody, 2026-09-08: toast and earcon by default, speech opt-in.</para>
    /// </summary>
    /// <param name="Narration">The tab's narration ladder at this close, when it has series
    /// flagged with N — appended to the notification body so a background tab reads exactly as
    /// the same chart does with the browser closed. Null when there is nothing to say. Additive
    /// with a null default so existing constructions still compile.</param>
    /// <param name="NarrationBrief">The same ladder as a notification body carries it: the first
    /// five items and "And N more items." (see <c>NarrationLadder</c>). Null = use
    /// <paramref name="Narration"/>.</param>
    public record BackgroundBarClosedEvent(
        ChartIdentity Identity, Ohlcv ClosedBar, Ohlcv NewBar, string? Narration = null,
        string? NarrationBrief = null);

    /// <summary>
    /// A time bar closed on a live background RENKO tab and completed one or more bricks. A
    /// Renko tab publishes this INSTEAD of <see cref="BackgroundBarClosedEvent"/>, and nothing at
    /// all for a close that completed no brick: the chart draws bricks, so bricks are its news
    /// (Cody, 2026-11-19: "yes announce new bricks on renko views").
    /// </summary>
    /// <param name="Summary">"new up brick, 95,000.00 to 95,500.00" — the body's first sentence,
    /// without the symbol (the title names the chart).</param>
    /// <param name="Narration">The tab's narration ladder at the newest brick, or null.</param>
    /// <param name="NarrationBrief">The ladder shortened for a notification; null = use
    /// <paramref name="Narration"/>.</param>
    public record BackgroundBricksFormedEvent(ChartIdentity Identity, string Summary, string? Narration = null,
        PriceChartStyle Style = PriceChartStyle.Renko, string? NarrationBrief = null);
    /// <summary>
    /// A watched chart's narration ladder at a bar close, said with the browser closed, for the
    /// change log's "Signals" (stage 5c). The open browser's background tabs record theirs from
    /// <see cref="BackgroundBarClosedEvent"/> and <see cref="BackgroundBricksFormedEvent"/>.
    /// </summary>
    /// <param name="BarUtc">The bar that closed; with the chart, the change log's key.</param>
    /// <param name="Text">"BTC/USDT 1h: RSI crossed above 70."</param>
    public record ChartSignalEvent(ChartIdentity Identity, DateTime BarUtc, string Text);

    /// <summary>
    /// A bar that closed far outside its chart's own usual move (<c>UnusualMoveRules</c>), for
    /// the change log's "Unusual moves" (stage 5c). Recorded, never spoken.
    /// </summary>
    public record UnusualMoveEvent(ChartIdentity Identity, DateTime BarUtc, string Text);

    /// <summary>Fired on every intra-bar tick (same bar count, last bar updated in place).</summary>
    public record IntraBarUpdateEvent(Ohlcv CurrentBar, Ohlcv? PreviousBar = null, Ohlcv? TwoBarsAgo = null);

    // ── Trading Order Events ──────────────────────────────────────────────────
    //
    // ── Why every one of these carries a Provider ─────────────────────────────
    // <see cref="OrderUpdate"/> says what happened to an order and never says WHERE:
    // the venue name is known at subscription time (one stream per provider) and was
    // being dropped on the floor. That was survivable while exactly one pipeline
    // announced fills. Phase 2 of the background monitor puts a SECOND one in the same
    // process — the headless session subscribes the same singleton provider streams so
    // fills announce with no browser open — and "which of us owns this fill" cannot be
    // answered without knowing which venue produced it. So the provider rides along.
    //
    // It is ROUTING data, not speech: no announcement wording changed. Null when the
    // publisher genuinely does not know (a hand-constructed event in a test, an older
    // caller), and a null provider is treated as "nobody covers it" — which routes it to
    // the headless side. Of the two ways to be wrong, a possible duplicate is
    // recoverable and silence is not.
    public record OrderFilledEvent(OrderUpdate Order, string? Provider = null);
    public record OrderPartialFillEvent(OrderUpdate Order, string? Provider = null);
    public record StopHitEvent(OrderUpdate Order, string? Provider = null);
    public record TakeProfitHitEvent(OrderUpdate Order, string? Provider = null);
    /// <summary>The trade status bar's look or contents were changed in Settings; it re-reads them.</summary>
    public record TradeStatusBarChangedEvent();
    public record OrderRejectedEvent(OrderUpdate Order, string Reason, string? Provider = null);
    /// <summary>An order left the book without filling — cancelled by the user,
    /// expired, or (on polled brokers, where the two are indistinguishable)
    /// rejected upstream. Announced so no order ever disappears silently.</summary>
    public record OrderCancelledEvent(OrderUpdate Order, string? Provider = null);
    /// <summary>The order's time-in-force ran out (IOC/FOK remainder, day order
    /// at the close). Not a cancel — nobody asked — and not a rejection — the
    /// venue accepted it. Announced distinctly so the trader knows their intent
    /// lapsed rather than was refused.</summary>
    public record OrderExpiredEvent(OrderUpdate Order, string? Provider = null);
    /// <summary>The order was modified and is STILL LIVE under a new id. Must
    /// never be announced as cancelled: a trader who hears "cancelled" believes
    /// they are flat, re-enters, and is double-sized with the original resting.</summary>
    public record OrderReplacedEvent(OrderUpdate Order, string? Provider = null);
    public record MarginWarningEvent(string Symbol, double MarginLevel, string Message);

    /// <summary>
    /// A background workspace monitor finished a poll and has fresh bars for a
    /// chart the user is NOT currently looking at.
    ///
    /// <para>
    /// The monitors were fetching these bars all along and spending them only on
    /// alerts and strategies. The paper broker listened to the focused chart
    /// alone, so a resting order in any other tab could not fill and an open
    /// position there reported a frozen price — the case where a trader is side
    /// tracked and forgets an open position is exactly the case that broke.
    /// </para>
    /// </summary>
    public record MonitoredBarEvent(ChartIdentity Identity, Ohlcv Latest);

    /// <summary>Raised when the user toggles paper trading mode in settings.</summary>
    public record PaperModeToggledEvent(bool Enabled);

    /// <summary>Raised when the user toggles braille / tactile-display output in settings.</summary>
    public record BrailleModeToggledEvent(bool Enabled);
    /// <summary>F4 pressed: flip braille output. Handled by TactileCanvasCoordinator,
    /// which owns the setting, the platform check, and the spoken confirmation.</summary>
    public record BrailleToggleRequestedEvent();
    /// <summary>
    /// A line for the tactile display's text strip that stays until the user moves on the chart
    /// (the market pulse's compact line). Long lines are shown a page of whole items at a time,
    /// stepped with the display's pan keys.
    /// </summary>
    public record TactileStripMessageEvent(string Text);

    // ── Strategy Events ───────────────────────────────────────────────────────
    public record StrategySignalEvent(string StrategyName, StrategySignal Signal, string InstanceId);

    // ── Composite Setup State Events ──────────────────────────────────────────
    /// <summary>
    /// Fired when a <c>ConfigurableStrategy</c> sees its full condition tree evaluate true
    /// for the first time and the <c>ResolvedRiskPlan</c> clears the minimum reward/risk gate.
    /// SetupSonifier rings <c>setup_long_bell</c> or <c>setup_short_bell</c> and speaks the rationale.
    /// </summary>
    public record SetupConfirmedEvent(
        string StrategyName,
        string InstanceId,
        AccessibleTrader.Sdk.Plugins.OrderSide Side,
        string Rationale,
        AccessibleTrader.Sdk.Strategies.ResolvedRiskPlan ResolvedPlan,
        string Symbol = "");

    /// <summary>
    /// Fired on every subsequent bar where an already-active setup's conditions still hold.
    /// SetupSonifier replays the setup bell at reduced volume and speaks a brief
    /// "still confirmed" message — the user wanted ongoing audio confirmation per their
    /// session A directive.
    /// </summary>
    public record SetupReconfirmedEvent(
        string StrategyName,
        string InstanceId,
        AccessibleTrader.Sdk.Plugins.OrderSide Side,
        int BarsSinceFirstConfirm,
        string Symbol = "");

    /// <summary>
    /// Fired when one or more leaves of an active setup flip from true to false. Carries the
    /// human-readable labels of the dropped leaves so the user hears exactly which condition
    /// failed (e.g. "Cipher A wave cross dropped off"). The setup itself may or may not still
    /// be active depending on the tree's logic.
    /// </summary>
    public record SetupDroppedEvent(
        string StrategyName,
        string InstanceId,
        IReadOnlyList<string> DroppedLeafLabels,
        bool SetupStillActive,
        string Symbol = "");

    /// <summary>
    /// Fired by <c>ConfigurableStrategy</c> when a setup's conditions clear and the resolved
    /// risk plan passes the R:R gate, but the entry trigger (e.g. OnPullbackToLevel) has not
    /// yet fired. The strategy enters the "Armed" state and waits for the entry trigger
    /// before emitting an actual order signal. SetupSonifier announces this with a lighter
    /// "armed" earcon distinct from the main setup bell — the user knows the setup is real
    /// but they aren't in a position yet.
    /// </summary>
    public record SetupArmedEvent(
        string StrategyName,
        string InstanceId,
        AccessibleTrader.Sdk.Plugins.OrderSide Side,
        string TriggerDescription,
        AccessibleTrader.Sdk.Strategies.ResolvedRiskPlan ResolvedPlan,
        string Symbol = "");

    /// <summary>
    /// Fired the moment the entry trigger of an Armed setup actually fires (e.g. price
    /// pulled back to the configured level). The order is placed on this bar; SetupSonifier
    /// plays an "entry reached" earcon (slightly brighter than Armed but lighter than the
    /// main setup bell) and announces the trigger price.
    /// </summary>
    public record SetupEntryReachedEvent(
        string StrategyName,
        string InstanceId,
        AccessibleTrader.Sdk.Plugins.OrderSide Side,
        double TriggerPrice,
        int BarsArmed,
        string Symbol = "");
}
