using System.Net;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Http;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// Cody 2026-12-29: one browser tab per guest (newest wins), at most three guests per network
/// address, the server-wide cap only an emergency switch.
/// </summary>
public class GuestLimitsTests
{
    private static readonly DateTime T0 = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    private static GuestSessions Sessions(int perAddress = 3, int max = 0) =>
        new(new GuestOptions(true, max, TimeSpan.FromHours(2), perAddress), TestTemp.NewDir("att-guests-"));

    private static DefaultHttpContext Get(string path, string ip, string? cookie = null)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = "GET";
        ctx.Request.PathBase = "/terminal";
        ctx.Request.Path = path;
        ctx.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        if (cookie != null) ctx.Request.Headers.Cookie = $"{GuestCookie.Name}={cookie}";
        return ctx;
    }

    private static async Task<bool> Run(GuestSessions guests, HttpContext ctx)
    {
        bool reached = false;
        var gate = new GuestGateMiddleware(_ => { reached = true; return Task.CompletedTask; }, guests);
        await gate.InvokeAsync(ctx);
        return reached;
    }

    /// <summary>A guest arrives: asks for the page, then a tab connects.</summary>
    private static async Task<(string Id, bool In)> Arrive(GuestSessions guests, string ip, DateTime now, string? cookie = null)
    {
        var ctx = Get("/", ip, cookie);
        bool reached = await Run(guests, ctx);
        string? id = cookie ?? GuestCookie.Parse(
            System.Text.RegularExpressions.Regex.Match(ctx.Response.Headers.SetCookie.ToString(), "att.guest=([0-9a-f]{32})").Groups[1].Value);
        if (reached && id != null)
        {
            guests.Seen(id, GuestSessions.AddressKey(ctx.Connection.RemoteIpAddress), now);
            guests.Opened(id);
            guests.ConnectionUp(id);
        }
        return (id ?? "", reached);
    }

    // ── options ──────────────────────────────────────────────────────────────

    [Fact]
    public void The_defaults_are_three_per_address_and_the_server_wide_cap_off()
    {
        var o = GuestOptions.From(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
        Assert.Equal(3, o.MaxGuestsPerAddress);
        Assert.Equal(0, o.MaxGuests);
    }

    [Fact]
    public async Task With_the_server_wide_cap_off_many_guests_from_different_addresses_get_in()
    {
        var guests = Sessions();
        for (int i = 1; i <= 60; i++)
            Assert.True((await Arrive(guests, $"198.51.100.{i}", T0)).In);
    }

    [Fact]
    public async Task The_emergency_cap_still_works_when_set()
    {
        var guests = Sessions(max: 2);
        Assert.True((await Arrive(guests, "198.51.100.1", T0)).In);
        Assert.True((await Arrive(guests, "198.51.100.2", T0)).In);
        var ctx = Get("/", "198.51.100.3");
        Assert.False(await Run(guests, ctx));
        Assert.Equal("/terminal/account/login?full=1", ctx.Response.Headers.Location.ToString());
    }

    // ── per address ──────────────────────────────────────────────────────────

    [Fact]
    public async Task A_fourth_guest_from_one_address_is_sent_to_sign_in_with_its_own_reason_and_return_address()
    {
        var guests = Sessions();
        for (int i = 0; i < 3; i++) Assert.True((await Arrive(guests, "203.0.113.7", DateTime.UtcNow)).In);

        var ctx = Get("/", "203.0.113.7");
        Assert.False(await Run(guests, ctx));
        Assert.Equal(StatusCodes.Status302Found, ctx.Response.StatusCode);
        Assert.Equal("/terminal/account/login?network=1", ctx.Response.Headers.Location.ToString());
        Assert.Equal("", ctx.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public async Task A_shared_link_turned_away_for_the_address_keeps_its_return_address()
    {
        var guests = Sessions(perAddress: 1);
        Assert.True((await Arrive(guests, "203.0.113.7", DateTime.UtcNow)).In);

        // No hub here, so the link has no viewer place: it is held to the address limit like the chart.
        var ctx = Get("/s/AbCdEfGhIjKlMnOpQrStUv", "203.0.113.7");
        Assert.False(await Run(guests, ctx));
        Assert.Equal("/terminal/account/login?network=1&returnUrl=%2Fterminal%2Fs%2FAbCdEfGhIjKlMnOpQrStUv",
            ctx.Response.Headers.Location.ToString());
    }

    [Fact]
    public async Task Another_address_is_not_affected()
    {
        var guests = Sessions();
        for (int i = 0; i < 3; i++) await Arrive(guests, "203.0.113.7", DateTime.UtcNow);
        Assert.True((await Arrive(guests, "203.0.113.8", DateTime.UtcNow)).In);
    }

    [Fact]
    public async Task The_same_cookie_never_counts_twice_and_a_guest_already_in_is_not_turned_away()
    {
        var guests = Sessions();
        var (a, _) = await Arrive(guests, "203.0.113.7", DateTime.UtcNow);
        await Arrive(guests, "203.0.113.7", DateTime.UtcNow);
        await Arrive(guests, "203.0.113.7", DateTime.UtcNow);       // three guests: full

        // The first guest opens a second tab and reloads: still one guest, so still in.
        guests.Opened(a);
        Assert.True((await Run(guests, Get("/", "203.0.113.7", a))));
        Assert.Equal(3, guests.AtAddress("203.0.113.7", null, DateTime.UtcNow));
    }

    [Theory]
    [InlineData("2001:db8:1:2:aaaa:bbbb:cccc:dddd", "2001:db8:1:2:1111:2222:3333:4444", true)]   // same /64
    [InlineData("2001:db8:1:2:aaaa:bbbb:cccc:dddd", "2001:db8:1:3:aaaa:bbbb:cccc:dddd", false)]  // next /64
    [InlineData("203.0.113.7", "::ffff:203.0.113.7", true)]                                      // IPv4 as IPv6
    [InlineData("203.0.113.7", "203.0.113.8", false)]
    public void Addresses_group_by_IPv4_address_or_IPv6_slash_64(string a, string b, bool same) =>
        Assert.Equal(same, GuestSessions.AddressKey(IPAddress.Parse(a)) == GuestSessions.AddressKey(IPAddress.Parse(b)));

    [Fact]
    public async Task Guests_in_one_IPv6_slash_64_fill_it_together()
    {
        var guests = Sessions(perAddress: 2);
        Assert.True((await Arrive(guests, "2001:db8:1:2::1", DateTime.UtcNow)).In);
        Assert.True((await Arrive(guests, "2001:db8:1:2:ffff::9", DateTime.UtcNow)).In);
        Assert.False((await Arrive(guests, "2001:db8:1:2:5::5", DateTime.UtcNow)).In);
        Assert.True((await Arrive(guests, "2001:db8:1:3::1", DateTime.UtcNow)).In);
    }

    [Fact]
    public void A_visitor_with_no_address_is_never_limited() =>
        Assert.True(Sessions(perAddress: 1).HasRoomAtAddress(null, null, T0));

    // ── the slot frees promptly ──────────────────────────────────────────────

    [Fact]
    public async Task A_guests_place_frees_a_minute_after_their_last_tab_disconnects_not_when_blazor_lets_the_circuit_go()
    {
        var guests = Sessions(perAddress: 1);
        var (id, _) = await Arrive(guests, "203.0.113.7", T0);
        Assert.False(guests.HasRoomAtAddress("203.0.113.7", null, T0.AddSeconds(5)));

        guests.ConnectionDown(id, T0.AddSeconds(10));      // tab closed; the circuit itself lingers (no Closed call)
        Assert.True(guests.IsLive(id));
        Assert.False(guests.HasRoomAtAddress("203.0.113.7", null, T0.AddSeconds(10) + GuestSessions.AddressGrace - TimeSpan.FromSeconds(1)));
        Assert.True(guests.HasRoomAtAddress("203.0.113.7", null, T0.AddSeconds(10) + GuestSessions.AddressGrace));
    }

    [Fact]
    public async Task A_second_tab_still_connected_keeps_the_place()
    {
        var guests = Sessions(perAddress: 1);
        var (id, _) = await Arrive(guests, "203.0.113.7", T0);
        guests.Opened(id);
        guests.ConnectionUp(id);
        guests.ConnectionDown(id, T0.AddSeconds(10));
        Assert.False(guests.HasRoomAtAddress("203.0.113.7", null, T0.AddHours(1)));
    }

    [Fact]
    public void A_guest_who_only_asked_for_the_page_holds_a_place_for_the_grace_then_lets_go()
    {
        var guests = Sessions(perAddress: 1);
        guests.Seen("a".PadRight(32, 'a'), "203.0.113.7", T0);
        Assert.False(guests.HasRoomAtAddress("203.0.113.7", null, T0.AddSeconds(30)));
        Assert.True(guests.HasRoomAtAddress("203.0.113.7", null, T0.AddSeconds(61)));
    }

    [Fact]
    public async Task Someone_only_viewing_a_shared_link_takes_no_address_place()
    {
        var guests = Sessions(perAddress: 1);
        string viewer = GuestCookie.NewId();
        guests.Viewing(viewer, T0);
        guests.Seen(viewer, "203.0.113.7", T0);
        guests.Opened(viewer);
        guests.ConnectionUp(viewer);
        Assert.True((await Arrive(guests, "203.0.113.7", T0)).In);
    }

    // ── one browser tab per guest, newest wins ───────────────────────────────

    [Fact]
    public void A_newer_page_of_the_same_guest_stops_the_older_one_and_only_the_older_one()
    {
        var guests = Sessions();
        object oldCircuit = new(), newCircuit = new();
        int oldStopped = 0, newStopped = 0;
        guests.ClaimTerminal("g1", oldCircuit, () => oldStopped++);
        guests.ClaimTerminal("g1", newCircuit, () => newStopped++);
        Assert.Equal(1, oldStopped);
        Assert.Equal(0, newStopped);
    }

    [Fact]
    public void The_same_circuit_claiming_again_is_a_reconnect_and_stops_nobody()
    {
        var guests = Sessions();
        object circuit = new();
        int stopped = 0;
        guests.ClaimTerminal("g1", circuit, () => stopped++);
        guests.ClaimTerminal("g1", circuit, () => stopped++);
        Assert.Equal(0, stopped);
    }

    [Fact]
    public void A_release_from_the_stopped_page_does_not_free_the_newer_pages_place()
    {
        // A release from the old circuit must not free the place the newer one holds (a reconnect
        // never claims again, which the same-circuit test above covers).
        var guests = Sessions();
        object oldCircuit = new(), newCircuit = new();
        int newStopped = 0;
        guests.ClaimTerminal("g1", oldCircuit, () => { });
        guests.ClaimTerminal("g1", newCircuit, () => newStopped++);
        guests.ReleaseTerminal("g1", oldCircuit);
        object third = new();
        int thirdStopped = 0;
        guests.ClaimTerminal("g1", third, () => thirdStopped++);
        Assert.Equal(1, newStopped);          // the newer one was still holding it, so it is the one stopped
        Assert.Equal(0, thirdStopped);
    }

    [Fact]
    public void Another_guest_is_not_stopped()
    {
        var guests = Sessions();
        int stopped = 0;
        guests.ClaimTerminal("g1", new object(), () => stopped++);
        guests.ClaimTerminal("g2", new object(), () => { });
        Assert.Equal(0, stopped);
    }

    [Fact]
    public void A_released_place_is_empty_so_the_next_page_stops_nobody()
    {
        var guests = Sessions();
        object c = new();
        int stopped = 0;
        guests.ClaimTerminal("g1", c, () => stopped++);
        guests.ReleaseTerminal("g1", c);
        guests.ClaimTerminal("g1", new object(), () => { });
        Assert.Equal(0, stopped);
    }

    // ── the address marks do not pile up ─────────────────────────────────────

    [Fact]
    public void The_sweep_drops_address_marks_nothing_is_connected_to_once_the_grace_has_run_out()
    {
        var guests = Sessions();
        // Page loads that never opened a circuit (a crawler, curl): one mark each, never closed.
        for (int i = 0; i < 50; i++) guests.Seen("crawler" + i, "203.0.113.9", T0);
        // A guest with a tab connected, and one that is still inside the grace.
        guests.Seen("connected", "203.0.113.9", T0); guests.Opened("connected"); guests.ConnectionUp("connected");
        guests.Seen("recent", "203.0.113.9", T0 + GuestSessions.AddressGrace + TimeSpan.FromSeconds(30));
        Assert.Equal(52, guests.SeenCount);

        guests.ForgetGoneViewers(T0 + GuestSessions.AddressGrace + TimeSpan.FromSeconds(31));

        Assert.Equal(2, guests.SeenCount);   // the connected one and the recent one
        Assert.Equal(2, guests.AtAddress("203.0.113.9", null, T0 + GuestSessions.AddressGrace + TimeSpan.FromSeconds(31)));
    }

    [Fact]
    public void The_sweep_keeps_a_mark_inside_the_grace()
    {
        var guests = Sessions();
        guests.Seen("g1", "203.0.113.9", T0);
        guests.ForgetGoneViewers(T0 + GuestSessions.AddressGrace - TimeSpan.FromSeconds(1));
        Assert.Equal(1, guests.SeenCount);
    }
}
