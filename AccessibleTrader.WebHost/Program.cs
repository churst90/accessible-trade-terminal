using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AccessibleTrader.Core.Services;
using AccessibleTrader.WebHost;
using AccessibleTrader.WebHost.Account;
// Looks unused — it is not. `App` is a Razor component, and the Razor
// declaration pre-pass compiles this file before the components exist, so the
// namespace has to be imported explicitly there. An "unused using" sweep that
// only sees the final compilation will offer to delete this line; don't.
using AccessibleTrader.WebHost.Components;
using AccessibleTrader.WebHost.Services;

// Everything this app emits — spoken numbers, JSON payloads, request URLs — is English and
// dot-decimal; nothing is localized. Pinning the process culture is the only fix that covers
// bare $"{value}" interpolation, which no source scan can enumerate. Per-site InvariantCulture
// in providers stays as defense in depth for plugins hosted outside these entry points.
// Guarded by CultureInvariantScanTests.EveryHostPinsInvariantCultureBeforeItsFirstRealAction.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// Hosted:LiveSettingsFile names a JSON file read after everything else and again whenever it changes, for
// the settings an operator changes on a running server (Pine:Enabled, the Pine limits). Missing is fine. A
// file that does not parse is skipped, so its settings fall back to their defaults, rather than the reload
// throwing on a background thread and stopping the server.
if (builder.Configuration["Hosted:LiveSettingsFile"] is { Length: > 0 } liveSettings)
    builder.Configuration.AddJsonFile(source =>
    {
        source.Path = Path.GetFullPath(liveSettings);
        source.Optional = true;
        source.ReloadOnChange = true;
        source.ResolveFileProvider();
        source.OnLoadException = failed =>
        {
            Console.Error.WriteLine($"Hosted:LiveSettingsFile {liveSettings} could not be read, so its settings are at their defaults: {failed.Exception.Message}");
            failed.Ignore = true;
        };
    });

// Multi-user web host: each Blazor circuit (browser connection) is its own DI scope,
// so per-visitor state services are registered Scoped (see ServiceCollectionExtensions
// + docs/archive/WEBHOST_MULTI_USER_SCOPING.md). Validate that nothing captures a Scoped service
// in a Singleton (captive dependency) or resolves Scoped from the root provider —
// ValidateOnBuild fails fast at startup with the exact offenders so they can be fixed.
builder.Host.UseDefaultServiceProvider(o =>
{
    o.ValidateScopes = true;
    o.ValidateOnBuild = true;
});

// Load the static-web-assets manifest in every environment, not just
// Development. CreateBuilder only auto-calls this when ASPNETCORE_ENVIRONMENT
// is "Development" — without it, blazor.web.js, the RCL's scoped-CSS bundle,
// and host-app styles all 404 in Production-style runs (e.g. plain `dotnet
// run` on Windows without a launchSettings.json).
builder.WebHost.UseStaticWebAssets();

// --no-launch → skip the browser auto-launch (useful when running headless or
//               attaching from VS Code). Also settable as config Launch:Disabled=true,
//               because WebApplicationFactory-based integration tests can pass settings
//               but not command-line args.
// The old public demo head (--demo, Demo:Enabled) was removed on 2026-12-26. The flag is not
// read: passing it changes nothing. The website serves everyone from the hosted head
// (--accounts) at /terminal/, with guests who need no account.
bool autoLaunch = !args.Contains("--no-launch")
    && !builder.Configuration.GetValue<bool>("Launch:Disabled");

// --accounts (or Accounts:Enabled=true) → hosted multi-user mode: ASP.NET Core Identity
// login + per-user persistence. OFF by default, so the local single-user mode
// (and the MAUI head) are completely unaffected. See docs/archive/HOSTED_AUTH_PERSISTENCE_DESIGN.md.
bool accountsEnabled = args.Contains("--accounts")
    || builder.Configuration.GetValue<bool>("Accounts:Enabled");
string? accountsDataRoot = builder.Configuration["Accounts:DataRoot"];

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    // A paste arrives as one message, with the text in it twice (the event's value and the field's), so
    // SignalR's 32 KB default dropped the connection on a 16 KB Pine script, desktop and website alike.
    // 1 MB takes the website's 200 KB scripts, and any desktop script, with room to spare.
    .AddHubOptions(o => o.MaximumReceiveMessageSize = 1024 * 1024);

var dataProtection = builder.Services.AddDataProtection()
    .SetApplicationName("AccessibleTrader.WebHost");

// Hosted accounts: persist the DataProtection keyring to disk so auth cookies and
// antiforgery tokens survive process restarts — otherwise every restart silently logs
// every user out and breaks in-flight form posts. Keys live under the accounts data root.
if (accountsEnabled)
{
    var keyRing = Path.Combine(
        string.IsNullOrWhiteSpace(accountsDataRoot)
            ? new WebHostPathService().AppDataDirectory
            : accountsDataRoot!,
        "dp-keys");
    // The ring is persisted WITHOUT ProtectKeysWith* — on Linux that is plaintext XML
    // holding the master keys for the auth cookie, the antiforgery token and every
    // encrypted secret on the instance. SERVER_SETUP documents `chmod -R 700` and that
    // is the right operational answer, but documentation is not a control: assert it
    // here, and refuse to serve if it cannot hold. See KeyRingPolicy.
    AccessibleTrader.WebHost.Services.KeyRingPolicy.EnsurePrivate(keyRing);
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyRing));
}

builder.Services.AddAccessibleTraderWebHostServices();

// Central feature policy — two tiers (see DemoPolicy / HostMode):
//   Full   (no flags) — desktop + local web, everything on
//   Hosted (--accounts) — full app MINUS desktop-only scripts / real-money trading /
//                         broker keys / AI analyst (paper trading + everything else ON)
var hostMode = accountsEnabled ? HostMode.Hosted
             :                    HostMode.Full;
var demoPolicy = new DemoPolicy(hostMode);
builder.Services.AddSingleton(demoPolicy);
// The withdrawal release gate, injected rather than read off a static so the markup that
// depends on it can be rendered both ways in tests. Shipped == closed for 2.4.0.
builder.Services.AddSingleton(AccessibleTrader.Core.Services.Trading.WithdrawalReleasePolicy.Shipped);

