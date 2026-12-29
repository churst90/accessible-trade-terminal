using AccessibleTrader.WebHost.Account;
using AccessibleTrader.WebHost.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// Guests on the hosted chart (Accounts:Guests, 2026-12-26): the cookie that names a guest's
/// folder, the gate that hands it out and turns new guests away when full, the folder itself,
/// and the sweeper that clears folders nobody is using.
/// </summary>
public class GuestAccessTests
{
    private static GuestSessions Sessions(int max = 40, double idleHours = 2, string? root = null) =>
        new(new GuestOptions(true, max, TimeSpan.FromHours(idleHours)), root ?? TestTemp.NewDir("att-guests-"));

    // ── the cookie ───────────────────────────────────────────────────────────

    [Fact]
    public void A_new_id_is_one_the_server_accepts_and_two_differ()
    {
        string a = GuestCookie.NewId(), b = GuestCookie.NewId();
        Assert.Equal(a, GuestCookie.Parse(a));
        Assert.Equal(32, a.Length);
        Assert.NotEqual(a, b);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0123456789abcdef0123456789abcde")]     // 31
    [InlineData("0123456789abcdef0123456789abcdef0")]   // 33
    [InlineData("0123456789ABCDEF0123456789ABCDEF")]    // not what NewId writes
    [InlineData("../../users/0123456789abcdef01234")]   // a path, 32 characters long
    [InlineData("0123456789abcdef0123456789abcdeg")]
    public void Anything_the_server_could_not_have_made_is_refused(string? value) =>
        Assert.Null(GuestCookie.Parse(value));

    // ── the gate ─────────────────────────────────────────────────────────────

    private static DefaultHttpContext Get(string path, string? cookie = null, bool signedIn = false)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Request.PathBase = "/terminal";
        ctx.Request.Path = path;
        if (cookie != null) ctx.Request.Headers.Cookie = $"{GuestCookie.Name}={cookie}";
        if (signedIn)
            ctx.User = new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity(new[] { new System.Security.Claims.Claim("sub", "u") }, "test"));
        return ctx;
    }

    private static async Task<bool> Run(GuestSessions guests, HttpContext ctx,
        AccessibleTrader.WebHost.Services.Sharing.SharedChartHub? shares = null)
    {
        bool reached = false;
        var gate = new GuestGateMiddleware(_ => { reached = true; return Task.CompletedTask; }, guests, shares);
        await gate.InvokeAsync(ctx);
        return reached;
    }

    [Fact]
    public async Task A_new_guest_gets_a_session_cookie_and_the_chart()
    {
        var ctx = Get("/");
        Assert.True(await Run(Sessions(), ctx));

        string setCookie = ctx.Response.Headers.SetCookie.ToString();
        Assert.StartsWith(GuestCookie.Name + "=", setCookie);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires", setCookie, StringComparison.OrdinalIgnoreCase);   // ends with the browser
        Assert.DoesNotContain("max-age", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_guest_who_has_a_cookie_is_not_given_another()
    {
        var ctx = Get("/", cookie: GuestCookie.NewId());
        Assert.True(await Run(Sessions(), ctx));
        Assert.Equal("", ctx.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public async Task When_the_places_are_full_a_new_guest_is_sent_to_sign_in()
    {
        var guests = Sessions(max: 1);
        guests.Opened(GuestCookie.NewId());

        var ctx = Get("/");
        Assert.False(await Run(guests, ctx));
        Assert.Equal(StatusCodes.Status302Found, ctx.Response.StatusCode);
        Assert.Equal("/terminal/account/login?full=1", ctx.Response.Headers.Location.ToString());
    }

    private static (AccessibleTrader.WebHost.Services.Sharing.SharedChartHub Hub, string Link) OneShare()
    {
        var hub = new AccessibleTrader.WebHost.Services.Sharing.SharedChartHub(TimeProvider.System,
            NullLogger<AccessibleTrader.WebHost.Services.Sharing.SharedChartHub>.Instance,
            new AccessibleTrader.WebHost.Services.Sharing.MemorySharedChartStore());
        var form = new AccessibleTrader.Core.Models.TabConfiguration { Provider = "Kraken", Symbol = "BTCUSDT", Timeframe = "1h" };
        string link = hub.Start("user-cody", "Cody", AccessibleTrader.Core.Services.Sharing.LinkedTabForm.Write(form), out var why)!;
        Assert.True(link != null, why);
        return (hub, link);
    }

    [Fact]
    public async Task When_full_a_new_guest_with_a_live_shared_link_still_gets_the_chart()
    {
        // Cody 2026-12-29: shared links skip the guest limit.
        var guests = Sessions(max: 1);
        guests.Opened(GuestCookie.NewId());
        var (hub, link) = OneShare();

        var ctx = Get("/s/" + link);
        Assert.True(await Run(guests, ctx, hub));
        Assert.StartsWith(GuestCookie.Name + "=", ctx.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public async Task When_full_a_shared_link_with_no_viewer_place_free_is_sent_to_sign_in()
    {
        var guests = Sessions(max: 1);
        guests.Opened(GuestCookie.NewId());
        var (hub, link) = OneShare();
        var follows = new List<IDisposable>();
        for (int i = 0; i < AccessibleTrader.WebHost.Services.Sharing.SharedChartHub.MaxViewers; i++)
            follows.Add(hub.Follow(link, _ => { }, _ => { }, out _, out _)!);
        Assert.DoesNotContain(null, follows);

        Assert.False(await Run(guests, Get("/s/" + link), hub));
        follows[0].Dispose();
        Assert.True(await Run(guests, Get("/s/" + link), hub));      // one left, so one may come in
    }

    [Fact]
    public async Task When_full_a_link_that_is_not_shared_is_sent_to_sign_in_and_comes_back_to_it()
    {
        // A made-up or stopped link must not get round the limit; signing in still lands on it,
        // where the chart says why it did not open.
        var guests = Sessions(max: 1);
        guests.Opened(GuestCookie.NewId());
        var (hub, link) = OneShare();
        hub.Stop("user-cody", link);
        Assert.False(await Run(guests, Get("/s/" + link), hub));

        var ctx = Get("/s/AbCdEfGhIjKlMnOpQrStUv");
        Assert.False(await Run(guests, ctx, hub));
        Assert.Equal("/terminal/account/login?full=1&returnUrl=%2Fterminal%2Fs%2FAbCdEfGhIjKlMnOpQrStUv",
            ctx.Response.Headers.Location.ToString());
    }

    private static string CookieOf(HttpContext ctx) =>
        GuestCookie.Parse(ctx.Response.Headers.SetCookie.ToString().Split(';')[0][(GuestCookie.Name.Length + 1)..])!;

    [Fact]
    public async Task Someone_who_came_in_on_a_shared_link_takes_no_guest_place()
    {
        // Cody 2026-12-29: "shared chart guest viewers should NOT count towards the limit.
        // they're simply viewing so no limit is fine."
        var guests = Sessions(max: 1);
        var (hub, link) = OneShare();
        var viewer = Get("/s/" + link);
        Assert.True(await Run(guests, viewer, hub));
        string id = CookieOf(viewer);
        guests.Opened(id);
        Assert.Equal(0, guests.LiveCount);

        var other = Get("/");
        Assert.True(await Run(guests, other, hub));          // the one guest place is still free
        guests.Opened(CookieOf(other));
        Assert.Equal(1, guests.LiveCount);

        Assert.True(await Run(guests, Get("/s/" + link, cookie: id), hub));   // a reload of the link
        Assert.Equal(1, guests.LiveCount);
    }

    [Fact]
    public async Task A_viewer_who_opens_the_chart_itself_needs_a_free_place_and_then_takes_it()
    {
        var guests = Sessions(max: 1);
        var (hub, link) = OneShare();
        var viewer = Get("/s/" + link);
        Assert.True(await Run(guests, viewer, hub));
        string id = CookieOf(viewer);
        guests.Opened(id);

        string someone = GuestCookie.NewId();
        guests.Opened(someone);
        Assert.False(await Run(guests, Get("/", cookie: id), hub));    // full: the link was not a place
        guests.Closed(someone, DateTime.UtcNow);

        Assert.True(await Run(guests, Get("/", cookie: id), hub));
        Assert.Equal(1, guests.LiveCount);
        Assert.False(await Run(guests, Get("/"), hub));
    }

    [Fact]
    public async Task A_guest_in_a_place_who_opens_a_shared_link_keeps_the_place()
    {
        var guests = Sessions(max: 1);
        var (hub, link) = OneShare();
        string id = GuestCookie.NewId();
        Assert.True(await Run(guests, Get("/", cookie: id), hub));
        guests.Opened(id);

        Assert.True(await Run(guests, Get("/s/" + link, cookie: id), hub));
        guests.Opened(id);
        Assert.Equal(1, guests.LiveCount);
        Assert.False(await Run(guests, Get("/"), hub));
    }

    [Fact]
    public void A_shared_link_mark_is_dropped_only_with_no_tab_open_five_minutes_on()
    {
        var (guests, sweeper, _) = Sweep();
        var t0 = DateTime.UtcNow;
        string open = GuestCookie.NewId(), gone = GuestCookie.NewId(), soon = GuestCookie.NewId();
        guests.Viewing(open, t0);
        guests.Viewing(gone, t0);
        guests.Viewing(soon, t0.AddMinutes(6));
        guests.Opened(open);

        sweeper.SweepOnce(t0.AddMinutes(10));

        guests.Opened(soon);
        Assert.Equal(0, guests.LiveCount);         // still viewing, and opened 4 minutes ago
        guests.Opened(gone);
        Assert.Equal(1, guests.LiveCount);         // its mark went; a tab opened without the link takes a place
    }

    [Fact]
    public async Task When_full_a_guest_already_in_and_a_signed_in_user_still_get_the_chart()
    {
        var guests = Sessions(max: 1);
        string inside = GuestCookie.NewId();
        guests.Opened(inside);

        Assert.True(await Run(guests, Get("/", cookie: inside)));     // a reload must not lock them out
        Assert.True(await Run(guests, Get("/", signedIn: true)));
    }

    [Theory]
    [InlineData("/account/login")]
    [InlineData("/account/register")]
    [InlineData("/_blazor")]
    [InlineData("/_framework/blazor.web.js")]
    [InlineData("/app.css")]
    [InlineData("/healthz")]
    public async Task When_full_the_account_pages_and_files_still_pass(string path)
    {
        var guests = Sessions(max: 0);
        var ctx = Get(path);
        Assert.True(await Run(guests, ctx));
        Assert.Equal("", ctx.Response.Headers.SetCookie.ToString());
    }

    // ── who is in ────────────────────────────────────────────────────────────

    [Fact]
    public void Two_tabs_of_one_guest_count_once_and_stay_live_until_both_close()
    {
        var guests = Sessions(max: 1);
        string id = GuestCookie.NewId();
        var t0 = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

        guests.Opened(id);
        guests.Opened(id);
        Assert.Equal(1, guests.LiveCount);

        guests.Closed(id, t0);
        Assert.True(guests.IsLive(id));
        Assert.Null(guests.LastClosedUtc(id));

        guests.Closed(id, t0);
        Assert.False(guests.IsLive(id));
        Assert.Equal(t0, guests.LastClosedUtc(id));
        Assert.True(guests.HasRoomFor(null));
    }

    [Fact]
    public void The_startup_notice_is_said_once_per_guest_until_the_guest_is_forgotten()
    {
        var guests = Sessions();
        string id = GuestCookie.NewId();
        Assert.True(guests.FirstAnnouncement(id));
        Assert.False(guests.FirstAnnouncement(id));   // a reload
        guests.Forget(id);
        Assert.True(guests.FirstAnnouncement(id));
    }

    // ── the folder ───────────────────────────────────────────────────────────

    [Fact]
    public void A_guest_writes_under_guests_never_under_users()
    {
        string root = TestTemp.NewDir("att-guest-paths-");
        string id = GuestCookie.NewId();
        var user = new CurrentUser();
        user.SetGuest(id);

        var path = new UserScopedPathService(user, accountsEnabled: true, root).AppDataDirectory;

        Assert.True(user.IsGuest);
        Assert.False(user.IsAuthenticated);
        Assert.Equal(CurrentUser.GuestPrefix + id, user.DataKey);
        Assert.Equal(Path.Combine(root, "guests", id), path);
        Assert.True(Directory.Exists(path));
        Assert.False(Directory.Exists(Path.Combine(root, "users")));
    }

    [Fact]
    public void A_visitor_who_is_not_a_guest_is_not_one()
    {
        var anon = new CurrentUser();
        anon.Set(null);
        Assert.False(anon.IsGuest);
        Assert.Equal("anon", anon.DataKey);

        var signedIn = new CurrentUser();
        signedIn.Set("user-a");
        Assert.False(signedIn.IsGuest);
    }

    // ── the sweeper ──────────────────────────────────────────────────────────

    private static (GuestSessions Guests, GuestDataSweeper Sweeper, string Root) Sweep()
    {
        string root = TestTemp.NewDir("att-guest-sweep-");
        var guests = Sessions(idleHours: 2, root: root);
        return (guests, new GuestDataSweeper(guests, NullLogger<GuestDataSweeper>.Instance), root);
    }

    private static string Folder(string root, string id)
    {
        string dir = Path.Combine(UserScopedPathService.GuestsRoot(root), id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{}");
        return dir;
    }

    [Fact]
    public void A_folder_unused_past_the_idle_limit_is_cleared_and_a_recent_one_kept()
    {
        var (_, sweeper, root) = Sweep();
        string old = Folder(root, GuestCookie.NewId());
        DateTime now = DateTime.UtcNow;

        Assert.Equal(0, sweeper.SweepOnce(now.AddHours(1)));
        Assert.True(Directory.Exists(old));

        Assert.Equal(1, sweeper.SweepOnce(now.AddHours(3)));
        Assert.False(Directory.Exists(old));
    }

    [Fact]
    public void A_folder_with_a_tab_open_is_never_cleared_however_old()
    {
        var (guests, sweeper, root) = Sweep();
        string id = GuestCookie.NewId();
        string dir = Folder(root, id);
        guests.Opened(id);

        Assert.Equal(0, sweeper.SweepOnce(DateTime.UtcNow.AddDays(3)));
        Assert.True(Directory.Exists(dir));
    }

    [Fact]
    public void The_idle_limit_counts_from_the_last_tab_closing_when_that_is_later_than_the_last_write()
    {
        var (guests, sweeper, root) = Sweep();
        string id = GuestCookie.NewId();
        string dir = Folder(root, id);
        DateTime now = DateTime.UtcNow;
        guests.Opened(id);
        guests.Closed(id, now.AddHours(2));   // read-only browsing for two hours, then closed

        Assert.Equal(0, sweeper.SweepOnce(now.AddHours(3)));
        Assert.True(Directory.Exists(dir));
        Assert.Equal(1, sweeper.SweepOnce(now.AddHours(4.5)));
    }

    [Fact]
    public void A_cleared_guest_hears_the_startup_notice_again()
    {
        var (guests, sweeper, root) = Sweep();
        string id = GuestCookie.NewId();
        Folder(root, id);
        Assert.True(guests.FirstAnnouncement(id));

        sweeper.SweepOnce(DateTime.UtcNow.AddHours(3));

        Assert.True(guests.FirstAnnouncement(id));
    }
}
