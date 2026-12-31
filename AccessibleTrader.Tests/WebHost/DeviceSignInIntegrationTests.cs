using System.Net;
using Microsoft.AspNetCore.Hosting;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AccessibleTrader.Sharing.Contracts;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// Desktop sign-in over HTTP against the real hosted head: the browser flow (authorization code,
/// PKCE, loopback redirect), the typed-code flow (RFC 8628), the refresh and revoke endpoints, and
/// the two pages. What these pin is what keeps an account from being signed in by someone else:
/// only a loopback address is ever redirected to, a code works once and only with its verifier,
/// Allow needs the page's own antiforgery token, five wrong typed codes lock, and no secret reaches
/// the log.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class DeviceSignInIntegrationTests : IDisposable
{
    private const string Secret = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";
    private const string State = "state-0123456789abcdef";   // 22 characters, the app's own random string

    private readonly PluginBridgeScope _bridges = new();
    private readonly string _root = TestTemp.NewDir("att-device-int-");
    private readonly CapturedLogs _logs = new();
    private readonly WebApplicationFactory<WebHostEntryPoint> _host;
    private int _jti;

    public DeviceSignInIntegrationTests() => _host = Host(Path.Combine(_root, "a"));

    public void Dispose()
    {
        _host.Dispose();
        _bridges.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private WebApplicationFactory<WebHostEntryPoint> Host(string dir) =>
        WebHostIntegration.HostedFactory(dir).WithWebHostBuilder(b =>
        {
            b.UseSetting("Sso:TerminalSecret", Secret);
            b.ConfigureLogging(l => { l.SetMinimumLevel(LogLevel.Trace); l.AddProvider(_logs); });
        });

    // ── plumbing ────────────────────────────────────────────────────────────────

    private string SsoToken(string sub, string email)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return SsoTokenTests.Mint(new Dictionary<string, object?>
        {
            ["v"] = 1, ["iss"] = "https://codyhurst.com", ["aud"] = "terminal", ["sub"] = sub, ["usr"] = "cody",
            ["nick"] = "Cody Hurst", ["email"] = email, ["ev"] = true, ["iat"] = now, ["exp"] = now + 60,
            ["jti"] = (++_jti).ToString("x32"),
        }, Secret);
    }

    private async Task<HttpClient> SignedInAsync(string sub = "11", string email = "dev-cody@example.test")
    {
        var client = WebHostIntegration.NewClient(_host);
        var resp = await client.PostAsync("/terminal/sso/callback",
            WebHostIntegration.Form(("token", SsoToken(sub, email)), ("return_to", "/terminal/")));
        Assert.True(WebHostIntegration.SetsAuthCookie(resp));
        return client;
    }

    private static string NewVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));
    private static string Challenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string AuthorizeUrl(string challenge, string host = "127.0.0.1", int port = 51234, string state = State,
        string? method = "S256", string deviceName = "CODY-PC")
    {
        string url = "/terminal/device/authorize?redirect_port=" + port
            + "&redirect_host=" + Uri.EscapeDataString(host)
            + "&state=" + Uri.EscapeDataString(state)
            + "&code_challenge=" + Uri.EscapeDataString(challenge)
            + "&device_name=" + Uri.EscapeDataString(deviceName) + "&platform=Windows";
        return method == null ? url : url + "&code_challenge_method=" + method;
    }

    /// <summary>Starts a browser sign-in and returns the id of the request the Allow page shows.</summary>
    private static async Task<string> BeginAsync(HttpClient client, string challenge, string host = "127.0.0.1", int port = 51234)
    {
        var resp = await client.GetAsync(AuthorizeUrl(challenge, host, port));
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        string loc = resp.Headers.Location!.OriginalString;
        Assert.StartsWith("/terminal/device?request=", loc);
        return loc["/terminal/device?request=".Length..];
    }

    private static async Task<HttpResponseMessage> DecideAsync(HttpClient client, string request, string decision, string? antiforgery = null)
    {
        string token = antiforgery ?? await WebHostIntegration.GetAntiforgeryTokenAsync(client, "/terminal/device?request=" + request);
        return await client.PostAsync("/terminal/device", WebHostIntegration.Form(
            ("__RequestVerificationToken", token), ("request", request), ("decision", decision)));
    }

    private static (string Code, string State) CallbackQuery(HttpResponseMessage resp, int port = 51234)
    {
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        var loc = resp.Headers.Location!;
        Assert.Equal("http", loc.Scheme);
        Assert.Equal("127.0.0.1", loc.Host);
        Assert.Equal(port, loc.Port);
        Assert.Equal("/account/callback", loc.AbsolutePath);
        var q = System.Web.HttpUtility.ParseQueryString(loc.Query);
        return (q["code"] ?? "", q["state"] ?? "");
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> TokenAsync(HttpClient c, params (string, string)[] form)
    {
        var resp = await c.PostAsync("/terminal/api/device/token", WebHostIntegration.Form(form));
        string text = await resp.Content.ReadAsStringAsync();
        return (resp.StatusCode, JsonDocument.Parse(text).RootElement.Clone());
    }

    private static Task<(HttpStatusCode, JsonElement)> Exchange(HttpClient c, string code, string verifier) =>
        TokenAsync(c, ("grant_type", "authorization_code"), ("code", code), ("code_verifier", verifier));

    private static Task<(HttpStatusCode, JsonElement)> Refresh(HttpClient c, string refresh) =>
        TokenAsync(c, ("grant_type", "refresh_token"), ("refresh_token", refresh));

    /// <summary>The whole browser flow for one device: a signed-in account, Allow, and the tokens.</summary>
    private async Task<(HttpClient Owner, JsonElement Tokens, string Verifier, string Code)> SignDeviceInAsync(
        string sub = "11", string email = "dev-cody@example.test")
    {
        var owner = await SignedInAsync(sub, email);
        string verifier = NewVerifier();
        string id = await BeginAsync(owner, Challenge(verifier));
        var (code, _) = CallbackQuery(await DecideAsync(owner, id, "allow"));
        var (status, body) = await Exchange(WebHostIntegration.NewClient(_host), code, verifier);
        Assert.Equal(HttpStatusCode.OK, status);
        return (owner, body, verifier, code);
    }

    private static string Location(HttpResponseMessage r) => r.Headers.Location!.OriginalString;
    private static string H1(string html) => Regex.Match(html, "<h1[^>]*>(.*?)</h1>", RegexOptions.Singleline).Groups[1].Value;
    private static string H1Tag(string html) => Regex.Match(html, "<h1[^>]*>").Value;
    /// <summary>How many elements ask for opening focus (attributes, not the word).</summary>
    private static int Focuses(string html) => Regex.Matches(html, @"\sautofocus(?=[\s=>/])").Count;
    private static int Count(string html, string needle) => Regex.Matches(html, Regex.Escape(needle)).Count;

    // ── the loopback host check ─────────────────────────────────────────────────

    [Theory]
    [InlineData("evil.example.com", 51234)]
    [InlineData("localhost", 51234)]
    [InlineData("10.0.0.5", 51234)]
    [InlineData("127.0.0.1.evil.com", 51234)]
    [InlineData("127.0.0.2", 51234)]
    [InlineData("127.0.0.1", 80)]       // a privileged port
    [InlineData("127.0.0.1", 1023)]
    [InlineData("127.0.0.1", 65536)]
    [InlineData("127.0.0.1", 0)]
    public async Task A_redirect_that_is_not_loopback_or_has_a_low_port_is_refused_and_no_request_is_made(string host, int port)
    {
        using var owner = await SignedInAsync();

        var resp = await owner.GetAsync(AuthorizeUrl(Challenge(NewVerifier()), host, port));

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Equal("/terminal/device?problem=request", Location(resp));
    }

    [Theory]
    [InlineData("short")]                               // state under 16 characters
    [InlineData("state with spaces and a bad char!!")]  // not a token
    public async Task A_state_that_is_not_the_apps_own_random_string_is_refused(string state)
    {
        using var owner = await SignedInAsync();
        var resp = await owner.GetAsync(AuthorizeUrl(Challenge(NewVerifier()), state: state));
        Assert.Equal("/terminal/device?problem=request", Location(resp));
    }

    [Theory]
    [InlineData("tooshort", "S256")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "plain")]   // 43 characters but the plain method
    public async Task A_challenge_that_is_not_an_S256_one_is_refused(string challenge, string method)
    {
        using var owner = await SignedInAsync();
        var resp = await owner.GetAsync(AuthorizeUrl(challenge, method: method));
        Assert.Equal("/terminal/device?problem=request", Location(resp));
    }

    [Fact]
    public async Task The_ipv6_loopback_address_is_allowed_and_the_answer_goes_there()
    {
        using var owner = await SignedInAsync();
        string verifier = NewVerifier();
        string id = await BeginAsync(owner, Challenge(verifier), host: "[::1]", port: 51999);

        var resp = await DecideAsync(owner, id, "allow");

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.StartsWith("http://[::1]:51999/account/callback?code=", Location(resp));
    }

    // ── the browser flow ────────────────────────────────────────────────────────

    [Fact]
    public async Task Allow_hands_the_browser_to_the_apps_loopback_page_with_the_state_unchanged_and_the_code_trades_for_tokens()
    {
        using var owner = await SignedInAsync();
        string verifier = NewVerifier();
        string id = await BeginAsync(owner, Challenge(verifier));

        var resp = await DecideAsync(owner, id, "allow");
        var (code, state) = CallbackQuery(resp);

        Assert.Equal(State, state);
        Assert.NotEmpty(code);
        using var app = WebHostIntegration.NewClient(_host);
        var (status, body) = await Exchange(app, code, verifier);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Bearer", body.GetProperty("token_type").GetString());
        Assert.Equal(600, body.GetProperty("expires_in").GetInt32());
        Assert.Equal("share", body.GetProperty("scope").GetString());
        string deviceId = body.GetProperty("device_id").GetString()!;
        // The access token verifies against the key the website published.
        var keys = _host.Services.GetRequiredService<DeviceSigningKeys>();
        var claims = DeviceAccessToken.Verify(body.GetProperty("access_token").GetString(), keys.PublicKeys, DateTimeOffset.UtcNow, out string why);
        Assert.True(claims != null, why);
        Assert.Equal(deviceId, claims!.DeviceId);
    }

    [Fact]
    public async Task An_authorization_code_works_once()
    {
        var (_, _, verifier, code) = await SignDeviceInAsync();
        using var app = WebHostIntegration.NewClient(_host);

        var (status, body) = await Exchange(app, code, verifier);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("invalid_grant", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task A_code_with_the_wrong_verifier_is_refused_and_is_burned_by_the_attempt()
    {
        using var owner = await SignedInAsync();
        string verifier = NewVerifier();
        string id = await BeginAsync(owner, Challenge(verifier));
        var (code, _) = CallbackQuery(await DecideAsync(owner, id, "allow"));
        using var app = WebHostIntegration.NewClient(_host);

        var (wrongStatus, wrong) = await Exchange(app, code, NewVerifier());
        var (retryStatus, retry) = await Exchange(app, code, verifier);

        Assert.Equal(HttpStatusCode.BadRequest, wrongStatus);
        Assert.Equal("invalid_grant", wrong.GetProperty("error").GetString());
        // A thief who guessed wrong cannot try again, and neither can the owner: the code is gone.
        Assert.Equal(HttpStatusCode.BadRequest, retryStatus);
        Assert.Equal("invalid_grant", retry.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Deny_sends_access_denied_with_the_state_and_no_code()
    {
        using var owner = await SignedInAsync();
        string id = await BeginAsync(owner, Challenge(NewVerifier()));

        var resp = await DecideAsync(owner, id, "deny");

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Equal($"http://127.0.0.1:51234/account/callback?error=access_denied&state={State}", Location(resp));
    }

    [Fact]
    public async Task The_Allow_post_needs_the_pages_own_antiforgery_token_and_the_request_survives_the_refusal()
    {
        using var owner = await SignedInAsync();
        string id = await BeginAsync(owner, Challenge(NewVerifier()));

        var bare = await owner.PostAsync("/terminal/device", WebHostIntegration.Form(("request", id), ("decision", "allow")));

        Assert.Equal(HttpStatusCode.BadRequest, bare.StatusCode);
        // Nothing was answered: the real page still has the request and the real button still works.
        var good = await DecideAsync(owner, id, "allow");
        Assert.Equal(HttpStatusCode.Redirect, good.StatusCode);
        Assert.Contains("/account/callback?code=", Location(good));
    }

    [Fact]
    public async Task Another_account_cannot_answer_a_request_it_did_not_make()
    {
        using var owner = await SignedInAsync();
        string id = await BeginAsync(owner, Challenge(NewVerifier()));
        using var other = await SignedInAsync("12", "dev-other@example.test");

        var html = await (await other.GetAsync("/terminal/device?request=" + id)).Content.ReadAsStringAsync();
        Assert.Equal("This sign-in request has expired", H1(html));
        string token = WebHostIntegration.ExtractAntiforgeryToken(await (await other.GetAsync("/terminal/device")).Content.ReadAsStringAsync());
        var resp = await DecideAsync(other, id, "allow", token);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);   // the "expired" page, not a redirect with a code
        Assert.Equal("This sign-in request has expired", H1(await resp.Content.ReadAsStringAsync()));
        // And the owner can still answer it.
        Assert.Equal(HttpStatusCode.Redirect, (await DecideAsync(owner, id, "allow")).StatusCode);
    }

    [Fact]
    public async Task An_anonymous_visitor_is_sent_to_sign_in_and_comes_back_to_the_same_request()
    {
        using var anon = WebHostIntegration.NewClient(_host);
        string url = AuthorizeUrl(Challenge(NewVerifier()));

        var resp = await anon.GetAsync(url);

        // First stop: the site's own sign-in page, carrying the full original request as its return address.
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        string first = Location(resp);
        Assert.StartsWith("https://localhost/terminal/account/login?", first);
        string returnTo = System.Web.HttpUtility.ParseQueryString(new Uri(first).Query)["ReturnUrl"]!;
        Assert.StartsWith("/terminal/device/authorize?", returnTo);
        Assert.Contains("state=" + State, returnTo);
        Assert.Contains("redirect_port=51234", returnTo);
        Assert.Contains("code_challenge=", returnTo);

        // Second stop: the central sign-in, and it hands the same address back.
        var login = await anon.GetAsync(first);
        string central = Location(login);
        Assert.StartsWith("https://codyhurst.com/account/sso/terminal?return_to=", central);
        Assert.Equal(returnTo, Uri.UnescapeDataString(central["https://codyhurst.com/account/sso/terminal?return_to=".Length..]));

        // And the site accepts that return address after sign-in (it does not fall back to the root).
        using var back = WebHostIntegration.NewClient(_host);
        var cb = await back.PostAsync("/terminal/sso/callback",
            WebHostIntegration.Form(("token", SsoToken("13", "dev-back@example.test")), ("return_to", returnTo)));
        Assert.Equal(returnTo, Location(cb));
    }

    // ── the pages ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_Allow_page_opens_on_its_heading_and_never_on_a_button()
    {
        using var owner = await SignedInAsync();
        string id = await BeginAsync(owner, Challenge(NewVerifier()));

        var resp = await owner.GetAsync("/terminal/device?request=" + id);
        string html = await resp.Content.ReadAsStringAsync();

        Assert.Contains("tabindex=\"-1\"", H1Tag(html));
        Assert.Contains("autofocus", H1Tag(html));
        // The only autofocus on the page is the heading's: a stray Enter must not approve a device.
        Assert.Equal(1, Focuses(html));
        var allow = Regex.Match(html, "<button[^>]*value=\"allow\"[^>]*>").Value;
        var deny = Regex.Match(html, "<button[^>]*value=\"deny\"[^>]*>").Value;
        Assert.NotEmpty(allow);
        Assert.DoesNotContain("autofocus", allow);
        Assert.DoesNotContain("autofocus", deny);
        Assert.Contains("aria-describedby=\"allow-warning\"", allow);
        Assert.True(html.IndexOf(allow, StringComparison.Ordinal) < html.IndexOf(deny, StringComparison.Ordinal), "Allow comes first");
        Assert.DoesNotContain("auth-btn--ghost", allow + deny);
        Assert.Contains("<title>Allow sign-in - Accessible Trade Terminal</title>", html);
        Assert.Equal("Allow Accessible Trade Terminal on CODY-PC to use your account?", H1(html));
        Assert.Contains("Signed in as dev-cody@example.test", html);
        Assert.Contains("id=\"allow-warning\"", html);
        Assert.Contains("href=\"/terminal/account/manage#devices\"", html);
        Assert.Equal(0, Count(html, "<h2"));
    }

    [Fact]
    public async Task The_Allow_page_cannot_be_framed_or_cached_and_lets_the_form_go_to_the_loopback_address_only()
    {
        using var owner = await SignedInAsync();
        string id = await BeginAsync(owner, Challenge(NewVerifier()), port: 52345);

        var resp = await owner.GetAsync("/terminal/device?request=" + id);

        Assert.Contains("no-store", resp.Headers.CacheControl!.ToString());
        Assert.Contains("frame-ancestors 'none'", string.Join(";", resp.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("DENY", resp.Headers.GetValues("X-Frame-Options").Single());
        string csp = string.Join(";", resp.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("form-action 'self' http://127.0.0.1:52345", csp);
        Assert.DoesNotContain("form-action *", csp);
    }

    [Fact]
    public async Task The_code_page_cannot_be_framed_or_cached()
    {
        using var owner = await SignedInAsync();

        var resp = await owner.GetAsync("/terminal/device");

        Assert.Contains("no-store", resp.Headers.CacheControl!.ToString());
        Assert.Contains("frame-ancestors 'none'", string.Join(";", resp.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("DENY", resp.Headers.GetValues("X-Frame-Options").Single());
        Assert.DoesNotContain("http://127.0.0.1", string.Join(";", resp.Headers.GetValues("Content-Security-Policy")));
    }

    [Fact]
    public async Task A_device_name_loses_its_direction_marks_control_characters_and_excess_length()
    {
        using var owner = await SignedInAsync();
        // U+202E (right-to-left override) would make "PC-YDOC" read as "CODY-PC", and U+2066 hides text.
        string sneaky = "CODY\u202E-PC\u2066\u200E\u0007" + new string('x', 200);
        string verifier = NewVerifier();
        var resp = await owner.GetAsync(AuthorizeUrl(Challenge(verifier), deviceName: sneaky));
        string id = Location(resp)["/terminal/device?request=".Length..];

        string html = await (await owner.GetAsync("/terminal/device?request=" + id)).Content.ReadAsStringAsync();

        foreach (char c in new[] { '\u202E', '\u2066', '\u200E', '\u0007' })
            Assert.True(!html.Contains(c), $"U+{(int)c:X4} at ...{html[Math.Max(0, html.IndexOf(c) - 60)..Math.Min(html.Length, html.IndexOf(c) + 20)]}");
        string h1 = H1(html);
        Assert.StartsWith("Allow Accessible Trade Terminal on CODY-PC", h1);
        Assert.True(h1.Length < 150, "the name is cut: " + h1.Length);
    }

    [Fact]
    public async Task A_device_name_is_written_into_the_page_encoded()
    {
        using var owner = await SignedInAsync();
        string verifier = NewVerifier();
        var resp = await owner.GetAsync(AuthorizeUrl(Challenge(verifier), deviceName: "<script>alert(1)</script>"));
        string id = Location(resp)["/terminal/device?request=".Length..];

        string html = await (await owner.GetAsync("/terminal/device?request=" + id)).Content.ReadAsStringAsync();

        Assert.DoesNotContain("<script>alert(1)", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public async Task An_unknown_request_shows_the_expired_heading_and_nothing_to_press()
    {
        using var owner = await SignedInAsync();

        string html = await (await owner.GetAsync("/terminal/device?request=nope")).Content.ReadAsStringAsync();

        Assert.Equal("This sign-in request has expired", H1(html));
        Assert.Contains("Go back to Accessible Trade Terminal and start signing in again.", html);
        Assert.DoesNotContain("value=\"allow\"", html);
        Assert.Contains("autofocus", H1Tag(html));
        Assert.Equal(1, Focuses(html));
        Assert.DoesNotContain("role=\"alert\"", html);
    }

    [Fact]
    public async Task A_request_that_was_already_answered_says_so_instead_of_expired()
    {
        using var owner = await SignedInAsync();
        string id = await BeginAsync(owner, Challenge(NewVerifier()));
        string token = await WebHostIntegration.GetAntiforgeryTokenAsync(owner, "/terminal/device?request=" + id);
        Assert.Equal(HttpStatusCode.Redirect, (await DecideAsync(owner, id, "allow", token)).StatusCode);

        var again = await DecideAsync(owner, id, "allow", token);

        string html = await again.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal("This sign-in was already used", H1(html));
        Assert.Contains("If that was you, go back to the app. You should be signed in.", html);
    }

    // ── the typed-code flow ─────────────────────────────────────────────────────

    private static async Task<(string DeviceCode, string UserCode)> StartDeviceAsync(HttpClient app)
    {
        var resp = await app.PostAsync("/terminal/api/device/code", WebHostIntegration.Form(("device_name", "LAPTOP"), ("platform", "Linux")));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = (await resp.Content.ReadFromJsonAsync<JsonElement>());
        string user = body.GetProperty("user_code").GetString()!;
        Assert.Matches("^[BCDFGHJKLMNPQRSTVWXZ]{4}-[BCDFGHJKLMNPQRSTVWXZ]{4}$", user);
        Assert.Equal(5, body.GetProperty("interval").GetInt32());
        Assert.Equal(600, body.GetProperty("expires_in").GetInt32());
        return (body.GetProperty("device_code").GetString()!, user);
    }

    private static async Task<(HttpResponseMessage Resp, string Html)> TypeCodeAsync(HttpClient owner, string typed)
    {
        string page = await (await owner.GetAsync("/terminal/device")).Content.ReadAsStringAsync();
        string token = WebHostIntegration.ExtractAntiforgeryToken(page);
        var resp = await owner.PostAsync("/terminal/device?handler=Code", WebHostIntegration.Form(
            ("__RequestVerificationToken", token), ("UserCode", typed)));
        return (resp, await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_code_page_opens_on_its_heading_and_has_the_agreed_field()
    {
        using var owner = await SignedInAsync();

        string html = await (await owner.GetAsync("/terminal/device")).Content.ReadAsStringAsync();

        Assert.Equal("Enter the code from the app", H1(html));
        Assert.Contains("<title>Enter your sign-in code - Accessible Trade Terminal</title>", html);
        Assert.Contains("autofocus", H1Tag(html));
        Assert.Equal(1, Focuses(html));
        var input = Regex.Match(html, "<input[^>]*name=\"UserCode\"[^>]*>").Value;
        Assert.Contains("maxlength=\"16\"", input);
        Assert.Contains("autocomplete=\"off\"", input);
        Assert.Contains("aria-describedby=\"code-hint code-err\"", input);
        Assert.DoesNotContain("type=\"password\"", input);
        Assert.Contains("<label for=\"UserCode\">Code from the app</label>", html);
        Assert.Contains("8 letters with no vowels or numbers, like BCDF-GHJK. The dash is optional. Capital or small letters both work.", html);
    }

    [Fact]
    public async Task The_Allowed_page_has_its_title_one_focus_on_the_heading_and_no_alert()
    {
        // The page that says "Allowed" is the one the typed-code flow ends on (the loopback flow redirects).
        using var app = WebHostIntegration.NewClient(_host);
        var (_, userCode) = await StartDeviceAsync(app);
        using var owner = await SignedInAsync();
        var (resp, _) = await TypeCodeAsync(owner, userCode);
        string request = Location(resp)["/terminal/device?request=".Length..];

        var done = await DecideAsync(owner, request, "allow");
        string html = await done.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, done.StatusCode);
        Assert.Equal("Allowed", H1(html));
        Assert.Contains("<title>Allowed - Accessible Trade Terminal</title>", html);
        Assert.Contains("autofocus", H1Tag(html));
        Assert.Contains("tabindex=\"-1\"", H1Tag(html));
        Assert.Equal(1, Focuses(html));
        Assert.DoesNotContain("role=\"alert\"", html);
    }

    [Fact]
    public async Task The_Sign_in_cancelled_page_has_its_title_one_focus_on_the_heading_and_no_alert()
    {
        using var app = WebHostIntegration.NewClient(_host);
        var (_, userCode) = await StartDeviceAsync(app);
        using var owner = await SignedInAsync();
        var (resp, _) = await TypeCodeAsync(owner, userCode);
        string request = Location(resp)["/terminal/device?request=".Length..];

        var denied = await DecideAsync(owner, request, "deny");
        string html = await denied.Content.ReadAsStringAsync();

        Assert.Equal("Sign-in cancelled", H1(html));
        Assert.Contains("<title>Sign-in cancelled - Accessible Trade Terminal</title>", html);
        Assert.Contains("autofocus", H1Tag(html));
        Assert.Contains("tabindex=\"-1\"", H1Tag(html));
        Assert.Equal(1, Focuses(html));
        Assert.DoesNotContain("role=\"alert\"", html);
    }

    [Fact]
    public async Task The_right_code_goes_to_the_Allow_page_by_request_id_and_never_puts_the_code_in_the_address()
    {
        using var app = WebHostIntegration.NewClient(_host);
        var (deviceCode, userCode) = await StartDeviceAsync(app);
        using var owner = await SignedInAsync();

        var (resp, _) = await TypeCodeAsync(owner, userCode.ToLowerInvariant().Replace("-", " "));   // small letters, a space

        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        string loc = Location(resp);
        Assert.StartsWith("/terminal/device?request=", loc);
        Assert.DoesNotContain(userCode.Replace("-", ""), loc, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(userCode[..4], loc, StringComparison.OrdinalIgnoreCase);
        // Allow it, and the app's poll gets its tokens.
        string id = loc["/terminal/device?request=".Length..];
        var allowed = await DecideAsync(owner, id, "allow");
        string html = await allowed.Content.ReadAsStringAsync();
        Assert.Equal("Allowed", H1(html));
        Assert.Contains("Go back to Accessible Trade Terminal on LAPTOP. It signs in within a few seconds.", html);
        var (status, body) = await TokenAsync(app, ("grant_type", "urn:ietf:params:oauth:grant-type:device_code"), ("device_code", deviceCode));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(string.IsNullOrEmpty(body.GetProperty("refresh_token").GetString()));
    }

    [Fact]
    public async Task Deny_on_the_typed_code_flow_says_cancelled_and_the_app_hears_access_denied()
    {
        using var app = WebHostIntegration.NewClient(_host);
        var (deviceCode, userCode) = await StartDeviceAsync(app);
        using var owner = await SignedInAsync();
        var (resp, _) = await TypeCodeAsync(owner, userCode);
        string id = Location(resp)["/terminal/device?request=".Length..];

        var denied = await DecideAsync(owner, id, "deny");

        string html = await denied.Content.ReadAsStringAsync();
        Assert.Equal("Sign-in cancelled", H1(html));
        Assert.Contains("Nothing was changed. You can close this tab.", html);
        var (status, body) = await TokenAsync(app, ("grant_type", "urn:ietf:params:oauth:grant-type:device_code"), ("device_code", deviceCode));
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("access_denied", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task The_apps_poll_hears_pending_then_slow_down_when_it_asks_too_soon()
    {
        using var app = WebHostIntegration.NewClient(_host);
        var (deviceCode, _) = await StartDeviceAsync(app);
        var grant = ("grant_type", "urn:ietf:params:oauth:grant-type:device_code");

        // The first look is allowed straight away, so the app learns the answer at once.
        var (s1, first) = await TokenAsync(app, grant, ("device_code", deviceCode));
        var (s2, second) = await TokenAsync(app, grant, ("device_code", deviceCode));

        Assert.Equal(HttpStatusCode.BadRequest, s1);
        Assert.Equal("slow_down", second.GetProperty("error").GetString());
        Assert.True(first.GetProperty("error").GetString() is "authorization_pending" or "slow_down");
        Assert.Equal(HttpStatusCode.BadRequest, s2);
        var (_, unknown) = await TokenAsync(app, grant, ("device_code", "not-a-code"));
        Assert.Equal("invalid_grant", unknown.GetProperty("error").GetString());
    }

    [Fact]
    public async Task The_polling_app_hears_authorization_pending_when_it_waits_the_interval()
    {
        var clock = new TestTimeProvider(DateTimeOffset.UtcNow);
        var auths = new DeviceAuthorizations(clock);
        var (deviceCode, _, _) = auths.StartDevice("LAPTOP", "Linux")!.Value;

        Assert.Equal(DevicePollStatus.Pending, auths.Poll(deviceCode).Status);
        clock.Advance(TimeSpan.FromSeconds(6));
        Assert.Equal(DevicePollStatus.Pending, auths.Poll(deviceCode).Status);
        Assert.Equal(DevicePollStatus.SlowDown, auths.Poll(deviceCode).Status);
        clock.Advance(TimeSpan.FromSeconds(11));   // the interval grew by 5 s
        Assert.Equal(DevicePollStatus.Pending, auths.Poll(deviceCode).Status);
        clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(DevicePollStatus.Expired, auths.Poll(deviceCode).Status);
    }

    [Fact]
    public async Task A_wrong_code_says_how_many_tries_are_left_and_puts_focus_on_the_field()
    {
        using var app = WebHostIntegration.NewClient(_host);
        await StartDeviceAsync(app);
        using var owner = await SignedInAsync();

        var (resp, html) = await TypeCodeAsync(owner, "bcdf-ghjk");

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("That code did not work. It may be wrong, expired or already used. Check the code in the app. 4 tries left.", html);
        // The user's own typing is put back; the heading no longer takes focus; the field does.
        var input = Regex.Match(html, "<input[^>]*name=\"UserCode\"[^>]*>").Value;
        Assert.Contains("value=\"bcdf-ghjk\"", input);
        Assert.Contains("autofocus", input);
        Assert.DoesNotContain("autofocus", H1Tag(html));
        Assert.Equal(1, Focuses(html));
        Assert.Contains("aria-invalid=\"true\"", input);
        Assert.DoesNotContain("role=\"alert\"", html);
        Assert.Contains("id=\"code-err\"", html);
        Assert.Contains("<title>Error: Enter your sign-in code - Accessible Trade Terminal</title>", html);
    }

    [Fact]
    public async Task The_last_try_reads_one_try_left_in_the_singular()
    {
        using var owner = await SignedInAsync();
        string last = "";
        for (int i = 0; i < 4; i++) last = (await TypeCodeAsync(owner, "BCDFGHJK")).Html;

        Assert.Contains("Check the code in the app. 1 try left.", last);
        Assert.DoesNotContain("1 tries", last);
    }

    [Fact]
    public async Task A_badly_shaped_code_is_told_so_and_does_not_use_up_a_try()
    {
        using var owner = await SignedInAsync();
        foreach (string bad in new[] { "BCDFGHJA", "BCDF-GH12", "BCDFG", "BCDFGHJKLM" })
        {
            var (_, html) = await TypeCodeAsync(owner, bad);
            Assert.Contains("Codes have 8 letters and no vowels or numbers.", html);
            Assert.DoesNotContain("tries left", html);
        }

        var (_, wrong) = await TypeCodeAsync(owner, "BCDFGHJK");

        // Four badly shaped codes in a row, and the first real wrong one still has the full five.
        Assert.Contains("4 tries left.", wrong);
    }

    [Fact]
    public async Task Five_wrong_codes_lock_entry_even_for_the_right_code_and_say_the_real_minutes()
    {
        using var app = WebHostIntegration.NewClient(_host);
        var (_, userCode) = await StartDeviceAsync(app);
        using var owner = await SignedInAsync();
        HttpResponseMessage resp = null!;
        string html = "";
        for (int i = 0; i < 5; i++) (resp, html) = await TypeCodeAsync(owner, "BCDFGHJK");

        Assert.Equal((HttpStatusCode)429, resp.StatusCode);
        Assert.Contains("Too many wrong codes. Code entry is locked for 15 minutes. Go back to the app and start signing in again to get a new code.", html);
        var box = Regex.Match(html, "<div[^>]*class=\"auth-error\"[^>]*>").Value;
        Assert.Contains("role=\"alert\"", box);
        Assert.Contains("autofocus", box);
        Assert.DoesNotContain("autofocus", H1Tag(html));
        Assert.Equal(1, Focuses(html));
        Assert.DoesNotContain("name=\"UserCode\"", html);   // no form while locked
        Assert.DoesNotContain("Type it here", html);         // nor the line inviting a code
        Assert.Contains("<title>Error: ", html);              // the locked page is an error page: its title says so

        // The right code during the lock is refused the same way.
        var (late, lateHtml) = await TypeCodeAsync(owner, userCode);
        Assert.Equal((HttpStatusCode)429, late.StatusCode);
        Assert.Contains("Too many wrong codes.", lateHtml);
    }

    [Fact]
    public async Task The_lock_counts_per_address_so_a_second_account_from_the_same_place_is_locked_too()
    {
        using var first = await SignedInAsync("11", "dev-one@example.test");
        for (int i = 0; i < 5; i++) await TypeCodeAsync(first, "BCDFGHJK");
        using var second = await SignedInAsync("12", "dev-two@example.test");

        var (resp, html) = await TypeCodeAsync(second, "BCDFGHJK");

        Assert.Equal((HttpStatusCode)429, resp.StatusCode);
        Assert.Contains("Too many wrong codes.", html);
    }

    [Fact]
    public void The_lock_lets_go_after_its_time_and_the_minutes_left_fall()
    {
        var clock = new TestTimeProvider(DateTimeOffset.UtcNow);
        var auths = new DeviceAuthorizations(clock);
        auths.StartDevice("LAPTOP", "Linux");
        UserCodeResult r = default; int left = 0, minutes = 0;
        for (int i = 0; i < 5; i++) r = auths.BindUserCode("BCDFGHJK", "u1", "1.2.3.4", out _, out left, out minutes);
        Assert.Equal(UserCodeResult.Locked, r);
        Assert.Equal(15, minutes);

        clock.Advance(TimeSpan.FromMinutes(10).Add(TimeSpan.FromSeconds(1)));
        Assert.Equal(UserCodeResult.Locked, auths.BindUserCode("BCDFGHJK", "u1", "1.2.3.4", out _, out left, out minutes));
        Assert.Equal(5, minutes);   // 4 min 59 s rounds up, so it never says "0 minutes"

        clock.Advance(TimeSpan.FromMinutes(5));
        var (_, user, _) = auths.StartDevice("LAPTOP", "Linux")!.Value;   // the first code ran out meanwhile
        Assert.Equal(UserCodeResult.Ok, auths.BindUserCode(user, "u1", "1.2.3.4", out string? id, out _, out _));
        Assert.NotNull(id);
    }

    [Fact]
    public void A_typed_code_is_eight_consonants_in_any_case_with_dashes_and_spaces_dropped()
    {
        Assert.Equal("BCDFGHJK", DeviceAuthorizations.Normalize("bcdf-ghjk"));
        Assert.Equal("BCDFGHJK", DeviceAuthorizations.Normalize(" b c d f g h j k "));
        Assert.Null(DeviceAuthorizations.Normalize("BCDFGHJA"));    // a vowel
        Assert.Null(DeviceAuthorizations.Normalize("BCDFGHJ2"));    // a digit
        Assert.Null(DeviceAuthorizations.Normalize("BCDFGHJ"));     // seven
        Assert.Null(DeviceAuthorizations.Normalize("BCDFGHJKL"));   // nine
        Assert.Null(DeviceAuthorizations.Normalize(null));
    }

    // ── tokens: refresh, revoke, what the log holds ─────────────────────────────

    [Fact]
    public async Task Refresh_gives_a_new_token_pair_and_the_old_refresh_token_stops_working_for_good()
    {
        var (_, tokens, _, _) = await SignDeviceInAsync();
        using var app = WebHostIntegration.NewClient(_host);
        string r1 = tokens.GetProperty("refresh_token").GetString()!;

        var (status, second) = await Refresh(app, r1);
        string r2 = second.GetProperty("refresh_token").GetString()!;
        var (replayStatus, replay) = await Refresh(app, r1);
        var (afterStatus, after) = await Refresh(app, r2);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.NotEqual(r1, r2);
        Assert.Equal(tokens.GetProperty("device_id").GetString(), second.GetProperty("device_id").GetString());
        // Showing the used token a second time signs the device out: the copy was stolen or the app is broken.
        Assert.Equal(HttpStatusCode.BadRequest, replayStatus);
        Assert.Equal("invalid_grant", replay.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, afterStatus);
        Assert.Equal("invalid_grant", after.GetProperty("error").GetString());
    }

    [Fact]
    public async Task A_device_signed_out_on_the_website_is_refused_at_the_next_refresh()
    {
        var (_, tokens, _, _) = await SignDeviceInAsync();
        using var app = WebHostIntegration.NewClient(_host);
        var sessions = _host.Services.GetRequiredService<DeviceSessionStore>();
        string deviceId = tokens.GetProperty("device_id").GetString()!;
        string userId = UserIdOf("dev-cody@example.test");
        Assert.True(sessions.Revoke(userId, deviceId));

        var (status, body) = await Refresh(app, tokens.GetProperty("refresh_token").GetString()!);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("invalid_grant", body.GetProperty("error").GetString());
    }

    private string UserIdOf(string email)
    {
        using var scope = _host.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<AppUser>>()
            .FindByEmailAsync(email).GetAwaiter().GetResult()!.Id;
    }

    [Fact]
    public async Task Revoke_signs_the_device_out_and_always_answers_the_same_thing()
    {
        var (_, tokens, _, _) = await SignDeviceInAsync();
        using var app = WebHostIntegration.NewClient(_host);
        string refresh = tokens.GetProperty("refresh_token").GetString()!;

        var nonsense = await app.PostAsync("/terminal/api/device/revoke", WebHostIntegration.Form(("token", "not-a-token")));
        var real = await app.PostAsync("/terminal/api/device/revoke", WebHostIntegration.Form(("token", refresh)));
        var (status, body) = await Refresh(app, refresh);

        Assert.Equal(HttpStatusCode.OK, nonsense.StatusCode);
        Assert.Equal(HttpStatusCode.OK, real.StatusCode);
        Assert.Equal(await nonsense.Content.ReadAsStringAsync(), await real.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("invalid_grant", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task An_unsupported_grant_type_is_named_as_such()
    {
        using var app = WebHostIntegration.NewClient(_host);
        var (status, body) = await TokenAsync(app, ("grant_type", "password"), ("username", "a"), ("password", "b"));
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("unsupported_grant_type", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task No_code_verifier_token_or_key_ever_reaches_the_log()
    {
        // Every credential the flows handle, on the success paths AND the refusals (a reused code, a wrong
        // verifier, a replayed refresh token), which are the paths that log.
        using var app = WebHostIntegration.NewClient(_host);
        var secrets = new List<string>();

        var (owner, tokens, verifier, usedCode) = await SignDeviceInAsync();
        string refresh = tokens.GetProperty("refresh_token").GetString()!;
        string access = tokens.GetProperty("access_token").GetString()!;
        secrets.AddRange(new[] { verifier, usedCode, refresh, access });
        await Exchange(app, usedCode, verifier);                       // a reused code
        await Exchange(app, usedCode, NewVerifier());                  // and a wrong verifier
        var (_, second) = await Refresh(app, refresh);
        secrets.Add(second.GetProperty("refresh_token").GetString()!);
        secrets.Add(second.GetProperty("access_token").GetString()!);
        await Refresh(app, refresh);                                   // the replay that signs the device out
        var (deviceCode, userCode) = await StartDeviceAsync(app);
        secrets.Add(deviceCode);
        await TokenAsync(app, ("grant_type", "device_code"), ("device_code", deviceCode));
        await TokenAsync(app, ("grant_type", "device_code"), ("device_code", deviceCode + "x"));
        await app.PostAsync("/terminal/api/device/revoke", WebHostIntegration.Form(("token", second.GetProperty("refresh_token").GetString()!)));
        await TypeCodeAsync(owner, userCode);

        string all = _logs.Text;
        Assert.NotEmpty(all);
        foreach (string s in secrets.Where(s => s.Length > 8))
            Assert.DoesNotContain(s, all);
        // The typed code is not logged either, and neither are the key's own bytes or the secret that signs sign-in.
        Assert.DoesNotContain(userCode, all);
        Assert.DoesNotContain(userCode.Replace("-", ""), all);
        Assert.DoesNotContain(Secret, all);
        string keyFile = File.ReadAllText(Path.Combine(_root, "a", DeviceSigningKeys.KeyFileName)).Trim();
        Assert.DoesNotContain(keyFile, all);
        // And the log is not empty of the thing it is for: a refusal names a short fingerprint, not the credential.
        Assert.Matches("credential ref-[0-9a-f]{8}", all);
    }

    // ── the signing key ─────────────────────────────────────────────────────────

    [Fact]
    public async Task The_signing_key_is_made_at_start_protected_on_disk_and_only_the_public_half_is_published()
    {
        string dir = Path.Combine(_root, "a");
        _ = _host.Services;   // the host starts; nothing has been asked of it yet
        string keyFile = Path.Combine(dir, DeviceSigningKeys.KeyFileName);
        string pubFile = Path.Combine(dir, DeviceSigningKeys.PublicFileName);

        Assert.True(File.Exists(keyFile), "made at start, before any request");
        Assert.True(File.Exists(pubFile));
        string raw = File.ReadAllText(keyFile).Trim();
        // A protected blob, not a bare base64 PKCS#8 key anyone with the file could load.
        Assert.ThrowsAny<Exception>(() =>
        {
            using var k = ECDsa.Create();
            k.ImportPkcs8PrivateKey(Convert.FromBase64String(raw), out _);
        });
        using var pub = JsonDocument.Parse(File.ReadAllText(pubFile));
        var root = pub.RootElement;
        Assert.False(root.TryGetProperty("d", out _), "the private part must never be in the public file");
        Assert.Equal("ES256", root.GetProperty("alg").GetString());
        Assert.Equal("P-256", root.GetProperty("crv").GetString());
        string kid = root.GetProperty("kid").GetString()!;
        Assert.Equal(kid, _host.Services.GetRequiredService<DeviceSigningKeys>().KeyId);
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(keyFile));
        await Task.CompletedTask;
    }

    [Fact]
    public void The_same_key_is_loaded_after_a_restart_so_tokens_already_issued_still_verify()
    {
        string dir = Path.Combine(_root, "restart");
        string kid1, token;
        using (var a = Host(dir))
        {
            var keys = a.Services.GetRequiredService<DeviceSigningKeys>();
            kid1 = keys.KeyId;
            token = keys.IssueAccessToken("user-1", "device-1", "Cody", true, DateTimeOffset.UtcNow);
        }

        using var b = Host(dir);
        var after = b.Services.GetRequiredService<DeviceSigningKeys>();

        Assert.Equal(kid1, after.KeyId);
        Assert.NotNull(DeviceAccessToken.Verify(token, after.PublicKeys, DateTimeOffset.UtcNow, out _));
    }

    // ── the log capture ─────────────────────────────────────────────────────────

    private sealed class CapturedLogs : ILoggerProvider
    {
        private readonly object _gate = new();
        private readonly List<string> _lines = new();
        public string Text { get { lock (_gate) return string.Join("\n", _lines); } }
        public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);
        public void Dispose() { }

        private sealed class Capture(CapturedLogs owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> formatter)
            {
                var sb = new StringBuilder($"[{level}] {category}: {formatter(state, ex)}");
                // Structured values too: a secret passed as a template argument is in the state even if the message hides it.
                if (state is IEnumerable<KeyValuePair<string, object?>> kv)
                    foreach (var p in kv) sb.Append(" | ").Append(p.Key).Append('=').Append(p.Value);
                if (ex != null) sb.Append(" :: ").Append(ex);
                lock (owner._gate) owner._lines.Add(sb.ToString());
            }
        }
    }
}