// Local background monitoring (HostMode.Full only): the server process outlives
// the browser tab, so alerts keep evaluating — delivered as a NOTIFICATION plus a
// sound, which is the one headless channel (speech went with the browser; the
// event's subject decides the channel, and with no browser nothing is focused).
// Registered only for Full because the
// singleton needs the singleton path service (hosted swaps it per-user), and
// because on hosted/demo the server has no speakers that reach the user anyway.
if (hostMode == HostMode.Full)
{
    // Shared recent-alerts list (unread/read/dismissed) feeding the tray's label and page,
    // plus the alert-snooze flag the tray sets and the monitor honours.
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.RecentAlertsBuffer>();
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.Tray.AlertSnooze>();
    // Per-circuit bridge: records browser-open alerts into the shared buffer too. The monitor
    // files the ones IT fires, and coverage guarantees the two sets do not overlap — a symbol an
    // open circuit is watching is that circuit's. Instantiated per circuit by the circuit handler.
    builder.Services.AddScoped<AccessibleTrader.WebHost.Services.InSessionAlertRecorder>();
    // Sound, toast and speech for the monitor, behind a seam: the PATH probing and the
    // Process.Start calls live in the presenter, so the monitor itself is constructible in a
    // test and its dead-feed escalation can be driven without spawning anything.
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.IDesktopAlertPresenter,
                                  AccessibleTrader.WebHost.Services.ProcessDesktopAlertPresenter>();
    // ONE DI scope for the life of the process — the terminal's session with no UI. The
    // monitor used to build a throwaway scope per poll, so nothing inside one could hold a
    // subscription for longer than a tick; "browser closed" is now "a session that happens to
    // have no browser", and the ordinary in-session subscribers live in it unchanged. Disposed
    // by the container on shutdown, which disposes the scope and every subscription in it.
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.HeadlessSession>();
    builder.Services.AddHostedService<AccessibleTrader.WebHost.Services.LocalBackgroundMonitor>();
    // Phase 2: order fills, stops and take-profits with the browser closed. Keeps the live
    // order stream of every venue with an active stored key and open work hooked to the
    // headless session; HeadlessOrderAnnouncer speaks/toasts/sounds the result, and
    // CircuitOrderCoverage decides per venue which of the two owners says it. Same opt-in
    // switch as the alert monitor. HEADLESS REPORTS; IT NEVER ACTS.
    builder.Services.AddHostedService<AccessibleTrader.WebHost.Services.HeadlessOrderWatch>();
    // One notification when the last browser connection goes away: "the browser is closed, the
    // terminal keeps running". Cody, 2026-09-11 — a blind user closing a browser has no visual
    // cue that a background process survived it, and the alternative to being told is finding
    // out by not hearing an alert. Debounced off BrowserPresence's 1→0 edge so a reload and a
    // network blip say nothing; see BrowserFarewellService for why no lifecycle hook will do.
    builder.Services.AddHostedService<AccessibleTrader.WebHost.Services.BrowserFarewellService>();
    // The updater (2.19, Cody 2026-12-24): checks the website at startup and every hour. A new
    // version opens the update window in the newest open tab, or with the browser closed the
    // server chimes and sends a notification. A copy run from source has no marker and never
    // checks. Full only: the hosted server is updated at a release, not by itself.
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.WebHostUpdateHead>();
    builder.Services.AddSingleton(sp => new AccessibleTrader.Core.Services.Updates.UpdateHub(
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.WebHostUpdateHead>()));
    builder.Services.AddSingleton(sp => AccessibleTrader.Core.Services.Updates.UpdateService.ForThisCopy(
        sp.GetRequiredService<AccessibleTrader.Core.Services.IPlatformPathService>(),
        sp.GetRequiredService<AccessibleTrader.Core.Services.Updates.UpdateHub>(),
        new HttpClient { Timeout = TimeSpan.FromMinutes(30) }));
    builder.Services.AddHostedService<AccessibleTrader.WebHost.Services.UpdateBackgroundService>();
    // Signing in to the website account from the desktop app (Settings, Account): the browser flow
    // comes back to this server's own loopback address, see WebHostLoopbackReceiver and the route
    // below. Full only: the hosted site has its own account pages.
    builder.Services.AddDesktopAccountSignIn();
    // Sharing a chart from the desktop app, through the sharing service (the website shares in-process, below).
    builder.Services.AddDesktopSharing();
    // In-session desktop notifications for events the trader cannot see — another open tab, a
    // market with no tab open — through the same presenter the monitor uses, so on Linux the
    // MATE notification daemon shows them and Orca can present them, on macOS they land in
    // Notification Center, and on Windows in the Action Center. The chart IN FRONT of the
    // trader is spoken in the live region and never toasted. Full only: the hosted
    // server's desktop is not the user's, and its Web Push path is the equivalent there.
    // Every other mode keeps the NullDesktopNotifier registered by
    // AddAccessibleTraderWebHostServices; this later registration replaces it.
    builder.Services.AddSingleton<AccessibleTrader.Core.Services.Notifications.IDesktopNotifier,
                                  AccessibleTrader.WebHost.Services.LocalDesktopNotifier>();
    // Cross-platform panel tray (Linux verified; Windows/macOS best-effort). Gives a control
    // surface — reopen the UI, review alerts, silence, status, copy address, toggle
    // monitoring, quit — with the browser closed. Never registered on the hosted server.
    builder.Services.AddHostedService<AccessibleTrader.WebHost.Services.Tray.DesktopTrayService>();
    // A Dot Pad on Linux, through our own serial driver (the Linux SDK has no graphic
    // API). Full only, like the notifier above: the Dot Pad is plugged into the machine
    // the server runs on, and on the hosted server that machine is not the user's.
    // Written from BRLTTY's description of the protocol; UNVERIFIED on hardware (see
    // SerialDotPadNative). A Canute 360 too, the same way (from BRLTTY's Canute driver;
    // also UNVERIFIED): the chart goes to whichever of the two answers first. Every other
    // case keeps the registrations from AddAccessibleTraderWebHostServices.
    if (OperatingSystem.IsLinux())
    {
        builder.Services.AddScoped<AccessibleTrader.Core.Services.Accessibility.Dotpad.IDotPadNative,
                                   AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial.SerialDotPadNative>();
        builder.Services.AddScoped<AccessibleTrader.Core.Services.Accessibility.ITactileDriver>(sp => new AccessibleTrader.Core.Services.Accessibility.FirstConnectedTactileDriver(new AccessibleTrader.Core.Services.Accessibility.ITactileDriver[]
        {
            ActivatorUtilities.CreateInstance<AccessibleTrader.Core.Services.Accessibility.Dotpad.DotpadTactileDriver>(sp),
            new AccessibleTrader.Core.Services.Accessibility.Canute.CanuteTactileDriver(
                sp.GetRequiredService<ILogger<AccessibleTrader.Core.Services.Accessibility.Canute.CanuteTactileDriver>>()),
        }));
    }
}

// Hosted server-side alerts (HostMode.Hosted only): every registered user's
// saved alerts keep evaluating after their browser closes, delivered through
// their configured channels. Per-user scopes are seeded with ICurrentUser so
// the whole per-user stack resolves as if inside that user's circuit; users
// with a live circuit are skipped (their session owns delivery).
string? healthDataRoot = null, healthLeaderboard = null;
if (hostMode == HostMode.Hosted)
{
    var instanceRoot = string.IsNullOrWhiteSpace(accountsDataRoot)
        ? new WebHostPathService().AppDataDirectory
        : accountsDataRoot!;
    var usersRoot = Path.Combine(instanceRoot, "users");

    // Web Push plumbing: instance VAPID keys, per-user subscription files, and
    // the sender the monitor fans out through.
    builder.Services.AddSingleton(sp => new AccessibleTrader.WebHost.Services.Push.VapidKeyService(
        instanceRoot,
        sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.Push.VapidKeyService>>(),
        // The VAPID private key is a secret like any other on this box — it goes
        // through the same DataProtection provider as the secrets/ store rather
        // than sitting beside it in plaintext JSON.
        sp.GetRequiredService<IDataProtectionProvider>()));
    builder.Services.AddSingleton(sp => new AccessibleTrader.WebHost.Services.Push.PushSubscriptionStore(
        usersRoot, sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.Push.PushSubscriptionStore>>()));
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.Push.HostedWebPushSender>();
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.Push.IWebPushSender>(sp =>
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.Push.HostedWebPushSender>());
    // A password-reset request reaches the owner's push subscriptions and the journal at
    // Warning, instead of only a security-event file (hosted notes §4c). Owner = Accounts:OwnerEmail
    // or, failing that, the seeded ACCOUNTS_SEED_EMAIL account.
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.Push.IPasswordResetRequestNotifier,
                                  AccessibleTrader.WebHost.Services.Push.OwnerPushResetRequestNotifier>();

    // The public leaderboard: one JSON file rebuilt every five minutes from the users who
    // opted in. Accounts-only (Hosted is exactly --accounts) and deliberately NOT behind
    // DemoPolicy.AllowBackgroundAlerts — that switch is about alerts, and the leaderboard is a
    // product surface of the hosted build. Desktop never reaches this block.
    string leaderboardOutput = builder.Configuration["Leaderboard:OutputPath"] ?? "";
    if (string.IsNullOrWhiteSpace(leaderboardOutput))
        leaderboardOutput = Path.Combine(instanceRoot, "public", "leaderboard.json");
    healthDataRoot = instanceRoot;
    healthLeaderboard = leaderboardOutput;
    builder.Services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(sp =>
        new AccessibleTrader.WebHost.Services.LeaderboardPublisher(
            sp.GetRequiredService<IServiceScopeFactory>(),
            instanceRoot,
            leaderboardOutput,
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.LeaderboardPublisher>>()));

    // Alerts while away. GATED off 2026-09-11 (Cody) when the website was paper-only; back on
    // 2026-12-29 ("revert the decision made earlier for alerts"): the server keeps watching a
    // signed-in account's alerts after its browser closes, once the address is confirmed, and
    // emails what fires (AlertEmail:PerDay a day, default 10). DemoPolicy.AllowHostedAlertsWhileAway.
    if (demoPolicy.AllowHostedAlertsWhileAway)
    {
        builder.Services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(sp =>
            new AccessibleTrader.WebHost.Services.HostedAlertMonitor(
                sp.GetRequiredService<IServiceScopeFactory>(),
                sp.GetRequiredService<DemoPolicy>(),
                usersRoot,
                sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.HostedAlertMonitor>>(),
                sp.GetRequiredService<AccessibleTrader.WebHost.Services.Push.HostedWebPushSender>(),
                new AccessibleTrader.WebHost.Services.HostedAlertMonitor.AwayDelivery(
                    sp.GetService<AccessibleTrader.WebHost.Account.AwayAlertMailer>(),
                    sp.GetService<AccessibleTrader.WebHost.Account.AlertStopLinks>(),
                    sp.GetKeyedService<AccessibleTrader.Sdk.Services.RateLimiter>(AccessibleTrader.WebHost.Services.MarketsStocksService.BudgetKey),
                    Math.Max(0, builder.Configuration.GetValue<int?>(AccessibleTrader.WebHost.Services.HostedAlertMonitor.AwayDelivery.TwelveDataPerDayKey)
                        ?? AccessibleTrader.WebHost.Services.HostedAlertMonitor.AwayDelivery.DefaultTwelveDataPerDay),
                    sp.GetRequiredService<TimeProvider>())));
    }
}

