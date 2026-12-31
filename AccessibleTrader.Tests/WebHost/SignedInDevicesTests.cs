using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The "Signed-in devices" section of the account page, and what deleting an account does to the
/// desktop apps signed in to it. What these pin: each button says which device it signs out, one
/// account can never sign out another's device, a signed-out device cannot refresh, every message
/// is announced once (focus lands on its box), and a deleted account leaves no working device and
/// a notice for the relay.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class SignedInDevicesTests : IDisposable
{
    private const string Secret = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";

    private readonly PluginBridgeScope _bridges = new();
    private readonly string _root = TestTemp.NewDir("att-devices-page-");
    private readonly WebApplicationFactory<WebHostEntryPoint> _host;
    private readonly WebApplicationFactory<WebHostEntryPoint> _sso;
    private int _jti;

    public SignedInDevicesTests()
    {
        _host = WebHostIntegration.HostedFactory(Path.Combine(_root, "plain"));
        _sso = WebHostIntegration.HostedFactory(Path.Combine(_root, "sso"))
            .WithWebHostBuilder(b => b.UseSetting("Sso:TerminalSecret", Secret));
    }

    public void Dispose()
    {
        _host.Dispose();
        _sso.Dispose();
        _bridges.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    // ── plumbing ────────────────────────────────────────────────────────────────

    private static string Section(string html)
    {
        int start = html.IndexOf("<h2 id=\"devices\">", StringComparison.Ordinal);
        Assert.True(start >= 0, "the page has no Signed-in devices heading");
        int end = html.IndexOf("<h2>Delete your account</h2>", start, StringComparison.Ordinal);
        Assert.True(end > start, "the devices section ends before Delete your account");
        return html[start..end];
    }

    private static int Focuses(string html) => Regex.Matches(html, @"\sautofocus(?=[\s=>/])").Count;
    private static string Plain(string html) => WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")).Replace("\r", "");
    private static string Squash(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    private async Task<(HttpClient Client, string UserId)> UserAsync(string email)
    {
        var client = await HostedAccountTestSupport.SeedAndSignInAsync(_host, email);
        return (client, (await HostedAccountTestSupport.UserAsync(_host, email)).Id);
    }

    private DeviceGrant Device(string userId, string name = "CODY-PC", string platform = "Windows") =>
        _host.Services.GetRequiredService<DeviceSessionStore>().Create(userId, name, platform)!;

    private static async Task<string> ManageAsync(HttpClient c) =>
        await (await c.GetAsync("/terminal/account/manage")).Content.ReadAsStringAsync();

    /// <summary>Posts a devices handler and follows the redirect, as a browser does.</summary>
    private static async Task<(HttpResponseMessage Post, string Html)> PostAndFollowAsync(
        HttpClient c, string handler, params (string, string)[] fields)
    {
        var post = await HostedAccountTestSupport.PostManageAsync(c, handler, fields);
        if (post.StatusCode != HttpStatusCode.Redirect && post.StatusCode != HttpStatusCode.Found)
            return (post, await post.Content.ReadAsStringAsync());
        Assert.Equal("/terminal/account/manage#devices", post.Headers.Location!.OriginalString);
        return (post, await ManageAsync(c));
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> RefreshAsync(HttpClient c, string token)
    {
        var resp = await c.PostAsync("/terminal/api/device/token",
            WebHostIntegration.Form(("grant_type", "refresh_token"), ("refresh_token", token)));
        return (resp.StatusCode, JsonDocument.Parse(await resp.Content.ReadAsStringAsync()).RootElement.Clone());
    }

    private T Auth<T>(Func<AuthDbContext, T> read, WebApplicationFactory<WebHostEntryPoint>? host = null)
    {
        using var scope = (host ?? _host).Services.CreateScope();
        return read(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
    }

    // ── the section ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task With_no_devices_the_section_says_so_and_offers_no_buttons()
    {
        var (c, _) = await UserAsync("dev-empty@example.test");
        using var _c = c;

        string html = await ManageAsync(c);
        string section = Section(html);

        Assert.Contains("No devices are signed in. When you sign in on the Accessible Trade Terminal desktop app, it appears here.", section);
        Assert.DoesNotContain("<button", section);
        Assert.DoesNotContain("<li", section);
        Assert.DoesNotContain("autofocus", section);   // nothing in the empty section asks for focus
        Assert.DoesNotContain("auth-announce", section);
    }

    [Fact]
    public async Task The_section_sits_between_Download_my_data_and_Delete_your_account_with_the_id_the_Allow_page_links_to()
    {
        var (c, _) = await UserAsync("dev-order@example.test");
        using var _c = c;

        string html = await ManageAsync(c);

        int download = html.IndexOf("id=\"download\"", StringComparison.Ordinal);
        int devices = html.IndexOf("<h2 id=\"devices\">Signed-in devices</h2>", StringComparison.Ordinal);
        int delete = html.IndexOf("<h2>Delete your account</h2>", StringComparison.Ordinal);
        Assert.True(download > 0 && download < devices && devices < delete, "order: download, devices, delete");
        Assert.Single(Regex.Matches(html, "id=\"devices\""));
    }

    [Fact]
    public async Task A_device_is_listed_with_its_platform_dates_and_a_button_named_after_it()
    {
        var (c, user) = await UserAsync("dev-one@example.test");
        using var _c = c;
        Device(user, "CODY-PC", "Windows");

        string section = Section(await ManageAsync(c));

        Assert.Contains("These are signed in to your account through the desktop app. Sign out any you no longer use or do not recognise.", section);
        Assert.Contains("<strong>CODY-PC</strong>", section);
        string today = DateTime.UtcNow.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Matches("id=\"dev-1-detail\"[^>]*>Windows, signed in <time datetime=\"\\d{4}-\\d{2}-\\d{2}\">" + today + "</time>, not used yet</span>", section);
        var button = Regex.Match(section, "<button[^>]*>Sign out CODY-PC</button>").Value;
        Assert.NotEmpty(button);
        Assert.Contains("aria-describedby=\"dev-1-detail\"", button);
        Assert.Contains("auth-btn--ghost", button);
        Assert.Contains("name=\"deviceId\"", section);
        Assert.DoesNotContain("Sign out every device", section);   // one device: nothing to sign out "every" of
        Assert.Empty(Regex.Matches(section, "autofocus"));
    }

    [Fact]
    public async Task Every_button_name_includes_its_device_name_and_most_recently_used_comes_first()
    {
        var (c, user) = await UserAsync("dev-names@example.test");
        using var _c = c;
        Device(user, "OLD-LAPTOP");
        Device(user, "WORK-PC");
        Device(user, "<b>TABLET</b>");
        SetLastUsed(user, "OLD-LAPTOP", DateTimeOffset.UtcNow.AddDays(-3));
        SetLastUsed(user, "WORK-PC", DateTimeOffset.UtcNow.AddMinutes(-1));
        SetLastUsed(user, "<b>TABLET</b>", DateTimeOffset.UtcNow.AddDays(-1));

        string section = Section(await ManageAsync(c));

        var names = Regex.Matches(section, "<button[^>]*>(Sign out [^<]*(?:&lt;|[^<])*)</button>").Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).ToList();
        Assert.Equal(new[] { "Sign out WORK-PC", "Sign out <b>TABLET</b>", "Sign out OLD-LAPTOP", "Sign out every device" }, names);
        Assert.DoesNotContain("<b>TABLET</b>", section);   // a device's name is written encoded
        // Each device button points at its own detail line.
        Assert.Contains("aria-describedby=\"dev-1-detail\">Sign out WORK-PC", section);
        Assert.Contains("aria-describedby=\"dev-3-detail\">Sign out OLD-LAPTOP", section);
    }

    private void SetLastUsed(string userId, string name, DateTimeOffset used)
    {
        using var scope = _host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
        var row = db.DeviceSessions.Single(d => d.UserId == userId && d.DeviceName == name);
        row.LastUsedUtc = used;
        row.CreatedUtc = used.AddDays(-10);
        db.SaveChanges();
    }

    [Fact]
    public async Task Last_used_reads_today_yesterday_a_date_or_not_used_yet()
    {
        var (c, user) = await UserAsync("dev-used@example.test");
        using var _c = c;
        Device(user, "A-NEVER");
        Device(user, "B-TODAY"); SetLastUsed(user, "B-TODAY", DateTimeOffset.UtcNow);
        Device(user, "C-YESTERDAY"); SetLastUsed(user, "C-YESTERDAY", DateTimeOffset.UtcNow.AddDays(-1));
        Device(user, "D-OLDER"); SetLastUsed(user, "D-OLDER", new DateTimeOffset(DateTime.UtcNow.Date.AddDays(-5), TimeSpan.Zero));

        string text = Squash(Plain(Section(await ManageAsync(c))));

        Assert.Contains(", last used today", text);
        Assert.Contains(", last used yesterday", text);
        Assert.Contains(", not used yet", text);
        string older = DateTime.UtcNow.Date.AddDays(-5).ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains(", last used " + older, text);
    }

    // ── signing one device out ──────────────────────────────────────────────────

    [Fact]
    public async Task Signing_a_device_out_goes_back_to_the_section_names_it_and_the_device_can_no_longer_refresh()
    {
        var (c, user) = await UserAsync("dev-out@example.test");
        using var _c = c;
        var grant = Device(user, "CODY-PC");
        var other = Device(user, "KEEP-ME");
        using var app = WebHostIntegration.NewClient(_host);

        var (post, html) = await PostAndFollowAsync(c, "SignOutDevice", ("deviceId", grant.SessionId));

        Assert.Equal("/terminal/account/manage#devices", post.Headers.Location!.OriginalString);
        string section = Section(html);
        Assert.Contains("Signed out CODY-PC. It stops working within 10 minutes.", section);
        Assert.DoesNotContain("Sign out CODY-PC", section);        // gone from the list
        Assert.Contains("Sign out KEEP-ME", section);
        var (status, body) = await RefreshAsync(app, grant.RefreshToken);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("invalid_grant", body.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(app, other.RefreshToken)).Status);   // the other still works
    }

    [Fact]
    public async Task The_status_box_is_inside_the_section_under_its_heading_takes_focus_exactly_once_and_is_not_shown_again()
    {
        var (c, user) = await UserAsync("dev-focus@example.test");
        using var _c = c;
        var grant = Device(user, "CODY-PC");
        Device(user, "SECOND");

        var (_, html) = await PostAndFollowAsync(c, "SignOutDevice", ("deviceId", grant.SessionId));

        string section = Section(html);
        var box = Regex.Match(section, "<div[^>]*role=\"status\"[^>]*>").Value;
        Assert.Contains("tabindex=\"-1\"", box);
        Assert.Contains("autofocus", box);
        Assert.Equal(1, Focuses(html));                       // one claim on the whole page
        Assert.True(section.IndexOf(box, StringComparison.Ordinal) > section.IndexOf("</h2>", StringComparison.Ordinal), "status is under the h2");
        // Not also in the page's own Status box at the top.
        string beforeSection = html[..html.IndexOf("<h2 id=\"devices\">", StringComparison.Ordinal)];
        Assert.DoesNotContain("Signed out CODY-PC", beforeSection);
        Assert.Single(Regex.Matches(html, "Signed out CODY-PC"));
        // A reload does not say it again.
        string again = await ManageAsync(c);
        Assert.DoesNotContain("Signed out CODY-PC", again);
        Assert.Equal(0, Focuses(again));
    }

    [Fact]
    public async Task One_account_cannot_sign_out_another_accounts_device_by_its_id()
    {
        var (victim, victimId) = await UserAsync("dev-victim@example.test");
        var (attacker, _) = await UserAsync("dev-attacker@example.test");
        using var _a = victim; using var _b = attacker;
        var grant = Device(victimId, "VICTIM-PC");
        using var app = WebHostIntegration.NewClient(_host);

        var (_, html) = await PostAndFollowAsync(attacker, "SignOutDevice", ("deviceId", grant.SessionId));

        string section = Section(html);
        Assert.Contains("We could not sign out that device. Try again.", section);
        var box = Regex.Match(section, "<div[^>]*class=\"auth-error\"[^>]*>").Value;
        Assert.Contains("role=\"alert\"", box);
        Assert.Contains("autofocus", box);
        Assert.Equal(1, Focuses(html));
        Assert.DoesNotContain("VICTIM-PC", html);                 // the attacker learns nothing about it
        // The device still works and still shows on its owner's page.
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(app, grant.RefreshToken)).Status);
        Assert.Contains("Sign out VICTIM-PC", Section(await ManageAsync(victim)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-such-device")]
    public async Task A_missing_or_unknown_device_id_is_the_same_plain_error(string id)
    {
        var (c, user) = await UserAsync("dev-unknown" + id.Length + "@example.test");
        using var _c = c;
        Device(user, "CODY-PC");

        var (_, html) = await PostAndFollowAsync(c, "SignOutDevice", ("deviceId", id));

        Assert.Contains("We could not sign out that device. Try again.", Section(html));
        Assert.Contains("Sign out CODY-PC", Section(html));
    }

    [Fact]
    public async Task A_device_that_is_already_signed_out_is_told_so_as_a_status_not_an_error()
    {
        var (c, user) = await UserAsync("dev-twice@example.test");
        using var _c = c;
        var grant = Device(user, "CODY-PC");
        await PostAndFollowAsync(c, "SignOutDevice", ("deviceId", grant.SessionId));

        var (_, html) = await PostAndFollowAsync(c, "SignOutDevice", ("deviceId", grant.SessionId));

        string section = Section(html);
        Assert.Contains("CODY-PC was already signed out.", section);
        Assert.Matches("<div[^>]*role=\"status\"[^>]*>CODY-PC was already signed out.</div>", section);
        Assert.DoesNotContain("auth-error", section);
        Assert.DoesNotContain("role=\"alert\"", html);
        Assert.Contains("<title>Your account", html);   // no "Error: " prefix on the page title
        Assert.Equal(1, Focuses(html));
    }

    // ── signing every device out ────────────────────────────────────────────────

    [Fact]
    public async Task Sign_out_every_device_asks_first_and_the_question_takes_focus_once()
    {
        var (c, user) = await UserAsync("dev-ask@example.test");
        using var _c = c;
        var a = Device(user, "ONE"); var b = Device(user, "TWO"); var d = Device(user, "THREE");
        using var app = WebHostIntegration.NewClient(_host);

        var post = await HostedAccountTestSupport.PostManageAsync(c, "AskSignOutAll");
        string html = await post.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        string section = Section(html);
        var group = Regex.Match(section, "<div[^>]*role=\"group\"[^>]*>").Value;
        Assert.Contains("aria-labelledby=\"signout-all-q\"", group);
        Assert.Contains("autofocus", group);
        Assert.Contains("tabindex=\"-1\"", group);
        Assert.Equal(1, Focuses(html));
        Assert.Contains("<p id=\"signout-all-q\">Sign out all 3 devices? Each one will need to be allowed again from the app.</p>", section);
        Assert.Contains("Yes, sign out every device</button>", section);
        Assert.Matches("<a class=\"auth-btn auth-btn--ghost\" href=\"/terminal/account/manage#devices\">Cancel</a>", section);
        Assert.DoesNotContain(">Sign out every device</button>", section);   // the question replaced the button
        // Asking changes nothing.
        foreach (var g in new[] { a, b, d }) Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(app, g.RefreshToken)).Status);
    }

    [Fact]
    public async Task Yes_signs_every_device_out_and_says_how_many_and_another_accounts_devices_stay()
    {
        var (c, user) = await UserAsync("dev-all@example.test");
        var (other, otherId) = await UserAsync("dev-all-other@example.test");
        using var _c = c; using var _o = other;
        var a = Device(user, "ONE"); var b = Device(user, "TWO");
        var theirs = Device(otherId, "THEIRS");
        using var app = WebHostIntegration.NewClient(_host);

        var (_, html) = await PostAndFollowAsync(c, "SignOutAllDevices");

        string section = Section(html);
        Assert.Contains("Signed out all 2 devices. They stop working within 10 minutes.", section);
        Assert.Contains("No devices are signed in.", section);
        Assert.Equal(1, Focuses(html));
        foreach (var g in new[] { a, b })
        {
            var (status, body) = await RefreshAsync(app, g.RefreshToken);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal("invalid_grant", body.GetProperty("error").GetString());
        }
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(app, theirs.RefreshToken)).Status);
    }

    [Fact]
    public async Task Asking_with_fewer_than_two_devices_just_goes_back_with_no_question()
    {
        var (c, user) = await UserAsync("dev-ask-one@example.test");
        using var _c = c;
        Device(user, "ONLY");

        var post = await HostedAccountTestSupport.PostManageAsync(c, "AskSignOutAll");

        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/terminal/account/manage#devices", post.Headers.Location!.OriginalString);
        Assert.DoesNotContain("signout-all-q", await ManageAsync(c));
    }

    [Fact]
    public async Task Every_devices_handlers_refuse_a_post_without_the_antiforgery_token_and_a_visitor_who_is_not_signed_in()
    {
        var (c, user) = await UserAsync("dev-csrf@example.test");
        using var _c = c;
        var grant = Device(user, "CODY-PC");

        var bare = await c.PostAsync("/terminal/account/manage?handler=SignOutDevice",
            WebHostIntegration.Form(("deviceId", grant.SessionId)));
        using var anon = WebHostIntegration.NewClient(_host);
        var stranger = await anon.PostAsync("/terminal/account/manage?handler=SignOutAllDevices", WebHostIntegration.Form());

        Assert.Equal(HttpStatusCode.BadRequest, bare.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, stranger.StatusCode);
        Assert.Contains("Sign out CODY-PC", Section(await ManageAsync(c)));
    }

    // ── under single sign-on the section stays on this page ─────────────────────

    [Fact]
    public async Task Under_single_sign_on_the_devices_section_and_its_buttons_stay_here_instead_of_going_to_the_central_site()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string token = SsoTokenTests.Mint(new Dictionary<string, object?>
        {
            ["v"] = 1, ["iss"] = "https://codyhurst.com", ["aud"] = "terminal", ["sub"] = "31", ["usr"] = "cody",
            ["nick"] = "Cody Hurst", ["email"] = "dev-sso@example.test", ["ev"] = true, ["iat"] = now, ["exp"] = now + 60,
            ["jti"] = (++_jti).ToString("x32"),
        }, Secret);
        using var c = WebHostIntegration.NewClient(_sso);
        Assert.True(WebHostIntegration.SetsAuthCookie(await c.PostAsync("/terminal/sso/callback",
            WebHostIntegration.Form(("token", token), ("return_to", "/terminal/")))));
        string userId;
        using (var scope = _sso.Services.CreateScope())
            userId = (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync("dev-sso@example.test"))!.Id;
        var grant = _sso.Services.GetRequiredService<DeviceSessionStore>().Create(userId, "SSO-PC", "Linux")!;

        var page = await c.GetAsync("/terminal/account/manage");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("Sign out SSO-PC", Section(await page.Content.ReadAsStringAsync()));

        var post = await HostedAccountTestSupport.PostManageAsync(c, "SignOutDevice", ("deviceId", grant.SessionId));

        Assert.Equal("/terminal/account/manage#devices", post.Headers.Location!.OriginalString);
        Assert.Equal(DeviceRefreshOutcome.Revoked, _sso.Services.GetRequiredService<DeviceSessionStore>().Rotate(grant.RefreshToken).Outcome);
    }

    // ── deleting the account ────────────────────────────────────────────────────

    private List<(string Kind, string Payload, bool Sent)> Outbox(WebApplicationFactory<WebHostEntryPoint>? host = null) =>
        Auth(db => db.RelayOutbox.AsNoTracking().OrderBy(o => o.Id).ToList()
            .Select(o => (o.Kind, o.Payload, o.SentUtc != null)).ToList(), host);

    [Fact]
    public async Task Deleting_the_account_signs_every_device_out_and_queues_one_notice_for_the_relay()
    {
        var (c, user) = await UserAsync("dev-delete@example.test");
        var (_, bystanderId) = await UserAsync("dev-delete-bystander@example.test");
        using var _c = c;
        var a = Device(user, "ONE"); var b = Device(user, "TWO");
        var theirs = Device(bystanderId, "BYSTANDER");
        int before = Outbox().Count;
        using var app = WebHostIntegration.NewClient(_host);

        var resp = await HostedAccountTestSupport.PostManageAsync(c, "Delete",
            ("DeleteInput.CurrentPassword", HostedAccountTestSupport.Password), ("DeleteInput.Understands", "true"));

        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
        foreach (var g in new[] { a, b })
        {
            var (status, body) = await RefreshAsync(app, g.RefreshToken);
            Assert.Equal(HttpStatusCode.BadRequest, status);
            Assert.Equal("invalid_grant", body.GetProperty("error").GetString());
        }
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(app, theirs.RefreshToken)).Status);
        var notices = Outbox().Skip(before).ToList();
        var notice = Assert.Single(notices);
        Assert.Equal("revoke-user", notice.Kind);
        Assert.False(notice.Sent);
        using var json = JsonDocument.Parse(notice.Payload);
        Assert.Equal(user, json.RootElement.GetProperty("userId").GetString());
        Assert.True(json.RootElement.GetProperty("deleteShares").GetBoolean());
    }

    [Fact]
    public async Task A_deletion_from_the_central_site_signs_every_device_out_and_queues_the_same_notice()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string Mint(string aud, string jti) => SsoTokenTests.Mint(new Dictionary<string, object?>
        {
            ["v"] = 1, ["iss"] = "https://codyhurst.com", ["aud"] = aud, ["sub"] = "41", ["usr"] = "cody",
            ["nick"] = "Cody", ["email"] = "dev-central@example.test", ["ev"] = true, ["iat"] = now, ["exp"] = now + 60, ["jti"] = jti,
        }, Secret);
        using var c = WebHostIntegration.NewClient(_sso);
        Assert.True(WebHostIntegration.SetsAuthCookie(await c.PostAsync("/terminal/sso/callback",
            WebHostIntegration.Form(("token", Mint("terminal", (++_jti).ToString("x32"))), ("return_to", "/terminal/")))));
        string userId;
        using (var scope = _sso.Services.CreateScope())
            userId = (await scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>().FindByEmailAsync("dev-central@example.test"))!.Id;
        var store = _sso.Services.GetRequiredService<DeviceSessionStore>();
        var a = store.Create(userId, "ONE", "Linux")!; var b = store.Create(userId, "TWO", "Linux")!;
        int before = Outbox(_sso).Count;

        using var central = WebHostIntegration.NewClient(_sso);
        var resp = await central.PostAsync("/terminal/sso/account-deleted",
            WebHostIntegration.Form(("token", Mint("terminal-account-deleted", (++_jti).ToString("x32")))));

        Assert.Equal("{\"deleted\":true}", await resp.Content.ReadAsStringAsync());
        foreach (var g in new[] { a, b })
            Assert.NotEqual(DeviceRefreshOutcome.Refreshed, store.Rotate(g.RefreshToken).Outcome);
        var notice = Assert.Single(Outbox(_sso).Skip(before).ToList());
        Assert.Equal("revoke-user", notice.Kind);
        using var json = JsonDocument.Parse(notice.Payload);
        Assert.Equal(userId, json.RootElement.GetProperty("userId").GetString());
        Assert.True(json.RootElement.GetProperty("deleteShares").GetBoolean());
    }

    /// <summary>
    /// The row cascade would also remove the devices, so foreign keys are off here: what is left is
    /// only what RemoveRowAsync itself did. Every device must be signed out, and the notice saved with the delete.
    /// </summary>
    [Fact]
    public async Task RemoveRowAsync_itself_signs_the_devices_out_and_saves_the_notice_with_the_delete()
    {
        string dir = TestTemp.NewDir("att-remove-row-");
        try
        {
            using var services = new ServiceCollection()
                .AddLogging()
                .AddDbContext<AuthDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(dir, "auth.db")};Foreign Keys=False"))
                .AddIdentityCore<AppUser>().AddEntityFrameworkStores<AuthDbContext>().Services
                .BuildServiceProvider();
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            AuthDbSchema.BringUpToDate(db);
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var user = new AppUser { UserName = "rm@example.test", Email = "rm@example.test" };
            Assert.True((await users.CreateAsync(user, "Correct-h0rse-battery")).Succeeded);
            var other = new AppUser { UserName = "rm2@example.test", Email = "rm2@example.test" };
            Assert.True((await users.CreateAsync(other, "Correct-h0rse-battery")).Succeeded);
            var store = new DeviceSessionStore(services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);
            store.Create(user.Id, "ONE", "Linux"); store.Create(user.Id, "TWO", "Linux"); store.Create(other.Id, "THEIRS", "Linux");
            string id = user.Id;

            var result = await AccountDeletion.RemoveRowAsync(
                users, new PaperAccountHub(), new QuickTradeEquityHub(), null, user, db, TimeProvider.System);

            Assert.True(result.Succeeded);
            using var check = services.CreateScope();
            var after = check.ServiceProvider.GetRequiredService<AuthDbContext>();
            var mine = after.DeviceSessions.AsNoTracking().Where(d => d.UserId == id).ToList();
            Assert.Equal(2, mine.Count);                                    // foreign keys are off, so no cascade removed them
            Assert.All(mine, d => Assert.NotNull(d.RevokedUtc));
            Assert.Null(after.DeviceSessions.AsNoTracking().Single(d => d.DeviceName == "THEIRS").RevokedUtc);
            var notice = Assert.Single(after.RelayOutbox.AsNoTracking().ToList());
            Assert.Equal("revoke-user", notice.Kind);
            Assert.Contains(id, notice.Payload);
            Assert.Null(notice.SentUtc);
            Assert.Null(after.Users.AsNoTracking().FirstOrDefault(u => u.Id == id));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}
