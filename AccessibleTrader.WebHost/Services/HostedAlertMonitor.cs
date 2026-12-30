using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Alerts;
using AccessibleTrader.Core.Services.ChangeLog;
using AccessibleTrader.Core.Services.MarketsBrief;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Identity;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// Server-side alert evaluation for the HOSTED terminal (Tier 2 item 2,
    /// docs/archive/ROADMAP_2.0.md): every registered user's saved simple alerts keep
    /// evaluating on the server after their browser closes, delivered through
    /// THEIR configured channels (email / Telegram / webhooks — and Web Push
    /// once subscribed). The hosted sibling of <see cref="LocalBackgroundMonitor"/>,
    /// with three differences: it iterates every user directory instead of one
    /// local profile; it seeds each evaluation scope's <see cref="ICurrentUser"/>
    /// so the WHOLE per-user stack (paths, settings, alert files, channel
    /// configs) resolves exactly as it would inside that user's circuit; and it
    /// delivers through alert channels, not local speech — the server has no
    /// speakers that reach anyone.
    ///
    /// Suppression is per SYMBOL, not per user — see the loop in PollOnceAsync,
    /// which is where the rule and the reason for it are written down. (This
    /// paragraph said "per-user" until 2026-09-12, describing the version that
    /// skipped a whole user whenever any of their circuits was connected. That
    /// left every symbol they did not have open unwatched, which is the defect
    /// the per-symbol rule exists to fix. Two statements of one rule in one file,
    /// and the wrong one came first.) Bars are fetched ONCE per (provider, symbol,
    /// timeframe) per poll and shared across users; hosted market data is
    /// server-seeded (users cannot add keys), so one data service serves all.
    /// Users can opt out via the "alerts.serverSide" setting (default ON — a
    /// saved alert IS the opt-in; this just honors it when the tab is closed).
    ///
    /// <para>
    /// <b>Back on, 2026-12-29 (Cody): "revert the decision made earlier for alerts".</b> Gated
    /// off on 2026-09-11 when the website was paper-only; it now runs for signed-in accounts
    /// whose email address is confirmed (<see cref="AwayAlertsEligibility"/>), reads every price
    /// since its last look rather than two closes (<see cref="AwayPriceWindow"/>), looks at
    /// stocks every 5 minutes inside the server's one Twelve Data budget, and emails what fired
    /// through the site's relay with a daily limit (<see cref="AwayAlertMailer"/>).
    /// </para>
    /// </summary>
    public sealed class HostedAlertMonitor : BackgroundService
    {
        public const string SettingKey = SettingsKeys.ServerSideAlerts;
        /// <summary>Email what fires while away (default on once the address is confirmed).</summary>
        public const string EmailSettingKey = SettingsKeys.AwayAlertEmail;
        public const string TwelveDataProvider = "Twelve Data";
        /// <summary>How often a stock chart is looked at: Twelve Data's 800 a day are shared with the stocks pages.</summary>
        public static readonly TimeSpan StockLookOpen = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan StockLookClosed = TimeSpan.FromMinutes(60);
        public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan ChannelTimeout = TimeSpan.FromSeconds(30);

        private readonly IServiceScopeFactory _scopes;
        private readonly Core.Services.DemoPolicy _demo;
        private readonly string _usersRoot;
        private readonly Push.IWebPushSender? _push;
        private readonly ILogger<HostedAlertMonitor> _logger;

        // One persistent evaluator per user: crossing-edge state (was-below,
        // now-above) must survive across polls or every level alert would
        // re-fire on each cycle.
        private readonly Dictionary<string, AlertEvaluator> _evaluators = new(StringComparer.Ordinal);

        // The newest bar each fetched chart showed last poll, for VenueSettling: a list fetched
        // in the seconds after a bar closed can lack that bar or carry a placeholder at a stale
        // price, and an alert reads bars[^1] against bars[^2].
        private readonly Dictionary<string, DateTime> _newestSeen = new(StringComparer.OrdinalIgnoreCase);
        private readonly VenueSettling _settling = new();

        private readonly AwayDelivery _away;
        private readonly AwayPriceWindow _window = new();
        // When each stock chart was last fetched, for the 5-minute cadence.
        private readonly Dictionary<string, DateTime> _lastFetched = new(StringComparer.OrdinalIgnoreCase);
        private string _twelveDataDay = "";
        private int _twelveDataUsed;
        private bool _twelveDataWarned;

        /// <summary>What the monitor needs to reach a user who is away. All optional, for the tests.</summary>
        public sealed record AwayDelivery(
            AwayAlertMailer? Mailer = null,
            AlertStopLinks? StopLinks = null,
            AccessibleTrader.Sdk.Services.RateLimiter? TwelveDataBudget = null,
            int TwelveDataPerDay = AwayDelivery.DefaultTwelveDataPerDay,
            TimeProvider? Time = null)
        {
            /// <summary>Of the key's 800 a day: the stocks pages take about 270 on a busy day.</summary>
            public const int DefaultTwelveDataPerDay = 200;
            public const string TwelveDataPerDayKey = "HostedAlerts:TwelveDataPerDay";
        }

        public HostedAlertMonitor(
            IServiceScopeFactory scopes,
            Core.Services.DemoPolicy demo,
            string usersRoot,
            ILogger<HostedAlertMonitor> logger,
            Push.IWebPushSender? push = null,
            AwayDelivery? away = null)
        {
            _scopes = scopes;
            _demo = demo;
            _usersRoot = usersRoot;
            _logger = logger;
            _push = push;
            _away = away ?? new AwayDelivery();
        }

        /// <summary>Tests only: bars for a watch (and the number asked for) instead of a venue.</summary>
        internal Func<LocalBackgroundMonitor.Watch, int, Task<List<Ohlcv>?>>? FetchForTests { get; init; }

        private DateTime Now => (_away.Time ?? TimeProvider.System).GetUtcNow().UtcDateTime;

        /// <summary>One chart's look this poll: its bars, and the price window since the last look.</summary>
        internal sealed record ChartLook(List<Ohlcv>? Bars, (Ohlcv Previous, Ohlcv Newest)? Window)
        {
            /// <summary>Not looked at this poll (a stock chart between its looks): skipped quietly.</summary>
            internal static readonly ChartLook NotThisTime = new(new List<Ohlcv>(), null);
        }

        private static string ChartKey((string Provider, string Symbol, string Timeframe, string Market) c) =>
            $"{c.Provider}|{c.Market}|{c.Symbol}|{c.Timeframe}";

        protected override async Task ExecuteAsync(CancellationToken ct)
        {
            if (!_demo.IsHosted) return;

            _logger.LogInformation("Hosted alert monitor active (users root: {Root}, poll {Seconds}s).",
                _usersRoot, PollInterval.TotalSeconds);

            while (!ct.IsCancellationRequested)
            {
                try { await PollOnceAsync(ct); }
                catch (OperationCanceledException) { break; }
                catch (Exception ex) { _logger.LogWarning(ex, "Hosted alert poll failed; retrying next cycle."); }

                try { await Task.Delay(PollInterval, ct); }
                catch (OperationCanceledException) { break; }
            }
        }

        internal async Task PollOnceAsync(CancellationToken ct)
        {
            var userKeys = EnumerateUserKeys(_usersRoot);
            if (userKeys.Count == 0) return;

            // One shared data scope per poll: hosted market data keys are
            // server-seeded and identical for every user.
            using var dataScope = _scopes.CreateScope();
            var data = dataScope.ServiceProvider.GetRequiredService<IDataService>();
            if (FetchForTests == null)
            {
                await data.InitializeAsync(dataScope.ServiceProvider.GetRequiredService<IPluginLoaderService>());
                await data.ConfigureStoredKeyProvidersAsync();
            }
            var barsCache = new Dictionary<(string Provider, string Symbol, string Timeframe, string Market), ChartLook>();
            var outbox = new Dictionary<string, Outgoing>(StringComparer.Ordinal);

            foreach (var userKey in userKeys)
            {
                ct.ThrowIfCancellationRequested();

                // Suppression is per SYMBOL, not per user.
                //
                // This used to be `if (ActiveCircuitsForUser(userKey) > 0) continue;` —
                // skipping the user entirely while any of their circuits was connected, on
                // the grounds that the in-session pipeline owns delivery then. But the
                // in-session pipeline only evaluates alerts whose Symbol matches the chart on
                // screen, BackgroundWorkspaceMonitor covers other open TABS only and is
                // opt-in and desktop-gated. So an alert on a symbol with no tab open was
                // evaluated by NOBODY while the browser was connected: **closing your browser
                // made more of your alerts work than leaving it open.**
                //
                // Now the in-session pipeline keeps the alerts it can genuinely see and the
                // server takes the rest. An empty set (user offline) suppresses nothing.
                var onScreen = WebHostBrowserCircuitHandler.OnScreenSymbolsForUser(userKey);

                try
                {
                    await EvaluateUserAsync(userKey, data, barsCache, onScreen, outbox, ct);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Hosted alert evaluation failed for user {User}.", userKey);
                }
            }

            await SendOutboxAsync(outbox, ct);

            // Users deleted between polls must not pin evaluator state forever.
            foreach (var stale in _evaluators.Keys.Where(k => !userKeys.Contains(k)).ToList())
            {
                _evaluators.Remove(stale);
                _lastUnwatchableByUser.Remove(stale);
            }
        }

        // Once per user per distinct set — a server-side alert the server cannot
        // evaluate must at least be named in the log, not silently skipped forever.
        private readonly Dictionary<string, string> _lastUnwatchableByUser = new(StringComparer.Ordinal);

        private void WarnOnceAboutUnwatchable(
            string userKey, IReadOnlyList<(AlertDefinition Alert, string Reason)> unwatchable)
        {
            var key = string.Join("|", unwatchable.Select(u => u.Alert.Id).OrderBy(id => id, StringComparer.Ordinal));
            if (_lastUnwatchableByUser.TryGetValue(userKey, out var prev) && prev == key) return;
            _lastUnwatchableByUser[userKey] = key;
            if (unwatchable.Count == 0) return;

            _logger.LogWarning(
                "{Count} active alert(s) for {User} cannot be evaluated server-side: {Detail}. " +
                "They still work while the user's chart is open.",
                unwatchable.Count, userKey,
                string.Join("; ", unwatchable.Select(u => $"'{u.Alert.Name}' — {u.Reason}")));
        }

        /// <summary>What one user is to be emailed after this poll.</summary>
        internal sealed record Outgoing(string Email, List<AwayNotice> Notices);

        private async Task SendOutboxAsync(Dictionary<string, Outgoing> outbox, CancellationToken ct)
        {
            if (_away.Mailer is not { } mailer) return;
            foreach (var (userKey, mail) in outbox)
            {
                if (mail.Notices.Count == 0) continue;
                try
                {
                    var result = await mailer.SendAsync(Path.Combine(_usersRoot, userKey), mail.Email, mail.Notices, ct);
                    _logger.LogInformation("Away email for {User}: {Result} ({Count} item(s)).", userKey, result, mail.Notices.Count);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { _logger.LogWarning(ex, "Away email failed for {User}.", userKey); }
            }
        }

        private async Task EvaluateUserAsync(
            string userKey,
            IDataService data,
            Dictionary<(string Provider, string Symbol, string Timeframe, string Market), ChartLook> barsCache,
            IReadOnlySet<string> onScreenSymbols,
            Dictionary<string, Outgoing> outbox,
            CancellationToken ct)
        {
            using var scope = _scopes.CreateScope();
            if (scope.ServiceProvider.GetService<ICurrentUser>() is not CurrentUser current) return;
            // Seeding the scoped ICurrentUser makes UserScopedPathService — and
            // therefore settings, alerts, and channel configs — resolve to this
            // user's directory, exactly as inside their own circuit.
            current.Set(userKey);

            var settings = scope.ServiceProvider.GetRequiredService<ISettingsManager>();
            bool serverSideOn = settings.GetSetting(SettingKey)?.ToObject<bool>() ?? true;

            // Signed-in accounts only. Guests' folders are not under users/, so they never reach
            // here; a folder whose account is gone (deleted) is not worked on.
            var users = scope.ServiceProvider.GetService<UserManager<AppUser>>();
            var user = users == null ? null : await users.FindByIdAsync(userKey);
            if (user == null) return;
            bool emailOn = settings.GetSetting(EmailSettingKey)?.ToObject<bool>() ?? true;
            // Alerts need a confirmed address and the watching switch (AwayAlertsEligibility).
            bool watchAlerts = AwayAlertsEligibility.WhyNot(user, serverSideOn) == null;

            // This user's Alt+U log. The scope's path service already points at their folder,
            // so the entry lands in the same change-log.json their circuit writes.
            var changeLog = scope.ServiceProvider.GetService<ChangeLogStore>();

            // The paper account first, so its fills go in the same email as this look's alerts.
            // Every account's, whatever the switches say: a resting order is an instruction the
            // user already gave, and a stop that waits for the browser to open is not a stop.
            // Cody, 2026-12-29: "all orders should be respected and that's because it is a
            // paper account." Only the EMAIL waits on a confirmed address and the email switch,
            // so the site never mails a stranger.
            await KeepPaperAsync(userKey, scope, data, barsCache, changeLog,
                user.EmailConfirmed && emailOn && !string.IsNullOrWhiteSpace(user.Email) ? user.Email : null,
                outbox, ct);
            if (!watchAlerts) return;

            var alerts = scope.ServiceProvider.GetRequiredService<IWorkspaceLibraryService>().LoadAlerts();
            // This monitor still evaluates against a BLANK chart (WorkspaceState.Initial below),
            // so it keeps the refusal list the local monitor outgrew on 2026-09-11.
            WarnOnceAboutUnwatchable(userKey, LocalBackgroundMonitor.DeriveUnwatchable(alerts, BackgroundWatchability.WhyUnwatchableWithoutAChart));
            var watches = LocalBackgroundMonitor.DeriveWatches(alerts, BackgroundWatchability.WhyUnwatchableWithoutAChart);
            if (watches.Count == 0) return;

            if (!_evaluators.TryGetValue(userKey, out var evaluator))
            {
                evaluator = new AlertEvaluator(
                    new AccessibleTrader.Core.Services.Accessibility.SdkCandlePatternAnalyzer(),
                    new AccessibleTrader.Core.Services.Accessibility.IndicatorContextAnalyzer())
                {
                    // Price crossings read the window's high and low: see AwayPriceWindow.
                    CrossingsReadTheRange = true,
                };
                _evaluators[userKey] = evaluator;
            }

            foreach (var watch in watches)
            {
                ct.ThrowIfCancellationRequested();

                // The in-session pipeline is already watching these; evaluating them here
                // too would double-deliver every email, Telegram message and push. Per alert:
                // the browser evaluates an alert only on the chart it was set on (AlertScope),
                // so a 4-hour alert is not covered by the 1-day tab of the same symbol.
                var mine = watch.Alerts
                    .Where(a => !onScreenSymbols.Contains(AccessibleTrader.Core.Services.Alerts.AlertScope.CoverageKey(a, watch.Symbol)))
                    .ToList();
                if (mine.Count == 0) continue;

                // Market is part of the key: two users watching one symbol on
                // different sub-types (Spot vs Futures) must not share a fetch.
                var key = (watch.Provider, watch.Symbol, watch.Timeframe, watch.Market);
                if (!barsCache.TryGetValue(key, out var look))
                {
                    look = await LookAtChartAsync(data, watch, key, ct);
                    barsCache[key] = look; // failures cached too: one failed fetch per poll, not per user
                }
                var bars = look.Bars;

                // A dead feed is reported, not just skipped.
                //
                // This used to be a bare `continue`: no consecutive-failure counter, no
                // notification, nothing that ever said "we can no longer watch BTC/USD". The
                // provider's API key expires at 02:00 and the user's stop-loss alert is
                // watching nothing until they happen to notice. Being told your alerts have
                // stopped is strictly more useful than being told nothing, even though the
                // news is bad.
                if (bars == null)
                {
                    await ReportFeedFailureAsync(userKey, watch, ct);
                    continue;
                }
                NoteFeedRecovered(userKey, watch.Symbol);

                if (!HasComparableBars(bars)) continue;

                var state = WorkspaceState.Initial with { SymbolDisplayName = watch.Symbol };
                var fired = new List<AlertFired>();
                // Price crossings and touches read every price since the last look; patterns,
                // direction changes and the rest read the real bars.
                var plain = mine.Where(a => !AwayPriceWindow.ReadsTheWindow(a)).ToList();
                var windowed = mine.Where(AwayPriceWindow.ReadsTheWindow).ToList();
                if (plain.Count > 0)
                    fired.AddRange(evaluator.EvaluateAlerts(plain, state, bars[^1], bars[^2], new Dictionary<string, double>()));
                if (windowed.Count > 0 && look.Window is { } window)
                    fired.AddRange(evaluator.EvaluateAlerts(windowed, state, window.Newest, window.Previous, new Dictionary<string, double>()));

                foreach (var f in fired)
                {
                    // The text names the user's symbol, level and direction: their trading intent,
                    // which does not belong in the shared server log. The id is enough to trace it.
                    _logger.LogInformation("Hosted alert {AlertId} fired for {User}.", f.Definition.Id, userKey);
                    _logger.LogDebug("Hosted alert {AlertId} text: {Text}", f.Definition.Id, f.SpeechText);

                    // No headless bus exists on this head, so this is where a server-side fire
                    // reaches the change log. The in-circuit recorder owns anything on screen.
                    if (changeLog != null)
                        await changeLog.AppendAsync(
                            ChangeLogRecorder.MapAlert(f, DateTime.UtcNow)).ConfigureAwait(false);

                    var channels = scope.ServiceProvider.GetServices<IAlertChannel>();
                    await DeliverToChannelsAsync(channels, f, _logger, ct).ConfigureAwait(false);

                    if (_push != null)
                    {
                        try { await _push.SendToUserAsync(userKey, "Accessible Trader alert", f.SpeechText, ct); }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) { _logger.LogWarning(ex, "Web Push fan-out failed for {User}.", userKey); }
                    }

                    if (emailOn && !string.IsNullOrWhiteSpace(user!.Email))
                        AddToOutbox(outbox, userKey, user.Email,
                            new AwayNotice(f.SpeechText, StopLink: _away.StopLinks?.LinkFor(userKey, f.Definition.Id)));
                }
            }
        }

        private static void AddToOutbox(Dictionary<string, Outgoing> outbox, string userKey, string email, AwayNotice notice)
        {
            if (!outbox.TryGetValue(userKey, out var mail))
                outbox[userKey] = mail = new Outgoing(email, new List<AwayNotice>());
            mail.Notices.Add(notice);
        }


        /// <summary>
        /// Feeds an account's paper trades while none of its tabs is open, and passes on
        /// what filled (<see cref="AwayPaperTrades"/>). The account is the user's one shared
        /// account from <see cref="PaperAccountHub"/>, built from its file if no tab has built it
        /// since the server started, so a tab opening later trades on the same account.
        /// </summary>
        private async Task KeepPaperAsync(
            string userKey, IServiceScope scope, IDataService data,
            Dictionary<(string Provider, string Symbol, string Timeframe, string Market), ChartLook> barsCache,
            ChangeLogStore? changeLog, string? email, Dictionary<string, Outgoing> outbox, CancellationToken ct)
        {
            // An open tab feeds every chart the account is exposed on (BackgroundMonitoringService)
            // and says what fills. Feeding here as well would only race it. Once it closes, each
            // chart is picked up from the last bar the tab fed (AwayPaperTrades.BarsToFeed).
            if (WebHostBrowserCircuitHandler.ActiveCircuitsForUser(userKey) > 0) return;
            if (scope.ServiceProvider.GetService<PaperAccountHub>() is not { } hub) return;
            var paths = scope.ServiceProvider.GetRequiredService<IPlatformPathService>();
            // An account that never traded has no file (every trade saves it), and building one
            // would only hold memory.
            if (!File.Exists(Path.Combine(paths.AppDataDirectory, PaperTradingProvider.StateFileName))) return;

            var store = scope.ServiceProvider.GetRequiredService<IWorkspaceStore>();
            // The poll's data service, already started; it is not disposed with its scope.
            var account = hub.ForUser(userKey, () => new PaperTradingProvider(
                store, paths, scope.ServiceProvider.GetRequiredService<ILogger<PaperTradingProvider>>(),
                eventBus: null, dataService: data));
            // This scope's chart ends with the poll; a tab that opens later attaches its own.
            if (ReferenceEquals(account.PrimaryStore, store)) account.TakePrimaryAttachment().Dispose();

            var exposed = account.ExposedIdentities();
            if (exposed.Count == 0) return;

            var resting = (await account.GetOpenOrdersAsync()).Select(o => o.Id).ToHashSet(StringComparer.Ordinal);
            var updates = new List<AccessibleTrader.Sdk.Trading.OrderUpdate>();
            using (account.OrderUpdateStream.Subscribe(u => { lock (updates) updates.Add(u); }))
            {
                foreach (var id in exposed)
                {
                    ct.ThrowIfCancellationRequested();
                    var watch = new LocalBackgroundMonitor.Watch(id.Provider, id.Symbol, id.Timeframe,
                        Array.Empty<AlertDefinition>(), id.Market);
                    var key = (watch.Provider, watch.Symbol, watch.Timeframe, watch.Market);
                    if (!barsCache.TryGetValue(key, out var look))
                    {
                        look = await LookAtChartAsync(data, watch, key, ct);
                        barsCache[key] = look;
                    }
                    if (look.Bars is not { Count: > 0 } bars) continue;

                    string stream = IPaperTradingProvider.StreamOf(id);
                    foreach (var bar in AwayPaperTrades.BarsToFeed(account.LastBarDate(id.Symbol, stream), bars))
                        account.ProcessBar(id.Symbol, bar, stream);
                }
            }

            var now = DateTime.UtcNow;
            List<AccessibleTrader.Sdk.Trading.OrderUpdate> seen;
            lock (updates) seen = updates.ToList();
            foreach (var u in seen)
            {
                // Only what the bars did. A tab opening while this ran places its own orders and
                // says its own fills.
                if (!resting.Contains(u.OrderId) && !AwayPaperTrades.IsLiquidation(u)) continue;
                if (AwayPaperTrades.NoticeFor(u) is not { } notice) continue;

                // The symbol and price are the user's trade; the log gets the fact, not the text.
                _logger.LogInformation("Paper order {Status} for {User} while away.", u.Status, userKey);
                if (changeLog != null && AwayPaperTrades.ChangeLogFor(u, now) is { } entry)
                    await changeLog.AppendAsync(entry).ConfigureAwait(false);

                if (_push != null)
                {
                    var (title, body) = AwayPaperTrades.PushFor(notice);
                    try { await _push.SendToUserAsync(userKey, title, body, ct); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { _logger.LogWarning(ex, "Web Push fan-out failed for {User}.", userKey); }
                }

                if (email != null) AddToOutbox(outbox, userKey, email, notice);
            }
        }

        /// <summary>
        /// Fetches one chart for this poll, or decides not to: a stock chart is looked at every
        /// <see cref="StockLookOpen"/> while the market is open and every <see cref="StockLookClosed"/>
        /// while it is shut, waits its turn in the server's one Twelve Data budget, and stops for
        /// the day at <see cref="AwayDelivery.TwelveDataPerDay"/>. Enough bars are asked for to
        /// cover every bar since the last look, so a slow look misses no price.
        /// </summary>
        private async Task<ChartLook> LookAtChartAsync(
            IDataService data, LocalBackgroundMonitor.Watch watch,
            (string Provider, string Symbol, string Timeframe, string Market) key, CancellationToken ct)
        {
            string chart = ChartKey(key);
            var now = Now;
            if (IsTwelveData(watch.Provider))
            {
                DateTime? last = _lastFetched.TryGetValue(chart, out var lf) ? lf : null;
                if (!StockLookDue(last, now, MarketsMarketPages.StocksRegularOpen(now))) return ChartLook.NotThisTime;
                if (!SpendTwelveData(now)) return ChartLook.NotThisTime;
                _lastFetched[chart] = now;
                if (_away.TwelveDataBudget is { } budget) await budget.WaitAsync(ct);
            }

            var since = _window.LastBarSeen(chart) is { } seen ? now - seen : (TimeSpan?)null;
            var bars = await FetchBarsAsync(data, watch, BarsToFetch(since, watch.Timeframe), ct);
            if (bars == null) return new ChartLook(null, null);
            if (!HasComparableBars(bars)) return new ChartLook(bars, null);
            bars = SetAsideIfUnsettled(key, bars);
            if (!HasComparableBars(bars)) return new ChartLook(bars, null);
            return new ChartLook(bars, _window.Look(chart, bars));
        }

        internal static bool IsTwelveData(string provider) =>
            string.Equals(provider, TwelveDataProvider, StringComparison.OrdinalIgnoreCase);

        /// <summary>Whether a stock chart is due a look. Pure.</summary>
        internal static bool StockLookDue(DateTime? lastFetched, DateTime now, bool marketOpen) =>
            lastFetched is not { } last || now - last >= (marketOpen ? StockLookOpen : StockLookClosed);

        /// <summary>
        /// Bars to ask for: every bar since the one the last look was inside, plus two. Three on a
        /// first look (as before), at most thirty. Pure.
        /// </summary>
        internal static int BarsToFetch(TimeSpan? sinceLastBarSeen, string timeframe)
        {
            long ms = TimeframeUtility.ToMilliseconds(timeframe);
            if (sinceLastBarSeen is not { } since || ms <= 0 || since <= TimeSpan.Zero) return 3;
            double bars = Math.Ceiling(since.TotalMilliseconds / ms) + 2;
            return (int)Math.Clamp(bars, 3, 30);
        }

        /// <summary>Counts one Twelve Data request against today's allowance; false once it is spent.</summary>
        internal bool SpendTwelveData(DateTime now)
        {
            string day = now.ToString("yyyy-MM-dd");
            if (day != _twelveDataDay) { _twelveDataDay = day; _twelveDataUsed = 0; _twelveDataWarned = false; }
            if (_twelveDataUsed >= _away.TwelveDataPerDay)
            {
                if (!_twelveDataWarned)
                    _logger.LogWarning("Stock alerts reached today's {Limit} Twelve Data requests; stock charts wait until midnight UTC.", _away.TwelveDataPerDay);
                _twelveDataWarned = true;
                return false;
            }
            _twelveDataUsed++;
            return true;
        }

        /// <summary>
        /// Whether a fetch returned enough bars to evaluate a crossing.
        ///
        /// <para>
        /// TWO, not one, and the number is load-bearing rather than defensive tidiness: the
        /// evaluation below reads <c>bars[^1]</c> against <c>bars[^2]</c>, so a one-bar answer
        /// throws <see cref="ArgumentOutOfRangeException"/> from the range operator. That
        /// exception does not fail loudly — <c>PollOnceAsync</c> catches per user and logs a
        /// warning, which means a single short answer from one provider ABANDONS EVERY
        /// REMAINING WATCH FOR THAT USER on that poll, silently, for as long as the feed keeps
        /// answering short. A blind user's only signal is the absence of an alert.
        /// </para>
        ///
        /// <para>
        /// Extracted to a named seam because the loop it guards needs the whole per-user DI
        /// stack to reach, and this repo has already learned that an inline bound nobody can
        /// call directly is a bound nobody tests — every one of the nine survivors in the
        /// 2026-08-29 mutation campaign was exactly that.
        /// </para>
        /// </summary>
        internal static bool HasComparableBars(IReadOnlyList<Ohlcv>? bars) => bars is { Count: >= 2 };

        /// <summary>
        /// The list as fetched, or an EMPTY list when it looks caught while the venue was still
        /// settling (see <see cref="VenueSettling"/>). Empty, not null: null is a failed fetch
        /// and reports a dead feed; empty is skipped quietly by <see cref="HasComparableBars"/>
        /// and the next poll tries again.
        /// </summary>
        internal List<Ohlcv> SetAsideIfUnsettled((string Provider, string Symbol, string Timeframe, string Market) chart, List<Ohlcv> bars)
        {
            string key = $"{chart.Provider}|{chart.Market}|{chart.Symbol}|{chart.Timeframe}";
            DateTime? previous = _newestSeen.TryGetValue(key, out var seen) ? seen : null;
            if (_settling.ShouldSkip(key, bars, previous)) return new List<Ohlcv>();
            _newestSeen[key] = bars[^1].Date;
            return bars;
        }

        // ── Dead-feed detection ──────────────────────────────────────────────
        //
        // Keyed on (user, symbol) rather than symbol alone: two users can watch the same
        // symbol through different credentials, so one user's key expiring is not the other's
        // feed going down, and telling them both would be a false alarm for one of them.

        /// <summary>
        /// The escalation, the once-only latch and the reset — shared with
        /// <see cref="LocalBackgroundMonitor"/>, which used to carry its own copy of all three.
        /// </summary>
        private readonly DeadFeedTracker<(string User, string Symbol)> _deadFeeds = new();

        /// <remarks>Internal rather than private so the escalation can be driven directly —
        /// the loop that calls it needs the whole per-user DI stack to reach.</remarks>
        internal async Task ReportFeedFailureAsync(
            string userKey, LocalBackgroundMonitor.Watch watch, CancellationToken ct)
        {
            if (_deadFeeds.NoteFailure((userKey, watch.Symbol)) is not int n) return;

            string text = $"Alert monitoring stopped for {watch.Symbol}: {watch.Provider} has "
                        + $"failed {n} times in a row. Alerts on this symbol are not being watched.";
            _logger.LogWarning("Hosted alert feed dead for {User}/{Symbol}: {Text}",
                userKey, watch.Symbol, text);

            if (_push == null) return;
            try { await _push.SendToUserAsync(userKey, "Alert monitoring stopped", text, ct); }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not push the dead-feed notice to {User}.", userKey);
            }
        }

        /// <remarks>The hosted monitor does not announce the recovery — the return value is
        /// discarded deliberately. A push saying "monitoring resumed" would arrive as a phone
        /// notification for a user who may never have seen the failure one; the local monitor,
        /// which speaks to somebody sitting at the machine, does say it.</remarks>
        internal void NoteFeedRecovered(string userKey, string symbol)
            => _deadFeeds.NoteRecovery((userKey, symbol));

        private async Task<List<Ohlcv>?> FetchBarsAsync(
            IDataService data, LocalBackgroundMonitor.Watch watch, int limit, CancellationToken ct)
        {
            if (FetchForTests != null) return await FetchForTests(watch, limit);
            try
            {
                var provider = await data.GetProviderAsync(watch.Provider);
                if (provider == null) return null;
                // A timeframe the venue does not serve is built the way the chart builds it.
                return await BackgroundBarFetch.FetchAsync(
                    provider, new ResamplerService(), watch.Market, watch.Symbol, watch.Timeframe, limit);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Hosted alert fetch failed for {Symbol} on {Provider}.",
                    watch.Symbol, watch.Provider);
                return null;
            }
        }

        /// <summary>Fan-out mirroring AlertDeliveryService's semantics: every
        /// configured channel, bounded per-channel timeout, one failure never
        /// starves the rest. Internal static for direct testing.</summary>
        internal static async Task DeliverToChannelsAsync(
            IEnumerable<IAlertChannel> channels, AlertFired fired, ILogger logger, CancellationToken ct)
        {
            foreach (var channel in channels)
            {
                bool configured;
                try { configured = channel.IsConfigured; }
                catch { continue; }
                if (!configured) continue;

                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeout.CancelAfter(ChannelTimeout);
                    await channel.SendAsync(fired, timeout.Token);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Hosted alert delivery via {Channel} failed.", channel.Id);
                }
            }
        }

        /// <summary>User directories that contain saved alerts. Pure; internal
        /// for direct testing. The "anon" slot is transient demo state, never a
        /// registered user.</summary>
        internal static IReadOnlyList<string> EnumerateUserKeys(string usersRoot)
        {
            try
            {
                if (!Directory.Exists(usersRoot)) return Array.Empty<string>();
                return Directory.GetDirectories(usersRoot)
                    .Select(Path.GetFileName)
                    .Where(name => !string.IsNullOrEmpty(name) && name != "anon")
                    .Cast<string>()
                    .Where(name => File.Exists(Path.Combine(usersRoot, name, "Workspaces", "alerts.json")))
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToList();
            }
            catch
            {
                return Array.Empty<string>();
            }
        }
    }
}