// Abuse guard for the public hosted endpoint — the strategy doc names a rate-limiter a
// prerequisite before public exposure. Two per-client-IP tiers (see AuthRateLimitPolicy):
// a generous general window over HTTP requests (page loads, SignalR negotiates), and a
// much stricter window on POSTs to the login/register pages so one IP can't brute-force
// credentials at page-load rates. The established per-circuit WebSocket is a single
// upgraded request, so normal use is unaffected.
if (accountsEnabled)
{
    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
            AuthRateLimitPolicy.GetPartition);

        // A bare 429 with no body and no Retry-After was the ONLY refusal in the app
        // that said nothing — on a product whose premise is that every refusal is
        // spoken, and on the one limit honest users actually reach (ten auth POSTs
        // per five minutes, with the policy's own comment noting that screen-reader
        // users type slower than average). See RateLimitRejection.
        options.OnRejected = async (context, ct) =>
        {
            var http = context.HttpContext;
            bool isAuthTier = AuthRateLimitPolicy.IsAuthMutation(http.Request.Method, http.Request.Path);

            // Prefer what the lease actually knows; fall back to the tier's window,
            // which is the correct upper bound for a fixed-window limiter.
            var window = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var leaseRetryAfter)
                ? leaseRetryAfter
                : AuthRateLimitPolicy.WindowFor(http.Request.Method, http.Request.Path);
            int seconds = Math.Max(1, (int)Math.Ceiling(window.TotalSeconds));

            http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            http.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

            // A rejected SignalR negotiate or static asset has no business being
            // handed an HTML page; only a document request gets the readable body.
            if (http.Request.Headers.Accept.Any(a => a != null && a.Contains("text/html", StringComparison.OrdinalIgnoreCase)))
            {
                http.Response.ContentType = "text/html; charset=utf-8";
                await http.Response.WriteAsync(RateLimitRejection.Render(isAuthTier, seconds), ct);
            }
        };
    });
}

// Per-circuit setup hook. Re-applies the Firefox Ctrl+Shift→Alt+Shift shortcut remap
// for each visitor — it used to run app-once, but IShortcutManager is now per-circuit
// (multi-user scoping), so the remap must run per circuit too.
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
    AccessibleTrader.WebHost.Services.WebHostBrowserCircuitHandler>();

// Hosted multi-user accounts (Identity + per-user persistence). Overrides the single-user
// path/cache defaults with per-circuit ones; only runs when explicitly enabled.
if (accountsEnabled)
    builder.Services.AddHostedAccounts(accountsDataRoot, builder.Configuration);

// Guests: visitors who are not signed in get the same chart, with their setup kept until they
// close the browser. Off unless Accounts:Guests is set; see GuestOptions for why.
var guestOptions = accountsEnabled
    ? AccessibleTrader.WebHost.Account.GuestOptions.From(builder.Configuration)
    : new AccessibleTrader.WebHost.Account.GuestOptions(false, 0, TimeSpan.Zero);
if (guestOptions.Enabled)
{
    builder.Services.AddSingleton(sp => new AccessibleTrader.WebHost.Account.GuestSessions(
        guestOptions,
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.InstancePaths>().Paths.AppDataDirectory));
    builder.Services.AddHostedService<AccessibleTrader.WebHost.Account.GuestDataSweeper>();
    builder.Services.AddScoped<VisitorSession>();
}

