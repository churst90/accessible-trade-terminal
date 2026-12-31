namespace AccessibleTrader.Core.Services.Settings
{
    /// <summary>
    /// One user-facing setting as the Settings search box and the Go bar know it: a spoken
    /// label, the tab that holds it, the control to focus and the extra words that should find
    /// it. The label and control id are checked against the dialog's markup by
    /// <c>SettingsSearchRegistryTests</c>; the markers that say whether a host renders a row
    /// live in <see cref="IsAvailable"/>.
    /// </summary>
    public sealed record SettingEntry(string Label, string Tab, string ControlId, string Keywords);

    /// <summary>
    /// The flags <see cref="SettingsRegistry.IsAvailable"/> reads. They are the same
    /// conditions the Settings dialog's markup uses, collected once so Core can answer for
    /// the Go bar without a reference to the Razor component.
    /// </summary>
    public sealed record SettingsHost(
        bool AllowLiveTrading,
        bool AllowBackgroundMonitoring,
        bool IsBrowserHost,
        bool IsWindows,
        bool IsHosted,
        bool IsBrowserTtsBackend,
        bool HasUpdater = false,
        bool HasAccount = false)
    {
        public static SettingsHost From(
            DemoPolicy? demo, IRuntimePlatform? platform, IBrowserSpeechOutput? speechOutput,
            Updates.UpdateService? updates = null,
            Account.DeviceSignIn? account = null) =>
            new(
                AllowLiveTrading: demo?.AllowLiveTrading ?? false,
                AllowBackgroundMonitoring: demo?.AllowBackgroundMonitoring ?? false,
                IsBrowserHost: platform?.IsBrowserHost ?? false,
                IsWindows: platform?.IsWindows ?? false,
                IsHosted: demo?.IsHosted ?? false,
                IsBrowserTtsBackend: speechOutput?.IsBrowserTtsBackend ?? false,
                HasUpdater: updates?.Enabled ?? false,
                HasAccount: account != null && (demo?.Mode == HostMode.Full));
    }

    /// <summary>
    /// Every setting the Settings dialog offers, in the dialog's own order. Moved out of
    /// <c>SettingsModal.razor</c> in stage 6c so the Go bar and the dialog answer from one list;
    /// the rows and their text are unchanged.
    /// </summary>
    public static class SettingsRegistry
    {
        // One registry row per user-facing setting: label + owning tab + control id
        // (focused after the jump) + extra match keywords.
        public static IReadOnlyList<SettingEntry> All { get; } = new List<SettingEntry>
        {
            new("Paper trading", "General", "s-paper-trading", "simulated practice demo"),
            new("Dead-man's switch", "General", "s-dead-mans-switch", "dead man kill cancel orders crash heartbeat hyperliquid"),
            new("Dead-man's switch seconds", "General", "s-dead-mans-seconds", "dead man timeout wait cancel orders"),
            new("Quick trade sizing", "General", "s-quick-sizing", "position size risk percent notional allocation stop"),
            new("Reset paper account", "General", "s-paper-reset", "balance restart"),
            new("Reset all settings to defaults", "General", "s-factory-reset", "factory reset defaults erase wipe personalization start over clean"),
            new("Resume last session at startup", "General", "s-resume-session", "autosave restore workspace"),
            new("Keep watching other tabs", "General", "s-bg-monitor", "background monitoring alerts strategies"),
            new("Check every (seconds)", "General", "s-bg-poll", "background poll seconds interval refresh"),
            new("Live-stream other tabs", "General", "s-bg-live-tabs", "background streaming tick fresh"),
            new("Keep monitoring when browser closed", "General", "s-bg-local", "background headless orca notify alert service"),
            new("Minimize to tray on exit", "General", "s-minimize-to-tray", "window close tray notification area quit background keep running"),
            new("Braille display", "Braille", "s-braille-enabled", "dot pad tactile"),
            new("Touch toolbar", "General", "s-touch-nav", "touchscreen buttons navigation bar"),
            new("Describe candle patterns", "General", "s-candle-patterns", "engulfing harami doji hammer bar close forming narration speech"),
            new("Describe chart patterns", "General", "s-chart-patterns", "formation double top triangle head shoulders flag narration new bar playback speech"),
            new("Magnet snap", "General", "s-magnet-snap", "drawing anchors snap open high low close"),
            new("Snap swing points to the wick", "General", "s-swing-snap", "drawing fibonacci pattern anchor low high wick swing snap"),
            new("Panning step", "General", "s-granularity", "step scroll viewport granularity"),
            new("Chart speech and narration", "Speech", "s-speech-enabled", "voice talk announce tts mute f2 narration"),
            new("Speak timestamps", "Speech", "s-speak-timestamps", "time date spoken"),
            new("Speak the time", "Speech", "s-timestamp-where", "timestamp when moving through time series"),
            new("Speak the date on every bar", "Speech", "s-date-every-bar", "date day boundary intraday timestamp"),
            new("Times of day are read in", "Speech", "s-time-zone", "time zone utc local gmt clock candle timestamp daylight saving"),
            new("12-hour clock with AM and PM", "Speech", "s-twelve-hour", "12 hour 24 hour am pm clock time format"),
            new("Announce other markers on the bar while navigating", "Speech", "s-speak-other-signals", "other markers signals speak arrowing same bar indicators focused component only cross series"),
            new("Announce nearby levels while navigating", "Speech", "s-nearby-levels", "near support resistance level zone pivot line alert price close arrowing"),
            new("Describe how markers and lines are drawn", "Speech", "s-describe-signal-looks", "describe colour color shape size position dot triangle marker signal line look appearance sighted"),
            new("Say emoji names in scripts", "Speech", "s-say-emoji-names", "emoji symbol pine script marker text title rocket name"),
            new("Speak values as", "Speech", "s-speech-order", "name value order header"),
            new("Read column headers", "Speech", "s-read-headers", "table grid"),

            new("Speech output on this device", "Speech", "s-speech-output", "double speech screen reader browser voice orca tts"),
            new("Event mute includes order outcomes", "Speech", "s-mute-includes-orders", "silence mute stop take profit shift fills"),
            new("Announce new bars", "Narration", "s-announce-bars", "live candle close narration"),
            new("Narrate signals on bar close", "Narration", "s-narrate-signals", "narration indicator signal auto master switch"),
            new("Narrate candle patterns as they form", "Narration", "s-narrate-forming-candles", "narration candle pattern forming live intra-bar hammer engulfing doji"),
            new("Narrate chart patterns as they form", "Narration", "s-narrate-forming-charts", "narration chart pattern formation forming live double top head shoulders triangle flag"),
            new("Narrate indicator signals as they form", "Narration", "s-narrate-forming-signals", "narration indicator signal forming live unconfirmed dot arrow cross heads up background tabs gone did not confirm repaint"),
            new("Narrate during playback", "Narration", "s-narrate-playback", "narration playback signal speech space master"),
            new("Speak time landmarks during playback", "Narration", "s-playback-landmarks", "narration playback landmark date hour time calendar boundary"),
            new("Market events on the chart", "Narration", "s-market-events-level", "market events cpi jobs report fed decision options expiry holiday bitcoin halving economy off important medium all"),
            new("Economy events", "Narration", "s-market-events-economy", "market events economy cpi jobs report nfp ppi gdp release"),
            new("Fed events", "Narration", "s-market-events-fed", "market events fed fomc decision"),
            new("Expiry events", "Narration", "s-market-events-expiries", "market events options expiry quarterly crypto"),
            new("Holiday events", "Narration", "s-market-events-holidays", "market events holidays market closed thanksgiving christmas"),
            new("Bitcoin halving events", "Narration", "s-market-events-halvings", "market events bitcoin halving crypto"),
            new("Company earnings events", "Narration", "s-market-events-earnings", "market events earnings eps revenue estimates beat missed report quarter finnhub sec edgar before the open after the close stock company"),
            new("Sound on event bars", "Narration", "s-market-events-sound", "market events bell earcon landing sound event bars"),
            new("Countdowns before events", "Narration", "s-market-events-countdowns", "market events countdown warning minutes before cpi jobs fed decision 15 5 1 30 off"),
            new("Headlines level", "Narration", "s-headlines-level", "headlines news sec edgar filings 8-k earnings results insider form 4 10-q 10-k company off important medium all"),
            new("Include news wire stories", "Narration", "s-headlines-news-wire", "headlines news wire benzinga fiscal.ai alpaca finnhub yahoo cnbc cointelegraph coindesk stories press release analyst upgrade downgrade crypto coin"),
            new("Pulse: crypto change measured from", "Narration", "s-market-pulse-crypto-start", "market pulse alt+p crypto bitcoin ethereum midnight utc last 24 hours rolling day change"),
            new("Offer a catch-up when I come back", "Narration", "s-change-log-offer", "what changed alt+u catch up away return prompt change log money alerts events connection"),
            new("Sonification enabled", "Sonification", "s-sonif-enabled", "tones audio sound music"),
            new("Sound under the mouse", "Sonification", "s-hover-sonif", "hover pointer sonification"),
            new("Tick other markers on the bar while navigating", "Sonification", "s-tick-other-signals", "cluster ticks markers signals dots crosses arrow arrowing navigation"),
            new("Sound theme", "Sonification", "s-sound-theme", "instrument voices patch orchestra"),
            new("Market earcons", "Sonification", "s-earcons-chart", "earcon alert new bar setup bell signal indicator tone beep chart"),
            new("Interface earcons", "Sonification", "s-earcons-interface", "earcon boundary edge beep success retry info connection modal toggle terminal application tone"),
            new("Theme", "Appearance", "s-theme", "dark light contrast solarized braille colors background gradient new clone edit"),
            new("Draw chart patterns", "Appearance", "s-pattern-visuals", "pattern formation shape double top triangle target trigger visual low vision"),
            new("Draw day separators", "Appearance", "s-day-separators", "day separator session break new day midnight vertical line visual low vision"),
            new("Draw headline markers", "Appearance", "s-headline-markers", "headline news story marker triangle solid hollow important visual low vision"),
            new("Visual earcons", "Appearance", "s-visual-earcons", "deaf hearing badge flash cue notification"),
            new("Color-vision-safe chart colors", "Appearance", "s-colorvision", "colorblind deuteranopia protanopia red green blue orange"),
            new("Hollow up-candles", "Appearance", "s-hollow-candles", "colorblind outline shape candle"),
            new("Toolbar captions", "Appearance", "s-toolbar-captions", "label text icon button caption chart height room space"),
            new("Text size", "Appearance", "s-ui-scale", "font zoom scale magnify low vision bigger"),
            new("Status line background", "Appearance", "s-status-backing", "legend status line indicator values transparent opacity backing"),
            new("Trade status bar", "Appearance", "s-trade-status-bar", "position open trades profit loss pnl green red bottom strip glance"),
            new("Each trade shows", "Appearance", "s-trade-status-figure", "position percent amount profit loss pnl trade status"),
            new("Keyboard shortcuts", "Keyboard", "tab-keyboard", "rebind keys hotkey remap reference"),
            new("Plugins", "Plugins", "tab-plugins", "plugin trust trusted unverified third party add-on extension fingerprint sha-256 hash"),
            new("Your plugins folder", "Plugins", "s-plugins-folder", "plugin folder directory install drop add-on extension path"),
            new("Account", "Account", "tab-account", "account sign in sign out log in login website accessibletrader code device password"),
            new("Sign in", "Account", "s-account-signin", "account sign in log in login browser website"),
            new("Sign in with a code", "Account", "s-account-code", "account sign in code device type code another computer"),
            new("License", "License", "tab-license", "gpl copyright free software"),
            new("Donate", "Donate", "tab-donate", "donate donation support cash app paypal crypto bitcoin ethereum solana xrp kaspa bnb bittensor tip"),
            new("Updates", "Updates", "tab-updates", "update upgrade new version download install release latest updater"),
            new("Check for updates now", "Updates", "s-updates-check", "update check now newest latest version upgrade"),
            new("Check for updates automatically", "Updates", "s-updates-auto", "update automatic hourly background check privacy upgrade"),
        };

        /// <summary>
        /// Whether this host renders the control a registry row points at. Some rows sit under
        /// an <c>@if</c> — paper trading is desktop-only, background monitoring and the braille
        /// display are gated per host, the speech-output picker exists only on a browser-TTS
        /// head — and a result for a control that is not there sends the user to a tab and drops
        /// focus on the body. The conditions are the same expressions the dialog's markup uses;
        /// <c>SettingsSearchRegistryTests</c> cannot see an <c>@if</c>, so
        /// <c>SettingsModal_SearchResults_NameOnlyControlsThatRender</c> checks this in the DOM.
        /// </summary>
        public static bool IsAvailable(string controlId, SettingsHost host) => controlId switch
        {
            "s-paper-trading"  => host.AllowLiveTrading,
            "s-dead-mans-switch" or "s-dead-mans-seconds" => host.AllowLiveTrading,
            "s-bg-monitor" or "s-bg-poll" or "s-bg-live-tabs" => host.AllowBackgroundMonitoring,
            "s-bg-local"       => host.AllowBackgroundMonitoring && host.IsBrowserHost && !host.IsHosted,
            "s-minimize-to-tray" => !host.IsBrowserHost && host.IsWindows,
            "s-braille-enabled" => !host.IsBrowserHost,
            "s-speech-output"  => host.IsBrowserTtsBackend,
            // A local install only: the hosted site has no user plugin trust list.
            "tab-plugins" or "s-plugins-folder" => !host.IsHosted,
            // Only a copy from a release download has the updater (docs/UPDATER_DESIGN.md section 1).
            // The desktop (Full) head with sign-in registered: the hosted site has its own account pages.
            "tab-account" or "s-account-signin" or "s-account-code" => host.HasAccount,
            "tab-updates" or "s-updates-check" or "s-updates-auto" => host.HasUpdater && !host.IsHosted,
            _ => true,
        };

        public static SettingEntry? Find(string? controlId) =>
            string.IsNullOrEmpty(controlId)
                ? null
                : All.FirstOrDefault(s => string.Equals(s.ControlId, controlId, StringComparison.Ordinal));
    }
}
