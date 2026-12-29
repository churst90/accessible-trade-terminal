using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using AccessibleTrader.WebHost.Services.Sharing;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The real hosted head with <c>Accounts:Guests</c> on: anyone opens /terminal and gets a guest
/// cookie, the account pages tell a guest their setup is not carried over, and what was
/// sign-in-only stays so. With guests off (the default) the head is unchanged, which
/// <see cref="WebHostHostedAccountsIntegrationTests"/> covers: an anonymous visitor goes to sign in.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class WebHostGuestsIntegrationTests : IClassFixture<WebHostGuestsIntegrationTests.GuestsFixture>
{
    public sealed class GuestsFixture : IDisposable
    {
        private readonly PluginBridgeScope _bridges = new();
        public string DataRoot { get; } = TestTemp.NewDir("att-webhost-guests-");
        public WebApplicationFactory<WebHostEntryPoint> Factory { get; }

        public GuestsFixture() =>
            Factory = WebHostIntegration.HostedFactory(DataRoot)
                .WithWebHostBuilder(b => b.UseSetting("Accounts:Guests", "true"));

        public void Dispose()
        {
            Factory.Dispose();
            _bridges.Dispose();
            try { Directory.Delete(DataRoot, recursive: true); } catch { }
        }
    }

    private readonly GuestsFixture _host;
    public WebHostGuestsIntegrationTests(GuestsFixture host) => _host = host;

    [Fact]
    public async Task An_anonymous_visitor_gets_the_chart_and_a_browser_session_guest_cookie()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var resp = await client.GetAsync("/terminal/");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var cookie = Assert.Single(resp.Headers.GetValues("Set-Cookie"), c => c.StartsWith("att.guest=", StringComparison.Ordinal));
        Assert.DoesNotContain("expires", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task With_no_guest_place_free_a_live_shared_link_still_opens_and_nothing_else_does()
    {
        // Cody 2026-12-29: shared links skip the guest limit. The real gate must be handed the hub.
        using var full = _host.Factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Accounts:MaxGuests", "1");
            b.ConfigureTestServices(s => s.AddSingleton<ISharedChartStore, MemorySharedChartStore>());
        });
        full.Services.GetRequiredService<AccessibleTrader.WebHost.Account.GuestSessions>().Opened(AccessibleTrader.WebHost.Account.GuestCookie.NewId());   // the one place, taken
        var hub = full.Services.GetRequiredService<SharedChartHub>();
        var form = new AccessibleTrader.Core.Models.TabConfiguration { Provider = "Kraken", Symbol = "BTCUSDT", Timeframe = "1h" };
        string? link = hub.Start("user-cody", "Cody", AccessibleTrader.Core.Services.Sharing.LinkedTabForm.Write(form), out var why);
        Assert.True(link != null, why);

        using var client = WebHostIntegration.NewClient(full);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/terminal/s/" + link)).StatusCode);

        using var other = WebHostIntegration.NewClient(full);
        var home = await other.GetAsync("/terminal/");
        Assert.Equal(HttpStatusCode.Redirect, home.StatusCode);
        Assert.Contains("/account/login?full=1", home.Headers.Location!.ToString(), StringComparison.Ordinal);
        var madeUp = await other.GetAsync("/terminal/s/AbCdEfGhIjKlMnOpQrStUv");
        Assert.Equal(HttpStatusCode.Redirect, madeUp.StatusCode);
    }

    [Fact]
    public async Task A_shared_charts_page_serves_the_terminal_and_keeps_its_link_out_of_search_and_referrers()
    {
        // Shared charts piece 6: anyone with the link may view, so the link is the secret. The page
        // tells search engines not to index it and the browser to send it to no one it links to,
        // in the headers and again in the page (a proxy may drop headers).
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var resp = await client.GetAsync("/terminal/s/AbCdEfGhIjKlMnOpQrStUv");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("no-referrer", resp.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("noindex, nofollow", resp.Headers.GetValues("X-Robots-Tag").Single());
        string html = await resp.Content.ReadAsStringAsync();
        Assert.Contains("<meta name=\"robots\" content=\"noindex, nofollow\"", html, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"referrer\" content=\"no-referrer\"", html, StringComparison.Ordinal);

        // The terminal itself is indexed as before and keeps its usual referrer policy.
        var home = await client.GetAsync("/terminal/");
        Assert.False(home.Headers.Contains("X-Robots-Tag"));
        Assert.DoesNotContain("noindex", await home.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reached_without_its_prefix_the_page_still_names_the_terminal_address()
    {
        // nginx only sends /terminal/... here, but a direct or misrouted request at the root still
        // gets a page whose <base href> is the address the terminal is served at, so its scripts
        // and circuit resolve there rather than at the site's root.
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var resp = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        string html = await resp.Content.ReadAsStringAsync();
        Assert.Contains("<base href=\"/terminal/\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_sign_in_and_register_pages_say_a_guest_setup_is_not_carried_over()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);
        foreach (var page in new[] { "/terminal/account/login", "/terminal/account/register" })
        {
            var html = await (await client.GetAsync(page)).Content.ReadAsStringAsync();
            Assert.Contains("id=\"guest-carry-over\"", html);
            Assert.DoesNotContain("id=\"guest-full\"", html);
        }
    }

    [Fact]
    public async Task Sent_here_because_three_guests_use_the_chart_from_the_network_the_page_says_so_once_and_offers_a_way_back()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var html = await (await client.GetAsync("/terminal/account/login?network=1")).Content.ReadAsStringAsync();

        Assert.Contains("Three guests are already using the guest chart from your network. Sign in or create a free account to use it, or try again when one of them closes it.", html);
        Assert.Contains(">Try the guest chart again</a>", html);
        Assert.DoesNotContain("id=\"guest-full\"", html);
        Assert.DoesNotContain("The guest chart is full right now.", html);
        var notice = System.Text.RegularExpressions.Regex.Match(html, @"<div[^>]*id=""guest-network""[^>]*>");
        Assert.True(notice.Success, "no network notice element");
        Assert.Contains("role=\"status\"", notice.Value);
        // One notice, so one reading: the same opening-focus pattern as the full notice, on this one only.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, @"\sautofocus(?=[\s=/>])"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "Three guests are already"));
    }

    [Fact]
    public async Task The_network_notice_is_not_shown_when_it_is_not_asked_for_and_not_after_a_failed_sign_in()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var plain = await (await client.GetAsync("/terminal/account/login")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("id=\"guest-network\"", plain);

        var token = await WebHostIntegration.GetAntiforgeryTokenAsync(client, "/terminal/account/login?network=1");
        var resp = await client.PostAsync("/terminal/account/login?network=1", WebHostIntegration.Form(
            ("__RequestVerificationToken", token),
            ("Input.Email", "nobody@example.com"),
            ("Input.Password", "not-the-password-1")));
        Assert.DoesNotContain("id=\"guest-network\"", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sent_here_because_the_guest_places_are_full_the_page_says_so_and_offers_a_way_back()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var html = await (await client.GetAsync("/terminal/account/login?full=1")).Content.ReadAsStringAsync();

        Assert.Contains("The guest chart is full right now.", html);
        Assert.Contains(">Try the guest chart again</a>", html);

        // The visitor did not ask for this page: the notice takes the opening focus, ahead of
        // the email field, so a screen reader starts on it.
        var notice = System.Text.RegularExpressions.Regex.Match(html, @"<div[^>]*id=""guest-full""[^>]*>");
        Assert.True(notice.Success, "no guest-full notice element");
        Assert.Contains("autofocus", notice.Value);
        Assert.Contains("role=\"status\"", notice.Value);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, @"\sautofocus(?=[\s=/>])"));   // not the email field too

        // Create account once, at the bottom where every visitor finds it.
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, ">Create a free account</a>"));
    }

    [Fact]
    public async Task Signing_in_from_a_shared_link_turned_away_when_full_lands_back_on_that_link()
    {
        // The gate's return address once lacked /terminal: the local sign-in then sent the
        // visitor to /s/<link> outside the terminal, and the central one dropped it for the home.
        using var full = _host.Factory.WithWebHostBuilder(b => b.UseSetting("Accounts:MaxGuests", "1"));
        full.Services.GetRequiredService<AccessibleTrader.WebHost.Account.GuestSessions>().Opened(AccessibleTrader.WebHost.Account.GuestCookie.NewId());   // the one place, taken
        await WebHostIntegration.SeedUserAsync(full, "full-link@example.test", "Correct-horse-9");
        using var client = WebHostIntegration.NewClient(full);

        var turned = await client.GetAsync("/terminal/s/AbCdEfGhIjKlMnOpQrStUv");
        string login = turned.Headers.Location!.OriginalString;
        Assert.StartsWith("/terminal/account/login?full=1&returnUrl=", login);
        var token = await WebHostIntegration.GetAntiforgeryTokenAsync(client, login);
        var signedIn = await client.PostAsync(login, WebHostIntegration.Form(
            ("__RequestVerificationToken", token),
            ("Input.Email", "full-link@example.test"),
            ("Input.Password", "Correct-horse-9")));

        Assert.True(WebHostIntegration.SetsAuthCookie(signedIn), "the sign-in did not succeed");
        Assert.Equal("/terminal/s/AbCdEfGhIjKlMnOpQrStUv", signedIn.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task A_failed_sign_in_from_the_full_page_opens_on_its_error_not_the_full_notice()
    {
        // The form posts back to the same address, ?full=1 and all. The error is what the
        // visitor needs to hear, so the full notice must not render and take the focus first.
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var token = await WebHostIntegration.GetAntiforgeryTokenAsync(client, "/terminal/account/login?full=1");
        var resp = await client.PostAsync("/terminal/account/login?full=1", WebHostIntegration.Form(
            ("__RequestVerificationToken", token),
            ("Input.Email", "nobody@example.com"),
            ("Input.Password", "not-the-password-1")));
        var html = await resp.Content.ReadAsStringAsync();

        var error = System.Text.RegularExpressions.Regex.Match(html, @"<div[^>]*class=""auth-error""[^>]*>");
        Assert.True(error.Success, "the failed sign-in rendered no error box");
        Assert.Contains("autofocus", error.Value);
        Assert.DoesNotContain("id=\"guest-full\"", html);
    }

    [Fact]
    public async Task Push_stays_for_signed_in_users_when_guests_are_on()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var key = await client.GetAsync("/terminal/push/vapid-public-key");
        Assert.Equal(HttpStatusCode.Found, key.StatusCode);
        Assert.StartsWith("/terminal/account/login", key.Headers.Location!.AbsolutePath);
    }
}