// Shared market data (hosted only): one copy of each chart's bars for every visitor, one request
// for visitors asking at the same moment, and ONE budget for the server's Twelve Data key, which
// the per-visitor provider objects used to treat as theirs alone (40 visitors x 8 a minute
// against a key that answers 8). HostedBarWarmer keeps the most-viewed charts fresh. Nothing
// per-user passes through: "My Data" is left out and the hosted head holds no user keys.
// See SharedBarCache.
if (hostMode == HostMode.Hosted)
{
    int twelveDataPerMinute = Math.Max(1, builder.Configuration.GetValue<int?>("HostedData:TwelveDataPerMinute") ?? 8);
    // The one Twelve Data budget: the charts' shared bars and the stocks pages' prices (MarketsStocksService) both wait on it.
    var twelveDataBudget = new AccessibleTrader.Sdk.Services.RateLimiter(twelveDataPerMinute, TimeSpan.FromMinutes(1));
    builder.Services.AddKeyedSingleton(AccessibleTrader.WebHost.Services.MarketsStocksService.BudgetKey, twelveDataBudget);
    builder.Services.AddSingleton(sp => new AccessibleTrader.Core.Services.SharedBarCache(
        shares: p => demoPolicy.IsProviderAllowed(p) && !string.Equals(p, "My Data", StringComparison.OrdinalIgnoreCase)
            && !AccessibleTrader.Core.Services.DemoPolicy.IsSharedFeed(p),
        streams: demoPolicy.AllowsLiveStream,
        budgets: new Dictionary<string, AccessibleTrader.Sdk.Services.RateLimiter>
        {
            ["Twelve Data"] = twelveDataBudget,
        },
        logger: sp.GetRequiredService<ILoggerFactory>().CreateLogger<AccessibleTrader.Core.Services.SharedBarCache>()));
    builder.Services.AddHostedService(sp => new AccessibleTrader.WebHost.Services.HostedBarWarmer(
        sp.GetRequiredService<AccessibleTrader.Core.Services.SharedBarCache>(),
        sp,
        new HashSet<string>(new[] { "Twelve Data" }, StringComparer.OrdinalIgnoreCase),
        sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.HostedBarWarmer>>()));

    // Pine scripts share the server's cores fairly (Cody, 2026-12-27): Pine:PoolSlots history runs at once
    // for the whole site, one per visitor, given round the visitors in turn, and Pine:RunsPerMinute runs a
    // minute for each script. Both are read on every run, so a change in the settings takes effect at once.
    var pineConfig = builder.Configuration;
    (int, int) PineTurnSettings() => (
        Math.Max(1, pineConfig.GetValue<int?>("Pine:PoolSlots") ?? 6),
        Math.Max(1, pineConfig.GetValue<int?>("Pine:RunsPerMinute") ?? 20));
    var (pineSlots, pineRuns) = PineTurnSettings();
    builder.Services.AddSingleton(new AccessibleTrader.Core.PineScript.Host.PineRunPool(pineSlots, pineRuns));
    // While this server uses more than Pine:PauseAboveMb (8 GB unless set; 0 turns it off), every visitor's
    // Pine scripts pause, and they start again under 85% of it.
    builder.Services.AddSingleton(sp => new AccessibleTrader.Core.PineScript.Host.PineMemoryWatch(
        () => (pineConfig.GetValue<long?>("Pine:PauseAboveMb") ?? 8192) << 20,
        logger: sp.GetRequiredService<ILoggerFactory>().CreateLogger<AccessibleTrader.Core.PineScript.Host.PineMemoryWatch>()));
    builder.Services.AddScoped(sp =>
    {
        var user = sp.GetRequiredService<AccessibleTrader.WebHost.Account.ICurrentUser>();
        // A visitor with no account or guest session still gets turns of their own, per page.
        string page = "page-" + Guid.NewGuid().ToString("N");
        var memory = sp.GetRequiredService<AccessibleTrader.Core.PineScript.Host.PineMemoryWatch>();
        return new AccessibleTrader.Core.PineScript.Host.PineRunTurns(
            sp.GetRequiredService<AccessibleTrader.Core.PineScript.Host.PineRunPool>(),
            () => user.DataKey is { Length: > 0 } key && key != "anon" ? key : page,
            PineTurnSettings,
            // Pine:Enabled false pauses every visitor's scripts at once, without a restart.
            enabled: () => (pineConfig.GetValue<bool?>("Pine:Enabled") ?? true) && !memory.Over);
    });

    // What each visitor keeps and runs (Cody, 2026-12-27): Pine:MaxSaved saved scripts and libraries (and as
    // many strategies), each up to Pine:MaxScriptKb, and Pine:MaxRunning Pine scripts on their charts at once.
    // A guest's are kept for the visit only. Read as each visitor's page opens.
    builder.Services.AddScoped(sp =>
    {
        var visitor = sp.GetService<AccessibleTrader.Core.Services.VisitorSession>();
        return new AccessibleTrader.Core.PineScript.Host.PineAccountLimits(
            maxSaved: pineConfig.GetValue<int?>("Pine:MaxSaved") ?? 50,
            maxSourceBytes: (pineConfig.GetValue<int?>("Pine:MaxScriptKb") ?? 200) * 1024,
            maxRunning: pineConfig.GetValue<int?>("Pine:MaxRunning") ?? 5,
            keeps: () => visitor is not { IsGuest: true });
    });

    // Shared charts and remote assistance (docs/SHARED_CHARTS_DESIGN.md): one hub of each for the whole
    // server, held in memory. A visitor's page reaches them only through its own attachment, which names
    // the visitor by the signed-in user id the server holds, never by anything the page sends.
    builder.Services.TryAddSingleton(TimeProvider.System);
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.Sharing.ISharedChartStore,
        AccessibleTrader.WebHost.Services.Sharing.AuthDbSharedChartStore>();
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.Sharing.SharedChartHub>();
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.Sharing.RemoteAssistHub>();
    // Charts shared from the desktop app: the relay's documents are kept here and drawn from their
    // values by the "Shared chart" data and series providers (RelayShareFeed, SharedFeedStore).
    builder.Services.AddSingleton<AccessibleTrader.Core.Services.Sharing.Feed.SharedFeedStore>();
    builder.Services.AddSingleton<AccessibleTrader.Core.Services.Sharing.Feed.ISharedFeedStore>(sp =>
        sp.GetRequiredService<AccessibleTrader.Core.Services.Sharing.Feed.SharedFeedStore>());
    builder.Services.AddSingleton<AccessibleTrader.Core.Services.MyData.IBuiltInDataProvider,
        AccessibleTrader.Core.Services.Sharing.Feed.SharedFeedProvider>();
    builder.Services.AddSingleton<AccessibleTrader.Sdk.Interfaces.IIndicatorProvider,
        AccessibleTrader.Core.Services.Sharing.Feed.SharedFeedSeriesProvider>();
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.Sharing.RelayShareFeed>();
    // Reports of shared charts mail the site's owner; only where account mail exists.
    builder.Services.AddSingleton(sp => new AccessibleTrader.WebHost.Services.Sharing.SharedChartReports(
        sp.GetRequiredService<AccessibleTrader.WebHost.Account.IAccountEmailSender>(),
        sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<TimeProvider>(),
        sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.Sharing.SharedChartReports>>()));
    builder.Services.AddHostedService<AccessibleTrader.WebHost.Services.Sharing.RemoteAssistSweeper>();
    // Each page's end of them: its tabs, its account, and the attachment the keys and dialogs reach
    // (ILinkedCharts, ILinkedChartsPanel). Without them the download's keys say "website only".
    builder.Services.AddScoped<AccessibleTrader.Core.Services.Sharing.LinkedTabApplier>();
    builder.Services.AddScoped<AccessibleTrader.Core.Services.Sharing.ILinkedTabSurface,
        AccessibleTrader.Core.Services.Sharing.WorkspaceLinkedTabSurface>();
    builder.Services.AddScoped<AccessibleTrader.WebHost.Services.Sharing.ILinkedPerson>(sp =>
        sp.GetService<Microsoft.AspNetCore.Identity.UserManager<AccessibleTrader.WebHost.Account.AppUser>>() is { } users
        && sp.GetService<AccessibleTrader.WebHost.Account.ICurrentUser>() is { } user
            ? new AccessibleTrader.WebHost.Services.Sharing.AccountLinkedPerson(user, users)
            : AccessibleTrader.WebHost.Services.Sharing.NoLinkedPerson.Instance);
    builder.Services.AddScoped(sp => new AccessibleTrader.WebHost.Services.Sharing.LinkedChartsAttachment(
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.Sharing.SharedChartHub>(),
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.Sharing.RemoteAssistHub>(),
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.Sharing.ILinkedPerson>(),
        sp.GetRequiredService<AccessibleTrader.Core.Services.Sharing.ILinkedTabSurface>(),
        sp.GetRequiredService<AccessibleTrader.Core.Services.IEventBus>(),
        AccessibleTrader.WebHost.Account.AccountLinks.PublicBaseUrl(sp.GetRequiredService<IConfiguration>()),
        TimeProvider.System,
        sp.GetService<AccessibleTrader.WebHost.Account.IAccountEmailSender>() != null
            ? sp.GetRequiredService<AccessibleTrader.WebHost.Services.Sharing.SharedChartReports>() : null,
        () => sp.GetService<AccessibleTrader.Core.Services.Workspace.ISessionAutosaveService>()?.SaveNow(),
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.Sharing.RelayShareFeed>()));
    builder.Services.AddScoped<AccessibleTrader.Core.Services.Sharing.ILinkedCharts>(sp =>
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.Sharing.LinkedChartsAttachment>());
    builder.Services.AddScoped<AccessibleTrader.Core.Services.Sharing.ILinkedChartsPanel>(sp =>
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.Sharing.LinkedChartsAttachment>());

    // The public markets pages' figures (the markets design notes): one saved fetch for everyone, served
    // at /api/markets. The daily fetch runs only where Markets:Refresh is set (the server), so no test asks
    // the publishers; without it the endpoint serves whatever was saved.
    builder.Services.TryAddSingleton(TimeProvider.System);
    builder.Services.AddSingleton(sp => new AccessibleTrader.WebHost.Services.MarketsBriefStore(Path.Combine(
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.InstancePaths>().Paths.AppDataDirectory, "Markets", "markets.json")));
    if (builder.Configuration.GetValue<bool>("Markets:Refresh"))
        builder.Services.AddHostedService(sp => new AccessibleTrader.WebHost.Services.MarketsRefreshService(
            sp.GetRequiredService<AccessibleTrader.WebHost.Services.MarketsBriefStore>(),
            sp.GetKeyedService<HttpClient>(AccessibleTrader.WebHost.Services.MarketsRefreshService.HttpClientKey)
                ?? new HttpClient { Timeout = AccessibleTrader.WebHost.Services.MarketsRefreshService.RequestTimeout },
            sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.MarketsRefreshService>>(),
            eiaKey: builder.Configuration["Markets:EiaKey"]));
    builder.Services.AddSingleton(sp => new AccessibleTrader.WebHost.Services.MarketsFilingsStore(Path.Combine(
        sp.GetRequiredService<AccessibleTrader.WebHost.Services.InstancePaths>().Paths.AppDataDirectory, "Markets", "filings.json")));
    // The home page's company filings, from EDGAR every hour, on the same switch.
    if (builder.Configuration.GetValue<bool>("Markets:Refresh"))
        builder.Services.AddHostedService(sp => new AccessibleTrader.WebHost.Services.MarketsFilingsService(
            sp.GetRequiredService<AccessibleTrader.WebHost.Services.MarketsFilingsStore>(),
            sp.GetKeyedService<HttpClient>(AccessibleTrader.WebHost.Services.MarketsRefreshService.HttpClientKey)
                ?? new HttpClient { Timeout = AccessibleTrader.WebHost.Services.MarketsRefreshService.RequestTimeout },
            sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.MarketsFilingsService>>()));
    // The crypto page's summary (CoinLore, every 10 minutes) and the news page's official headlines (every hour), on the same switch.
    builder.Services.AddSingleton(sp => new AccessibleTrader.WebHost.Services.MarketsSavedStore<AccessibleTrader.WebHost.Services.MarketsCryptoSaved>(
        Path.Combine(sp.GetRequiredService<AccessibleTrader.WebHost.Services.InstancePaths>().Paths.AppDataDirectory, "Markets", "crypto.json")));
    builder.Services.AddSingleton(sp => new AccessibleTrader.WebHost.Services.MarketsSavedStore<AccessibleTrader.WebHost.Services.MarketsNewsSaved>(
        Path.Combine(sp.GetRequiredService<AccessibleTrader.WebHost.Services.InstancePaths>().Paths.AppDataDirectory, "Markets", "news.json")));
    if (builder.Configuration.GetValue<bool>("Markets:Refresh"))
    {
        builder.Services.AddHostedService(sp => new AccessibleTrader.WebHost.Services.MarketsCryptoService(
            sp.GetRequiredService<AccessibleTrader.WebHost.Services.MarketsSavedStore<AccessibleTrader.WebHost.Services.MarketsCryptoSaved>>(),
            sp.GetKeyedService<HttpClient>(AccessibleTrader.WebHost.Services.MarketsRefreshService.HttpClientKey)
                ?? new HttpClient { Timeout = AccessibleTrader.WebHost.Services.MarketsRefreshService.RequestTimeout },
            sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.MarketsCryptoService>>()));
        builder.Services.AddHostedService(sp => new AccessibleTrader.WebHost.Services.MarketsNewsService(
            sp.GetRequiredService<AccessibleTrader.WebHost.Services.MarketsSavedStore<AccessibleTrader.WebHost.Services.MarketsNewsSaved>>(),
            sp.GetKeyedService<HttpClient>(AccessibleTrader.WebHost.Services.MarketsRefreshService.HttpClientKey)
                ?? new HttpClient { Timeout = AccessibleTrader.WebHost.Services.MarketsRefreshService.RequestTimeout },
            sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.MarketsNewsService>>()));
    }
    // The stocks and indices pages' prices (Twelve Data, with the server's own key, through the one budget
    // above), asked for only while someone has read /api/markets in the last hour (MarketsDemand).
    builder.Services.AddSingleton<AccessibleTrader.WebHost.Services.MarketsDemand>();
    builder.Services.AddSingleton(sp => new AccessibleTrader.WebHost.Services.MarketsSavedStore<AccessibleTrader.WebHost.Services.MarketsStocksSaved>(
        Path.Combine(sp.GetRequiredService<AccessibleTrader.WebHost.Services.InstancePaths>().Paths.AppDataDirectory, "Markets", "stocks.json")));
    if (builder.Configuration.GetValue<bool>("Markets:Refresh"))
        builder.Services.AddHostedService(sp => new AccessibleTrader.WebHost.Services.MarketsStocksService(
            sp.GetRequiredService<AccessibleTrader.WebHost.Services.MarketsSavedStore<AccessibleTrader.WebHost.Services.MarketsStocksSaved>>(),
            sp.GetRequiredService<AccessibleTrader.WebHost.Services.MarketsDemand>(),
            sp.GetKeyedService<HttpClient>(AccessibleTrader.WebHost.Services.MarketsRefreshService.HttpClientKey)
                ?? new HttpClient { Timeout = AccessibleTrader.WebHost.Services.MarketsRefreshService.RequestTimeout },
            Environment.GetEnvironmentVariable("TWELVEDATA_APIKEY"),
            sp.GetKeyedService<AccessibleTrader.Sdk.Services.RateLimiter>(AccessibleTrader.WebHost.Services.MarketsStocksService.BudgetKey),
            TimeSpan.FromMinutes(Math.Max(15, builder.Configuration.GetValue<int?>("Markets:StocksEveryMinutes") ?? 60)),
            sp.GetRequiredService<ILogger<AccessibleTrader.WebHost.Services.MarketsStocksService>>()));
}

