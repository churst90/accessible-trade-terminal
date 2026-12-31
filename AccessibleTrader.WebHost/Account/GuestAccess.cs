using System.Collections.Concurrent;
using System.Security.Cryptography;
using AccessibleTrader.WebHost.Services;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// The hosted head's guest switches, from <c>Accounts:Guests</c>, <c>Accounts:MaxGuestsPerAddress</c>,
    /// <c>Accounts:MaxGuests</c> (an emergency cap, off by default) and <c>Accounts:GuestIdleHours</c>.
    ///
    /// <para>
    /// Off unless asked for. A self-hosted server that turned accounts on did so to keep its chart
    /// private, and an upgrade must not open it to anonymous visitors. The public site turns it on.
    /// </para>
    /// </summary>
    public sealed record GuestOptions(bool Enabled, int MaxGuests, TimeSpan IdleLimit, int MaxGuestsPerAddress = GuestOptions.DefaultMaxGuestsPerAddress)
    {
        /// <summary>The server-wide cap is an emergency setting: 0 is off (Cody 2026-12-29).</summary>
        public const int DefaultMaxGuests = 0;

        /// <summary>Guests from one network address (an IPv4 address, an IPv6 /64) at once.</summary>
        public const int DefaultMaxGuestsPerAddress = 3;
        public const double DefaultIdleHours = AccessibleTrader.Core.Services.VisitorSession.DefaultIdleHours;

        public static GuestOptions From(IConfiguration config)
        {
            bool enabled = config.GetValue<bool>("Accounts:Guests");
            int max = config.GetValue<int?>("Accounts:MaxGuests") ?? DefaultMaxGuests;
            double hours = config.GetValue<double?>("Accounts:GuestIdleHours") ?? DefaultIdleHours;
            int perAddress = config.GetValue<int?>("Accounts:MaxGuestsPerAddress") ?? DefaultMaxGuestsPerAddress;
            return new GuestOptions(enabled, Math.Max(0, max), TimeSpan.FromHours(Math.Max(0, hours)), Math.Max(0, perAddress));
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
            Options.MaxGuests <= 0
            || (guestId != null && IsLive(guestId) && !_viewers.ContainsKey(guestId)) || LiveCount < Options.MaxGuests;

        // ── Per network address (Cody 2026-12-29) ─────────────────────────────────────────
        //
        // A guest is "there" while a tab of theirs is connected, and for a short grace after the
        // last page request or disconnect (a page opens its circuit in seconds; a reload drops
        // and reconnects). Blazor keeps a closed tab's circuit for about three minutes, which is
        // far too long to hold a place for someone who has gone, so the count does not use it.
        // The same cookie is one guest however many tabs it has.

        /// <summary>How long a guest still holds an address place after the last page request or disconnect.</summary>
        public static readonly TimeSpan AddressGrace = TimeSpan.FromSeconds(60);

        private readonly ConcurrentDictionary<string, (string Address, DateTime LastActive)> _seen = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, int> _connected = new(StringComparer.Ordinal);

        /// <summary>
        /// The key guests are grouped by: the IPv4 address, or the first 64 bits of an IPv6 address
        /// (one subscriber's whole /64). Null when there is no address to group by, which is never limited.
        /// </summary>
        public static string? AddressKey(System.Net.IPAddress? ip)
        {
            if (ip == null) return null;
            if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
            if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return ip.ToString();
            var bytes = ip.GetAddressBytes();
            return bytes.Length == 16 ? "v6:" + Convert.ToHexString(bytes, 0, 8).ToLowerInvariant() : ip.ToString();
        }

        /// <summary>Guests at this address now, not counting <paramref name="exceptGuestId"/> or anyone only viewing a shared link.</summary>
        public int AtAddress(string address, string? exceptGuestId, DateTime utcNow)
        {
            int n = 0;
            foreach (var (id, seen) in _seen)
            {
                if (id == exceptGuestId || seen.Address != address || _viewers.ContainsKey(id)) continue;
                if (_connected.TryGetValue(id, out var c) && c > 0 || utcNow - seen.LastActive < AddressGrace) n++;
            }
            return n;
        }

        /// <summary>True when a guest from this address may open the chart: the same cookie is never counted twice.</summary>
        public bool HasRoomAtAddress(string? address, string? guestId, DateTime utcNow) =>
            Options.MaxGuestsPerAddress <= 0 || address == null
            || AtAddress(address, guestId, utcNow) < Options.MaxGuestsPerAddress;

        /// <summary>Address marks held now (tests: the sweep must keep this from growing).</summary>
        internal int SeenCount => _seen.Count;

        /// <summary>A page request from this guest, from this address.</summary>
        public void Seen(string guestId, string? address, DateTime utcNow)
        {
            if (address != null) _seen[guestId] = (address, utcNow);
        }

        /// <summary>A tab of this guest's connected, or came back after a drop.</summary>
        public void ConnectionUp(string guestId) => _connected.AddOrUpdate(guestId, 1, (_, n) => n + 1);

        /// <summary>A tab of this guest's disconnected or closed; the place is held a little longer.</summary>
        public void ConnectionDown(string guestId, DateTime utcNow)
        {
            while (_connected.TryGetValue(guestId, out var n))
            {
                if (n <= 1 ? _connected.TryRemove(new KeyValuePair<string, int>(guestId, n)) : _connected.TryUpdate(guestId, n - 1, n)) break;
            }
            if (_seen.TryGetValue(guestId, out var s)) _seen[guestId] = (s.Address, utcNow);
        }

        // ── One browser tab per guest, newest wins ─────────────────────────────────────────
        //
        // The page that opens last holds the guest's terminal; the page that held it is told to
        // stop. Keyed by the circuit, not the cookie, so Blazor reconnecting the OLD circuit does
        // not claim again and cannot take the place back: only a new page load can.

        private readonly object _claimLock = new();
        private readonly Dictionary<string, (object Circuit, Action Stop)> _terminal = new(StringComparer.Ordinal);

        /// <summary>This circuit's page opened; any older page of the same guest is stopped.</summary>
        public void ClaimTerminal(string guestId, object circuit, Action stop)
        {
            Action? older = null;
            lock (_claimLock)
            {
                if (_terminal.TryGetValue(guestId, out var held))
                {
                    if (ReferenceEquals(held.Circuit, circuit)) return;
                    older = held.Stop;
                }
                _terminal[guestId] = (circuit, stop);
            }
            try { older?.Invoke(); } catch { /* the old page is gone; nothing to tell */ }
        }

        /// <summary>This circuit closed; frees the guest's terminal only if it is still the one that holds it.</summary>
        public void ReleaseTerminal(string guestId, object circuit)
        {
            lock (_claimLock)
                if (_terminal.TryGetValue(guestId, out var held) && ReferenceEquals(held.Circuit, circuit))
                    _terminal.Remove(guestId);
        }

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
            // An address mark is made by every page load, including ones that never open a
            // circuit (a crawler, curl), and only Forget removed it. Once nothing is connected and
            // the grace has run out it cannot count for anything, so it goes.
            foreach (var (id, seen) in _seen)
                if (!(_connected.TryGetValue(id, out var c) && c > 0) && utcNow - seen.LastActive >= AddressGrace)
                    _seen.TryRemove(new KeyValuePair<string, (string Address, DateTime LastActive)>(id, seen));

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
            _seen.TryRemove(guestId, out _);
            _connected.TryRemove(guestId, out _);
        }
    }

    /// <summary>
    /// Lets a visitor who is not signed in onto the chart as a guest: gives the browser its guest
    /// cookie, and sends a NEW guest to the sign-in page when the guest places are full.
    ///
    /// <para>
    /// A new guest is also sent to sign-in, with <c>?network=1</c>, when guests from the same
    /// network address already fill their places (<see cref="GuestOptions.MaxGuestsPerAddress"/>).
    /// The server-wide cap is for emergencies and off unless set.
    /// </para>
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
                // Read after UseForwardedHeaders, so it is the visitor's own address behind nginx.
                string? address = GuestSessions.AddressKey(ctx.Connection.RemoteIpAddress);
                bool addressFull = !viewing && !_guests.HasRoomAtAddress(address, id, DateTime.UtcNow);
                if (addressFull || (!viewing && !_guests.HasRoomFor(id)))
                {
                    // A link that is full or ended is kept, so signing in still says why on the chart.
                    // With the base (/terminal), as every return address is: the central sign-in
                    // refuses one without it, and the local one would land outside the terminal.
                    string back = shared
                        ? "&returnUrl=" + Uri.EscapeDataString(ctx.Request.PathBase + ctx.Request.Path)
                        : "";
                    ctx.Response.Redirect($"{ctx.Request.PathBase}/account/login?{(addressFull ? "network" : "full")}=1{back}");
                    return Task.CompletedTask;
                }
                if (id == null)
                {
                    id = GuestCookie.NewId();
                    GuestCookie.Write(ctx, id);
                }
                if (viewing) _guests.Viewing(id, DateTime.UtcNow);
                else
                {
                    _guests.UsingTheChart(id);
                    _guests.Seen(id, address, DateTime.UtcNow);
                }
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
            if (path.StartsWith("/device", StringComparison.OrdinalIgnoreCase)) return false;   // desktop sign-in: the owner signs in, never a guest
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
