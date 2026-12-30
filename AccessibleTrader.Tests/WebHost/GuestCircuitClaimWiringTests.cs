using AccessibleTrader.Core.Services;
using AccessibleTrader.WebHost.Account;
using AccessibleTrader.WebHost.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The circuit handler's side of "one browser tab per guest, newest wins": a page that opens
/// claims the guest's place and stops the page that held it; a reconnect of the same circuit
/// stops nobody; a closed circuit gives the place up. <see cref="GuestLimitsTests"/> pins the rule
/// in <see cref="GuestSessions"/>; this pins that the handler actually calls it, with itself as the key.
/// </summary>
[Collection("CircuitCoverage")]
public sealed class GuestCircuitClaimWiringTests : IDisposable
{
    // The handler registers the circuit with the process-wide coverage and presence registries.
    public GuestCircuitClaimWiringTests() => CircuitAlertCoverage.ResetForTests();
    public void Dispose() => CircuitAlertCoverage.ResetForTests();

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    private sealed class Cookie : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
        public Cookie(string id)
        {
            var ctx = new DefaultHttpContext();
            ctx.Request.Headers.Cookie = $"{GuestCookie.Name}={id}";
            HttpContext = ctx;
        }
    }

    private sealed record Page(WebHostBrowserCircuitHandler Handler, VisitorSession Visitor);

    private static async Task<Page> OpenAsync(GuestSessions guests, string guestId, string circuitId)
    {
        var services = new ServiceCollection();
        var http = new Cookie(guestId);
        services.AddSingleton<IHttpContextAccessor>(http);
        services.AddSingleton<ICurrentUser>(new CurrentUser(http));
        services.AddSingleton<AuthenticationStateProvider, Anonymous>();
        services.AddSingleton(guests);
        var visitor = new VisitorSession();
        services.AddSingleton(visitor);
        var handler = new WebHostBrowserCircuitHandler(NullLogger<WebHostBrowserCircuitHandler>.Instance, services.BuildServiceProvider());
        await handler.OpenedAsync(circuitId);
        return new Page(handler, visitor);
    }

    private static GuestSessions Sessions() =>
        new(new GuestOptions(true, 0, TimeSpan.FromHours(2), 3), TestTemp.NewDir("att-guests-"));

    private static string NewId() => Guid.NewGuid().ToString("N");

    [Fact]
    public async Task A_newer_circuit_for_the_same_guest_stops_the_older_one_and_only_the_older_one()
    {
        var guests = Sessions();
        string id = NewId();
        var older = await OpenAsync(guests, id, "c1");
        older.Visitor.ClaimTerminal(sharedLink: false);
        var newer = await OpenAsync(guests, id, "c2");
        newer.Visitor.ClaimTerminal(sharedLink: false);

        Assert.True(older.Visitor.IsStopped, "the newer page did not stop the older one");
        Assert.False(newer.Visitor.IsStopped);
    }

    [Fact]
    public async Task A_different_guest_is_not_stopped()
    {
        var guests = Sessions();
        var a = await OpenAsync(guests, NewId(), "c1");
        a.Visitor.ClaimTerminal(false);
        var b = await OpenAsync(guests, NewId(), "c2");
        b.Visitor.ClaimTerminal(false);
        Assert.False(a.Visitor.IsStopped);
    }

    [Fact]
    public async Task A_shared_charts_link_neither_takes_the_place_nor_stops_anyone()
    {
        var guests = Sessions();
        string id = NewId();
        var own = await OpenAsync(guests, id, "c1");
        own.Visitor.ClaimTerminal(false);
        var viewer = await OpenAsync(guests, id, "c2");
        viewer.Visitor.ClaimTerminal(sharedLink: true);
        Assert.False(own.Visitor.IsStopped);
    }

    [Fact]
    public async Task A_reconnect_of_the_same_circuit_stops_nobody_and_takes_nothing_back()
    {
        var guests = Sessions();
        string id = NewId();
        var older = await OpenAsync(guests, id, "c1");
        older.Visitor.ClaimTerminal(false);
        var newer = await OpenAsync(guests, id, "c2");
        newer.Visitor.ClaimTerminal(false);

        // The newer circuit's connection drops and comes back; the page claims once, as it opens.
        await newer.Handler.OnConnectionDownAsync(null!, CancellationToken.None);
        await newer.Handler.OnConnectionUpAsync(null!, CancellationToken.None);
        newer.Visitor.ClaimTerminal(false);                 // the same handler asking again

        Assert.False(newer.Visitor.IsStopped, "a reconnect stopped the page that was reconnecting");
    }

    [Fact]
    public async Task A_closed_circuit_gives_the_place_up_so_the_next_page_stops_nobody()
    {
        var guests = Sessions();
        string id = NewId();
        var first = await OpenAsync(guests, id, "c1");
        first.Visitor.ClaimTerminal(false);
        await first.Handler.OnCircuitClosedAsync(null!, CancellationToken.None);

        var second = await OpenAsync(guests, id, "c2");
        second.Visitor.ClaimTerminal(false);
        Assert.False(first.Visitor.IsStopped, "a closed circuit was told to stop");

        var third = await OpenAsync(guests, id, "c3");
        third.Visitor.ClaimTerminal(false);
        Assert.True(second.Visitor.IsStopped);
    }
}
