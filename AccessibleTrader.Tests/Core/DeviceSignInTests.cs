using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Account;
using AccessibleTrader.Core.Services.Accessibility;

namespace AccessibleTrader.Tests.SignIn;

/// <summary>
/// The desktop's sign-in to the website account (sharing plan S5). Everything is local: a fake HTTP
/// handler stands in for the website, a fake opener for the browser, a fake receiver for the loopback
/// listener, and a dictionary for the secret store. Nothing here opens a window, reaches a network or
/// touches a keyring.
/// </summary>
public sealed class DeviceSignInTests
{
    private static readonly Uri Site = new("https://accessibletrader.example/terminal");

    private sealed class FakeSite : HttpMessageHandler
    {
        public readonly List<(string Path, Dictionary<string, string> Form)> Requests = new();
        public readonly Dictionary<string, Queue<Func<HttpResponseMessage>>> Replies = new();

        public void Reply(string path, params Func<HttpResponseMessage>[] replies)
        {
            if (!Replies.TryGetValue(path, out var q)) Replies[path] = q = new Queue<Func<HttpResponseMessage>>();
            foreach (var r in replies) q.Enqueue(r);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
            var form = body.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2))
                .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1]) : "");
            string path = request.RequestUri!.AbsolutePath.Replace("/terminal", "");
            lock (Requests) Requests.Add((path, form));
            if (!Replies.TryGetValue(path, out var q) || q.Count == 0)
                return Json(HttpStatusCode.OK, "{}");
            var next = q.Count > 1 ? q.Dequeue() : q.Peek();
            return next();
        }

        public int Count(string path) { lock (Requests) return Requests.Count(r => r.Path == path); }
        public Dictionary<string, string> Last(string path) { lock (Requests) return Requests.Last(r => r.Path == path).Form; }
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string json) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static Func<HttpResponseMessage> Tokens(string refresh = "refresh-1", string access = "access-1", string? name = "Cody") =>
        () => Json(HttpStatusCode.OK,
            $$"""{"access_token":"{{access}}","token_type":"Bearer","expires_in":600,"refresh_token":"{{refresh}}","device_id":"dev-1","scope":"x","display_name":{{(name == null ? "null" : "\"" + name + "\"")}}}""");

    private static Func<HttpResponseMessage> Err(string error, HttpStatusCode code = HttpStatusCode.BadRequest) =>
        () => Json(code, $$"""{"error":"{{error}}","error_description":"x"}""");

    private sealed class Opener : IBrowserOpener
    {
        public readonly List<Uri> Opened = new();
        public bool Result = true;
        public Task<bool> OpenAsync(Uri address) { Opened.Add(address); return Task.FromResult(Result); }
    }

    private sealed class Receiver : ILoopbackReceiver
    {
        public LoopbackHandler? Handler;
        public bool Disposed;
        public int Port = 54321;
        public ILoopbackListener Listen(LoopbackHandler handler)
        {
            Handler = handler;
            return new L(this);
        }
        private sealed class L(Receiver o) : ILoopbackListener
        {
            public int Port => o.Port;
            public void Dispose() => o.Disposed = true;
        }
    }

    private sealed class Store : ISecureStorageService
    {
        public readonly Dictionary<string, string> Data = new();
        public readonly List<string> Writes = new();
        public Task<string?> GetAsync(string key) => Task.FromResult(Data.TryGetValue(key, out var v) ? v : null);
        public Task SetAsync(string key, string value) { Data[key] = value; Writes.Add(key); return Task.CompletedTask; }
        public void Remove(string key) => Data.Remove(key);
    }

    private sealed class Rig
    {
        public readonly FakeSite Web = new();
        public readonly Opener Browser = new();
        public readonly Receiver Listener = new();
        public readonly Store Secrets = new();
        public readonly EventBus Bus = new();
        public readonly List<string> Said = new();
        public readonly List<TimeSpan> Waits = new();
        public DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
        public readonly DeviceSignIn Account;

        public Rig()
        {
            Bus.Subscribe<FeedbackRequestEvent>(e =>
            {
                Assert.Equal(SpeechChannel.Interface, e.Channel);
                lock (Said) Said.Add(e.Message ?? "");
            });
            Account = new DeviceSignIn(Site, new HttpClient(Web), Secrets, Bus, Browser, Listener, Delay, () => Now,
                deviceName: "Test PC", platform: "Linux");
        }

        /// <summary>Polling waits (seconds) come back at once; the ten-minute browser wait never does.</summary>
        private async Task Delay(TimeSpan span, CancellationToken ct)
        {
            if (span >= TimeSpan.FromMinutes(1)) { await Task.Delay(Timeout.Infinite, ct); return; }
            lock (Waits) Waits.Add(span);
            ct.ThrowIfCancellationRequested();
            await Task.Yield();
        }

        public int SaidCount(string text) { lock (Said) return Said.Count(s => s == text); }
        public string[] AllSaid() { lock (Said) return Said.ToArray(); }
    }

    private static string Query(Uri u, string key) =>
        u.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).First(p => p[0] == key)[1];

    private static bool Wait(Func<bool> done) => SpinWait.SpinUntil(done, TimeSpan.FromSeconds(10));

    private static async Task<Rig> SignedInByBrowser(string refresh = "refresh-1")
    {
        var r = new Rig();
        r.Web.Reply("/api/device/token", Tokens(refresh));
        await r.Account.StartBrowserAsync();
        string state = Query(r.Browser.Opened[0], "state");
        var page = await r.Listener.Handler!(new LoopbackCallback("the-code", null, state));
        Assert.Equal(CallbackPage.SignedIn, page);
        return r;
    }

    // ── Browser flow ─────────────────────────────────────────────────────────

    [Fact]
    public async Task The_browser_flow_asks_for_a_loopback_return_with_PKCE_and_signs_in_once_the_code_is_traded()
    {
        var r = new Rig();
        r.Web.Reply("/api/device/token", Tokens());

        await r.Account.StartBrowserAsync();

        Assert.Equal(AccountPhase.WaitingForBrowser, r.Account.Phase);
        var url = Assert.Single(r.Browser.Opened);
        Assert.Equal("/terminal/device/authorize", url.AbsolutePath);
        Assert.Equal("54321", Query(url, "redirect_port"));
        Assert.Equal("S256", Query(url, "code_challenge_method"));
        string state = Query(url, "state");
        Assert.InRange(state.Length, 16, 128);
        string challenge = Query(url, "code_challenge");
        Assert.Equal(43, challenge.Length);
        Assert.Equal("Test%20PC", Query(url, "device_name"));

        var page = await r.Listener.Handler!(new LoopbackCallback("the-code", null, state));

        Assert.Equal(CallbackPage.SignedIn, page);
        Assert.Equal(AccountPhase.SignedIn, r.Account.Phase);
        Assert.Equal("Cody", r.Account.DisplayName);
        var form = r.Web.Last("/api/device/token");
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal("the-code", form["code"]);
        // The challenge sent to the website is the S256 of the verifier sent to the token endpoint.
        string expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"])))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, challenge);
        Assert.True(form["code_verifier"].Length >= 43);
        Assert.True(r.Listener.Disposed);
        Assert.Equal(1, r.SaidCount("Opening your browser to sign in."));
        Assert.Equal(1, r.SaidCount("Signed in as Cody."));
    }

    [Fact]
    public async Task A_callback_with_the_wrong_state_is_refused_and_nothing_is_traded_or_stored()
    {
        var r = new Rig();
        r.Web.Reply("/api/device/token", Tokens());
        await r.Account.StartBrowserAsync();

        var page = await r.Listener.Handler!(new LoopbackCallback("the-code", null, "not-the-state-we-sent"));

        Assert.Equal(CallbackPage.DidNotFinish, page);
        Assert.Equal(0, r.Web.Count("/api/device/token"));
        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
        Assert.Empty(r.Secrets.Data);
        Assert.Equal(DeviceSignIn.MsgRefused, r.Account.Error);
        Assert.True(r.Listener.Disposed);
    }

    [Fact]
    public async Task A_callback_with_no_state_is_refused()
    {
        var r = new Rig();
        await r.Account.StartBrowserAsync();

        var page = await r.Listener.Handler!(new LoopbackCallback("the-code", null, null));

        Assert.Equal(CallbackPage.DidNotFinish, page);
        Assert.Equal(0, r.Web.Count("/api/device/token"));
    }

    [Fact]
    public async Task Choosing_not_to_allow_it_says_so_and_changes_nothing()
    {
        var r = new Rig();
        await r.Account.StartBrowserAsync();
        string state = Query(r.Browser.Opened[0], "state");

        var page = await r.Listener.Handler!(new LoopbackCallback(null, "access_denied", state));

        Assert.Equal(CallbackPage.Cancelled, page);
        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
        Assert.Equal(1, r.SaidCount(DeviceSignIn.MsgDenied));
        Assert.Empty(r.Secrets.Data);
    }

    [Fact]
    public async Task A_second_callback_is_the_already_used_page()
    {
        var r = await SignedInByBrowser();
        string state = Query(r.Browser.Opened[0], "state");

        var again = await r.Listener.Handler!(new LoopbackCallback("another", null, state));

        Assert.Equal(CallbackPage.AlreadyUsed, again);
        Assert.Equal(1, r.Web.Count("/api/device/token"));
    }

    [Fact]
    public async Task A_browser_that_cannot_be_opened_points_to_the_code_option_once()
    {
        var r = new Rig();
        r.Browser.Result = false;

        await r.Account.StartBrowserAsync();

        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
        Assert.Equal(AccountError.BrowserFailed, r.Account.ErrorKind);
        Assert.Equal(1, r.SaidCount(DeviceSignIn.MsgBrowserFailed));
        Assert.True(r.Listener.Disposed);
    }

    [Fact]
    public async Task Waiting_ten_minutes_for_the_browser_times_out_and_says_so_once()
    {
        // The rig's delay returns at once only under a minute, so this one is released by hand.
        var release = new TaskCompletionSource();
        var r = new Rig();
        var account = new DeviceSignIn(Site, new HttpClient(r.Web), r.Secrets, r.Bus, r.Browser, r.Listener,
            (span, ct) => span >= TimeSpan.FromMinutes(1) ? release.Task.WaitAsync(ct) : Task.CompletedTask,
            () => r.Now, "Test PC", "Linux");
        await account.StartBrowserAsync();

        release.SetResult();

        // The phase turns SignedOut inside EndFlow, a moment BEFORE Fail() sets the error and speaks,
        // so wait for the speech, the last thing the timeout does (CI, 2027-01-01: said 0 times).
        Assert.True(Wait(() => r.SaidCount(DeviceSignIn.MsgTimedOut) > 0));
        Assert.Equal(AccountPhase.SignedOut, account.Phase);
        Assert.Equal(AccountError.TimedOut, account.ErrorKind);
        Assert.Equal(1, r.SaidCount(DeviceSignIn.MsgTimedOut));
        Assert.True(r.Listener.Disposed);
    }

    // ── Cancel ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cancel_while_waiting_says_Sign_in_cancelled_once_and_closes_the_listener()
    {
        var r = new Rig();
        await r.Account.StartBrowserAsync();

        Assert.True(r.Account.Cancel());
        Assert.False(r.Account.Cancel());

        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
        Assert.Equal(1, r.SaidCount("Sign-in cancelled."));
        Assert.True(r.Listener.Disposed);
    }

    [Fact]
    public async Task Tokens_that_arrive_after_a_cancel_are_signed_straight_back_out()
    {
        var r = new Rig();
        var gate = new TaskCompletionSource();
        r.Web.Reply("/api/device/token", () => { gate.Task.Wait(); return Tokens("late-refresh")(); });
        await r.Account.StartBrowserAsync();
        string state = Query(r.Browser.Opened[0], "state");

        var exchange = Task.Run(() => r.Listener.Handler!(new LoopbackCallback("c", null, state)));
        Assert.True(Wait(() => r.Web.Count("/api/device/token") == 1));
        r.Account.Cancel();
        gate.SetResult();
        await exchange;

        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
        Assert.Empty(r.Secrets.Data);
        Assert.Equal("late-refresh", r.Web.Last("/api/device/revoke")["token"]);
        Assert.Equal(0, r.SaidCount("Signed in as Cody."));
    }

    // ── Code flow ────────────────────────────────────────────────────────────

    private static Func<HttpResponseMessage> Code() => () => Json(HttpStatusCode.OK,
        """{"device_code":"dc-secret","user_code":"BCDF-GHJK","verification_uri":"https://x/device","expires_in":600,"interval":5}""");

    [Fact]
    public async Task The_code_flow_shows_the_code_speaks_it_letter_by_letter_and_never_the_device_code()
    {
        var r = new Rig();
        r.Web.Reply("/api/device/code", Code());
        r.Web.Reply("/api/device/token", Err("authorization_pending"), Err("slow_down"), Err("authorization_pending"), Tokens("refresh-code"));

        await r.Account.StartCodeAsync();

        Assert.Equal("BCDF-GHJK", r.Account.UserCode);
        Assert.Equal("B C D F, G H J K", DeviceSignIn.Spell(r.Account.UserCode!));
        Assert.Equal(1, r.SaidCount("Your code is B C D F, G H J K. It lasts 10 minutes."));

        Assert.True(Wait(() => r.Account.Phase == AccountPhase.SignedIn));
        Assert.Equal("refresh-code", r.Secrets.Data[DeviceSignIn.RefreshTokenKey]);
        // slow_down adds five seconds from then on: 5, 5, 10, 10.
        lock (r.Waits) Assert.Equal(new[] { 5, 5, 10, 10 }, r.Waits.Select(w => (int)w.TotalSeconds).ToArray());
        Assert.Equal("dc-secret", r.Web.Last("/api/device/token")["device_code"]);
        foreach (string said in r.AllSaid())
        {
            Assert.DoesNotContain("dc-secret", said);
            Assert.DoesNotContain("BCDF-GHJK", said);
        }
        Assert.Null(r.Account.UserCode);
    }

    [Fact]
    public async Task The_code_flow_stops_when_the_website_says_denied_or_expired()
    {
        var r = new Rig();
        r.Web.Reply("/api/device/code", Code());
        r.Web.Reply("/api/device/token", Err("access_denied"));
        await r.Account.StartCodeAsync();
        Assert.True(Wait(() => r.Account.Phase == AccountPhase.SignedOut));
        Assert.Equal(AccountError.Denied, r.Account.ErrorKind);

        var s = new Rig();
        s.Web.Reply("/api/device/code", Code());
        s.Web.Reply("/api/device/token", Err("expired_token"));
        await s.Account.StartCodeAsync();
        Assert.True(Wait(() => s.Account.Phase == AccountPhase.SignedOut));
        Assert.Equal(AccountError.TimedOut, s.Account.ErrorKind);
        Assert.Equal(1, s.SaidCount(DeviceSignIn.MsgTimedOut));
    }

    [Fact]
    public async Task Cancelling_the_code_stops_the_polling_and_says_so_once()
    {
        var r = new Rig();
        r.Web.Reply("/api/device/code", Code());
        r.Web.Reply("/api/device/token", Err("authorization_pending"));
        await r.Account.StartCodeAsync();

        r.Account.Cancel();
        int polls = r.Web.Count("/api/device/token");
        await Task.Delay(100);

        Assert.True(r.Web.Count("/api/device/token") <= polls + 1);
        Assert.Equal(1, r.SaidCount("Sign-in cancelled."));
        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
    }

    [Fact]
    public async Task No_network_when_asking_for_a_code_says_so_and_stays_signed_out()
    {
        var r = new Rig();
        r.Web.Reply("/api/device/code", () => throw new HttpRequestException("down"));

        await r.Account.StartCodeAsync();

        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
        Assert.Equal(AccountError.NoNetwork, r.Account.ErrorKind);
        Assert.Equal(1, r.SaidCount(DeviceSignIn.MsgNoNetwork));
    }

    // ── Staying signed in ────────────────────────────────────────────────────

    private static async Task<Rig> Restored()
    {
        var r = new Rig();
        r.Secrets.Data[DeviceSignIn.RefreshTokenKey] = "stored-refresh";
        r.Secrets.Data[DeviceSignIn.SiteKey] = Site.AbsoluteUri.TrimEnd('/');
        r.Secrets.Data[DeviceSignIn.DisplayNameKey] = "Cody";
        await r.Account.RestoreAsync();
        return r;
    }

    [Fact]
    public async Task A_stored_sign_in_is_restored_without_asking_the_website()
    {
        var r = await Restored();

        Assert.Equal(AccountPhase.SignedIn, r.Account.Phase);
        Assert.Equal("Cody", r.Account.DisplayName);
        Assert.Empty(r.Web.Requests);
    }

    [Fact]
    public async Task A_sign_in_stored_for_another_site_is_not_used()
    {
        var r = new Rig();
        r.Secrets.Data[DeviceSignIn.RefreshTokenKey] = "x";
        r.Secrets.Data[DeviceSignIn.SiteKey] = "https://elsewhere.example/terminal";

        await r.Account.RestoreAsync();

        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
    }

    [Fact]
    public async Task A_network_failure_keeps_the_app_signed_in_and_says_nothing()
    {
        var r = await Restored();
        r.Web.Reply("/api/device/token", () => throw new HttpRequestException("down"),
            Err("temporarily_unavailable", HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>") });

        for (int i = 0; i < 3; i++) Assert.Null(await r.Account.GetAccessTokenAsync());

        Assert.Equal(AccountPhase.SignedIn, r.Account.Phase);
        Assert.Equal("stored-refresh", r.Secrets.Data[DeviceSignIn.RefreshTokenKey]);
        Assert.Empty(r.AllSaid());
        Assert.Null(r.Account.Error);
    }

    [Fact]
    public async Task invalid_grant_signs_out_clears_what_was_stored_and_says_why_once()
    {
        var r = await Restored();
        r.Web.Reply("/api/device/token", Err("invalid_grant"));

        Assert.Null(await r.Account.GetAccessTokenAsync());
        Assert.Null(await r.Account.GetAccessTokenAsync());

        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
        Assert.Empty(r.Secrets.Data);
        Assert.Equal("You were signed out on the website. Sign in again in Settings, Account.", r.Account.Error);
        Assert.Equal(AccountError.Revoked, r.Account.ErrorKind);
        Assert.Equal(1, r.SaidCount("You were signed out on the website. Sign in again in Settings, Account."));
    }

    [Fact]
    public async Task A_refresh_stores_the_new_token_through_secure_storage_before_using_the_access_token()
    {
        var r = await Restored();
        r.Web.Reply("/api/device/token", Tokens("rotated", "fresh-access"));

        string? access = await r.Account.GetAccessTokenAsync();
        string? again = await r.Account.GetAccessTokenAsync();

        Assert.Equal("fresh-access", access);
        Assert.Equal("fresh-access", again);
        Assert.Equal(1, r.Web.Count("/api/device/token"));
        Assert.Equal("stored-refresh", r.Web.Last("/api/device/token")["refresh_token"]);
        Assert.Equal("rotated", r.Secrets.Data[DeviceSignIn.RefreshTokenKey]);
        Assert.Contains(DeviceSignIn.RefreshTokenKey, r.Secrets.Writes);
    }

    [Fact]
    public async Task The_refresh_token_is_written_only_through_secure_storage_and_never_spoken()
    {
        var r = await SignedInByBrowser("only-in-the-store");

        Assert.Equal("only-in-the-store", r.Secrets.Data[DeviceSignIn.RefreshTokenKey]);
        Assert.Equal("dev-1", r.Secrets.Data[DeviceSignIn.DeviceIdKey]);
        Assert.Equal(Site.AbsoluteUri.TrimEnd('/'), r.Secrets.Data[DeviceSignIn.SiteKey]);
        Assert.Contains(DeviceSignIn.RefreshTokenKey, r.Secrets.Writes);
        // The access token is held in memory only: no key of it exists in the store.
        Assert.DoesNotContain(r.Secrets.Data.Values, v => v == "access-1");
        foreach (string said in r.AllSaid()) Assert.DoesNotContain("only-in-the-store", said);
        Assert.DoesNotContain("only-in-the-store", r.Account.Error ?? "");
    }

    [Fact]
    public async Task Signing_out_tells_the_website_forgets_everything_and_says_Signed_out_once()
    {
        var r = await SignedInByBrowser("to-revoke");

        await r.Account.SignOutAsync();

        Assert.Equal(AccountPhase.SignedOut, r.Account.Phase);
        Assert.Equal("to-revoke", r.Web.Last("/api/device/revoke")["token"]);
        Assert.Empty(r.Secrets.Data);
        Assert.Equal(1, r.SaidCount("Signed out."));
        Assert.Null(await r.Account.GetAccessTokenAsync());
    }

    // ── Pieces ───────────────────────────────────────────────────────────────

    [Fact]
    public void The_site_must_be_https_or_this_computer()
    {
        Assert.True(AccountSite.IsAcceptable(AccountSite.Default));
        Assert.True(AccountSite.IsAcceptable(new Uri("http://127.0.0.1:5000/terminal")));
        Assert.False(AccountSite.IsAcceptable(new Uri("http://accessibletrader.com/terminal")));
        Assert.Throws<ArgumentException>(() => new DeviceSignIn(new Uri("http://example.com/terminal"), new HttpClient(), new Store(),
            new EventBus(), new Opener(), new Receiver()));
    }

    // ── The loopback listener ────────────────────────────────────────────────

    [Fact]
    public async Task The_listener_binds_127_0_0_1_only_answers_the_callback_once_and_closes()
    {
        LoopbackCallback? seen = null;
        var receiver = new TcpLoopbackReceiver();
        using var listener = receiver.Listen(cb => { seen = cb; return Task.FromResult(CallbackPage.SignedIn); });
        int port = listener.Port;

        var mine = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(e => e.Port == port).ToList();
        Assert.Single(mine);
        Assert.Equal(IPAddress.Loopback, mine[0].Address);

        string notFound = await Get(port, "/favicon.ico");
        Assert.StartsWith("HTTP/1.1 404", notFound);
        Assert.Null(seen);

        string ok = await Get(port, "/account/callback?code=abc&state=xyz");
        Assert.StartsWith("HTTP/1.1 200", ok);
        Assert.Equal(new LoopbackCallback("abc", null, "xyz"), seen);
        Assert.Contains("<h1 tabindex=\"-1\" autofocus>Signed in</h1>", ok);
        Assert.Contains("You can close this tab and go back to Accessible Trade Terminal.", ok);
        Assert.Contains("Cache-Control: no-store", ok);
        Assert.Contains("Referrer-Policy: no-referrer", ok);
        Assert.Contains("Content-Security-Policy: default-src 'none'", ok);
        Assert.Contains("history.replaceState", ok);
        Assert.DoesNotContain("abc", ok.Split("\r\n\r\n", 2)[1]);

        Assert.True(Wait(() => !IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port)));
        await Assert.ThrowsAnyAsync<SocketException>(async () =>
        {
            using var c = new TcpClient();
            await c.ConnectAsync(IPAddress.Loopback, port);
        });
    }

    private static async Task<string> Get(int port, string target)
    {
        using var c = new TcpClient();
        await c.ConnectAsync(IPAddress.Loopback, port);
        var stream = c.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"GET {target} HTTP/1.1\r\nHost: 127.0.0.1:{port}\r\nConnection: close\r\n\r\n"));
        using var ms = new MemoryStream();
        await stream.CopyToAsync(ms);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    [Fact]
    public void The_four_pages_say_what_the_brief_says()
    {
        Assert.Equal(("Sign-in cancelled", "You chose not to allow Accessible Trade Terminal. Nothing was changed. Start signing in from the app to try again."),
            LoopbackPages.Words(CallbackPage.Cancelled));
        Assert.Equal(("Sign-in did not finish", "Go back to the app and try again. If it keeps happening, use the code option."),
            LoopbackPages.Words(CallbackPage.DidNotFinish));
        Assert.Equal(("This sign-in link was already used", "Go back to the app."), LoopbackPages.Words(CallbackPage.AlreadyUsed));
        Assert.Contains("<title>Signed in - Accessible Trade Terminal</title>", LoopbackPages.Html(CallbackPage.SignedIn));
        Assert.Contains("lang=\"en\"", LoopbackPages.Html(CallbackPage.SignedIn));
    }
}