var app = builder.Build();

// ONE LINE NAMING EVERY CAPABILITY THIS PROCESS HAS.
//
// A HostMode gate lands with no runtime signal of its own. When the hosted alert monitor
// stopped being constructed on 2026-09-11, the only proof it had stopped was grepping the
// journal for a line that was no longer there — an ABSENCE, which is the weakest evidence
// there is, and exactly the shape of check "assert the artifact, not the incantation" exists
// to refuse. It is also what the public feature page keeps getting wrong, because a sentence
// about what the app does has no way to ask the build.
//
// So the process says what it can do, in full, at startup. Reflected off DemoPolicy, so a flag
// added tomorrow is in this line tomorrow. See CapabilityManifest.
app.Logger.LogInformation("{Capabilities}", AccessibleTrader.Core.Services.CapabilityManifest.StartupLine(demoPolicy));

// Plugin host-services bridge: hand plugins the host's secure storage (today the only
// consumer is Schwab's OAuth refresh token). Full mode ONLY — the bridge is a process-wide
// static, and the hosted head's secret store is deliberately shared across users
// (AccountsServiceExtensions), so installing it there would persist one Schwab token that
// every signed-in user reads. Hosted/demo leave the bridge null: the plugin's non-persist
// tier applies (token lives in memory per circuit), and Schwab is not in the hosted
// provider list anyway.
if (hostMode == HostMode.Full)
{
    AccessibleTrader.Sdk.Services.PluginHostServices.SecureStorage =
        app.Services.GetRequiredService<AccessibleTrader.WebHost.Services.WebHostSecureStorageService>();
}

// Outbound-host allow-list for plugins — ALL modes, unlike SecureStorage above.
// This one carries no user state (the factory is stateless and every HttpClient it
// builds is scoped to the calling plugin's own declared policy), so the process-wide
// static is the right home for it and there is nothing to leak between users.
//
// It was previously never installed on this head: MauiProgram assigns five bridges,
// Program.cs assigned one, so PluginHostServices.HttpClientFactory was null here and
// CreateHttpClient fell through to `new HttpClient()` with a size cap and NO host
// check — on demo, hosted and local Full alike. The SDK doc on PluginHostServices
// says a request to any other host "is rejected at the handler level before bytes
// leave the process"; that was true only on the desktop head.
//
AccessibleTrader.Sdk.Services.PluginHostServices.HttpClientFactory =
    app.Services.GetRequiredService<AccessibleTrader.Sdk.Services.IPluginHttpClientFactory>();

// ApiKeys and SecurityEvents — ALL modes, like the factory above.
//
// These two were left null here on the reasoning that both are Scoped (per user) while
// the bridge is a process-wide static, so filling it would pin one user's state. That
// held for the REGISTRATIONS and not for the data behind them. IApiKeyService is a
// Singleton on this head, backed by a secret store that AccountsServiceExtensions
// deliberately shares process-wide — there is exactly one credential store per process,
// so there is nothing per-user to pin; the adapter is Scoped only because the latency
// tracker is. And host security events (sandbox fallbacks, plugin trust rejections,
// OAuth token failures) are properties of the instance, not of a user, so they get an
// instance-level sink rather than whichever user's directory happened to win the race.
//
// What it fixes: with ApiKeys null, six trading providers fell back to Configure-stashed
// credentials, making the whole per-request credential-checkout migration inert on this
// head — including local HostMode.Full, the one WebHost mode that trades real money with
// real keys. With SecurityEvents null, 22 audit call sites wrote to the floor.
// See PluginHostBridges for the full reasoning.
AccessibleTrader.Sdk.Services.PluginHostServices.ApiKeys =
    app.Services.GetRequiredService<AccessibleTrader.WebHost.Services.PluginHostApiKeyBridge>();
AccessibleTrader.Sdk.Services.PluginHostServices.SecurityEvents =
    app.Services.GetRequiredService<AccessibleTrader.WebHost.Services.PluginHostSecurityEventLog>();

// Bring the accounts (Identity) schema up to date.
//
// This was `EnsureCreated()`, and the repo contained NO EF migrations at all — `find` for
// *Migration* returned one markdown file. EnsureCreated is create-or-nothing: it will not
// alter a database that already has tables. So the moment anyone added a property to AppUser
// (which already carries three custom columns — CreatedUtc, LastSeenUtc, Tier — so it has
// happened before and will again), or an Identity minor version added one, the next deploy
// would see tables, do nothing, and every query against AspNetUsers would throw
// `SqliteException: no such column`. **Sign-in breaks for every existing account, with no
// recovery short of hand-editing SQLite or deleting the accounts.**
//
// SERVER_SETUP.md documents that risk for trader_local.db only, and its advice there —
// "delete it on deploy and let it rebuild — it is a cache, and nothing in it is
// authoritative" — is exactly the advice that CANNOT be followed for auth.db.
//
// Migrate() applies pending migrations and creates the database when it does not exist, so it
// covers both the first run and every subsequent shape change. An existing auth.db created by
// EnsureCreated has no __EFMigrationsHistory table, so the initial migration would try to
// re-create tables that are already there; MarkExistingDatabaseAsBaselined handles that case
// by recording the initial migration as already applied.
if (accountsEnabled)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AccessibleTrader.WebHost.Account.AuthDbContext>();
    AccessibleTrader.WebHost.Account.AuthDbSchema.BringUpToDate(
        db, app.Services.GetService<ILoggerFactory>()?.CreateLogger("AuthDbSchema"));
}

// One-time owner/admin seed: provision a pre-set account from env vars, BYPASSING the public
// password policy (a server-provisioned account, e.g. the site owner). Idempotent — only acts
// when the email doesn't already exist. The hash is set directly so the password validators
// never run; sign-in only verifies the hash, so any chosen password works for this account.
if (accountsEnabled)
{
    var seedEmail = Environment.GetEnvironmentVariable("ACCOUNTS_SEED_EMAIL");
    var seedPass  = Environment.GetEnvironmentVariable("ACCOUNTS_SEED_PASSWORD");
    if (!string.IsNullOrWhiteSpace(seedEmail) && !string.IsNullOrWhiteSpace(seedPass))
    {
        using var seedScope = app.Services.CreateScope();
        var users = seedScope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        if (await users.FindByEmailAsync(seedEmail) is null)
        {
            var seedUser = new AppUser { UserName = seedEmail, Email = seedEmail, EmailConfirmed = true };
            seedUser.PasswordHash = seedScope.ServiceProvider
                .GetRequiredService<IPasswordHasher<AppUser>>()
                .HashPassword(seedUser, seedPass);
            var seeded = await users.CreateAsync(seedUser);   // no password arg → skips the policy validators
            if (!seeded.Succeeded)
            {
                // A silently failed seed locks the operator out of the account they
                // configured. Refuse to start rather than run without it.
                throw new InvalidOperationException(
                    "ACCOUNTS_SEED_EMAIL was set but the seed account could not be created: " +
                    string.Join("; ", seeded.Errors.Select(e => e.Description)));
            }
        }
    }
}

