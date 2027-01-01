namespace AccessibleTrader.Core.Models
{
    public enum SystemCommand
    {
        None,
        
        // Global UI
        OpenSettings,
        OpenProperties,
        OpenObjectTree,     // Alt+O

        /// <summary>
        /// Alt+I — the asset dossier for whatever is loaded on the active chart.
        /// I for Instrument / Info. Verified free: the plain-Alt letters already taken are
        /// A, B, C, D, H, J, K, L, M, O, R, S, T, W and comma.
        /// </summary>
        OpenAssetDossier,   // Alt+I
        OpenTradingDashboard, // Alt+T
        OpenOrderBook,      // Alt+B
        OpenHelp,           // F1
        OpenApiKeys,        // Alt+K
        OpenAlerts,         // Alt+J
        OpenIndicators,     // Alt+A
        OpenDrawingTools,
        OpenStrategies,     // Alt+S
        OpenCustomScripts,  // Alt+,
        OpenPineScript,     // Go bar PINE: the Pine Script tab of the custom scripts panel
        OpenSoundDesigner,  // Alt+W
        OpenJournal,        // Ctrl+Alt+Shift+J: open the alert / speech journal modal
        OpenMyData,         // Ctrl+Alt+Shift+I: import/manage My Data CSV datasets
        OpenWatchlist,      // Alt+M: market watch — watchlists + the screener
        OpenLevelReport,    // Alt+R: respect report — which lines this market actually honours
        OpenScriptDrawings, // Alt+Y: Script drawings, what the Pine scripts drew
        OpenScriptTables,   // Ctrl+Alt+T: Script drawings on its Tables tab
        OpenMarketEventCalendar, // Alt+E: the market event calendar (days, filters, alerts, history)
        MarketPulse,         // Alt+P: the market pulse in one spoken sentence
        MarketPulseDetail,   // Ctrl+Alt+P: the last pulse item by item — source, price, reference, age
        WhatChanged,        // Alt+U: what changed while you were not listening — the catch-up
        OpenGoBar,          // Alt+G: one text box that reaches every action by typing
        ReplayToggle,       // Ctrl+Alt+Shift+P: start bar replay at the cursor / stop it
        ReplayStepForward,  // F9: reveal the next bar
        ReplayStepBack,     // Shift+F9: hide the last revealed bar
        ReplayPlayPause,    // F10: auto-advance on/off
        ContextSummary,
        MonitoringStatus,   // Ctrl+Alt+Shift+M: speak the background-workspace monitoring summary
        ChartFocus,         // Ctrl+Alt+Shift+C: explicit chart focus + context summary
        ToggleFocusMode,    // Alt+Z: hide the toolbar, tab bar and indicator bar so the chart gets the window
        
        // Accessibility Toggles
        ToggleSpeech,        // F2: chart speech and narration (dialogs always speak)
        ToggleSonification,  // F3: chart sonification (nav tones, playback)
        ToggleEventSpeech,   // Shift+F2: event speech (alerts, monitoring, connection status)
        ToggleEarcons,       // Shift+F3: earcons (order-outcome + error earcons break through)
        ToggleBraille,       // F4: braille / tactile display output on/off
        OpenBrailleSettings, // Shift+F4: braille display settings (Settings dialog)
        ToggleNarration,    // N: narrate the focused component or series (chart-scoped; the global chord was retired 2026-09-11)
        // Navigation (Historical/Static)
        NavLeft,
        NavRight,
        NavUp,
        NavDown,
        NavHome,
        NavEnd,
        NavPageUp,
        NavPageDown,
        NavLeftJump,   // Ctrl+Left: jump to previous trendline/price crossing
        NavRightJump,  // Ctrl+Right: jump to next trendline/price crossing

        /// <summary>
        /// Shift+comma — step back to the previous chart-formation edge (the start of a formation,
        /// or the bar one resolved on). Bare comma until 2026-11-20.
        /// <para>
        /// Bare keys, not chords: a chart can hold dozens of formations and this is a key the user
        /// presses repeatedly while reading. Since 2026-11-20 each of the three bar lists has one
        /// key, plain for next and Shift for previous (Cody): comma formations, period headlines,
        /// apostrophe market events.
        /// </para>
        /// </summary>
        NavPatternPrev,

        /// <summary>Comma — step forward to the next chart-formation edge (period until 2026-11-20).</summary>
        NavPatternNext,

        /// <summary>
        /// Apostrophe — jump to the next bar carrying a market event that passes the setting.
        /// Bound beside comma and period; both keys were free on 2026-11-18. Shift+apostrophe
        /// goes back one.
        /// </summary>
        NavEventNext,

        /// <summary>Shift+apostrophe — jump to the previous bar carrying a passing market event.</summary>
        NavEventPrev,

        /// <summary>
        /// Period — jump to the next bar carrying a headline for the chart's stock or coin that
        /// passes the Headlines level (Cody, 2026-11-20: comma for formations, period for headlines,
        /// apostrophe for market events). Shift+period goes back one.
        /// </summary>
        NavHeadlineNext,

        /// <summary>Shift+period — jump to the previous bar carrying a passing headline.</summary>
        NavHeadlinePrev,

        /// <summary>
        /// The Go bar's NEWS list: every headline seen, said or not, newest first. No key of its
        /// own; it opens the Go bar with NEWS typed, so a user may bind one.
        /// </summary>
        OpenNewsList,

        /// <summary>
        /// Ctrl+Alt+B (Cody, 2026-11-21; Alt+B stays the order book), Go bar BRIEF: what changed,
        /// the pulse, then today's market events, as one sentence.
        /// </summary>
        MorningBrief,

        /// <summary>Ctrl+Alt+Shift+comma — turn "Describe chart patterns" on or off.</summary>
        ToggleChartPatterns,

        /// <summary>
        /// Ctrl+Alt+Shift+period — turn headlines off, or back on at the level they had before
        /// (Important only when there was none). The same three keys as the jumps, with every
        /// modifier: the jump key's list switched on and off (Cody, 2026-11-20).
        /// </summary>
        ToggleHeadlines,

        /// <summary>Ctrl+Alt+Shift+apostrophe — turn market events off, or back on at their last level.</summary>
        ToggleMarketEvents,

        /// <summary>
        /// Semicolon — cycle which of the overlapping formations at this bar leads the readout.
        /// Press again to move to the next; Shift+semicolon goes back one. The choice is sticky — kept
        /// wherever the cursor goes and across restarts, until semicolon picks another — and never
        /// limits comma and period.
        /// <para>
        /// The terminal ranks overlapping shapes by size because that is the only tie-break that is
        /// not a directional opinion. This lets the user override that ranking with their own,
        /// without the application acquiring one.
        /// </para>
        /// </summary>
        CyclePatternFocus,

        /// <summary>
        /// Shift+semicolon — the PREVIOUS overlapping formation at this bar leads the readout
        /// (CyclePatternFocus backwards). It was "release the pin" until 2026-11-13, when the pin
        /// went (see <c>ChartPatternFocus</c>). The name is kept because shortcut profiles are saved
        /// by command name and a saved profile replaces the defaults whole: a renamed member would
        /// be dropped from every saved profile as retired, leaving Shift+semicolon bound to nothing.
        /// </summary>
        ClearPatternFocus,

        // ── Quick trade from the chart ────────────────────────────────────────
        // Arm a risk budget, set a stop from a bar, place. See QuickTradeService for
        // why the stop must come before the size.
        QuickArmRisk1,      // Ctrl+Alt+Shift+1 — 0.5%
        QuickArmRisk2,      // Ctrl+Alt+Shift+2 — 1%
        QuickArmRisk3,      // Ctrl+Alt+Shift+3 — 2%
        QuickSetStop,       // Ctrl+Alt+Shift+X — the bar under the cursor becomes the stop
        QuickPlaceLimit,    // Shift+Enter — limit at the cursor bar
        QuickPlaceMarket,   // Ctrl+Enter — market now
        QuickDisarm,        // Ctrl+Alt+Shift+0 — cancel
        QuickArmStatus,     // Ctrl+Alt+Shift+Q — what am I armed with?

        // ── Typed money commands (Go bar only, stage 6c) ─────────────────────
        // The codes BUY, SELL and FLAT are spelled exactly, first word only, and every one
        // only FILLS IN the trading dashboard. No key binding: money is typed deliberately.
        TypedBuy,
        TypedSell,
        TypedFlat,


        // View/Zoom
        ZoomIn,
        ZoomOut,
        PanLeft,
        PanRight,
        JumpToLatest,
        GranularityUp,   // Shift+[ : widen pan step
        GranularityDown, // Shift+] : narrow pan step
        
        // Playback (Live/Dynamic)
        PlayChart,
        PlaySeries,
        PlayComponent,
        PlayPause,
        PlayStop,
        PlaySpeedUp,
        PlaySpeedDown,
        
        // Volume
        VolCompUp,
        VolCompDown,
        VolSeriesUp,
        VolSeriesDown,
        VolChartUp,
        VolChartDown,
        
        // Chart Settings
        ToggleHeikinAshi,
        ToggleLogScale,
        TogglePriceInvert, // I: the price pane upside down (Cody, 2026-11-22)
        ToggleIndicatorVisibility, // H
        ToggleIndicatorAudio, // M
        ToggleHeatmap, // no default key since 2026-11-21 (Go bar HEAT)
        AddReferenceLevel, // 0
        // Chart types, Go bar only (no new key: Alt+Shift+C is Draw channel). Heikin-Ashi is
        // still ToggleHeikinAshi's command; these four name the four choices outright.
        ShowCandleChart,
        ShowHeikinAshiChart,
        ShowLineChart,
        ShowAreaChart,
        // Renko, plus the settings dialog every brick type will share. RENKO takes an optional
        // box argument in the Go bar; the command itself means "the tab's settings".
        ShowRenkoChart,
        ShowBrickSettings,
        // The other two charts built off the clock, sharing Renko's settings dialog. RANGEBAR and
        // LINEBREAK take an optional argument in the Go bar, as RENKO does.
        ShowRangeBarsChart,
        ShowLineBreakChart,
        // Kagi, the fourth, likewise: KAGI takes an optional reversal amount.
        ShowKagiChart,
        // Point and figure, the fifth: PNF takes an optional box size and reversal.
        ShowPointFigureChart,
        // Six more ways to draw the same time bars (Cody, 2026-11-20): bars, hollow candles,
        // baseline (BASELINE takes an optional base price in the Go bar), high-low, HLC area and
        // volume candles. Nothing is built off the clock; the bars are the chart's own.
        ShowBarsChart,
        ShowHollowCandleChart,
        ShowBaselineChart,
        ShowHighLowChart,
        ShowHlcAreaChart,
        ShowVolumeCandleChart,
        // The price-scale menu's other three entries. Logarithmic is still ToggleLogScale above;
        // these name a ruler outright so the Go bar can reach it without a new key.
        ShowRegularScale,
        ShowPercentScale,
        ShowIndexedScale,
        // Alt+C / Alt+L since 2026-11-19 (Cody: "change alt c and l to focus on those
        // dropdowns"): the keys go to the Chart type and Price scale lists, where every choice
        // is, rather than toggling one entry of each. The toggles stay in the Go bar.
        FocusChartTypeSelect,
        FocusPriceScaleSelect,

        // Drawings — Alt+Shift+letter on every head since 2026-09-05 (see ShortcutManager)
        DrawTrend,          // Alt+Shift+T
        DrawHorizontal,     // Alt+Shift+H
        DrawVertical,       // Alt+Shift+V
        DrawChannel,        // Alt+Shift+C
        DrawFibonacci,      // Alt+Shift+F
        DrawLabel,          // Alt+Shift+L
        DrawFibExtension,   // Alt+Shift+E
        DrawRectangle,      // Alt+Shift+R
        DrawGannFan,        // Alt+Shift+G
        DrawRiskReward,     // Alt+Shift+P
        DrawAnchoredVwap,   // Alt+Shift+W
        DrawMeasure,        // Alt+Shift+M
        DrawGannBox,        // Alt+Shift+B
        DrawPitchfork,      // Alt+Shift+A
        DrawAngleFib,       // Alt+Shift+J
        
        // Series Management
        RemoveSelectedSeries, // Delete: remove the currently focused indicator series
        SelectNextSeries,     // cycle focus to the next series (no default binding)
        SelectPrevSeries,     // cycle focus to the previous series (no default binding)

        // Detail / Drawing
        DetailedPointSummary, // Alt+Shift+D: speak full candle pattern analysis
        CancelDrawing,        // Escape (no modal): cancel an in-progress drawing placement
        ConfirmCoordinateEntry, // Enter on the chart: place the next point of the drawing in progress (2026-11-01; was reserved and unbound). Re-pressing the tool's shortcut still works too.
        OpenDrawingContextMenu, // ContextMenu key / Shift+F10: open the drawing context menu on the focused drawing
        CloseModal,           // Escape (modal open): close the topmost open modal

        // Data/Market
        ChangeProvider,
        ChangeSymbol,
        ChangeTimeframe,
        RefreshData,

        // Multi-tab
        AddTab,          // Ctrl+T: open new tab
        CloseTab,        // Ctrl+W: close active tab
        SwitchTabNext,   // Ctrl+Tab: cycle to next tab
        SwitchTabPrev,   // Ctrl+Shift+Tab: cycle to previous tab
        FocusTabBar,     // Ctrl+Alt+Shift+T: move keyboard focus onto the workspace tab switcher bar

        // AI Analyst
        OpenAIAnalyst,   // Ctrl+Alt+Shift+A: open AI Technical Analyst

        // Workspace management
        SaveWorkspace,   // Ctrl+Alt+Shift+W: save workspace profile
        LoadWorkspace,   // Ctrl+Alt+W: load workspace profile
        SaveIndicatorTemplate,  // no key; Go bar TPLS
        ApplyIndicatorTemplate, // no key; Go bar TPL, or TPL name to apply directly
        LoadChart,       // Ctrl+Alt+Shift+L: load the chart for the toolbar's selected symbol

        // Top-level pane navigation — a pane is a Y axis, so this is the key that moves
        // between the chart's horizontal bands (price → volume → Cipher B → …).
        NavPaneNext,           // Alt+PageDown: first series of the next pane down
        NavPanePrev,           // Alt+PageUp:   first series of the previous pane up

        // Intra-pane component navigation. Walks components in the CURRENT STRIP — the pane's
        // main area, or one sub-pane of it — across every series in the pane, which is what
        // finally puts candles and price on one key.
        NavComponentInPaneNext, // Ctrl+Down: next component in this strip
        NavComponentInPanePrev, // Ctrl+Up:   previous component in this strip

        // Orientation and recovery
        /// <summary>Ctrl+Alt+Shift+Y: describe the chart's LAYOUT — axes, scales, panes, series
        /// counts, and whether the feed has gone stale. The one thing a sighted user gets for
        /// free by glancing at the screen.
        /// <para>
        /// These three were Alt+Shift+L / H / M when they landed, and this comment still said so
        /// long after they moved. Alt+Shift+letter is the drawing family on every head, so all
        /// three sat on top of the Text Label, Horizontal Line and Measure tools; they moved to
        /// three-modifier chords, which no host remap touches.
        /// Alt+Shift+L on the WebHost is the TEXT LABEL tool, and nothing else.
        /// </para></summary>
        SpeakChartLayout,
        /// <summary>
        /// Alt+Shift+/ : describe THE PANE THE CURSOR IS IN — what its two axes measure, the
        /// range each covers, and the step between gridlines.
        /// <para>
        /// <see cref="SpeakChartLayout"/> answers "what is on this chart"; this answers "what is
        /// this band of it, and what scale am I reading against". They are different questions
        /// and the second one arrives constantly: a value means nothing without the range it sits
        /// in, and a sighted user reads that range off an axis they can see. Per pane rather than
        /// per chart because each pane HAS its own Y axis — that is what makes it a pane.
        /// </para></summary>
        SpeakPaneInfo,
        /// <summary>Ctrl+Alt+Shift+K: make every hidden component visible again.</summary>
        ShowAllComponents,
        /// <summary>Ctrl+Alt+Shift+U: unmute every muted component.</summary>
        UnmuteAllComponents,
        /// <summary>
        /// Ctrl+Alt+Shift+O: narration OFF on every series, every component selection cleared.
        /// The third of the set — H, M and N are each undone by one chord — added 2026-09-05
        /// when Cody asked for "a way to quickly bring everything back to a known state" after
        /// narrating some components and not others across several indicators.
        /// </summary>
        ClearAllNarration,

        // Undo / redo
        /// <summary>Ctrl+Z: reverse the last chart edit (drawing anchor move, series delete).
        /// Before 2026-08-27 nothing in the repo implemented undo at all, so a drawing grabbed
        /// by accident — the anchor tolerance is 10 px — was gone with no way back.</summary>
        UndoChartEdit,
        /// <summary>Ctrl+Y: re-apply the last undone chart edit.</summary>
        RedoChartEdit,

        // ── Keyboard nudge for drawing anchors ─────────────────────────────────
        // Before 2026-09-03 an existing drawing's anchors could be moved only by a 10-pixel
        // mouse drag or by typing an absolute value into Properties. These four move the
        // SELECTED anchor of the FOCUSED drawing (Page Up / Page Down focus a series) one
        // bar or one price step at a time. SHIFT+ARROW since 2026-09-03 — it shipped on
        // Alt+Shift+Arrow, which Orca takes for table-cell navigation, so the chord never
        // reached the app on the desktop this application is built for. The alternatives are
        // all taken: Ctrl+Alt+Arrow is the VoiceOver modifier on macOS and the workspace
        // switch on every Linux desktop, Ctrl+Shift+Arrow is select-by-word, plain Alt+Arrow
        // is pane scrolling and plain Ctrl+Arrow is the jump. The price of Shift+Arrow is
        // select-by-character, which keyboard.js pays by releasing the chord to form controls.
        /// <summary>Shift+Left: move the selected anchor one BAR earlier (a bar index,
        /// never date arithmetic, so weekends and halts are stepped over).</summary>
        NudgeAnchorEarlier,
        /// <summary>Shift+Right: one bar later; past the last bar it projects into the
        /// reserved right margin.</summary>
        NudgeAnchorLater,
        /// <summary>Shift+Up: raise the selected anchor's price by one step — 1% of the
        /// visible range, never less than one unit in the last spoken decimal place.</summary>
        NudgeAnchorUp,
        /// <summary>Shift+Down: lower it by the same step.</summary>
        NudgeAnchorDown,
        /// <summary>Ctrl+Alt+Shift+G: cycle which anchor of the focused drawing is selected
        /// for nudging; the first press on a newly focused drawing only says which is
        /// selected.</summary>
        CycleDrawingAnchor,
        /// <summary>Ctrl+Alt+Shift+B: snap the selected anchor's price onto its bar's high,
        /// low, open or close — nearest first, then cycling through the four.</summary>
        SnapAnchorToBar,
        /// <summary>Go bar FUND (no key): the chart's perpetual now, funding, open interest,
        /// mark against index and the day's volume, read from the venue.</summary>
        SpeakFundingNow,
        /// <summary>Ctrl+Alt+R (website only): open remote assistance, to ask for help or help
        /// someone; while a session runs, end it (docs/SHARED_CHARTS_DESIGN.md).</summary>
        RemoteAssist,
        /// <summary>Ctrl+Alt+Shift+R (website only): switch between your own chart and the
        /// remote one while helping someone.</summary>
        RemoteSwitch,
        /// <summary>Ctrl+Alt+Shift+S (website and desktop app): share this chart under a link anyone can
        /// open, read only; on a shared chart, the link and Stop sharing.</summary>
        ShareChart,
        /// <summary>Go bar CHANGES (website only): who changed a shared chart, what, and when.</summary>
        SharedChartLog,
        /// <summary>Ctrl+Alt+Shift+D (website only): copy the shared chart you are following
        /// into a tab of your own, which you can change.</summary>
        CopySharedChart,
        /// <summary>Go bar REPORT (website only): report the shared chart you are following to the
        /// site's owner.</summary>
        ReportSharedChart,
        /// <summary>The toolbar's Deposit and Withdraw buttons (no key of their own): named so a
        /// helper's remote tab can leave them out, as it leaves out every account command.</summary>
        OpenWallet,
        OpenWithdraw
    }
}
