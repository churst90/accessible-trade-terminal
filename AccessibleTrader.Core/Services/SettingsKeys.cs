namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// Every settings.json key path, in one place. A key that exists only as a
    /// string literal at its call sites can be typo'd into a silent default —
    /// "alerts.setup.enabled" instead of "alerts.setups.enabled" compiles clean
    /// and simply never works. All reads and writes should go through these
    /// constants (or better, through <see cref="IAppSettings"/>, which uses them).
    ///
    /// Legacy per-service constants (ThemeService.ColorVisionSafeKey,
    /// BackgroundMonitoringService.EnabledKey, …) now alias into this class, so
    /// existing call sites keep compiling while new code has one home to look in.
    /// </summary>
    public static class SettingsKeys
    {
        // ── Accessibility ────────────────────────────────────────────────────
        public const string BrailleEnabled     = "accessibility.braille.enabled";
        // Opt-in: Shift+F2 / Shift+F3 mutes ALSO silence order-execution outcomes
        // (fills, stops, TPs). Default false — money events break through mutes.
        public const string MuteIncludesOrderEvents = "speech.muteIncludesOrderEvents";
        public const string HoverSonification  = "accessibility.hoverSonification";
        public const string VisualEarcons      = "accessibility.visualEarcons";
        // Opt-in: while arrowing, the focused indicator's OTHER markers on the bar tick quietly
        // after the focused component's own tone. Off by default (Cody, 2026-10-22: they made it
        // "hard to hear what I'm supposed to be listening for on a particular component").
        public const string TickOtherSignalsWhileArrowing = "audio.tickOtherSignalsWhileArrowing";
        // Opt-in: while arrowing, the other signals on the bar (the focused indicator's other
        // markers and other price-pane indicators') are SPOKEN after the focused reading. Off by
        // default (Cody, 2026-10-23: on Cipher A's Green Dot he heard the Yellow Diamond and the
        // rest, which "breaks the rule of hearing just what component I'm on").
        public const string SpeakOtherSignalsWhileArrowing = "speech.speakOtherSignalsWhileArrowing";
        // While arrowing the candles, "Near resistance at 12.00, pivot R1." when the bar comes
        // within half a percent of a level. Default ON, as it shipped; the switch is so it can be
        // turned off for the whole price pane at once rather than by muting each level (Cody,
        // 2026-11-22: "It is nice but want the option to enable or disable that functionality").
        public const string AnnounceNearbyLevels = "speech.announceNearbyLevels";

        // The chart formation semicolon put in front, per chart: { "<chart key>": { kind, start,
        // end } }, the dates as UTC ticks. Kept until semicolon picks another (Cody, 2026-11-13:
        // "if I close the terminal and reopen it, that choice should stay selected").
        public const string ChartFormationChoices = "charts.formationChoices";

        // ── The two earcon families ──────────────────────────────────────────
        // Shift+F3 (WorkspaceState.IsEarconsEnabled) is the master mute over both.
        // These two decide which family it is muting when it is OFF, and both
        // default TRUE so an untouched install sounds exactly as it did before.
        //
        // CHART earcons are about the market: an alert firing, a bar opening, a
        // strategy setup arming. INTERFACE earcons are about the terminal: the
        // edge of the data, a mode toggled, an action that succeeded. They are
        // separable because they answer to different appetites — a user who wants
        // every setup bell may not want a beep for each end-of-chart, and the one
        // that fires most often is not the one carrying the most information.
        public const string ChartEarconsEnabled     = "accessibility.earcons.chart";
        public const string InterfaceEarconsEnabled = "accessibility.earcons.interface";

        // ── Appearance ───────────────────────────────────────────────────────
        // RETIRED 2026-09-03 with the settings restructure, and deliberately NOT kept as
        // constants: appearance.backgroundColor, appearance.backgroundGradient,
        // appearance.backgroundColor2, appearance.bullishColor, appearance.bearishColor,
        // appearance.unifiedGradient, appearance.unifiedGradientTop and
        // appearance.unifiedGradientBottom. Each was an app-level colour layered over EVERY
        // theme. Colours are a property of a theme now — the same six surfaces are fields in
        // the theme editor and the window fade is one button there — and a stale value under
        // one of these paths in settings.json is ignored (ThemeService.WithAccessibilityOverrides).

        // Id of the user's own theme currently in use, or empty for a built-in one. Kept
        // separate from UiTheme rather than folded into it: a custom theme still records which
        // built-in it is BASED ON, so both facts have to survive a restart.
        public const string CustomThemeId        = "appearance.customThemeId";

        public const string ColorVisionSafe    = "appearance.colorVisionSafe";
        public const string HollowUpCandles    = "appearance.hollowUpCandles";
        /// <summary>Show the text caption under every toolbar icon. Default FALSE (icon-only).</summary>
        public const string ToolbarCaptions    = "appearance.toolbarCaptions";
        public const string UiScale            = "appearance.uiScale";
        public const string UiTheme            = "ui.theme";
        /// <summary>"auto" (touch devices only), "show", or "hide".</summary>
        public const string TouchNavBar        = "ui.touchNavBar";

        // ── Audio ────────────────────────────────────────────────────────────
        public const string SoundTheme         = "audio.soundTheme";
        /// <summary>
        /// Persisted and mirrored into <c>WorkspaceState</c> and the audio profile, and read by
        /// NOTHING in the audio stack — no driver on any head consults it. Its Settings control was
        /// removed 2026-09-03; the key and the state field stay only so saved profiles and the
        /// sandbox wire format keep their shape. See <c>SettingsWiringAuditTests.NoDirectControl</c>.
        /// </summary>
        public const string WasapiLatency      = "audio.wasapiLatency";

        // ── Speech (stage b: persisted mirrors of WorkspaceState preferences) ─
        public const string SpeakTimestamps       = "speech.speakTimestamps";
        public const string SpeakDateOnEveryBar  = "speech.dateOnEveryBar";
        /// <summary>Intraday times are read in UTC instead of this computer's zone. See SpeechTimeFormatter.UseUtc.</summary>
        public const string TimesInUtc           = "speech.timesInUtc";
        /// <summary>Times are read on a 12-hour clock with AM and PM. See SpeechTimeFormatter.TwelveHour.</summary>
        public const string TwelveHourClock      = "speech.twelveHourClock";
        public const string DescribeSignalLooks  = "speech.describeSignalLooks";
        public const string SayEmojiNamesInScripts = "speech.sayEmojiNamesInScripts";
        public const string TimestampReadLocation = "speech.timestampReadLocation";
        public const string ReadColumnHeaders     = "speech.readColumnHeaders";
        public const string SpeechOrder           = "speech.speechOrder";
        public const string AnnounceNewBars       = "speech.announceNewBars";

        // Chart-pattern description. OFF by default: it adds speech to a navigation action the user
        // already knows the shape of, so it has to be asked for rather than imposed — the same
        // opt-in rule the visual-accessibility additions follow.
        public const string DescribeChartPatterns = "speech.describeChartPatterns";
        public const string DescribeCandlePatterns = "speech.describeCandlePatterns";

        // ── Narration (Settings → Narration): what the terminal says when the user
        // pressed NOTHING. The Speech tab governs how it says what you ASKED for; these
        // two govern the unprompted channel. The split is by TRIGGER, not by topic —
        // that is what keeps "Describe chart patterns" in Speech (it also changes what
        // the arrow keys say) while "Announce new bars" belongs here.

        /// <summary>
        /// Master switch over the bar-close narrator (<c>AutoNarrationService</c>). Default ON,
        /// because it changes nothing on its own: the narrator only ever scans series the user
        /// flagged with N, so on a chart with none flagged this switch has nothing
        /// to gate. N picks WHAT speaks; this says WHETHER any of it does.
        /// </summary>
        public const string NarrateSignalsOnBarClose = "narration.signalsOnBarClose";

        // ── ABILITY vs WHEN IT SPEAKS (Cody, 2026-09-11) ─────────────────────
        //
        // "Describe candle patterns" and "Describe chart patterns" live on the Speech tab and
        // are the ABILITY: they decide whether a pattern is ever named — on the arrow keys, in
        // the bar-close suffix, in the detail summary. That was also, accidentally, the only
        // switch over the LIVE intra-bar commentary, so a user who wanted pattern names while
        // arrowing over the chart had no way to refuse a running commentary on the forming bar.
        //
        // These two are the WHEN: they govern only the unprompted, intra-bar half, and they
        // require the ability above. "I may want to hear the patterns as I arrow over them but
        // maybe not during narration" — which is exactly the split the Narration tab exists for.

        /// <summary>
        /// Speak the candle pattern on the bar that is still FORMING, as it changes.
        /// <b>Default ON</b> — it is what shipped, and what is new here is the ability to turn it
        /// off without also losing pattern names on the arrow keys.
        /// </summary>
        public const string NarrateFormingCandlePatterns = "narration.formingCandlePatterns";

        /// <summary>
        /// Speak a chart FORMATION — double top, head and shoulders, triangle, flag — while it is
        /// still forming on the live bar, with the level that would confirm it.
        /// <b>Default OFF.</b> It is a new occasion for speech rather than a clause on one the
        /// user already opted into, and the standing rule here is that continuous speech is
        /// asked for rather than imposed. Same call as DescribeChartPatterns' own default.
        /// </summary>
        public const string NarrateFormingChartPatterns = "narration.formingChartPatterns";

        /// <summary>
        /// Speak an indicator's signal — a dot, an arrow, a cross — when it appears on the bar
        /// still forming, before the bar closes and confirms it; say when it goes away, and at
        /// the close say which ones did not confirm. Focused chart, narrated indicators (N).
        /// <b>Default OFF</b> (Cody, 2026-12-02: "have it off by default and apply to any
        /// indicator"). A signal that has not confirmed can come and go many times a bar.
        /// </summary>
        public const string NarrateFormingSignals = "narration.formingSignals";

        /// <summary>
        /// Whether playback speaks at all beyond its own start/pause/stop/speed confirmations —
        /// time landmarks, marker signals, and chart-pattern outcomes. Default ON for the same
        /// reason: ON preserves exactly what shipped (landmarks), and everything it ADDS is
        /// already behind an opt-in (the per-series narration flag, and "Describe chart patterns"
        /// for the outcomes). OFF is the thing nobody had before — playback as pure tones.
        /// </summary>
        public const string NarrateDuringPlayback = "narration.duringPlayback";
        public const string SpeakPlaybackLandmarks = "narration.playbackLandmarks";

        // Market events on the chart (Settings → Narration). Off by default (Cody, 2026-11-18:
        // "don't want to overwhelm new users"). The level gates the kinds; the kind boxes are
        // all ticked so turning the level on does not also require a second pass.
        public const string MarketEventsLevel = "narration.marketEventsLevel";
        public const string MarketEventsEconomy = "narration.marketEvents.economy";
        public const string MarketEventsFed = "narration.marketEvents.fed";
        public const string MarketEventsExpiries = "narration.marketEvents.expiries";
        public const string MarketEventsHolidays = "narration.marketEvents.holidays";
        public const string MarketEventsHalvings = "narration.marketEvents.halvings";
        public const string MarketEventsSound = "narration.marketEvents.sound";

        /// <summary>
        /// Which countdowns fire before an event: "off", "1", "5,1", "15,1" (default) or
        /// "30,15,1". A narration preference, so it survives a restart.
        /// </summary>
        public const string MarketEventsCountdowns = "narration.marketEvents.countdowns";

        /// <summary>
        /// Event ids the user asked to be alerted about by name ("cpi-2026-03-11"). A watched
        /// event gets its countdowns and read-out even when the level is off, its kind or
        /// importance is filtered out, or it touches nothing open or held.
        /// </summary>
        public const string MarketEventsWatched = "narration.marketEvents.watched";

        /// <summary>
        /// "Pulse: crypto change measured from" — "midnightUtc" (default) or "last24h". A
        /// narration preference, so it survives a restart.
        /// </summary>
        public const string MarketPulseCryptoStart = "marketPulseCryptoStart";

        /// <summary>
        /// Offer the Alt+U return prompt after five minutes away. ON by default; the prompt
        /// offers the catch-up and never reads it unasked.
        /// </summary>
        public const string ChangeLogOfferOnReturn = "changeLogOfferOnReturn";

        /// <summary>
        /// "Headlines": off (default), important only, important and medium, or all. Stage 1 is SEC
        /// filings for the stocks on open charts and in held positions.
        /// </summary>
        public const string HeadlinesLevel = "narration.headlinesLevel";

        /// <summary>"Headlines": include Finnhub's news stories (default on; needs a Finnhub key).
        /// "narration.headlinesAlpaca", Alpaca's news wire, was taken out 2026-11-22; a saved
        /// value is left in settings.json and never read.</summary>
        public const string HeadlinesNewsWire = "narration.headlinesNewsWire";

        public const string MarketEventsEarnings = "narration.marketEvents.earnings";

        /// <summary>The playback speed Shift+= and Shift+- set. A preference, so it survives a restart.</summary>
        public const string PlaybackSpeed = "playback.speed";

        /// <summary>
        /// Draw chart formations on the canvas. Appearance rather than speech: the audience is a
        /// low-vision or sighted viewer, since a blind user already has the whole formation by ear.
        /// </summary>
        public const string ShowChartPatternVisuals = "appearance.showChartPatternVisuals";

        /// <summary>Draw a line where each new day starts on an intraday chart. Default off.</summary>
        public const string ShowDaySeparators = "appearance.showDaySeparators";

        /// <summary>Draw a triangle under each bar that has a news headline. Default on.</summary>
        public const string ShowHeadlineMarkers = "appearance.showHeadlineMarkers";

        /// <summary>
        /// How opaque the backing behind the chart's status lines is, in percent (TradingView:
        /// Chart settings, Status line, Background). Default 96, the legend's 245 of 255: below
        /// that a line behind the text shows through, and at 70% it read as a strikethrough (Cody's
        /// 2026-10-15 screenshots). Appearance only; nothing spoken depends on it.
        /// </summary>
        public const string StatusLineBackingOpacity = "appearance.statusLineBackingOpacity";
        /// <summary>The trade status bar under the indicator bar: "blocks" (default), "outline" or "off".</summary>
        public const string TradeStatusBar = "appearance.tradeStatusBar";
        /// <summary>What each trade in the status bar shows: "percent" (default), "amount" or "both".</summary>
        public const string TradeStatusFigure = "appearance.tradeStatusFigure";

        // ── Viewport ─────────────────────────────────────────────────────────
        public const string PanningGranularity  = "viewport.panningGranularity";

        // ── Drawing ──────────────────────────────────────────────────────────
        public const string MagnetSnap         = "drawing.magnetSnap";

        /// <summary>
        /// Fib and pattern points take the swing's wick — the low of a swing low, the high of a
        /// swing high — instead of the close. Default ON (Cody 2026-11-01: fib tutorials anchor
        /// wick to wick, and a keyboard point otherwise lands on the close). Which points are
        /// highs is read from the first two: they alternate from there.
        /// </summary>
        public const string SwingSnap          = "drawing.swingSnap";

        // ── Trading ──────────────────────────────────────────────────────────
        public const string PaperTradingMode   = "trading.paperTradingMode";

        /// <summary>
        /// What the quick-trade risk percentage is a percentage OF — see
        /// <see cref="Trading.QuickTradeSizingMode"/>. Stored as the enum's integer value.
        /// Defaults to position value, which is what an exchange order ticket does and what most
        /// people mean by "half a percent".
        /// </summary>
        public const string QuickTradeSizingMode = "trading.quickTradeSizingMode";

        /// <summary>
        /// The dead-man's switch (Cody 2026-11-26): off by default. On, every venue that offers
        /// one (<see cref="AccessibleTrader.Sdk.Interfaces.IDeadMansSwitch"/>, Hyperliquid today) is asked to
        /// cancel the account's open orders if the terminal stops checking in for
        /// <see cref="DeadMansSwitchSeconds"/>; a normal close clears it, so orders stay.
        /// </summary>
        public const string DeadMansSwitch        = "trading.deadMansSwitch";
        /// <summary>Seconds of silence before the venue cancels; default 60, 30 to 3600.</summary>
        public const string DeadMansSwitchSeconds = "trading.deadMansSwitchSeconds";

        // ── Workspace ────────────────────────────────────────────────────────
        public const string BackgroundMonitoring = "workspace.backgroundMonitoring";
        public const string MonitorPollSeconds   = "workspace.monitorPollSeconds";
        public const string LiveBackgroundTabs   = "workspace.liveBackgroundTabs";
        public const string ResumeLastSession    = "workspace.resumeLastSession";

        // ── Notifications for what you CANNOT SEE (the OS toast) ─────────────
        //
        // ONE switch, and it defaults TRUE. Cody, 2026-09-11.
        //
        // The rule it implements: the channel is decided by the event's SUBJECT. Whatever is
        // happening on the chart in front of you is spoken in the browser's live region and
        // never toasted — you are already there. Everything else — a bar closing on another
        // open tab, an alert or a fill on a symbol with no tab open, and every terminal event
        // while the browser is closed — arrives as a system notification, because that is the
        // only way it can reach you.
        //
        // It replaces three switches (notifications.desktop.alerts / .newBars / .orderFills)
        // which all defaulted FALSE and lived in a different dialog from the thing they gated.
        // That arrangement produced the thirty-ninth pass's incident — a feature reported as
        // broken that was merely switched off — and for a blind user an accidental silence has
        // no compensating channel. One switch, on by default, and the timeframe floor below as
        // the volume control.
        // The default (ON) lives on NotificationPolicy, not here: two guards in AppSettingsTests
        // read every public literal of this class AS A STRING, so a bool constant among them is
        // an InvalidCastException. This class is string keys and nothing else.
        public const string NotifyUnseenEvents = "notifications.unseen";

        // The website's alerts while away (HostedAlertMonitor), 2026-12-29. Both default ON,
        // and the defaults live where they are read: this class is string keys only (see above).
        // ServerSideAlerts: keep watching my alerts after the browser closes.
        public const string ServerSideAlerts = "alerts.serverSide";
        // AwayAlertEmail: email me what fires (and what fills) while I am away.
        public const string AwayAlertEmail = "alerts.email.away";

        // Retired 2026-09-11. Read ONLY by NotificationPolicy, and only when the new key is
        // absent, so a user who had deliberately turned all three OFF is not switched back on
        // by the new default. Nothing writes them.
        internal const string LegacyDesktopNotifyAlerts     = "notifications.desktop.alerts";
        internal const string LegacyDesktopNotifyNewBars    = "notifications.desktop.newBars";
        internal const string LegacyDesktopNotifyOrderFills = "notifications.desktop.orderFills";

        // ── Bars closing on a LIVE BACKGROUND TAB (a chart you have open, not the one you are
        // looking at). The notification rides NotifyUnseenEvents above; the earcon plays
        // UNCONDITIONALLY, as an ambient "something happened elsewhere" — this comment used to
        // say it rode the switches above, and it never has. SPEECH is its own opt-in and defaults
        // FALSE, because a bar close on a chart you are not looking at interrupting the chart
        // you ARE is how a feature gets switched off for good. Cody, 2026-09-08.
        public const string SpeakBackgroundTabBars = "notifications.backgroundTabBars.speak";

        /// <summary>
        /// The shortest timeframe whose bar closes are announced with the BROWSER CLOSED — and,
        /// since 2026-09-11, whose NARRATION LADDER is spoken there too (Cody: the floor means
        /// "do not talk to me about charts faster than this", which is what the settings hint
        /// had always promised while the ladder ignored it and recited every minute).
        ///
        /// <para>Default "1m" — i.e. every timeframe announces. NEW BARS AND THE LADDER ONLY:
        /// it must never gate an alert or a trade event, which are per-occurrence.</para>
        /// </summary>
        public const string HeadlessNewBarMinTimeframe = "notifications.newBars.minTimeframe";

        // ── The browser-closed master switch ─────────────────────────────────
        //
        // "Keep monitoring when the browser is closed" (Settings → General, and the tray).
        // It had NO constant until 2026-09-11: it was a const on LocalBackgroundMonitor in the
        // WebHost project and a raw string literal twice in SettingsModal.razor, so the master
        // switch of the whole browser-closed half was typo-exposed across a project boundary.
        public const string BackgroundLocalMonitoring = "monitoring.backgroundLocal";

        // ── Alerts: email (SMTP) ─────────────────────────────────────────────
        public const string EmailHost          = "alerts.email.host";
        public const string EmailPort          = "alerts.email.port";
        public const string EmailUseTls        = "alerts.email.useTls";
        public const string EmailUsername      = "alerts.email.username";
        public const string EmailPassword      = "alerts.email.password";
        public const string EmailFromAddress   = "alerts.email.fromAddress";
        public const string EmailToAddress     = "alerts.email.toAddress";

        // ── Alerts: Telegram ─────────────────────────────────────────────────
        public const string TelegramBotToken   = "alerts.telegram.botToken";
        public const string TelegramChatId     = "alerts.telegram.chatId";

        // ── Alerts: webhooks ─────────────────────────────────────────────────
        /// <summary>Named webhook list (JSON array — parsed by WebhookAlertConfigLoader).</summary>
        public const string Webhooks           = "alerts.webhooks";
        /// <summary>Legacy single webhook URL (auto-migrated into <see cref="Webhooks"/>).</summary>
        public const string LegacyWebhookUrl   = "alerts.webhook.url";
        /// <summary>Legacy single webhook auth header.</summary>
        public const string LegacyWebhookAuth  = "alerts.webhook.authHeader";

        // ── Alerts: strategy setup delivery ──────────────────────────────────
        public const string SetupAlertsEnabled = "alerts.setups.enabled";
        /// <summary>Per-symbol webhook routing map (JSON object {"BTC/USD": "BTC channel"}).</summary>
        public const string SetupWebhookMap    = "alerts.setups.webhookMap";
        public const string SetupWebhookTarget = "alerts.setups.webhookTarget";

        // ── Updates ──────────────────────────────────────────────────────────
        /// <summary>Check the website at startup and every hour (docs/UPDATER_DESIGN.md section 3). Default true.</summary>
        public const string CheckForUpdatesAutomatically = "updates.checkAutomatically";
    }
}