// One-off admin CLI: mint a password-reset link and exit WITHOUT starting Kestrel
// (mirrors the owner-seed one-off above). There is no outbound mail server, so the
// admin generates the reset token here and delivers the URL to the user through a
// trusted channel; the user sets their own new password on the ResetPassword page.
// Run as:  dotnet AccessibleTrader.WebHost.dll --accounts --reset-link user@example.com
if (accountsEnabled)
{
    var resetIdx = Array.IndexOf(args, "--reset-link");
    if (resetIdx >= 0)
    {
        var resetEmail = resetIdx + 1 < args.Length ? args[resetIdx + 1]?.Trim() : null;
        if (string.IsNullOrWhiteSpace(resetEmail))
        {
            Console.WriteLine("Usage: --accounts --reset-link <email>");
            return;
        }

        using var resetScope = app.Services.CreateScope();
        var resetUsers = resetScope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var resetUser = await resetUsers.FindByEmailAsync(resetEmail);
        if (resetUser is null)
        {
            // No enumeration even at the CLI: same generic message whether or not the
            // account exists. (The admin can retry with the exact address on file.)
            Console.WriteLine("If that account exists, a reset link was generated.");
            return;
        }

        var resetToken = await resetUsers.GeneratePasswordResetTokenAsync(resetUser);
        // Public HTTPS base, including the /terminal PathBase. Configurable so a
        // differently-mounted host can still print a correct link.
        var resetBase = (builder.Configuration["Accounts:ResetLinkBaseUrl"]
                         ?? "https://trade.codyhurst.com/terminal").TrimEnd('/');
        var resetUrl = $"{resetBase}/account/resetpassword" +
                       $"?email={Uri.EscapeDataString(resetEmail)}" +
                       $"&token={Uri.EscapeDataString(resetToken)}";

        // NOT Console.WriteLine(resetUrl).
        //
        // That URL carries a one-day Identity reset token good for a full password change
        // with no second-factor challenge. The documented deployment shape is a systemd
        // unit, so stdout is the journal: printing the token persisted a live credential
        // to disk, readable by anyone in the systemd-journal group, indefinitely, long
        // after the reset had been used. Write it to an owner-only file and print the
        // PATH — the admin reads the file and delivers the link out of band, exactly as
        // before, and the journal records only where it went. See SERVER_SETUP.md.
        var resetRoot = string.IsNullOrWhiteSpace(accountsDataRoot)
            ? new WebHostPathService().AppDataDirectory
            : accountsDataRoot!;
        var resetDir = Path.Combine(resetRoot, "reset-links");
        Directory.CreateDirectory(resetDir);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(resetDir,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        // Expired links are dead weight that still LOOK like credentials; the token is
        // valid for a day, so anything older than two is swept on the way past.
        foreach (var stale in Directory.EnumerateFiles(resetDir, "reset-*.url"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(stale) < DateTime.UtcNow.AddDays(-2)) File.Delete(stale);
            }
            catch { /* best effort — a sweep failure must not block the reset */ }
        }

        // The filename carries no email: it is listed by anything that lists the data
        // root, and which addresses have needed a reset is itself information.
        var resetFile = Path.Combine(resetDir,
            $"reset-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.url");
        File.WriteAllText(resetFile, resetUrl + Environment.NewLine);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(resetFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);

        Console.WriteLine("Reset link written to: " + resetFile);
        Console.WriteLine("It is valid for 24 hours. Deliver it to the account holder over a trusted");
        Console.WriteLine("channel, then delete the file. Do not paste it anywhere it will be logged.");
        return;
    }
}

// Hosted accounts run behind nginx (TLS terminated upstream). Honour X-Forwarded-Proto/For
// so the app knows requests are HTTPS (Secure-cookie policy + correct redirect URLs after
// login) and sees the real client IP for the rate limiter. nginx is the only upstream and
// is on loopback, so the proxy/network allow-lists are cleared to trust the forwarded values.
if (accountsEnabled)
{
    var fwd = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
    };
    fwd.KnownIPNetworks.Clear();
    fwd.KnownProxies.Clear();
    app.UseForwardedHeaders(fwd);
}

// The public build is reverse-proxied behind nginx under a subpath on the marketing
// site: hosted accounts under /terminal/. UsePathBase aligns every
// route, static asset, and the /_blazor SignalR endpoint with the base href App.razor
// derives from Request.PathBase. Must run first in the pipeline.
//
// `PathBase` in configuration overrides the mode's default, and exists for one caller: the
// browser harness, which runs the Full-mode terminal — the honest surface for the modal and
// keyboard sweeps — and since 2026-09-05 runs it under a prefix, because both hosted heads run
// under nothing else and the prefix-only bug class (a535c744: every login POST answered 405)
// had no automated coverage at the circuit level.
string? pathBase = app.Configuration["PathBase"];
if (string.IsNullOrWhiteSpace(pathBase))
    pathBase = accountsEnabled ? "/terminal" : null;
