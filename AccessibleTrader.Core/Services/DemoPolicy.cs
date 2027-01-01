namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// Which deployment a <see cref="DemoPolicy"/> governs.
    /// <list type="bullet">
    /// <item><b>Full</b> — desktop (MAUI) and local web: every feature on.</item>
    /// <item><b>Hosted</b> — the public, logged-in <c>--accounts</c> build: the FULL app MINUS the
    /// desktop-only differentiators (custom scripts, real-money trading, broker API keys, AI analyst).
    /// Paper trading and all indicators/markets/sound/settings/workspaces are ON.</item>
    /// </list>
    /// </summary>
    public enum HostMode { Full, Hosted }

    /// <summary>
    /// Central, server-side policy for what each deployment may do (see <see cref="HostMode"/>).
    /// The class keeps its old name: it used to govern the retired public <c>--demo</c> head too.
    /// Full is a no-op: every Is*Allowed() returns true and every Allow* flag is true.
    /// </summary>
    public sealed class DemoPolicy
    {
        /// <summary>Which deployment this policy governs (see <see cref="HostMode"/>).</summary>
        public HostMode Mode { get; }

        /// <summary>True for the hosted, logged-in <c>--accounts</c> build (paper-only full app).</summary>
        public bool IsHosted => Mode == HostMode.Hosted;

        /// <summary>
        /// True for the server-hosted build (Hosted) that holds NO user broker keys, so they
        /// can only offer server-provided market data. These builds curate the provider/market/symbol
        /// lists to the sources that actually work server-side — Bitstamp (crypto, no key) and Twelve
        /// Data (stocks/forex, seeded key) — instead of showing dead-end "API key required" providers.
        /// False for Full (desktop/local), where the user supplies their own keys and everything is open.
        /// (Feature gates and timeframe/indicator breadth stay separate: Hosted keeps the full set.)
        /// </summary>
        public bool RestrictsData => Mode != HostMode.Full;

        public DemoPolicy(HostMode mode)
        {
            Mode = mode;
        }

        /// <summary>The app's bottom line: the copyright and risk line, in every build.</summary>
        public string FooterText => "Accessible Trade Terminal \u00a9 2026. Trading carries risk.";

        // ── Whitelists ───────────────────────────────────────────────────────

        /// <summary>
        /// Providers the HOSTED build offers — everything that actually works with no
        /// user-supplied key.
        ///
        /// Membership rule, so this list stays honest: a provider belongs here if EITHER its public
        /// market data needs no credential at all, OR the server seeds its key at startup
        /// (Twelve Data, FRED — see Program.cs). Anything that would send the user to the API-keys
        /// modal must stay out: hosted has that modal switched off, so it can only ever render as a
        /// dead end reading "API key required".
        /// </summary>
        public IReadOnlyList<string> HostedProviders { get; } = new[]
        {
            // Crypto spot — public REST + public WebSocket, no key.
            "Binance", "Bitstamp", "Kraken", "MEXC",
            // Crypto, historical only (no public stream implemented).
            "Gemini", "KrakenFutures",
            // Perpetuals on crypto, stocks, metals, oil, currencies and indices; public REST, no key.
            "Kalshi",
            // Stocks / forex / indices — server-seeded key.
            "Twelve Data",
            // Economic and Bonds (Treasury yields) — server-seeded FRED key.
            "FRED", "SEC EDGAR",
            // On-chain / derivatives / sentiment — keyless public APIs.
            "CoinGecko", "CoinMetrics", "DefiLlama", "Mempool", "BGeometrics",
            "BinanceDerivatives", "BinanceVision", "OkxDerivatives", "Deribit",
            "CFTC", "FINRA", "AlternativeMe", "Wikipedia",
            // The user's own imported datasets. Note the SPACE — MyDataProvider.ProviderName is
            // "My Data", and this list is matched against a provider's Name. Omitting it left the
            // MyData market in HostedMarkets with an empty provider dropdown: selectable, and
            // then a dead end.
            "My Data",
        };

        /// <summary>
        /// Markets the HOSTED build exposes: every category in <see cref="HostedProviders"/> has at
        /// least one keyless provider, so none of these can land on an empty provider list.
        /// "MyData" is included because a logged-in user's imported datasets are their own, stored
        /// under their per-user directory — the one market that needs no provider at all.
        /// </summary>
        public IReadOnlyList<string> HostedMarkets { get; } =
            new[] { "Crypto", "Stock", "Forex", "Bonds", "Economic", "OnChain", "Derivatives", "Sentiment", "MyData" };

        /// <summary>Whether a live WebSocket stream may be started for the provider. Hosted
        /// allows only the providers with a public stream: asking any other to stream just loops
        /// on reconnects. Always true in Full.</summary>
        public bool AllowsLiveStream(string provider) =>
            !RestrictsData
            || HostedStreamingProviders.Contains(provider, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The hosted providers that actually implement a public WebSocket feed. Everything else in
        /// <see cref="HostedProviders"/> is historical-only, and asking it to stream just loops on
        /// reconnects.
        /// </summary>
        public IReadOnlyList<string> HostedStreamingProviders { get; } =
            new[] { "Bitstamp", "Binance", "Kraken", "MEXC" };

        // ── Feature flags — two tiers (Full / Hosted) ───────────────
        // Desktop-only differentiators — OFF in Hosted (only Full has them):
        public bool AllowCustomScripts    => Mode == HostMode.Full;   // server-side Roslyn = RCE; desktop only
        public bool AllowApiKeysModal     => Mode == HostMode.Full;   // no real broker keys held server-side
        public bool AllowLiveTrading      => Mode == HostMode.Full;   // real money is desktop-only; hosted = paper
        public bool AllowAiAnalyst        => Mode == HostMode.Full;   // external-LLM cost; desktop / tiered
        public bool AllowStrategies       => Mode == HostMode.Full;   // experimental auto-trading — local/desktop power feature
        public bool AllowBackgroundMonitoring => Mode == HostMode.Full; // multi-workspace background eval: N polling loops + N indicator recomputes is a desktop power feature; hosted stays single-workspace by design
        // Alerts evaluated and delivered AFTER the browser closes — the local desktop monitor, the
        // hosted server-side monitor, Web Push — and the settings that exist only for them.
        // Cody, 2026-09-11: "for the web terminal hosted version where paper trading is only
        // available, background alerts and related settings should be gated because they wouldn't
        // be useful for the website when the browser is closed." A paper trade does not need to
        // wake anyone. Email / Telegram / webhook delivery is NOT under this flag: those channels
        // also carry alerts fired while the browser is open.
        public bool AllowBackgroundAlerts => Mode == HostMode.Full;
        // Alerts that keep working after the browser closes ON THE WEBSITE: the hosted server-side
        // monitor, its email through the site's own relay, browser notifications, and the paper
        // account's resting orders and liquidations priced by the server. Cody, 2026-12-29,
        // reversing 2026-09-11 for signed-in accounts: "it would be nice for someone to log into
        // their chart, set an alert and have an email or notification sent to them about an alert
        // they set while they weren't logged in like tv allows you to do." Separate from
        // AllowBackgroundAlerts because that flag also carries the desktop's own notifier and
        // bar-close settings, which mean nothing in a browser. Guests never get it (their folders
        // are swept), and an account gets it only once its email address is confirmed; see
        // IAlertsWhileAway on the hosted head.
        public bool AllowHostedAlertsWhileAway => Mode == HostMode.Hosted;

        // On a server, a user-supplied webhook URL or SMTP host/port is an SSRF
        // primitive: "deliver my alert to https://169.254.169.254/…" or "connect
        // to 10.0.0.5:6379" probes the network the SERVER sits on, with delivery
        // success/failure spoken back as the oracle. On the desktop the same
        // config only reaches the user's own machine and LAN — where pointing a
        // webhook at Home Assistant on 192.168.x is a legitimate feature.
        public bool BlockPrivateNetworkTargets => Mode != HostMode.Full;

        // Full-app features — ON in every build:
        public bool AllowTrading          => true;   // paper-trading dashboard — the hosted educational core
        public bool AllowAlerts           => true;
        public bool AllowWorkspaceSaveLoad=> true;
        public bool AllowSymbolSearch     => true;
        public bool AllowSettingsPersist  => true;
        public bool AllowOrderBook        => true;
        public bool AllowSettingsModal    => true;
        public bool AllowSoundDesigner    => true;
        public bool AllowDrawingTools     => true;

        // ── Helpers ──────────────────────────────────────────────────────────

        /// <summary>The provider whitelist that applies to THIS mode. Full = no whitelist.</summary>
        private IReadOnlyList<string> ProviderWhitelist => HostedProviders;

        /// <summary>The market whitelist that applies to THIS mode. Full = no whitelist.</summary>
        private IReadOnlyList<string> MarketWhitelist => HostedMarkets;

        public bool IsProviderAllowed(string provider) =>
            !RestrictsData || ProviderWhitelist.Contains(provider, StringComparer.OrdinalIgnoreCase)
            || IsSharedFeed(provider);

        /// <summary>The provider a shared chart from the desktop app is opened through. It can be
        /// loaded by a link but is never listed: there is nothing in it to pick.</summary>
        public static bool IsSharedFeed(string? provider) =>
            string.Equals(provider, Sharing.Feed.SharedFeedProvider.ProviderName, StringComparison.OrdinalIgnoreCase);

        /// <summary>Intersect the discovered provider list with the whitelist.
        /// Call from MarketOrchestrator.RefreshProvidersAsync.</summary>
        public IReadOnlyList<string> FilterProviders(IReadOnlyList<string> providers)
        {
            if (!RestrictsData) return providers;
            return providers.Where(p => IsProviderAllowed(p) && !IsSharedFeed(p)).ToList();
        }

        /// <summary>Intersect the discovered market list with the whitelist.
        /// Call from MarketOrchestrator.RefreshPipelineAsync.</summary>
        public IReadOnlyList<string> FilterMarkets(IReadOnlyList<string> markets)
        {
            if (!RestrictsData) return markets;
            return markets.Where(m => MarketWhitelist.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
        }
    }
}
