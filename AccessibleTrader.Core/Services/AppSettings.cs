using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// Strongly-typed facade over the settings.json store (debt item 3, stage a).
    ///
    /// Why: preferences were read via <c>GetSetting("alerts.setups.enabled")?.ToObject&lt;bool&gt;() ?? false</c>
    /// at every call site — stringly-typed keys (typos silently default), repeated
    /// null-coalescing, and repeated default values that could drift apart between
    /// readers. Here each preference is one property: the key, the type, and the
    /// default live in exactly one place, and a typo is a compile error.
    ///
    /// Setters write through immediately but do NOT save; call <see cref="Save"/>
    /// once after a batch (mirrors the SettingsManager contract). Structured blobs
    /// (the named webhook list, the per-symbol setup routing map) stay on
    /// <see cref="ISettingsManager"/> via their loaders — this facade covers the
    /// scalar preferences.
    ///
    /// Stage (b) — migrating the preferences that currently live on WorkspaceState
    /// (speak timestamps, WASAPI latency, …) into this facade — is tracked in
    /// docs/TODO.md and lands separately.
    /// </summary>
    public interface IAppSettings
    {
        // Accessibility
        bool BrailleEnabled { get; set; }
        /// <summary>Shift-tier mutes also silence order-execution outcomes. Default false.</summary>
        bool MuteIncludesOrderEvents { get; set; }
        bool HoverSonification { get; set; }
        bool TickOtherSignalsWhileArrowing { get; set; }
        /// <summary>While arrowing, speak the other signals on the bar after the focused reading.
        /// Default false: only the focused component is heard.</summary>
        bool SpeakOtherSignalsWhileArrowing { get; set; }
        /// <summary>While arrowing the candles, say a level the bar is near ("Near resistance at
        /// 12.00, pivot R1."). Default true.</summary>
        bool AnnounceNearbyLevels { get; set; }
        bool VisualEarcons { get; set; }

        /// <summary>
        /// Earcons about the MARKET — an alert firing, a new bar opening, a strategy setup
        /// arming or reaching its entry. Default true.
        /// </summary>
        bool ChartEarconsEnabled { get; set; }

        /// <summary>
        /// Earcons about the TERMINAL — the edge of the data, a mode toggled, an action that
        /// succeeded, a connection state. Default true.
        /// </summary>
        bool InterfaceEarconsEnabled { get; set; }

        // Appearance
        bool ColorVisionSafe { get; set; }
        bool HollowUpCandles { get; set; }
        /// <summary>
        /// Show the text caption under every toolbar icon. Default FALSE, and the default is the
        /// whole point: on a maximised 1280x781 window the terminal's own chrome took 394 CSS px
        /// against 279 for the chart (2026-09-22), and the captions were the single largest
        /// avoidable cost — 13px per icon row, two rows, plus the width that forced a third. The
        /// accessible name never lived in the caption (it is <c>aria-label</c>), so a screen-reader
        /// user loses nothing; a low-vision sighted user who reads the captions can turn them on.
        /// Named positively so a bare NSubstitute fake (which answers false) agrees with the default.
        /// </summary>
        bool ShowToolbarCaptions { get; set; }

        // Analysis
        int UiScale { get; set; }
        /// <summary>The chart status lines' backing opacity, percent, 50 to 100. See SettingsKeys.StatusLineBackingOpacity.</summary>
        int StatusLineBackingOpacity { get; set; }
        /// <summary>The trade status bar's look: "blocks", "outline" or "off". See SettingsKeys.TradeStatusBar.</summary>
        string TradeStatusBar { get; set; }
        /// <summary>What each trade shows: "percent", "amount" or "both". See SettingsKeys.TradeStatusFigure.</summary>
        string TradeStatusFigure { get; set; }

        // Audio
        string SoundTheme { get; set; }
        int WasapiLatency { get; set; }

        // Speech (persisted source for the WorkspaceState mirrors — see
        // PreferencePersistenceService, which seeds the store at startup and
        // writes changes back here)
        bool SpeakTimestamps { get; set; }
        bool SpeakDateOnEveryBar { get; set; }
        /// <summary>Intraday times in UTC rather than this computer's zone. Default false.</summary>
        bool TimesInUtc { get; set; }
        /// <summary>Times on a 12-hour clock, "2:30 PM". Default false.</summary>
        bool TwelveHourClock { get; set; }
        /// <summary>Follow a spoken signal with what its marker looks like. See MarkerLook.</summary>
        bool DescribeSignalLooks { get; set; }
        bool SayEmojiNamesInScripts { get; set; }
        string TimestampReadLocation { get; set; }
        bool ReadColumnHeaders { get; set; }
        string SpeechOrder { get; set; }
        bool AnnounceNewBars { get; set; }
        bool DescribeChartPatterns { get; set; }
        bool DescribeCandlePatterns { get; set; }
        bool ShowChartPatternVisuals { get; set; }
        bool ShowDaySeparators { get; set; }
        bool ShowHeadlineMarkers { get; set; }

        // Narration (Settings → Narration) — the unprompted speech channel.
        bool NarrateFormingCandlePatterns { get; set; }
        bool NarrateFormingChartPatterns { get; set; }
        bool NarrateFormingSignals { get; set; }
        bool NarrateSignalsOnBarClose { get; set; }
        bool NarrateDuringPlayback { get; set; }

        /// <summary>"off", "importantOnly", "importantAndMedium" or "all". Default "off".</summary>
        string MarketEventsLevel { get; set; }
        bool MarketEventsEconomy { get; set; }
        bool MarketEventsFed { get; set; }
        bool MarketEventsExpiries { get; set; }
        bool MarketEventsHolidays { get; set; }
        bool MarketEventsHalvings { get; set; }
        bool MarketEventsSoundOnEventBars { get; set; }

        /// <summary>"off", "1", "5,1", "15,1" or "30,15,1". Default "15,1".</summary>
        string MarketEventsCountdowns { get; set; }

        /// <summary>Event ids watched by name from the calendar. Empty by default.</summary>
        IReadOnlyList<string> MarketEventsWatched { get; set; }

        /// <summary>"midnightUtc" (default) or "last24h": where a crypto pulse change starts.</summary>
        string MarketPulseCryptoStart { get; set; }

        /// <summary>Offer the Alt+U catch-up when the user comes back after five minutes.</summary>
        bool ChangeLogOfferOnReturn { get; set; }

        /// <summary>"Headlines": off, important only, important and medium, or all.</summary>
        string HeadlinesLevel { get; set; }

        /// <summary>"Headlines": include Finnhub's news stories as well as filings.</summary>
        bool HeadlinesNewsWire { get; set; }
        bool MarketEventsEarnings { get; set; }

        /// <summary>The playback speed Shift+= / Shift+- set, remembered across restarts.</summary>
        float PlaybackSpeed { get; set; }
        bool SpeakPlaybackLandmarks { get; set; }

        // Viewport
        int PanningGranularity { get; set; }

        /// <summary>Touch navigation bar: "auto" (coarse-pointer devices only), "show", "hide".</summary>
        string TouchNavBarMode { get; set; }

        // Drawing
        bool MagnetSnap { get; set; }
        /// <summary>Fib and pattern points snap to the swing's wick. Default true.</summary>
        bool SwingSnap { get; set; }

        // Trading
        bool PaperTradingMode { get; set; }

        // Workspace
        bool BackgroundMonitoring { get; set; }
        int MonitorPollSeconds { get; set; }
        bool LiveBackgroundTabs { get; set; }
        bool ResumeLastSession { get; set; }

        // Alerts — email
        string EmailHost { get; set; }
        int EmailPort { get; set; }
        bool EmailUseTls { get; set; }
        string EmailUsername { get; set; }
        string EmailPassword { get; set; }
        string EmailFromAddress { get; set; }
        string EmailToAddress { get; set; }

        // Alerts — Telegram
        string TelegramBotToken { get; set; }
        string TelegramChatId { get; set; }

        // Alerts — strategy setup delivery
        bool SetupAlertsEnabled { get; set; }
        string SetupWebhookTarget { get; set; }

        // Updates
        /// <summary>Check the website for a new version at startup and every hour. Default true.</summary>
        bool CheckForUpdatesAutomatically { get; set; }

        /// <summary>Persists all pending writes (delegates to SettingsManager.SaveSettings).</summary>
        void Save();
    }

    public sealed class AppSettings : IAppSettings
    {
        private readonly ISettingsManager _sm;

        public AppSettings(ISettingsManager settingsManager) => _sm = settingsManager;

        private bool GetBool(string key, bool def = false) => _sm.GetSetting(key)?.ToObject<bool>() ?? def;
        private int GetInt(string key, int def) => _sm.GetSetting(key)?.ToObject<int>() ?? def;
        private float GetFloat(string key, float def) => _sm.GetSetting(key)?.ToObject<float>() ?? def;
        private string GetString(string key, string def = "") => _sm.GetSetting(key)?.ToString() ?? def;
        private void Set<T>(string key, T value) where T : notnull => _sm.SetSetting(key, JToken.FromObject(value));

        public bool BrailleEnabled
        {
            get => GetBool(SettingsKeys.BrailleEnabled);
            set => Set(SettingsKeys.BrailleEnabled, value);
        }

        public bool MuteIncludesOrderEvents
        {
            get => GetBool(SettingsKeys.MuteIncludesOrderEvents);
            set => Set(SettingsKeys.MuteIncludesOrderEvents, value);
        }
        public bool HoverSonification
        {
            get => GetBool(SettingsKeys.HoverSonification);
            set => Set(SettingsKeys.HoverSonification, value);
        }
        public bool TickOtherSignalsWhileArrowing
        {
            get => GetBool(SettingsKeys.TickOtherSignalsWhileArrowing);
            set => Set(SettingsKeys.TickOtherSignalsWhileArrowing, value);
        }
        public bool SpeakOtherSignalsWhileArrowing
        {
            get => GetBool(SettingsKeys.SpeakOtherSignalsWhileArrowing);
            set => Set(SettingsKeys.SpeakOtherSignalsWhileArrowing, value);
        }
        public bool AnnounceNearbyLevels
        {
            get => GetBool(SettingsKeys.AnnounceNearbyLevels, def: true);
            set => Set(SettingsKeys.AnnounceNearbyLevels, value);
        }
        public bool VisualEarcons
        {
            get => GetBool(SettingsKeys.VisualEarcons);
            set => Set(SettingsKeys.VisualEarcons, value);
        }

        // Both opt-OUT: an install that has never opened Settings must sound exactly as it
        // did before the split, so the default has to be the pre-split behaviour.
        public bool ChartEarconsEnabled
        {
            get => GetBool(SettingsKeys.ChartEarconsEnabled, def: true);
            set => Set(SettingsKeys.ChartEarconsEnabled, value);
        }
        public bool InterfaceEarconsEnabled
        {
            get => GetBool(SettingsKeys.InterfaceEarconsEnabled, def: true);
            set => Set(SettingsKeys.InterfaceEarconsEnabled, value);
        }

        public bool ColorVisionSafe
        {
            get => GetBool(SettingsKeys.ColorVisionSafe);
            set => Set(SettingsKeys.ColorVisionSafe, value);
        }

        public bool HollowUpCandles
        {
            get => GetBool(SettingsKeys.HollowUpCandles);
            set => Set(SettingsKeys.HollowUpCandles, value);
        }
        public bool ShowToolbarCaptions
        {
            get => GetBool(SettingsKeys.ToolbarCaptions);
            set => Set(SettingsKeys.ToolbarCaptions, value);
        }
        public int UiScale
        {
            get => GetInt(SettingsKeys.UiScale, 100);
            set => Set(SettingsKeys.UiScale, value);
        }
        public int StatusLineBackingOpacity
        {
            get => GetInt(SettingsKeys.StatusLineBackingOpacity, 96);
            set => Set(SettingsKeys.StatusLineBackingOpacity, value);
        }
        public string TradeStatusBar
        {
            get => GetString(SettingsKeys.TradeStatusBar, "blocks");
            set => Set(SettingsKeys.TradeStatusBar, value);
        }
        public string TradeStatusFigure
        {
            get => GetString(SettingsKeys.TradeStatusFigure, "percent");
            set => Set(SettingsKeys.TradeStatusFigure, value);
        }

        public string SoundTheme
        {
            get => GetString(SettingsKeys.SoundTheme, Audio.SoundThemes.ClassicId);
            set => Set(SettingsKeys.SoundTheme, value);
        }
        public int WasapiLatency
        {
            get => GetInt(SettingsKeys.WasapiLatency, 100);
            set => Set(SettingsKeys.WasapiLatency, value);
        }

        // Defaults mirror WorkspaceState.Initial — the store seeds from here at startup.
        public bool SpeakTimestamps
        {
            get => GetBool(SettingsKeys.SpeakTimestamps, def: true);
            set => Set(SettingsKeys.SpeakTimestamps, value);
        }

        /// <summary>
        /// Whether every bar's timestamp carries the date, or only the ones that cross into a new
        /// day. Default FALSE — boundaries only, which is what Cody asked for and the quieter
        /// reading: on an hour chart the date is the same for twenty-four bars in a row.
        ///
        /// <para>
        /// Opt-IN by design, so a bare substitute returning false gives the default behaviour —
        /// an opt-OUT setting would silently invert in every test that does not configure it.
        /// </para>
        /// </summary>
        public bool SpeakDateOnEveryBar
        {
            get => GetBool(SettingsKeys.SpeakDateOnEveryBar, def: false);
            set => Set(SettingsKeys.SpeakDateOnEveryBar, value);
        }

        public bool TimesInUtc
        {
            get => GetBool(SettingsKeys.TimesInUtc, def: false);
            set => Set(SettingsKeys.TimesInUtc, value);
        }

        public bool TwelveHourClock
        {
            get => GetBool(SettingsKeys.TwelveHourClock, def: false);
            set => Set(SettingsKeys.TwelveHourClock, value);
        }

        public bool DescribeSignalLooks
        {
            get => GetBool(SettingsKeys.DescribeSignalLooks, def: false);
            set => Set(SettingsKeys.DescribeSignalLooks, value);
        }
        public bool SayEmojiNamesInScripts
        {
            get => GetBool(SettingsKeys.SayEmojiNamesInScripts, def: true);
            set => Set(SettingsKeys.SayEmojiNamesInScripts, value);
        }
        public string TimestampReadLocation
        {
            get => GetString(SettingsKeys.TimestampReadLocation, "Along X Axis");
            set => Set(SettingsKeys.TimestampReadLocation, value);
        }
        public bool ReadColumnHeaders
        {
            get => GetBool(SettingsKeys.ReadColumnHeaders, def: true);
            set => Set(SettingsKeys.ReadColumnHeaders, value);
        }
        public string SpeechOrder
        {
            get => GetString(SettingsKeys.SpeechOrder, "HeaderValue");
            set => Set(SettingsKeys.SpeechOrder, value);
        }
        public bool AnnounceNewBars
        {
            get => GetBool(SettingsKeys.AnnounceNewBars, def: true);
            set => Set(SettingsKeys.AnnounceNewBars, value);
        }

        /// <summary>
        /// Speak classical chart formations (double top, head and shoulders, triangles, flags) when
        /// navigation lands inside one. Both patterns still forming and patterns already completed
        /// are announced, with the forming ones hedged and carrying their trigger level.
        ///
        /// <para>
        /// Default OFF. It adds continuous speech to a navigation action, and the standing
        /// convention here is that extra narration is opted into, never imposed.
        /// </para>
        /// </summary>
        public bool DescribeChartPatterns
        {
            get => GetBool(SettingsKeys.DescribeChartPatterns, def: false);
            set => Set(SettingsKeys.DescribeChartPatterns, value);
        }

        /// <summary>
        /// Whether a bar's CANDLE pattern is spoken — the closed bar's on a new-bar
        /// announcement, and the live bar's while it is still forming.
        ///
        /// <para>
        /// Not the same thing as <see cref="DescribeChartPatterns"/>, which is about multi-bar
        /// formations (double tops, triangles, head and shoulders). The two were a single
        /// undifferentiated idea until 2026-09-04, when only one of them had a switch and the
        /// Narration tab's own help text promised the other unconditionally.
        /// </para>
        ///
        /// <para>
        /// Default ON, the opposite of <see cref="DescribeChartPatterns"/> and for the reason the
        /// narration switches give: ON is what already shipped, and the clause rides on an
        /// announcement the user opted into (<see cref="AnnounceNewBars"/>) rather than creating
        /// a new occasion to speak. Turning it OFF is the new capability.
        /// </para>
        /// </summary>
        public bool DescribeCandlePatterns
        {
            get => GetBool(SettingsKeys.DescribeCandlePatterns, def: true);
            set => Set(SettingsKeys.DescribeCandlePatterns, value);
        }

        /// <summary>
        /// Master switch over the bar-close narrator. Default ON, and that is not the same
        /// decision as <see cref="DescribeChartPatterns"/>'s default OFF: the narrator speaks
        /// only about series the user has already opted in per-series with N, so
        /// ON adds nothing to a chart where nothing is flagged. It exists so the whole channel
        /// can be silenced in one place without un-flagging every series one at a time.
        /// </summary>
        /// <summary>
        /// Speak the candle pattern on the still-forming bar. Default ON — see
        /// <see cref="SettingsKeys.NarrateFormingCandlePatterns"/> for why the ability and the
        /// occasion are two switches.
        /// </summary>
        public bool NarrateFormingCandlePatterns
        {
            get => GetBool(SettingsKeys.NarrateFormingCandlePatterns, def: true);
            set => Set(SettingsKeys.NarrateFormingCandlePatterns, value);
        }

        /// <summary>
        /// Speak a chart formation while it is still forming, with the level that would confirm
        /// it. Default OFF: a new occasion for speech is opted into, never imposed.
        /// </summary>
        public bool NarrateFormingChartPatterns
        {
            get => GetBool(SettingsKeys.NarrateFormingChartPatterns, def: false);
            set => Set(SettingsKeys.NarrateFormingChartPatterns, value);
        }

        /// <summary>
        /// Speak an indicator signal while it is still forming on the live bar, when it goes
        /// away, and which did not confirm at the close. Default OFF.
        /// </summary>
        public bool NarrateFormingSignals
        {
            get => GetBool(SettingsKeys.NarrateFormingSignals, def: false);
            set => Set(SettingsKeys.NarrateFormingSignals, value);
        }

        public bool NarrateSignalsOnBarClose
        {
            get => GetBool(SettingsKeys.NarrateSignalsOnBarClose, def: true);
            set => Set(SettingsKeys.NarrateSignalsOnBarClose, value);
        }

        /// <summary>
        /// Whether playback speaks time landmarks, marker signals and chart-pattern outcomes
        /// while it runs. Default ON because ON is what already shipped — landmarks have spoken
        /// since 2026-09-02 — and because the signals it adds are behind the per-series narration
        /// flag. Turning it OFF is the new capability: playback as tones and nothing else.
        /// </summary>
        public bool NarrateDuringPlayback
        {
            get => GetBool(SettingsKeys.NarrateDuringPlayback, def: true);
            set => Set(SettingsKeys.NarrateDuringPlayback, value);
        }

        /// <summary>
        /// "Market events on the chart": off, important only, important and medium, or all.
        /// Default OFF — new users should not be overwhelmed (Cody, 2026-11-18).
        /// </summary>
        public string MarketEventsLevel
        {
            get => GetString(SettingsKeys.MarketEventsLevel) is { Length: > 0 } value
                ? value
                : Services.MarketEvents.MarketEventLevels.Off;
            set => Set(SettingsKeys.MarketEventsLevel, value);
        }

        public bool MarketEventsEconomy
        {
            get => GetBool(SettingsKeys.MarketEventsEconomy, def: true);
            set => Set(SettingsKeys.MarketEventsEconomy, value);
        }

        public bool MarketEventsFed
        {
            get => GetBool(SettingsKeys.MarketEventsFed, def: true);
            set => Set(SettingsKeys.MarketEventsFed, value);
        }

        public bool MarketEventsExpiries
        {
            get => GetBool(SettingsKeys.MarketEventsExpiries, def: true);
            set => Set(SettingsKeys.MarketEventsExpiries, value);
        }

        public bool MarketEventsHolidays
        {
            get => GetBool(SettingsKeys.MarketEventsHolidays, def: true);
            set => Set(SettingsKeys.MarketEventsHolidays, value);
        }

        public bool MarketEventsHalvings
        {
            get => GetBool(SettingsKeys.MarketEventsHalvings, def: true);
            set => Set(SettingsKeys.MarketEventsHalvings, value);
        }

        /// <summary>The market-event landing bell. On by default; Shift+F3 and the level still gate it.</summary>
        public bool MarketEventsSoundOnEventBars
        {
            get => GetBool(SettingsKeys.MarketEventsSound, def: true);
            set => Set(SettingsKeys.MarketEventsSound, value);
        }

        /// <summary>
        /// The countdowns before a live event, as the setting string. Default "15,1" — the two
        /// leads the design doc promises. Parsed by <c>MarketEventCountdowns</c>.
        /// </summary>
        public string MarketEventsCountdowns
        {
            get => GetString(SettingsKeys.MarketEventsCountdowns, "15,1");
            set => Set(SettingsKeys.MarketEventsCountdowns, value);
        }

        /// <summary>
        /// Event ids watched by name from the calendar. Stored as a JSON string array; an older
        /// or hand-edited value that is not one reads as an empty list rather than throwing.
        /// </summary>
        public IReadOnlyList<string> MarketEventsWatched
        {
            get
            {
                try
                {
                    return _sm.GetSetting(SettingsKeys.MarketEventsWatched)?.ToObject<List<string>>()
                        ?? (IReadOnlyList<string>)Array.Empty<string>();
                }
                catch
                {
                    return Array.Empty<string>();
                }
            }
            set => Set(SettingsKeys.MarketEventsWatched, value.ToList());
        }

        /// <summary>
        /// "Pulse: crypto change measured from" — midnight UTC (default) or the last 24 hours.
        /// An unknown value reads as midnight in <c>MarketPulseSettings</c>.
        /// </summary>
        public string MarketPulseCryptoStart
        {
            get => GetString(SettingsKeys.MarketPulseCryptoStart, "midnightUtc");
            set => Set(SettingsKeys.MarketPulseCryptoStart, value);
        }

        /// <summary>
        /// "Offer a catch-up when I come back" — ON by default. The prompt only says how many
        /// things changed; Alt+U still does the reading.
        /// </summary>
        public bool ChangeLogOfferOnReturn
        {
            get => GetBool(SettingsKeys.ChangeLogOfferOnReturn, true);
            set => Set(SettingsKeys.ChangeLogOfferOnReturn, value);
        }

        /// <summary>
        /// "Headlines": off, important only, important and medium, or all. Default OFF, like the
        /// market events — nothing is fetched until the user picks a level.
        /// </summary>
        public string HeadlinesLevel
        {
            get => GetString(SettingsKeys.HeadlinesLevel) is { Length: > 0 } value
                ? value
                : Services.MarketEvents.MarketEventLevels.Off;
            set => Set(SettingsKeys.HeadlinesLevel, value);
        }

        /// <summary>
        /// "Headlines": also say Finnhub's news stories, not only SEC filings.
        /// Default ON: it does nothing until a headlines level is picked AND a Finnhub key is in
        /// API Keys, so the default costs nothing for anyone without one.
        /// </summary>
        public bool HeadlinesNewsWire
        {
            get => GetBool(SettingsKeys.HeadlinesNewsWire, true);
            set => Set(SettingsKeys.HeadlinesNewsWire, value);
        }

        /// <summary>Market events: companies' earnings on their own charts (stage 4b). On by
        /// default; it needs a Finnhub key to have anything to say.</summary>
        public bool MarketEventsEarnings
        {
            get => GetBool(SettingsKeys.MarketEventsEarnings, true);
            set => Set(SettingsKeys.MarketEventsEarnings, value);
        }

        /// <summary>
        /// How fast playback runs, in bars per 100 ms at 1.0 — the speed Shift+= and Shift+- set.
        ///
        /// <para>
        /// It is a PREFERENCE, not chart state, which is why it lives here rather than in the tab
        /// snapshot. Cody, 2026-09-12: <i>"playback sonification speed using shift and - = doesn't
        /// persist across browser restores."</i> It did not persist anywhere at all: the speed
        /// lived only in <c>WorkspaceState</c>, whose <c>Initial</c> hard-codes 1.0, and the tab
        /// configuration never carried it. Every restart put it back to 1x.
        /// </para>
        ///
        /// <para>
        /// Saved here rather than per tab because the speed a person can follow is a fact about
        /// the person, not about the chart — a new tab should open at the speed they use, not at
        /// the speed the app ships with.
        /// </para>
        /// </summary>
        public float PlaybackSpeed
        {
            get => Math.Clamp(GetFloat(SettingsKeys.PlaybackSpeed, 1.0f), 0.1f, 10.0f);
            set => Set(SettingsKeys.PlaybackSpeed, Math.Clamp(value, 0.1f, 10.0f));
        }

        /// <summary>
        /// Draw the formations on the chart. Default OFF — a chart carrying five formations at once
        /// becomes unreadable, and the audience for the drawing is the secondary one.
        /// </summary>
        public bool ShowChartPatternVisuals
        {
            get => GetBool(SettingsKeys.ShowChartPatternVisuals, def: false);
            set => Set(SettingsKeys.ShowChartPatternVisuals, value);
        }

        /// <summary>
        /// Draw a dotted line where each new day starts on an intraday chart
        /// (Rendering.DaySeparatorPainter). Default OFF, Cody's call, 2026-11-23.
        /// </summary>
        public bool ShowDaySeparators
        {
            get => GetBool(SettingsKeys.ShowDaySeparators, def: false);
            set => Set(SettingsKeys.ShowDaySeparators, value);
        }

        /// <summary>
        /// Draw a triangle under each bar that has a news headline (Rendering.HeadlineMarkerPainter).
        /// Default ON: the marking is the only visual sign of the news, and the speech is unchanged.
        /// </summary>
        public bool ShowHeadlineMarkers
        {
            get => GetBool(SettingsKeys.ShowHeadlineMarkers, def: true);
            set => Set(SettingsKeys.ShowHeadlineMarkers, value);
        }

        /// <summary>
        /// The date or hour spoken as playback crosses a boundary. Default ON — it has spoken
        /// since 2026-09-02 and is the only thing that says WHERE IN TIME the tones are.
        /// </summary>
        public bool SpeakPlaybackLandmarks
        {
            get => GetBool(SettingsKeys.SpeakPlaybackLandmarks, def: true);
            set => Set(SettingsKeys.SpeakPlaybackLandmarks, value);
        }

        public int PanningGranularity
        {
            get => GetInt(SettingsKeys.PanningGranularity, 10);
            set => Set(SettingsKeys.PanningGranularity, value);
        }

        public string TouchNavBarMode
        {
            get => GetString(SettingsKeys.TouchNavBar, "auto");
            set => Set(SettingsKeys.TouchNavBar, value);
        }

        public bool MagnetSnap
        {
            get => GetBool(SettingsKeys.MagnetSnap);
            set => Set(SettingsKeys.MagnetSnap, value);
        }

        public bool SwingSnap
        {
            get => GetBool(SettingsKeys.SwingSnap, true);
            set => Set(SettingsKeys.SwingSnap, value);
        }

        public bool PaperTradingMode
        {
            get => GetBool(SettingsKeys.PaperTradingMode);
            set => Set(SettingsKeys.PaperTradingMode, value);
        }

        public bool BackgroundMonitoring
        {
            get => GetBool(SettingsKeys.BackgroundMonitoring);
            set => Set(SettingsKeys.BackgroundMonitoring, value);
        }
        public bool LiveBackgroundTabs
        {
            get => GetBool(SettingsKeys.LiveBackgroundTabs);
            set => Set(SettingsKeys.LiveBackgroundTabs, value);
        }
        public bool ResumeLastSession
        {
            get => GetBool(SettingsKeys.ResumeLastSession, def: true);
            set => Set(SettingsKeys.ResumeLastSession, value);
        }
        public int MonitorPollSeconds
        {
            get => GetInt(SettingsKeys.MonitorPollSeconds, 30);
            set => Set(SettingsKeys.MonitorPollSeconds, value);
        }

        public string EmailHost
        {
            get => GetString(SettingsKeys.EmailHost);
            set => Set(SettingsKeys.EmailHost, value);
        }
        public int EmailPort
        {
            get => GetInt(SettingsKeys.EmailPort, 587);
            set => Set(SettingsKeys.EmailPort, value);
        }
        public bool EmailUseTls
        {
            get => GetBool(SettingsKeys.EmailUseTls, def: true);
            set => Set(SettingsKeys.EmailUseTls, value);
        }
        public string EmailUsername
        {
            get => GetString(SettingsKeys.EmailUsername);
            set => Set(SettingsKeys.EmailUsername, value);
        }
        public string EmailPassword
        {
            get => GetString(SettingsKeys.EmailPassword);
            set => Set(SettingsKeys.EmailPassword, value);
        }
        public string EmailFromAddress
        {
            get => GetString(SettingsKeys.EmailFromAddress);
            set => Set(SettingsKeys.EmailFromAddress, value);
        }
        public string EmailToAddress
        {
            get => GetString(SettingsKeys.EmailToAddress);
            set => Set(SettingsKeys.EmailToAddress, value);
        }

        public string TelegramBotToken
        {
            get => GetString(SettingsKeys.TelegramBotToken);
            set => Set(SettingsKeys.TelegramBotToken, value);
        }
        public string TelegramChatId
        {
            get => GetString(SettingsKeys.TelegramChatId);
            set => Set(SettingsKeys.TelegramChatId, value);
        }

        public bool SetupAlertsEnabled
        {
            get => GetBool(SettingsKeys.SetupAlertsEnabled);
            set => Set(SettingsKeys.SetupAlertsEnabled, value);
        }
        public string SetupWebhookTarget
        {
            get => GetString(SettingsKeys.SetupWebhookTarget);
            set => Set(SettingsKeys.SetupWebhookTarget, value);
        }

        public bool CheckForUpdatesAutomatically
        {
            get => GetBool(SettingsKeys.CheckForUpdatesAutomatically, def: true);
            set => Set(SettingsKeys.CheckForUpdatesAutomatically, value);
        }

        public void Save() => _sm.SaveSettings();
    }
}