if (pathBase != null)
{
    app.UsePathBase(pathBase);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

// Response security headers on every mode and every response (static assets
// included): CSP, X-Content-Type-Options, X-Frame-Options, Referrer-Policy,
// Permissions-Policy, and HSTS on HTTPS requests. Runs after UseForwardedHeaders
// so IsHttps reflects the nginx-terminated TLS on the public deployments.
// Values + rationale live in SecurityHeadersPolicy.
app.Use(async (ctx, next) =>
{
    SecurityHeadersPolicy.Apply(ctx);
    await next();
});

// A tab reconnecting while the server stops is turned away; without it every stop with a tab open
// took 30 seconds. See RefuseWhileStopping.
app.UseMiddleware<RefuseWhileStopping>();

// Route AFTER UsePathBase, explicitly. Without this, WebApplication auto-inserts
// endpoint routing at the very START of the pipeline, which matches against the
// still-prefixed path (/terminal/..., /app/...). GETs survive that by accident —
// the first pass finds nothing and the post-PathBase re-route matches — but a
// POST whose prefixed path grazes the static-assets fallback ({**path:file},
// GET/HEAD-only, present whenever the dev asset manifest is loaded) gets a
// STICKY "405 Method Not Supported" endpoint pinned on the first pass, and the
// re-route skips an already-set endpoint. Net effect: every login/register POST
// under a path prefix returned 405 on dev-manifest runs. Found by the WebHost
// integration tests, 2026-08-22.
app.UseRouting();

// MapStaticAssets (not UseStaticFiles) serves the manifest-based asset endpoints —
// including _framework/blazor.web.js and the RCL's content-fingerprinted scoped-CSS
// bundle. UseStaticFiles only serves physical filenames, so those 404 in a published
// build and the Blazor circuit never boots ("no data loaded"). (Deploy-only fix.)
app.MapStaticAssets();

// ── Liveness, and it is deliberately the cheapest endpoint in the application ───────
//
// Mapped HERE: after UsePathBase (so it lands at /terminal/healthz and /app/healthz rather
// than at the origin root) and BEFORE the auth middleware (so it answers without a session).
//
// Asked for by the server on 2026-09-21, and the reason is a real outage rather than tidiness.
// The systemd unit is Type=simple, so `systemctl restart` returns when the process is SPAWNED,
// not when Kestrel is LISTENING. In that window nginx got connection-refused and every browser
// sitting on /terminal/ retried as fast as it could: 100 of 141 negotiate requests returned 502
// between 7 and 20 September, in bursts of ten-plus within the same second. From the user's side
// that is silence — no speech, no message, nothing to act on.
//
// The endpoint exists so the unit can gate readiness on the socket actually accepting, and so
// the server's unavailable page can poll something that means "ready" instead of HEAD / (which
// answers 302 and is a clumsier signal). Its honesty depends on it staying trivial: NO database
// call, NO provider call, no auth, no logging noise. Before the app can serve, the correct
// answer is not to be listening at all, and that is exactly what the proxy keys off.
app.MapGet("/healthz", (HttpContext ctx) =>
{
    ctx.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
    // A constant, so it keeps this trivial: an open tab reloads when the version differs (reconnect.js).
    if (AccessibleTrader.WebHost.Services.TerminalVersion.Text.Length > 0)
        ctx.Response.Headers[AccessibleTrader.WebHost.Services.TerminalVersion.Header] =
            AccessibleTrader.WebHost.Services.TerminalVersion.Text;
    return Results.Text("ok", "text/plain");
}).AllowAnonymous();

// The operator's view (code review, 2026-11-20): version, uptime, the clock against the venues',
// free disk, the leaderboard's last write. Answers only a request made on the server itself
// (curl 127.0.0.1 over ssh); through nginx it is a 404. See DeepHealth.
app.MapGet("/healthz/deep", (HttpContext ctx) =>
{
    if (!AccessibleTrader.WebHost.Services.DeepHealth.IsLocalOperator(ctx)) return Results.NotFound();
    ctx.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
    return Results.Text(AccessibleTrader.WebHost.Services.DeepHealth.Report(
        ctx.RequestServices.GetService<AccessibleTrader.Core.Services.ClockSkewMonitor>(),
        healthDataRoot ?? new AccessibleTrader.WebHost.Services.WebHostPathService().AppDataDirectory,
        healthLeaderboard, DateTime.UtcNow), "text/plain");
}).AllowAnonymous();

// Rate limiter + auth middleware run only when accounts are enabled. The limiter goes
// first so floods are shed before auth/Identity work (cheap brute-force/DoS guard).
if (accountsEnabled)
{
    app.UseRateLimiter();
    app.UseAuthentication();
    app.UseAuthorization();
    if (guestOptions.Enabled)
        app.UseMiddleware<AccessibleTrader.WebHost.Account.GuestGateMiddleware>();
}

app.UseAntiforgery();

// The target of UseExceptionHandler("/Error") above. It had no endpoint at all:
// "/Error" only matched the Blazor fallback, so on the accounts head an
// unauthenticated failure redirected to the login page and an authenticated one
// booted a fresh circuit inside a 500 and rendered "Page not found." Mapped in
// EVERY mode because the exception handler is registered in every non-Development
// mode, anonymous because an error page that requires a sign-in cannot report the
// failure of the thing that signs you in, and served as plain HTML because
// booting an interactive circuit is exactly what may have just broken.
// See ErrorPage.
app.Map("/Error", (HttpContext ctx) =>
{
    string home = ctx.Request.PathBase.HasValue ? ctx.Request.PathBase.Value! + "/" : "/";
    string traceId = System.Diagnostics.Activity.Current?.Id ?? ctx.TraceIdentifier;
    return Results.Text(
        AccessibleTrader.WebHost.Services.ErrorPage.Render(traceId, home),
        "text/html",
        System.Text.Encoding.UTF8,
        StatusCodes.Status500InternalServerError);
}).AllowAnonymous();

var blazorApp = app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    // The RCL holds every @page directive (Pages/Home.razor today). Without
    // AddAdditionalAssemblies the WebHost Router scans only this assembly and
    // would 404 on every route.
    .AddAdditionalAssemblies(typeof(AccessibleTrader.BlazorClient.Components.Routes).Assembly);

if (accountsEnabled)
{
    // The whole app requires a signed-in user; anonymous visitors are redirected to the
    // accessible /account/login page (the cookie LoginPath). The login/register/logout
    // Razor Pages are served separately and stay anonymous. With guests on, anyone may open
    // the chart: GuestGateMiddleware gives them their cookie and turns new guests away when
    // the guest places are full.
    if (!guestOptions.Enabled)
        blazorApp.RequireAuthorization();
    app.MapRazorPages();

    // Single sign-on callback and logout. Present only when Sso:TerminalSecret is configured.
    if (app.Services.GetService<AccessibleTrader.WebHost.Account.SsoOptions>() != null)
        AccessibleTrader.WebHost.Account.SsoEndpoints.Map(app);

    // Desktop sign-in: /device/authorize, /api/device/{code,token,revoke}; the Allow page is Pages/Account/Device.
    AccessibleTrader.WebHost.Account.DeviceEndpoints.Map(app);

    // ── Web Push endpoints (hosted only, authenticated) ──────────────────────
    // JSON POSTs from webPush.js ride the same auth cookie as the circuit;
    // subscriptions are stored per user, keyed by the Identity user id.
    static string? PushUserId(HttpContext ctx) =>
        ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

    app.MapGet("/push/vapid-public-key",
        (AccessibleTrader.WebHost.Services.Push.VapidKeyService vapid) => Results.Text(vapid.PublicKey))
        .RequireAuthorization();

    app.MapPost("/push/subscribe", async (HttpContext ctx,
        AccessibleTrader.WebHost.Services.Push.PushSubscriptionStore store) =>
    {
        var userId = PushUserId(ctx);
        if (userId == null) return Results.Unauthorized();
        var subscription = await ctx.Request.ReadFromJsonAsync<AccessibleTrader.WebHost.Services.Push.StoredPushSubscription>();
        if (subscription == null || !store.Add(userId, subscription)) return Results.BadRequest();
        return Results.Ok();
    }).RequireAuthorization();

    // Lets the public website say "My account" / "Sign out" to a signed-in visitor.
    // Anonymous on purpose; see AccountStatusEndpoint.
    app.MapGet(AccessibleTrader.WebHost.Account.AccountStatusEndpoint.Path,
        AccessibleTrader.WebHost.Account.AccountStatusEndpoint.HandleAsync).AllowAnonymous();

    app.MapPost("/push/unsubscribe", async (HttpContext ctx,
        AccessibleTrader.WebHost.Services.Push.PushSubscriptionStore store) =>
    {
        var userId = PushUserId(ctx);
        if (userId == null) return Results.Unauthorized();
        var subscription = await ctx.Request.ReadFromJsonAsync<AccessibleTrader.WebHost.Services.Push.StoredPushSubscription>();
        if (subscription == null || string.IsNullOrWhiteSpace(subscription.Endpoint)) return Results.BadRequest();
        store.Remove(userId, subscription.Endpoint);
        return Results.Ok();
    }).RequireAuthorization();
}

// The admin's takedown of a shared chart: answers on the server itself only (SharedChartTakedown).
if (app.Services.GetService<AccessibleTrader.WebHost.Services.Sharing.SharedChartHub>() != null)
{
    app.MapPost(AccessibleTrader.WebHost.Services.Sharing.SharedChartTakedown.Path,
        AccessibleTrader.WebHost.Services.Sharing.SharedChartTakedown.Handle).AllowAnonymous().DisableAntiforgery();
}

// The public markets pages read their words and figures here; anonymous, nothing per visitor.
// See MarketsEndpoint.
if (hostMode == HostMode.Hosted)
{
    app.MapGet(AccessibleTrader.WebHost.Services.MarketsEndpoint.Path,
        AccessibleTrader.WebHost.Services.MarketsEndpoint.Handle).AllowAnonymous();
    app.MapGet(AccessibleTrader.WebHost.Services.MarketsEndpoint.CalendarPath,
        AccessibleTrader.WebHost.Services.MarketsEndpoint.HandleCalendar).AllowAnonymous();

    // The signed-in pieces: what a visitor follows, "Today for you", and the market pages' Follow
    // form (no antiforgery token from a PHP page; SameSite and an Origin check instead). See
    // MarketsAccountEndpoints.
    if (accountsEnabled)
    {
        app.MapGet(AccessibleTrader.WebHost.Account.MarketsAccountEndpoints.StatePath,
            AccessibleTrader.WebHost.Account.MarketsAccountEndpoints.HandleStateAsync).AllowAnonymous();
        app.MapGet(AccessibleTrader.WebHost.Account.MarketsAccountEndpoints.TodayPath,
            AccessibleTrader.WebHost.Account.MarketsAccountEndpoints.HandleTodayAsync).AllowAnonymous();
        app.MapPost(AccessibleTrader.WebHost.Account.MarketsAccountEndpoints.FollowPath,
            AccessibleTrader.WebHost.Account.MarketsAccountEndpoints.HandleFollowAsync).AllowAnonymous().DisableAntiforgery();
    }
}

// Diagnostic endpoint — returns the last N journal entries so we can see
// what speech the server believes it produced. Useful for debugging the
// speech pipeline when Orca isn't announcing changes. Gated behind
// --enable-diag to keep it off in shipped builds, and — on the accounts
// head — behind authorization: the journal is a transcript of everything
// spoken to the user, and an anonymous dump of it on a hosted instance
// would leak positions, balances and alerts.
//
// It reads the JournalMirror, not IJournalService. The journal is SCOPED (it is
// one visitor's transcript) and this is an HTTP request, so resolving the service
// here handed back a brand-new empty buffer every single time — the endpoint could
// not return anything but [] in any mode, while the comment above described a leak
// the code was incapable of. The mirror keys entries by owner and this only ever
// asks for the caller's own: their Identity id on the accounts head, the single
// local owner otherwise.
if (args.Contains("--enable-diag") || app.Environment.IsDevelopment())
{
    var diag = app.MapGet("/diag/journal", (HttpContext ctx,
        AccessibleTrader.WebHost.Services.JournalMirror mirror) =>
    {
        string owner = accountsEnabled
            ? ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anon"
            : AccessibleTrader.WebHost.Services.JournalMirror.LocalOwner;

        var recent = mirror.Snapshot(owner)
            .Reverse()
            .Take(100)
            .Select(e => new { time = e.Timestamp, kind = e.Kind.ToString(), source = e.Source, text = e.Text })
            .ToList();
        return Results.Json(recent);
    });
    if (accountsEnabled) diag.RequireAuthorization();
}

// Kick off the same startup sequence MAUI's MainPage constructor runs
// (line 54 of MainPage.xaml.cs). Without it, DataService._isInitialized
// stays false and every LoadSymbolsAsync silently returns an empty list,
// which presents as empty Symbol dropdowns and no chart data despite the
// provider dropdown looking populated.
// NOTE: pipeline init (AppStartupService.InitializeAsync), the shortcut remap, and the
// Twelve Data warm-up used to run ONCE here at app start. With per-circuit (Scoped)
// services they must run PER CIRCUIT instead — they are now invoked from
// MainLayout.OnInitializedAsync (which runs inside each visitor's DI scope). Resolving
// those Scoped services from the root provider here would throw under ValidateScopes.
// Only genuinely app-once work (e.g. seeding the shared Twelve Data key below) remains
// at app start.

// Recent-alerts review page (HostMode.Full, local desktop). The tray's "Show recent
// alerts" opens this; each alert carries Mark-read / Dismiss buttons. Plain server-rendered
// HTML — no Blazor circuit — so it's reachable even in a freshly (re)opened browser after a
// crash. Antiforgery is disabled on the POSTs: local, single-user, same-origin only.
if (hostMode == HostMode.Full)
{
    // The browser's return from signing in to the website account (one callback, then closed).
    app.MapGet(AccessibleTrader.Core.Services.Account.LoopbackPages.CallbackPath, async (HttpContext ctx,
        AccessibleTrader.WebHost.Services.WebHostLoopbackReceiver receiver) =>
    {
        var (status, html) = await receiver.HandleAsync(ctx.Connection.RemoteIpAddress, ctx.Request.QueryString.Value);
        foreach (var h in AccessibleTrader.Core.Services.Account.LoopbackPages.Headers) ctx.Response.Headers[h.Key] = h.Value;
        ctx.Response.StatusCode = status;
        if (status != 200) return;
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.WriteAsync(html);
    }).ExcludeFromDescription();
    static string RenderAlertsPage(AccessibleTrader.WebHost.Services.RecentAlertsBuffer buffer)
    {
        var enc = System.Text.Encodings.Web.HtmlEncoder.Default;
        var items = buffer.Snapshot();
        var sb = new System.Text.StringBuilder();
        sb.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.Append("<title>Recent alerts — Accessible Trade Terminal</title></head><body>");
        sb.Append("<h1>Recent alerts</h1>");
        if (items.Count == 0)
        {
            sb.Append("<p>No recent alerts.</p>");
        }
        else
        {
            sb.Append("<form method=\"post\" action=\"/alerts/recent/read-all\"><button type=\"submit\">Mark all read</button></form><ul>");
            foreach (var a in items)
            {
                string when = a.FiredAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                string sym = a.Symbol != null ? enc.Encode(a.Symbol) + ": " : "";
                bool unread = a.State == AccessibleTrader.WebHost.Services.RecentAlertState.Unread;
                sb.Append("<li><p><strong>").Append(sym).Append("</strong>").Append(enc.Encode(a.Text));
                sb.Append(" <span>(").Append(when).Append(", ").Append(unread ? "unread" : "read").Append(")</span></p>");
                if (unread)
                    sb.Append("<form method=\"post\" action=\"/alerts/recent/").Append(a.Id)
                      .Append("/read\"><button type=\"submit\">Mark as read</button></form>");
                sb.Append("<form method=\"post\" action=\"/alerts/recent/").Append(a.Id)
                  .Append("/dismiss\"><button type=\"submit\">Dismiss</button></form></li>");
            }
            sb.Append("</ul>");
        }
        sb.Append("</body></html>");
        return sb.ToString();
    }

    app.MapGet("/alerts/recent", (AccessibleTrader.WebHost.Services.RecentAlertsBuffer buffer) =>
        Results.Content(RenderAlertsPage(buffer), "text/html"));
    app.MapPost("/alerts/recent/read-all", (AccessibleTrader.WebHost.Services.RecentAlertsBuffer buffer) =>
        { buffer.MarkAllRead(); return Results.Redirect("/alerts/recent"); }).DisableAntiforgery();
    app.MapPost("/alerts/recent/{id}/read", (string id, AccessibleTrader.WebHost.Services.RecentAlertsBuffer buffer) =>
        { buffer.MarkRead(id); return Results.Redirect("/alerts/recent"); }).DisableAntiforgery();
    app.MapPost("/alerts/recent/{id}/dismiss", (string id, AccessibleTrader.WebHost.Services.RecentAlertsBuffer buffer) =>
        { buffer.Dismiss(id); return Results.Redirect("/alerts/recent"); }).DisableAntiforgery();
}

if (autoLaunch)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        var addresses = app.Services
            .GetService<Microsoft.AspNetCore.Hosting.Server.IServer>()
            ?.Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()
            ?.Addresses;
        var url = addresses?.FirstOrDefault() ?? "http://localhost:5000";
        OpenBrowser(url);
    });
}

