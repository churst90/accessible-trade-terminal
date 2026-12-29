using System.Net;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// Single sign-on over HTTP against the real hosted head: the callback signs a visitor in (making
/// or linking the Identity user), refuses what it should, and the old account pages hand over to the
/// central site. A second host WITHOUT the secret proves the whole thing is inert by default.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class SsoIntegrationTests : IDisposable
{
    private const string Secret = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";

    private readonly PluginBridgeScope _bridges = new();
    private readonly string _root = TestTemp.NewDir("att-sso-int-");
    private readonly WebApplicationFactory<WebHostEntryPoint> _sso;
    private readonly WebApplicationFactory<WebHostEntryPoint> _plain;
    private int _jti;

    public SsoIntegrationTests()
    {
        _sso = WebHostIntegration.HostedFactory(Path.Combine(_root, "sso"))
            .WithWebHostBuilder(b => b.UseSetting("Sso:TerminalSecret", Secret));
        _plain = WebHostIntegration.HostedFactory(Path.Combine(_root, "plain"));
    }

    public void Dispose()
    {
        _sso.Dispose();
        _plain.Dispose();
        _bridges.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Token(string sub = "11", string email = "sso-cody@example.test", bool ev = true,
        string? nick = "Cody Hurst", string usr = "cody")
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return SsoTokenTests.Mint(new Dictionary<string, object?>
        {
            ["v"] = 1, ["iss"] = "https://codyhurst.com", ["aud"] = "terminal", ["sub"] = sub, ["usr"] = usr,
            ["nick"] = nick, ["email"] = email, ["ev"] = ev, ["iat"] = now, ["exp"] = now + 60,
            ["jti"] = (++_jti).ToString("x32"),
        }, Secret);
    }

    private static Task<HttpResponseMessage> Callback(HttpClient c, string token, string returnTo = "/terminal/")
        => c.PostAsync("/terminal/sso/callback",
            WebHostIntegration.Form(("token", token), ("return_to", returnTo)));

    private async Task<AppUser?> FindAsync(string email)
    {
        using var scope = _sso.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync(email);
    }

    [Fact]
    public async Task A_good_token_creates_the_account_links_it_and_signs_in()
    {
        using var client = WebHostIntegration.NewClient(_sso);

        var resp = await Callback(client, Token(), "/terminal/account/status");

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Equal("/terminal/account/status", resp.Headers.Location!.OriginalString);
        Assert.True(WebHostIntegration.SetsAuthCookie(resp));
        var user = await FindAsync("sso-cody@example.test");
        Assert.NotNull(user);
        Assert.True(user!.EmailConfirmed);
        Assert.Equal("Cody Hurst", user.DisplayName);
        using var scope = _sso.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        Assert.Contains(await users.GetLoginsAsync(user), l => l.LoginProvider == "codyhurst" && l.ProviderKey == "11");
        // Non-persistent: no expiry on the cookie itself.
        Assert.DoesNotContain(resp.Headers.GetValues("Set-Cookie"), c => c.Contains("expires=", StringComparison.OrdinalIgnoreCase)
                                                                      && c.StartsWith("__Host-att.auth=", StringComparison.Ordinal));
        var status = await client.GetStringAsync("/terminal/account/status");
        Assert.Contains("\"signedIn\":true", status);
    }

    [Fact]
    public async Task A_second_sign_in_reuses_the_account_and_follows_a_changed_nickname()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "21", email: "sso-again@example.test", nick: "First Name"));
        var first = await FindAsync("sso-again@example.test");

        using var again = WebHostIntegration.NewClient(_sso);
        // The email on the central side changed; the link, not the address, identifies the account.
        await Callback(again, Token(sub: "21", email: "sso-changed@example.test", nick: "Second Name"));

        Assert.Null(await FindAsync("sso-changed@example.test"));
        var user = await FindAsync("sso-again@example.test");
        Assert.Equal(first!.Id, user!.Id);
        Assert.Equal("Second Name", user.DisplayName);
    }

    [Fact]
    public async Task A_verified_email_links_an_existing_account_and_keeps_its_data_folder()
    {
        var existing = await WebHostIntegration.SeedUserAsync(_sso, "sso-old@example.test", HostedAccountTestSupport.Password);
        using var client = WebHostIntegration.NewClient(_sso);

        var resp = await Callback(client, Token(sub: "31", email: "sso-old@example.test"));

        Assert.True(WebHostIntegration.SetsAuthCookie(resp));
        Assert.Equal(existing.Id, (await FindAsync("sso-old@example.test"))!.Id);
    }

    [Fact]
    public async Task An_unverified_email_never_links_an_existing_account()
    {
        await WebHostIntegration.SeedUserAsync(_sso, "sso-victim@example.test", HostedAccountTestSupport.Password);
        using var client = WebHostIntegration.NewClient(_sso);

        var resp = await Callback(client, Token(sub: "41", email: "sso-victim@example.test", ev: false));

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.False(WebHostIntegration.SetsAuthCookie(resp));
    }

    [Fact]
    public async Task A_locked_out_account_is_refused()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "51", email: "sso-locked@example.test"));
        using (var scope = _sso.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = await users.FindByEmailAsync("sso-locked@example.test");
            await users.SetLockoutEndDateAsync(user!, DateTimeOffset.UtcNow.AddHours(1));
        }

        using var again = WebHostIntegration.NewClient(_sso);
        var resp = await Callback(again, Token(sub: "51", email: "sso-locked@example.test"));

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.False(WebHostIntegration.SetsAuthCookie(resp));
    }

    [Fact]
    public async Task A_bad_or_replayed_token_gets_the_plain_400_page_with_a_way_back()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        string good = Token(sub: "61", email: "sso-replay@example.test");

        var bad = await Callback(client, good[..^2] + "AA");
        string body = await bad.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("Sign-in link expired or invalid. Go back and try again.", body);
        Assert.Contains("https://codyhurst.com/account/sso/terminal", body);

        Assert.Equal(HttpStatusCode.Redirect, (await Callback(client, good)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Callback(client, good)).StatusCode);
    }

    [Fact]
    public async Task An_outside_return_to_lands_on_the_terminal_root()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        var resp = await Callback(client, Token(sub: "71", email: "sso-open@example.test"), "//evil.example/");
        Assert.Equal("/terminal/", resp.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Logout_ends_the_session_and_goes_only_to_codyhurst_com()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "81", email: "sso-out@example.test"));

        var ok = await client.GetAsync("/terminal/sso/logout?next=" + Uri.EscapeDataString("https://codyhurst.com/account/"));
        Assert.Equal("https://codyhurst.com/account/", ok.Headers.Location!.OriginalString);
        Assert.Contains("\"signedIn\":false", await client.GetStringAsync("/terminal/account/status"));

        var evil = await client.GetAsync("/terminal/sso/logout?next=" + Uri.EscapeDataString("https://evil.example/"));
        Assert.Equal("https://codyhurst.com/account/", evil.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("/terminal/account/login?returnUrl=%2Fterminal%2F", "https://codyhurst.com/account/sso/terminal?return_to=%2Fterminal%2F")]
    [InlineData("/terminal/account/login", "https://codyhurst.com/account/sso/terminal?return_to=%2Fterminal%2F")]
    [InlineData("/terminal/account/register", "https://codyhurst.com/account/register?return_to=https%3A%2F%2Ftrade.codyhurst.com%2Fterminal%2F")]
    [InlineData("/terminal/account/logout", "https://codyhurst.com/account/logout?return_to=https%3A%2F%2Ftrade.codyhurst.com%2Fterminal%2F")]
    [InlineData("/terminal/account/forgotpassword", "https://codyhurst.com/account/")]
    public async Task The_old_account_pages_hand_over_to_the_central_site(string path, string expected)
    {
        using var client = WebHostIntegration.NewClient(_sso);
        var resp = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Equal(expected, resp.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task A_guest_sent_to_sign_in_because_the_places_are_full_is_sent_on_with_that_reason()
    {
        // Cody 2026-12-29 agreed: the central sign-in says the guest chart was full.
        using var guests = _sso.WithWebHostBuilder(b => b.UseSetting("Accounts:Guests", "true"));
        using var client = guests.CreateClient(new() { AllowAutoRedirect = false });
        var resp = await client.GetAsync("/terminal/account/login?full=1&returnUrl=%2Fterminal%2Fs%2FAbCdEfGhIjKlMnOpQrStUv");
        Assert.Equal("https://codyhurst.com/account/sso/terminal?return_to=%2Fterminal%2Fs%2FAbCdEfGhIjKlMnOpQrStUv&reason=guest-full",
            resp.Headers.Location!.OriginalString);

        var plain = await client.GetAsync("/terminal/account/login?returnUrl=%2F");
        Assert.DoesNotContain("reason=", plain.Headers.Location!.OriginalString);

        using var noGuests = WebHostIntegration.NewClient(_sso);
        var typed = await noGuests.GetAsync("/terminal/account/login?full=1");
        Assert.Equal("https://codyhurst.com/account/sso/terminal?return_to=%2Fterminal%2F", typed.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task A_guest_sent_to_sign_in_because_of_their_network_is_sent_on_with_its_own_reason()
    {
        using var guests = _sso.WithWebHostBuilder(b => b.UseSetting("Accounts:Guests", "true"));
        using var client = guests.CreateClient(new() { AllowAutoRedirect = false });
        var resp = await client.GetAsync("/terminal/account/login?network=1&returnUrl=%2Fterminal%2Fs%2FAbCdEfGhIjKlMnOpQrStUv");
        Assert.Equal("https://codyhurst.com/account/sso/terminal?return_to=%2Fterminal%2Fs%2FAbCdEfGhIjKlMnOpQrStUv&reason=guest-network",
            resp.Headers.Location!.OriginalString);

        using var noGuests = WebHostIntegration.NewClient(_sso);
        var typed = await noGuests.GetAsync("/terminal/account/login?network=1");
        Assert.DoesNotContain("reason=", typed.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task The_account_page_keeps_its_terminal_sections_and_points_identity_to_the_central_account()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "91", email: "sso-manage@example.test"));

        var resp = await client.GetAsync("/terminal/account/manage");
        var html = await resp.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("Password, email and two-step verification are managed in your Cody Hurst account", html);
        Assert.Contains("https://codyhurst.com/account/", html);
        Assert.Contains("Download my data", html);
        Assert.Contains("Delete your account", html);
        Assert.DoesNotContain("Change password", html);
        Assert.DoesNotContain("Change email", html);
    }

    [Theory]
    [InlineData("/terminal/account/security")]
    [InlineData("/terminal/account/enable2fa")]
    public async Task A_signed_in_visitor_asking_for_a_security_page_goes_to_the_central_account(string path)
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "92", email: "sso-sec@example.test"));

        var resp = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Equal("https://codyhurst.com/account/", resp.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Without_the_secret_single_sign_on_does_not_exist()
    {
        using var client = WebHostIntegration.NewClient(_plain);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/terminal/account/login")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/terminal/account/register")).StatusCode);
        var cb = await Callback(client, Token());
        Assert.NotEqual(HttpStatusCode.Redirect, cb.StatusCode);
        Assert.False(WebHostIntegration.SetsAuthCookie(cb));
        Assert.NotEqual(HttpStatusCode.Redirect, (await client.GetAsync("/terminal/sso/logout?next=https%3A%2F%2Fcodyhurst.com%2F")).StatusCode);
    }
}
