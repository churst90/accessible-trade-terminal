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
        // The email on the central side changed; the link, not the address, identifies the account,
        // and the address follows (SyncEmailAsync).
        await Callback(again, Token(sub: "21", email: "sso-changed@example.test", nick: "Second Name"));

        Assert.Null(await FindAsync("sso-again@example.test"));
        var user = await FindAsync("sso-changed@example.test");
        Assert.Equal(first!.Id, user!.Id);
        Assert.Equal("Second Name", user.DisplayName);
    }

    [Fact]
    public async Task A_sign_in_that_changes_the_email_keeps_its_own_session_and_ends_the_others_at_the_next_check()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "22", email: "sso-stamp-a@example.test"));
        string before = (await FindAsync("sso-stamp-a@example.test"))!.SecurityStamp!;

        using var again = WebHostIntegration.NewClient(_sso);
        var resp = await Callback(again, Token(sub: "22", email: "sso-stamp-b@example.test"));

        string after = (await FindAsync("sso-stamp-b@example.test"))!.SecurityStamp!;
        // The address changing rotates the stamp: a browser signed in earlier fails its next re-check.
        Assert.NotEqual(before, after);
        // The cookie this sign-in issued carries the NEW stamp, so it is not signed out by its own change.
        string cookie = resp.Headers.GetValues("Set-Cookie").First(c => c.StartsWith("__Host-att.auth=", StringComparison.Ordinal));
        string value = cookie["__Host-att.auth=".Length..].Split(';')[0];
        var options = _sso.Services.GetRequiredService<Microsoft.Extensions.Options.IOptionsMonitor<
            Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
        var ticket = options.TicketDataFormat.Unprotect(Uri.UnescapeDataString(value));
        Assert.Equal(after, ticket!.Principal.FindFirst("AspNet.Identity.SecurityStamp")!.Value);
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

    // ---- F: the verified email follows the central account on every sign-in ----

    [Fact]
    public async Task An_address_verified_centrally_after_the_first_sign_in_counts_here()
    {
        using var first = WebHostIntegration.NewClient(_sso);
        await Callback(first, Token(sub: "101", email: "sso-ev@example.test", ev: false));
        Assert.False((await FindAsync("sso-ev@example.test"))!.EmailConfirmed);

        using var later = WebHostIntegration.NewClient(_sso);
        await Callback(later, Token(sub: "101", email: "sso-ev@example.test", ev: true));

        Assert.True((await FindAsync("sso-ev@example.test"))!.EmailConfirmed);
    }

    [Fact]
    public async Task A_changed_central_address_is_copied_and_is_unconfirmed_until_it_is_verified()
    {
        using var first = WebHostIntegration.NewClient(_sso);
        await Callback(first, Token(sub: "102", email: "sso-old-addr@example.test", ev: true));
        Assert.True((await FindAsync("sso-old-addr@example.test"))!.EmailConfirmed);

        using var second = WebHostIntegration.NewClient(_sso);
        var resp = await Callback(second, Token(sub: "102", email: "sso-new-addr@example.test", ev: false));
        Assert.True(WebHostIntegration.SetsAuthCookie(resp));
        var moved = await FindAsync("sso-new-addr@example.test");
        Assert.NotNull(moved);
        Assert.False(moved!.EmailConfirmed);
        Assert.Null(await FindAsync("sso-old-addr@example.test"));

        using var third = WebHostIntegration.NewClient(_sso);
        await Callback(third, Token(sub: "102", email: "sso-new-addr@example.test", ev: true));
        Assert.True((await FindAsync("sso-new-addr@example.test"))!.EmailConfirmed);
    }

    [Fact]
    public async Task A_central_address_another_local_account_holds_is_not_copied_and_the_sign_in_still_works()
    {
        await WebHostIntegration.SeedUserAsync(_sso, "sso-taken@example.test", HostedAccountTestSupport.Password);
        using var first = WebHostIntegration.NewClient(_sso);
        await Callback(first, Token(sub: "103", email: "sso-mine@example.test", ev: true));

        using var second = WebHostIntegration.NewClient(_sso);
        var resp = await Callback(second, Token(sub: "103", email: "sso-taken@example.test", ev: true));

        Assert.True(WebHostIntegration.SetsAuthCookie(resp));
        Assert.NotNull(await FindAsync("sso-mine@example.test"));
        Assert.NotEqual((await FindAsync("sso-mine@example.test"))!.Id, (await FindAsync("sso-taken@example.test"))!.Id);
    }

    // ---- D: deleting the account on codyhurst.com deletes it here ----

    private const string DeletedAud = "terminal-account-deleted";

    private string DeletionToken(string sub, string aud = DeletedAud, long lifetime = 60,
        Action<Dictionary<string, object?>>? tweak = null, string? jti = null)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var claims = new Dictionary<string, object?>
        {
            ["v"] = 1, ["iss"] = "https://codyhurst.com", ["aud"] = aud, ["sub"] = sub,
            ["iat"] = now, ["exp"] = now + lifetime, ["jti"] = jti ?? (++_jti).ToString("x32"),
        };
        tweak?.Invoke(claims);
        return SsoTokenTests.Mint(claims, Secret);
    }

    private static Task<HttpResponseMessage> AccountDeleted(HttpClient c, string? token)
        => c.PostAsync("/terminal/sso/account-deleted",
            token == null ? WebHostIntegration.Form() : WebHostIntegration.Form(("token", token)));

    private string Marker(AppUser user)
    {
        var folder = HostedAccountTestSupport.UserFolder(Path.Combine(_root, "sso"), user.Id);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "settings.json");
        File.WriteAllText(path, "{\"keep\":\"me\"}");
        return path;
    }

    [Fact]
    public async Task A_good_deletion_token_removes_the_linked_account_and_its_data_folder()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "201", email: "sso-del@example.test"));
        var user = (await FindAsync("sso-del@example.test"))!;
        string marker = Marker(user);
        await WebHostIntegration.SeedUserAsync(_sso, "sso-del-bystander@example.test", HostedAccountTestSupport.Password);
        string bystander = Marker((await FindAsync("sso-del-bystander@example.test"))!);

        using var central = WebHostIntegration.NewClient(_sso);
        var resp = await AccountDeleted(central, DeletionToken("201"));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("{\"deleted\":true}", await resp.Content.ReadAsStringAsync());
        Assert.Contains("json", resp.Content.Headers.ContentType!.MediaType);
        Assert.Null(await FindAsync("sso-del@example.test"));
        Assert.False(File.Exists(marker));
        Assert.False(Directory.Exists(Path.GetDirectoryName(marker)));
        Assert.True(File.Exists(bystander), "another user's folder must stay");
    }

    private sealed class OpenCircuitUser(string id) : AccessibleTrader.WebHost.Account.ICurrentUser
    {
        public bool IsAuthenticated => true;
        public string? UserId => id;
        public string DataKey => id;
    }

    [Fact]
    public async Task A_tab_still_open_after_the_deletion_cannot_bring_the_folder_back()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "208", email: "sso-open-tab@example.test"));
        var user = (await FindAsync("sso-open-tab@example.test"))!;
        string marker = Marker(user);
        string root = Path.Combine(_root, "sso");
        // The open tab's own path service, built before the deletion like a live circuit's.
        var circuitPaths = new AccessibleTrader.WebHost.Services.UserScopedPathService(new OpenCircuitUser(user.Id), true, root);

        using var central = WebHostIntegration.NewClient(_sso);
        Assert.Equal(HttpStatusCode.OK, (await AccountDeleted(central, DeletionToken("208"))).StatusCode);
        Assert.False(Directory.Exists(Path.GetDirectoryName(marker)));

        // The circuit saves its session (and anything else) after the deletion.
        File.WriteAllText(Path.Combine(circuitPaths.AppDataDirectory, "last-session.json"), "{}");

        Assert.False(Directory.Exists(Path.GetDirectoryName(marker)), "the deleted user's folder came back");
        Assert.DoesNotContain(user.Id, circuitPaths.AppDataDirectory);
    }

    [Fact]
    public async Task The_closing_save_of_a_deleted_users_tab_is_skipped()
    {
        string id = "deleted-open-" + Guid.NewGuid().ToString("N");
        var saver = new CountingAutosave();
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        services.AddSingleton<AccessibleTrader.WebHost.Account.ICurrentUser>(new OpenCircuitUser(id));
        services.AddSingleton<AccessibleTrader.Core.Services.Workspace.ISessionAutosaveService>(saver);
        var handler = new AccessibleTrader.WebHost.Services.WebHostBrowserCircuitHandler(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AccessibleTrader.WebHost.Services.WebHostBrowserCircuitHandler>.Instance,
            services.BuildServiceProvider());

        await handler.OnConnectionDownAsync(null!, CancellationToken.None);
        Assert.Equal(1, saver.Saves);   // alive: it saves

        AccessibleTrader.WebHost.Account.AccountDeletion.MarkDeleted(id);
        await handler.OnConnectionDownAsync(null!, CancellationToken.None);
        Assert.Equal(1, saver.Saves);   // deleted: it does not
    }

    private sealed class CountingAutosave : AccessibleTrader.Core.Services.Workspace.ISessionAutosaveService
    {
        public int Saves;
        public void SaveNow() => Saves++;
        public bool TryResumeAtStartup() => false;
        public bool IsEnabled => true;
        public void Dispose() { }
    }

    [Fact]
    public async Task The_deleted_users_existing_cookie_stops_working_at_once()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "202", email: "sso-cookie@example.test"));
        Assert.Contains("\"signedIn\":true", await client.GetStringAsync("/terminal/account/status"));

        using var central = WebHostIntegration.NewClient(_sso);
        Assert.Equal(HttpStatusCode.OK, (await AccountDeleted(central, DeletionToken("202"))).StatusCode);

        Assert.Contains("\"signedIn\":false", await client.GetStringAsync("/terminal/account/status"));
        // The status call looks the user up in the database; the page itself trusts the cookie's
        // principal, which is what has to be refused (it is a guest now, sent to sign in).
        var page = await client.GetAsync("/terminal/");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Contains("/account/login", page.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task An_unknown_sub_is_200_deleted_false_and_a_second_call_is_too()
    {
        using var central = WebHostIntegration.NewClient(_sso);
        var unknown = await AccountDeleted(central, DeletionToken("999"));
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Equal("{\"deleted\":false}", await unknown.Content.ReadAsStringAsync());

        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "203", email: "sso-twice@example.test"));
        Assert.Equal("{\"deleted\":true}", await (await AccountDeleted(central, DeletionToken("203"))).Content.ReadAsStringAsync());
        Assert.Equal("{\"deleted\":false}", await (await AccountDeleted(central, DeletionToken("203"))).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_bad_deletion_token_is_refused_with_no_detail_and_deletes_nothing()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "204", email: "sso-keep@example.test"));
        string marker = Marker((await FindAsync("sso-keep@example.test"))!);
        using var central = WebHostIntegration.NewClient(_sso);

        string good = DeletionToken("204");
        string reused = DeletionToken("204", jti: "00000000000000000000000000000abc");
        var bad = new Dictionary<string, string?>
        {
            ["wrong audience (the sign-in one)"] = DeletionToken("204", aud: "terminal"),
            ["expired"] = DeletionToken("204", tweak: c => { c["iat"] = 1000L; c["exp"] = 1060L; }),
            ["too long a life"] = DeletionToken("204", lifetime: 600),
            ["bad signature"] = good[..^2] + "AA",
            ["wrong issuer"] = DeletionToken("204", tweak: c => c["iss"] = "https://evil.example"),
            ["no token"] = null,
            ["not a token"] = "abc",
        };
        foreach (var (what, token) in bad)
        {
            var resp = await AccountDeleted(central, token);
            Assert.True(resp.StatusCode == HttpStatusCode.BadRequest, $"{what}: got {(int)resp.StatusCode}");
            Assert.Equal("", await resp.Content.ReadAsStringAsync());
        }
        Assert.NotNull(await FindAsync("sso-keep@example.test"));
        Assert.True(File.Exists(marker));

        // A token that was already used is refused the second time, even though it was good once.
        Assert.Equal(HttpStatusCode.OK, (await AccountDeleted(central, reused)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AccountDeleted(central, reused)).StatusCode);
    }

    [Fact]
    public async Task A_token_with_a_purpose_or_the_deletion_audience_never_signs_anyone_in()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        // The deletion token presented at the sign-in callback.
        var asSignIn = await Callback(client, DeletionToken("205"));
        Assert.Equal(HttpStatusCode.BadRequest, asSignIn.StatusCode);
        Assert.False(WebHostIntegration.SetsAuthCookie(asSignIn));

        // A sign-in-shaped token that carries a purpose claim.
        var withPurpose = await Callback(client, SsoTokenTests.Mint(new Dictionary<string, object?>
        {
            ["v"] = 1, ["iss"] = "https://codyhurst.com", ["aud"] = "terminal", ["sub"] = "206", ["usr"] = "x",
            ["email"] = "sso-purpose@example.test", ["ev"] = true, ["purpose"] = "delete",
            ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(), ["exp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60,
            ["jti"] = (++_jti).ToString("x32"),
        }, Secret));
        Assert.Equal(HttpStatusCode.BadRequest, withPurpose.StatusCode);
        Assert.Null(await FindAsync("sso-purpose@example.test"));

        // And a sign-in token is no deletion order.
        await Callback(client, Token(sub: "207", email: "sso-notdeleted@example.test"));
        using var central = WebHostIntegration.NewClient(_sso);
        Assert.Equal(HttpStatusCode.BadRequest, (await AccountDeleted(central, Token(sub: "207"))).StatusCode);
        Assert.NotNull(await FindAsync("sso-notdeleted@example.test"));
    }

    [Fact]
    public async Task An_account_whose_email_matches_but_has_no_central_link_is_not_deleted()
    {
        var local = await WebHostIntegration.SeedUserAsync(_sso, "sso-unlinked@example.test", HostedAccountTestSupport.Password);
        string marker = Marker(local);
        using var central = WebHostIntegration.NewClient(_sso);

        // The central account 208 has this very address, but this one was never linked to it.
        var resp = await AccountDeleted(central, DeletionToken("208", tweak: c => c["email"] = "sso-unlinked@example.test"));

        Assert.Equal("{\"deleted\":false}", await resp.Content.ReadAsStringAsync());
        Assert.NotNull(await FindAsync("sso-unlinked@example.test"));
        Assert.True(File.Exists(marker));
    }

    [Fact]
    public async Task The_endpoint_is_reached_without_a_form_token_or_cookie_and_is_not_in_the_strict_rate_tier()
    {
        // 15 calls from one address: more than the strict tier's 10 per 5 minutes.
        using var central = WebHostIntegration.NewClient(_sso);
        for (int i = 0; i < 15; i++)
            Assert.Equal(HttpStatusCode.OK, (await AccountDeleted(central, DeletionToken("3" + i.ToString("00")))).StatusCode);
        Assert.False(AccessibleTrader.WebHost.Services.AuthRateLimitPolicy.IsAuthMutation("POST", "/sso/account-deleted"));
        Assert.True(AccessibleTrader.WebHost.Services.AuthRateLimitPolicy.IsAuthMutation("POST", "/sso/callback"));
        // Without the secret the endpoint does not exist.
        using var plain = WebHostIntegration.NewClient(_plain);
        Assert.NotEqual(HttpStatusCode.OK, (await AccountDeleted(plain, DeletionToken("1"))).StatusCode);
    }

    [Fact]
    public async Task Posting_the_old_delete_form_under_single_sign_on_deletes_nothing()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "209", email: "sso-oldform@example.test"));
        string marker = Marker((await FindAsync("sso-oldform@example.test"))!);

        var resp = await HostedAccountTestSupport.PostManageAsync(client, "Delete", ("DeleteInput.Understands", "true"));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("Delete it on codyhurst.com", await resp.Content.ReadAsStringAsync());
        Assert.NotNull(await FindAsync("sso-oldform@example.test"));
        Assert.True(File.Exists(marker));
    }

    [Fact]
    public async Task The_account_page_under_single_sign_on_links_to_the_central_delete_and_has_no_delete_form()
    {
        using var client = WebHostIntegration.NewClient(_sso);
        await Callback(client, Token(sub: "210", email: "sso-link@example.test"));

        string html = await client.GetStringAsync("/terminal/account/manage");

        Assert.Contains("<h2>Delete your account</h2>", html);
        Assert.Contains("This terminal uses your Cody Hurst account, so there is one account, not two.", html);
        Assert.Contains("href=\"https://codyhurst.com/account/delete?return_to=https%3A%2F%2Ftrade.codyhurst.com%2Fterminal%2Faccount%2Fmanage\"", html);
        Assert.Contains("Delete your Cody Hurst account on codyhurst.com", html);
        Assert.Contains("href=\"#download\"", html);
        Assert.DoesNotContain("Delete my account", html);
        Assert.DoesNotContain("DeleteInput", html);
    }

    [Fact]
    public async Task Without_single_sign_on_the_account_page_keeps_its_delete_form()
    {
        using var client = await HostedAccountTestSupport.SeedAndSignInAsync(_plain, "plain-delform@example.test");

        string html = await client.GetStringAsync("/terminal/account/manage");

        Assert.Contains("Delete my account", html);
        Assert.Contains("DeleteInput.Understands", html);
        Assert.DoesNotContain("codyhurst.com/account/delete", html);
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
