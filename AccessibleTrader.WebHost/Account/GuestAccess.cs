using System.Collections.Concurrent;
using System.Security.Cryptography;
using AccessibleTrader.WebHost.Services;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// The hosted head's guest switches, from <c>Accounts:Guests</c>, <c>Accounts:MaxGuests</c>
    /// and <c>Accounts:GuestIdleHours</c>.
    ///
    /// <para>
    /// Off unless asked for. A self-hosted server that turned accounts on did so to keep its chart
    /// private, and an upgrade must not open it to anonymous visitors. The public site turns it on.
    /// </para>
    /// </summary>
    public sealed record GuestOptions(bool Enabled, int MaxGuests, TimeSpan IdleLimit)
    {
        public const int DefaultMaxGuests = 40;
        public const double DefaultIdleHours = AccessibleTrader.Core.Services.VisitorSession.DefaultIdleHours;

        public static GuestOptions From(IConfiguration config)
        {
            bool enabled = config.GetValue<bool>("Accounts:Guests");
            int max = config.GetValue<int?>("Accounts:MaxGuests") ?? DefaultMaxGuests;
            double hours = config.GetValue<double?>("Accounts:GuestIdleHours") ?? DefaultIdleHours;
            return new GuestOptions(enabled, Math.Max(0, max), TimeSpan.FromHours(Math.Max(0, hours)));
        }
    }

    /// <summary>
    /// The browser-session cookie that ties a guest's tabs to one data folder.
    ///
    /// <para>
    /// A session cookie (no expiry), so a reload keeps the guest's setup and closing the browser
    /// ends it, which is exactly what the guest is told. The value is 128 random bits written as
    /// 32 hex digits; it is the only thing that names the folder, so anything else a client sends
    /// is ignored and a fresh id is made.
    /// </para>
    /// </summary>
    public static class GuestCookie
    {
        public const string Name = "att.guest";

        public static string NewId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

        /// <summary>The id when <paramref name="value"/> is one this server could have made; null otherwise.</summary>
        public static string? Parse(string? value)
        {
            if (value is not { Length: 32 }) return null;
            foreach (char c in value)
                if (!(c is >= '0' and <= '9' or >= 'a' and <= 'f')) return null;
            return value;
        }

        public static string? Read(HttpContext? ctx) =>
            ctx == null ? null : Parse(ctx.Request.Cookies[Name]);

        public static void Write(HttpContext ctx, string id) =>
            ctx.Response.Cookies.Append(Name, id, new CookieOptions
            {
                HttpOnly = true,
                Secure = ctx.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Path = "/",
                IsEssential = true,
            });
    }

    /// <summary>
    /// Which guests have a tab open, process-wide. Read by the gate (is there room for one more?),
    /// by the sweeper (never clear a folder someone is using) and by the circuit handler (say the
    /// guest notice once per browser session, not on every reload).
    /// </summary>
    public sealed class GuestSessions
    {
        private readonly ConcurrentDictionary<string, int> _circuits = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, DateTime> _lastClosedUtc = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, byte> _announced = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, DateTime> _viewers = new(StringComparer.Ordinal);

        public GuestSessions(GuestOptions options, string dataRoot)
        {
            Options = options;
            DataRoot = dataRoot;
        }

        public GuestOptions Options { get; }

        /// <summary>The instance data root; guest folders are under {DataRoot}/guests.</summary>
        public string DataRoot { get; }

        /// <summary>
        /// Guests with at least one tab open who take a guest place (a closed tab counts for the ~3
        /// minutes Blazor keeps it). Someone who came in on a shared chart's link is not counted.
        /// </summary>
        public int LiveCount => _circuits.Keys.Count(id => !_viewers.ContainsKey(id));

        public bool IsLive(string guestId) => _circuits.ContainsKey(guestId);

        /// <summary>
        /// True when a guest with this id may open the chart: one already in a guest place counts as
        /// in, and a new one (or one who came in on a shared link) needs a free place.
        /// </summary>
        public bool HasRoomFor(string? guestId) =>
            (guestId != null && IsLive(guestId) && !_viewers.ContainsKey(guestId)) || LiveCount < Options.MaxGuests;

        /// <summary>
        /// A guest opening a shared chart's link: only viewing, so no guest place is taken (Cody
        /// 2026-12-29), unless this guest already has one from the chart itself.
        /// </summary>
        public void Viewing(string guestId, DateTime utcNow)
        {
            if (IsLive(guestId) && !_viewers.ContainsKey(guestId)) return;
            _viewers[guestId] = utcNow;
        }

        /// <summary>A guest opening the chart itself, with a place free: they take a place from now on.</summary>
        public void UsingTheChart(string guestId) => _viewers.TryRemove(guestId, out _);

        /// <summary>
        /// Drops the shared-link marks of guests who never opened a tab, or whose tabs have all
        /// closed, five minutes or more after the link was opened. A page opens its tab in seconds,
        /// and coming back by the link marks the guest again.
        /// </summary>
        public void ForgetGoneViewers(DateTime utcNow)
        {
            foreach (var (id, at) in _viewers)
                if (!IsLive(id) && utcNow - at >= TimeSpan.FromMinutes(5))
                    _viewers.TryRemove(new KeyValuePair<string, DateTime>(id, at));
        }

        public void Opened(string guestId)
        {
            _circuits.AddOrUpdate(guestId, 1, (_, n) => n + 1);
            _lastClosedUtc.TryRemove(guestId, out _);
        }

        public void Closed(string guestId, DateTime utcNow)
        {
            while (_circuits.TryGetValue(guestId, out var n))
            {
                if (n <= 1)
                {
                    if (_circuits.TryRemove(new KeyValuePair<string, int>(guestId, n)))
                    {
                        _lastClosedUtc[guestId] = utcNow;
                        return;
                    }
                }
                else if (_circuits.TryUpdate(guestId, n - 1, n)) return;
            }
        }

        /// <summary>When this guest's last tab closed, if this process saw it.</summary>
        public DateTime? LastClosedUtc(string guestId) =>
            _lastClosedUtc.TryGetValue(guestId, out var t) ? t : null;

        /// <summary>True the first time it is asked for a guest id, false after, until the guest is forgotten.</summary>
        public bool FirstAnnouncement(string guestId) => _announced.TryAdd(guestId, 0);

        /// <summary>Drops everything held for a guest whose folder has been cleared.</summary>
        public void Forget(string guestId)
        {
            _lastClosedUtc.TryRemove(guestId, out _);
            _announced.TryRemove(guestId, out _);
        }
    }

    /// <summary>
    /// Lets a visitor who is not signed in onto the chart as a guest: gives the browser its guest
    /// cookie, and sends a NEW guest to the sign-in page when the guest places are full.
    ///
    /// <para>
    /// A shared chart's link is let in even when full, and its viewers take no guest place (Cody
    /// 2026-12-29: "they're simply viewing so no limit is fine"). Only a link that is shared now
    /// and has a viewer place free, so a made-up link does not get round the limit, and each
    /// share's <see cref="Services.Sharing.SharedChartHub.MaxViewers"/> bounds how many come in
    /// this way. A viewer who later opens the chart itself needs a free place like anyone else.
    /// </para>
    ///
    /// <para>
    /// Only page requests are looked at: a GET that asks for HTML, outside the account pages.
    /// The SignalR connection, scripts, styles and the account pages pass straight through, so a
    /// guest already in is never cut off part way, and the sign-in page is always reachable.
    /// </para>
    /// </summary>
    public sealed class GuestGateMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly GuestSessions _guests;
        private readonly Services.Sharing.SharedChartHub? _shares;

        public GuestGateMiddleware(RequestDelegate next, GuestSessions guests,
            Services.Sharing.SharedChartHub? shares = null)
        {
            _next = next;
            _guests = guests;
            _shares = shares;
        }

        public Task InvokeAsync(HttpContext ctx)
        {
            if (IsAppPageRequest(ctx) && ctx.User.Identity?.IsAuthenticated != true)
            {
                string? id = GuestCookie.Read(ctx);
                bool shared = SecurityHeadersPolicy.IsSharedChartPage(ctx.Request.Path);
                bool viewing = shared && SharedLinkHasRoom(ctx);
                if (!viewing && !_guests.HasRoomFor(id))
                {
                    // A link that is full or ended is kept, so signing in still says why on the chart.
                    // With the base (/terminal), as every return address is: the central sign-in
                    // refuses one without it, and the local one would land outside the terminal.
                    string back = shared
                        ? "&returnUrl=" + Uri.EscapeDataString(ctx.Request.PathBase + ctx.Request.Path)
                        : "";
                    ctx.Response.Redirect($"{ctx.Request.PathBase}/account/login?full=1{back}");
                    return Task.CompletedTask;
                }
                if (id == null)
                {
                    id = GuestCookie.NewId();
                    GuestCookie.Write(ctx, id);
                }
                if (viewing) _guests.Viewing(id, DateTime.UtcNow);
                else _guests.UsingTheChart(id);
            }
            return _next(ctx);
        }

        private bool SharedLinkHasRoom(HttpContext ctx) =>
            _shares != null
            && AccessibleTrader.Core.Services.Sharing.SharedChartAddress.Read(ctx.Request.Path.Value?.TrimStart('/')) is { } link
            && _shares.HasRoomToFollow(link);

        /// <summary>A GET for an HTML page of the app itself; never the account pages or a file.</summary>
        public static bool IsAppPageRequest(HttpContext ctx)
        {
            if (!HttpMethods.IsGet(ctx.Request.Method)) return false;
            string path = ctx.Request.Path.Value ?? "/";
            if (path.StartsWith("/account", StringComparison.OrdinalIgnoreCase)) return false;
            if (path.StartsWith("/sso", StringComparison.OrdinalIgnoreCase)) return false;
            if (path.StartsWith("/_", StringComparison.Ordinal)) return false;          // _blazor, _framework, _content
            if (path.StartsWith("/push", StringComparison.OrdinalIgnoreCase)) return false;
            if (path.StartsWith("/healthz", StringComparison.OrdinalIgnoreCase)) return false;
            if (path.StartsWith("/Error", StringComparison.OrdinalIgnoreCase)) return false;
            if (Path.HasExtension(path)) return false;                                  // scripts, styles, images
            return true;
        }
    }

    /// <summary>
    /// Clears guest folders nobody is using: no tab open, and nothing written for
    /// <see cref="GuestOptions.IdleLimit"/>. Runs at start (a restart leaves every folder with no
    /// tab) and then every quarter hour. Also drops the guest's paper account and position-sizing
    /// cache from memory, which would otherwise outlive the folder for the life of the process.
    /// </summary>
    public sealed class GuestDataSweeper : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

        private readonly GuestSessions _guests;
        private readonly AccessibleTrader.Core.Services.PaperAccountHub? _paper;
        private readonly AccessibleTrader.Core.Services.Trading.QuickTradeEquityHub? _equity;
        private readonly ILogger<GuestDataSweeper> _logger;

        public GuestDataSweeper(
            GuestSessions guests,
            ILogger<GuestDataSweeper> logger,
            AccessibleTrader.Core.Services.PaperAccountHub? paper = null,
            AccessibleTrader.Core.Services.Trading.QuickTradeEquityHub? equity = null)
        {
            _guests = guests;
            _logger = logger;
            _paper = paper;
            _equity = equity;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(Interval);
            do
            {
                try { SweepOnce(DateTime.UtcNow); }
                catch (Exception ex) { _logger.LogWarning(ex, "Guest folder sweep failed."); }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }

        /// <summary>One pass. Returns how many guest folders were cleared.</summary>
        public int SweepOnce(DateTime utcNow)
        {
            _guests.ForgetGoneViewers(utcNow);
            string root = Services.UserScopedPathService.GuestsRoot(_guests.DataRoot);
            if (!Directory.Exists(root)) return 0;

            int cleared = 0;
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                string id = Path.GetFileName(dir);
                if (_guests.IsLive(id)) continue;

                DateTime lastUse = LastWriteUtc(dir);
                if (_guests.LastClosedUtc(id) is { } closed && closed > lastUse) lastUse = closed;
                if (utcNow - lastUse < _guests.Options.IdleLimit) continue;

                try
                {
                    string key = CurrentUser.GuestPrefix + id;
                    _paper?.Evict(key);
                    _equity?.Evict(key);
                    Directory.Delete(dir, recursive: true);
                    _guests.Forget(id);
                    cleared++;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "A guest folder could not be cleared; the next sweep tries again.");
                }
            }
            if (cleared > 0) _logger.LogInformation("Cleared {Count} guest folder(s).", cleared);
            return cleared;
        }

        /// <summary>The newest write anywhere in the folder, the folder itself included.</summary>
        private static DateTime LastWriteUtc(string dir)
        {
            DateTime newest = Directory.GetLastWriteTimeUtc(dir);
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories))
            {
                var t = File.GetLastWriteTimeUtc(entry);
                if (t > newest) newest = t;
            }
            return newest;
        }
    }
}