// Stocks/forex market data (Twelve Data) needs a server-side key; crypto (Bitstamp) needs
// none. Seed it from an env var in hosted-accounts mode — hosted
// users can't add their own keys (the API-keys modal is gated off), so the server provides
// the shared market-data key. The key never lands in source control. (It is read-only
// market data, not a trading credential — hosted trading is paper-only.)
if (accountsEnabled)
{
    // Each entry: the provider's Name, the env vars to read (first non-empty wins), and the
    // MarketType to store the key under — the sub-type the data path looks it up by
    // (GetKeyForProviderAsync matches MarketType == subType). Seeding "Stock" for Twelve Data
    // would never match → the provider stays unconfigured; FRED's sub-type is "Standard".
    var seeds = new[]
    {
        (Provider: "Twelve Data",
         EnvVars:  new[] { "TWELVEDATA_APIKEY" },
         Market:   "Spot"),
        // FRED unlocks the Economic market (CPI, NFP, GDP, unemployment, fed funds, yields).
        // Read-only public research data; there is nothing to trade with it, so it is safe to
        // hold server-side and share across hosted users exactly like the Twelve Data key.
        (Provider: "FRED",
         EnvVars:  new[] { "FRED_APIKEY", "FRED_API_KEY" },
         Market:   "Standard"),
    };

    var seedLogger = app.Services.GetService<ILogger<Program>>();
    foreach (var seed in seeds)
    {
        var key = seed.EnvVars
            .Select(Environment.GetEnvironmentVariable)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        if (string.IsNullOrWhiteSpace(key))
        {
            // DemoPolicy.HostedProviders is a static list, but whether these providers actually
            // WORK depends on the environment. An unseeded provider still appears in the hosted
            // dropdown and can only render "API key required" — with the API-keys modal gated off,
            // that is a dead end the user cannot clear. Say so at startup, where an operator can
            // see it, rather than leaving it to be discovered from the UI.
            seedLogger?.LogWarning(
                "No server-side key for {Provider}: set one of {EnvVars}. It is offered in the " +
                "hosted provider list but will render as \"API key required\", which a hosted " +
                "user cannot resolve.",
                seed.Provider, string.Join(" or ", seed.EnvVars));
            continue;
        }

        try
        {
            // The concrete type on purpose: SaveKeyAsync is walled off by DemoPolicy
            // (no user-supplied credentials on hosted/demo heads), and this is the
            // operator's own seeding of the shared read-only data keys.
            var apiKeys = (AccessibleTrader.Core.Services.ApiKeyService)
                app.Services.GetRequiredService<IApiKeyService>();
            await apiKeys.SaveServerManagedKeyAsync(new ApiKeyConfig(
                Provider:    seed.Provider,
                Nickname:    "demo",
                ApiKey:      key,
                ApiSecret:   "",
                Passphrase:  "",
                MarketType:  seed.Market,
                Environment: "Live",
                IsActive:    true));
            seedLogger?.LogInformation("Seeded server-side API key for {Provider}.", seed.Provider);
        }
        catch (Exception ex)
        {
            seedLogger?.LogWarning(ex, "Server-side key seed failed for {Provider}.", seed.Provider);
        }
    }
}

// Start Kestrel, then verify the bind before serving traffic in Full mode.
// Full mode is the fully-trusted local terminal (live trading, API keys,
// server-side Roslyn — no auth in front of any of it); refusing a non-loopback
// bind means one absent command-line flag can no longer turn it into an open
// terminal for every visitor. See FullModeBindPolicy.
await app.StartAsync();

if (hostMode == HostMode.Full && !args.Contains("--unsafe-remote-full"))
{
    var boundAddresses = app.Services
        .GetService<Microsoft.AspNetCore.Hosting.Server.IServer>()
        ?.Features.Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()
        ?.Addresses ?? Array.Empty<string>();
    var offending = AccessibleTrader.WebHost.Services.FullModeBindPolicy.FindNonLoopbackAddress(boundAddresses);
    if (offending != null)
    {
        await app.StopAsync();
        throw new InvalidOperationException(
            $"Refusing to serve Full mode on non-loopback address '{offending}'. Full mode is the " +
            "fully-trusted local terminal: live trading, the API-keys modal and custom scripts are " +
            "all enabled with no authentication. To host publicly use --accounts, or " +
            "bind to localhost (Kestrel__Endpoints__Http__Url=http://localhost:5145). If this is a " +
            "trusted private network and you accept that every visitor gets the whole terminal, " +
            "pass --unsafe-remote-full.");
    }
}

await app.WaitForShutdownAsync();

static void OpenBrowser(string url)
{
    // A test host must never raise a real browser window on the developer's desktop: it takes
    // focus, and for a screen-reader user the keyboard with it. See DesktopOutput.
    if (AccessibleTrader.WebHost.Services.DesktopOutput.Suppressed) return;
    try
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            Process.Start("xdg-open", url);
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Process.Start("open", url);
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            Process.Start(new ProcessStartInfo("cmd", $"/c start {url}") { CreateNoWindow = true });
        }
    }
    catch
    {
        // Best-effort. Headless container? SSH? User can paste the URL by hand.
    }
}

/// <summary>
/// Marker type naming this assembly's entry point, for <c>WebApplicationFactory&lt;T&gt;</c> in
/// the tests (the top-level-statements Program class is not public).
/// </summary>
public sealed class WebHostEntryPoint { }
