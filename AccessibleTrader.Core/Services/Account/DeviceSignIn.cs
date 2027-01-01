using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;

namespace AccessibleTrader.Core.Services.Account;

public enum AccountPhase { SignedOut, WaitingForBrowser, ShowingCode, SignedIn }

public enum SignInMethod { Browser, Code }

/// <summary>What just happened, so the Settings tab can decide where focus goes.</summary>
public enum AccountChange
{
    /// <summary>A sign-in began (the browser was asked for, or a code is on screen).</summary>
    Started,
    /// <summary>It finished: the app is signed in.</summary>
    SignedIn,
    /// <summary>It was stopped by the user (Cancel, Escape, closing Settings).</summary>
    Cancelled,
    /// <summary>The app signed itself out on request.</summary>
    SignedOut,
    /// <summary>A sign-in ended with a message in <see cref="DeviceSignIn.Error"/>.</summary>
    Failed,
    /// <summary>The website ended this device's sign-in; the message is in <see cref="DeviceSignIn.Error"/>.</summary>
    Revoked,
}

/// <summary>Why <see cref="DeviceSignIn.Error"/> is set; the tab uses it to choose where focus returns.</summary>
public enum AccountError { None, NoNetwork, Denied, Refused, BrowserFailed, TimedOut, Revoked }

/// <summary>
/// The desktop's half of signing in to the website's account (docs of the sharing plan, step 1).
/// Two ways in: the browser flow (RFC 8252: authorization code, PKCE S256, a loopback redirect to
/// this computer) and the code flow (RFC 8628: the app shows a short code, the person types it on
/// the website, the app polls). Afterwards the app holds a refresh token, in
/// <see cref="ISecureStorageService"/> and nowhere else, and trades it for 10-minute access tokens
/// kept in memory only.
///
/// <para>
/// Staying signed in: a network failure never signs the app out. Only the website saying
/// <c>invalid_grant</c> (the device was signed out there, or the password changed, or 90 idle days)
/// does, and the app says so. Everything the person hears goes out once, on the Interface channel,
/// from here; the Settings tab only draws and moves focus. Secrets (codes, verifier, tokens) are
/// never spoken, never logged and never put in a message.
/// </para>
/// </summary>
public sealed class DeviceSignIn : IDisposable
{
    public const string RefreshTokenKey = "account.refresh-token";
    public const string DeviceIdKey = "account.device-id";
    public const string SiteKey = "account.site";
    public const string DisplayNameKey = "account.display-name";

    public const string MsgOpening = "Opening your browser to sign in.";
    public const string MsgCancelled = "Sign-in cancelled.";
    public const string MsgTimedOut = "Sign-in timed out. Try again, or use a code.";
    public const string MsgSignedOut = "Signed out.";
    public const string MsgNoNetwork = "Can't reach the website. Check your connection and try again.";
    public const string MsgDenied = "Sign-in was not allowed. Nothing was changed.";
    public const string MsgRefused = "The website refused the sign-in. Try again, or use a code.";
    public const string MsgBrowserFailed = "Could not open your browser. Use Sign in with a code instead.";
    public const string MsgRevoked = "You were signed out on the website. Sign in again in Settings, Account.";

    /// <summary>How long the app waits for the browser to come back (plan: 10 minutes).</summary>
    public static readonly TimeSpan BrowserWait = TimeSpan.FromMinutes(10);

    private readonly Uri _site;
    private readonly HttpClient _http;
    private readonly ISecureStorageService _secrets;
    private readonly IEventBus? _bus;
    private readonly List<Speaker> _speakers = new();
    private Speaker? _active;
    private readonly IBrowserOpener _opener;
    private readonly ILoopbackReceiver _receiver;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<DateTimeOffset> _now;
    private readonly string _deviceName;
    private readonly string _platform;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly object _gate = new();

    private AccountPhase _phase = AccountPhase.SignedOut;
    private CancellationTokenSource? _flow;
    private ILoopbackListener? _listener;
    private bool _starting;
    private string? _accessToken;
    private DateTimeOffset _accessExpires;

    public DeviceSignIn(
        Uri site, HttpClient http, ISecureStorageService secrets, IEventBus? bus,
        IBrowserOpener opener, ILoopbackReceiver receiver,
        Func<TimeSpan, CancellationToken, Task>? delay = null, Func<DateTimeOffset>? now = null,
        string? deviceName = null, string? platform = null)
    {
        if (!AccountSite.IsAcceptable(site)) throw new ArgumentException("The sign-in address must be https.", nameof(site));
        _site = site;
        _http = http;
        _secrets = secrets;
        _bus = bus;
        _opener = opener;
        _receiver = receiver;
        _delay = delay ?? ((span, ct) => Task.Delay(span, ct));
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _deviceName = Clean(deviceName ?? SafeMachineName(), 60);
        _platform = Clean(platform ?? PlatformName(), 24);
    }

    /// <summary>Raised after any change; handlers must not assume a thread.</summary>
    public event Action<AccountChange>? Changed;

    public AccountPhase Phase { get { lock (_gate) return _phase; } }
    public bool IsWaiting => Phase is AccountPhase.WaitingForBrowser or AccountPhase.ShowingCode;
    public string? DisplayName { get; private set; }
    /// <summary>The code on screen as the website prints it, <c>BCDF-GHJK</c>; null unless <see cref="AccountPhase.ShowingCode"/>.</summary>
    public string? UserCode { get; private set; }
    public int CodeMinutes { get; private set; }
    public string? Error { get; private set; }
    public AccountError ErrorKind { get; private set; }
    /// <summary>The way the last sign-in was started, so the tab knows which button an error belongs to.</summary>
    public SignInMethod LastMethod { get; private set; }

    /// <summary><c>BCDF-GHJK</c> read letter by letter: <c>B C D F, G H J K</c>.</summary>
    public static string Spell(string code)
    {
        string letters = new(code.Where(char.IsLetterOrDigit).ToArray());
        if (letters.Length <= 4) return string.Join(' ', letters.ToUpperInvariant().ToCharArray());
        return string.Join(' ', letters[..4].ToUpperInvariant().ToCharArray()) + ", "
            + string.Join(' ', letters[4..].ToUpperInvariant().ToCharArray());
    }

    // ── Starting, from what was stored ─────────────────────────────────────────

    /// <summary>
    /// Reads what an earlier run stored. No network: a stored refresh token means signed in until the
    /// website says otherwise. Another site stored by an older build is ignored.
    /// </summary>
    public async Task RestoreAsync()
    {
        string? token = await _secrets.GetAsync(RefreshTokenKey).ConfigureAwait(false);
        string? site = await _secrets.GetAsync(SiteKey).ConfigureAwait(false);
        if (string.IsNullOrEmpty(token) || (site != null && !SameSite(site))) return;
        DisplayName = NullIfBlank(await _secrets.GetAsync(DisplayNameKey).ConfigureAwait(false));
        lock (_gate) { if (_phase == AccountPhase.SignedOut) _phase = AccountPhase.SignedIn; }
        Raise(AccountChange.SignedIn);
    }

    /// <summary>Forgets the last message (the tab shows it only until the next thing the person does).</summary>
    public void ClearError()
    {
        Error = null;
        ErrorKind = AccountError.None;
    }

    // ── Browser sign-in ────────────────────────────────────────────────────────

    public async Task StartBrowserAsync()
    {
        if (!TryBegin()) return;
        LastMethod = SignInMethod.Browser;
        ClearError();
        var cts = new CancellationTokenSource();
        var flow = cts;   // cts is cleared once the flow owns it; closures use flow
        try
        {
            string state = RandomUrlSafe(16);       // 128 bits
            string verifier = RandomUrlSafe(32);    // 256 bits
            ILoopbackListener listener;
            try { listener = _receiver.Listen(callback => OnCallbackAsync(callback, state, verifier, flow)); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Fail(AccountError.BrowserFailed, MsgBrowserFailed);
                return;
            }

            Uri address = AuthorizeAddress(listener.Port, state, Challenge(verifier));
            lock (_gate)
            {
                _flow = cts;
                _listener = listener;
                _phase = AccountPhase.WaitingForBrowser;
            }
            Speak(MsgOpening);
            Raise(AccountChange.Started);

            bool opened;
            try { opened = await _opener.OpenAsync(address).ConfigureAwait(false); }
            catch { opened = false; }
            if (!opened)
            {
                if (EndFlow(flow)) Fail(AccountError.BrowserFailed, MsgBrowserFailed);
                return;
            }
            _ = TimeoutAsync(flow, BrowserWait);
            cts = null;   // the flow now owns it
        }
        finally
        {
            lock (_gate) _starting = false;
            cts?.Dispose();
        }
    }

    private Uri AuthorizeAddress(int port, string state, string challenge) =>
        new(AccountSite.Endpoint(_site, "/device/authorize").AbsoluteUri
            + "?redirect_port=" + port
            + "&state=" + Uri.EscapeDataString(state)
            + "&code_challenge=" + Uri.EscapeDataString(challenge)
            + "&code_challenge_method=S256"
            + "&device_name=" + Uri.EscapeDataString(_deviceName)
            + "&platform=" + Uri.EscapeDataString(_platform));

    /// <summary>What the loopback listener hands over: the state is checked first, then the code is traded.</summary>
    private async Task<CallbackPage> OnCallbackAsync(LoopbackCallback cb, string state, string verifier, CancellationTokenSource flow)
    {
        // One callback only: whatever it says, the listener closes after it.
        if (flow.IsCancellationRequested) return CallbackPage.AlreadyUsed;
        if (!StateMatches(cb.State, state))
        {
            if (EndFlow(flow)) Fail(AccountError.Refused, MsgRefused);
            return CallbackPage.DidNotFinish;
        }
        if (cb.Error != null)
        {
            bool denied = cb.Error == "access_denied";
            if (EndFlow(flow)) Fail(denied ? AccountError.Denied : AccountError.Refused, denied ? MsgDenied : MsgRefused);
            return denied ? CallbackPage.Cancelled : CallbackPage.DidNotFinish;
        }
        if (string.IsNullOrEmpty(cb.Code))
        {
            if (EndFlow(flow)) Fail(AccountError.Refused, MsgRefused);
            return CallbackPage.DidNotFinish;
        }

        var result = await PostAsync("/api/device/token", flow.Token,
            ("grant_type", "authorization_code"), ("code", cb.Code), ("code_verifier", verifier)).ConfigureAwait(false);
        return await FinishGrantAsync(result, flow).ConfigureAwait(false)
            ? CallbackPage.SignedIn
            : CallbackPage.DidNotFinish;
    }

    /// <summary>Exactly the comparison that decides whether a callback is ours. Fixed-time, ordinal.</summary>
    internal static bool StateMatches(string? presented, string expected) =>
        presented != null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(presented), Encoding.UTF8.GetBytes(expected));

    // ── Code sign-in ───────────────────────────────────────────────────────────

    public async Task StartCodeAsync()
    {
        if (!TryBegin()) return;
        LastMethod = SignInMethod.Code;
        ClearError();
        var cts = new CancellationTokenSource();
        try
        {
            var start = await PostAsync("/api/device/code", cts.Token,
                ("device_name", _deviceName), ("platform", _platform)).ConfigureAwait(false);
            if (start.Outcome != Reply.Ok || start.Json is not { } j
                || Str(j, "device_code") is not { Length: > 0 } deviceCode
                || Str(j, "user_code") is not { Length: > 0 } userCode)
            {
                Fail(start.Outcome == Reply.NoNetwork ? AccountError.NoNetwork : AccountError.Refused,
                    start.Outcome == Reply.NoNetwork ? MsgNoNetwork : MsgRefused);
                return;
            }
            int lifetime = Int(j, "expires_in") is > 0 and var e ? e : 600;
            int interval = Int(j, "interval") is > 0 and var i ? i : 5;
            lock (_gate)
            {
                _flow = cts;
                _phase = AccountPhase.ShowingCode;
                UserCode = userCode;
                CodeMinutes = Math.Max(1, (lifetime + 30) / 60);
            }
            Speak($"Your code is {Spell(userCode)}. It lasts {CodeMinutes} {(CodeMinutes == 1 ? "minute" : "minutes")}.");
            Raise(AccountChange.Started);
            _ = PollAsync(cts, deviceCode, interval, TimeSpan.FromSeconds(lifetime));
            cts = null;
        }
        finally
        {
            lock (_gate) _starting = false;
            cts?.Dispose();
        }
    }

    private async Task PollAsync(CancellationTokenSource flow, string deviceCode, int intervalSeconds, TimeSpan lifetime)
    {
        var deadline = _now() + lifetime;
        try
        {
            while (true)
            {
                await _delay(TimeSpan.FromSeconds(intervalSeconds), flow.Token).ConfigureAwait(false);
                if (_now() >= deadline)
                {
                    if (EndFlow(flow)) Fail(AccountError.TimedOut, MsgTimedOut);
                    return;
                }
                var r = await PostAsync("/api/device/token", flow.Token,
                    ("grant_type", "urn:ietf:params:oauth:grant-type:device_code"), ("device_code", deviceCode)).ConfigureAwait(false);
                if (flow.IsCancellationRequested) return;
                switch (r.Outcome == Reply.Error ? r.ErrorName : null)
                {
                    case "authorization_pending": continue;
                    case "slow_down": intervalSeconds += 5; continue;
                    case "access_denied":
                        if (EndFlow(flow)) Fail(AccountError.Denied, MsgDenied);
                        return;
                    case "expired_token":
                        if (EndFlow(flow)) Fail(AccountError.TimedOut, MsgTimedOut);
                        return;
                }
                if (r.Outcome == Reply.NoNetwork) continue;   // a blip: ask again at the next tick
                if (r.Outcome == Reply.Error && r.ErrorName == "temporarily_unavailable") continue;
                await FinishGrantAsync(r, flow).ConfigureAwait(false);
                return;
            }
        }
        catch (OperationCanceledException) { }
    }

    // ── The ends of a flow ─────────────────────────────────────────────────────

    /// <summary>
    /// Takes the tokens of a granted sign-in. If the person cancelled while the answer was on its
    /// way, the new device is signed straight back out: nothing signs in after a Cancel.
    /// </summary>
    private async Task<bool> FinishGrantAsync(Answer r, CancellationTokenSource flow)
    {
        if (r.Outcome != Reply.Ok || r.Json is not { } j
            || Str(j, "refresh_token") is not { Length: > 0 } refresh
            || Str(j, "access_token") is not { Length: > 0 } access)
        {
            if (EndFlow(flow))
            {
                if (r.Outcome == Reply.NoNetwork) Fail(AccountError.NoNetwork, MsgNoNetwork);
                else if (r.Outcome == Reply.Error && r.ErrorName == "access_denied") Fail(AccountError.Denied, MsgDenied);
                else Fail(AccountError.Refused, MsgRefused);
            }
            return false;
        }

        if (flow.IsCancellationRequested)
        {
            await RevokeQuietlyAsync(refresh).ConfigureAwait(false);
            return false;
        }

        string? name = NullIfBlank(Str(j, "display_name"));
        try
        {
            await Store(refresh, Str(j, "device_id"), name).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await RevokeQuietlyAsync(refresh).ConfigureAwait(false);
            if (EndFlow(flow)) Fail(AccountError.Refused, "Could not save your sign-in on this computer. Nothing was changed.");
            return false;
        }

        // Cancel can land while storing; it wins.
        lock (_gate)
        {
            if (flow.IsCancellationRequested || !ReferenceEquals(_flow, flow))
            {
                _ = RevokeQuietlyAsync(refresh);
                _ = ForgetStoredAsync();
                return false;
            }
            _flow = null;
            _phase = AccountPhase.SignedIn;
            UserCode = null;
            DisplayName = name;
            SetAccess(access, Int(j, "expires_in"));
        }
        DisposeFlow(flow, listener: true);
        Speak(name == null ? "Signed in." : $"Signed in as {name}.");
        Raise(AccountChange.SignedIn);
        return true;
    }

    private async Task Store(string refresh, string? deviceId, string? name)
    {
        await _secrets.SetAsync(RefreshTokenKey, refresh).ConfigureAwait(false);
        await _secrets.SetAsync(DeviceIdKey, deviceId ?? "").ConfigureAwait(false);
        await _secrets.SetAsync(SiteKey, _site.AbsoluteUri.TrimEnd('/')).ConfigureAwait(false);
        await _secrets.SetAsync(DisplayNameKey, name ?? "").ConfigureAwait(false);
    }

    private async Task ForgetStoredAsync()
    {
        foreach (string key in new[] { RefreshTokenKey, DeviceIdKey, SiteKey, DisplayNameKey })
        {
            try { _secrets.Remove(key); } catch { }
        }
        await Task.CompletedTask.ConfigureAwait(false);
    }

    private async Task TimeoutAsync(CancellationTokenSource flow, TimeSpan wait)
    {
        try
        {
            await _delay(wait, flow.Token).ConfigureAwait(false);
            if (EndFlow(flow)) Fail(AccountError.TimedOut, MsgTimedOut);
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// Ends <paramref name="flow"/> if it is still the live one: back to signed out, listener closed,
    /// verifier and state dropped with it. False when something else already ended it.
    /// </summary>
    private bool EndFlow(CancellationTokenSource flow)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_flow, flow) && _phase != AccountPhase.SignedOut) return false;
            if (_phase is AccountPhase.SignedIn) return false;
            _flow = null;
            _phase = AccountPhase.SignedOut;
            UserCode = null;
        }
        DisposeFlow(flow, listener: true);
        return true;
    }

    private void DisposeFlow(CancellationTokenSource flow, bool listener)
    {
        ILoopbackListener? l;
        lock (_gate) { l = listener ? _listener : null; if (listener) _listener = null; }
        try { flow.Cancel(); } catch (ObjectDisposedException) { }
        try { l?.Dispose(); } catch { }
    }

    /// <summary>Stops a sign-in that is waiting: Cancel, the first Escape, and closing Settings. Says "Sign-in cancelled." once.</summary>
    public bool Cancel()
    {
        CancellationTokenSource? flow;
        lock (_gate)
        {
            if (_phase is not (AccountPhase.WaitingForBrowser or AccountPhase.ShowingCode)) return false;
            flow = _flow;
            _flow = null;
            _phase = AccountPhase.SignedOut;
            UserCode = null;
        }
        if (flow != null) DisposeFlow(flow, listener: true);
        ClearError();
        Speak(MsgCancelled);
        Raise(AccountChange.Cancelled);
        return true;
    }

    // ── Signed in ──────────────────────────────────────────────────────────────

    /// <summary>
    /// Signs this device out: tells the website (best effort), forgets the tokens, says "Signed out."
    /// If the website cannot be reached the device stays listed on the account page until it is signed
    /// out there or is idle for 90 days.
    /// </summary>
    public async Task SignOutAsync()
    {
        string? refresh;
        lock (_gate)
        {
            if (_phase != AccountPhase.SignedIn) return;
            _phase = AccountPhase.SignedOut;
        }
        refresh = await _secrets.GetAsync(RefreshTokenKey).ConfigureAwait(false);
        _accessToken = null;
        DisplayName = null;
        ClearError();
        await ForgetStoredAsync().ConfigureAwait(false);
        if (!string.IsNullOrEmpty(refresh)) await RevokeQuietlyAsync(refresh).ConfigureAwait(false);
        Speak(MsgSignedOut);
        Raise(AccountChange.SignedOut);
    }

    /// <summary>
    /// A current access token, refreshing it when needed (the refresh token rotates on every use and the
    /// new one is stored before anything else happens). Null when there is none: signed out, or the website
    /// cannot be reached right now (still signed in), or the website ended the sign-in (now signed out,
    /// with <see cref="MsgRevoked"/>).
    /// </summary>
    public async Task<string?> GetAccessTokenAsync(CancellationToken ct = default)
    {
        if (Phase != AccountPhase.SignedIn) return null;
        await _refreshGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_accessToken != null && _now() < _accessExpires - TimeSpan.FromSeconds(30)) return _accessToken;
            string? refresh = await _secrets.GetAsync(RefreshTokenKey).ConfigureAwait(false);
            if (string.IsNullOrEmpty(refresh)) { await SignedOutByWebsiteAsync().ConfigureAwait(false); return null; }

            var r = await PostAsync("/api/device/token", ct, ("grant_type", "refresh_token"), ("refresh_token", refresh)).ConfigureAwait(false);
            if (r.Outcome == Reply.Error && r.ErrorName == "invalid_grant")
            {
                await SignedOutByWebsiteAsync().ConfigureAwait(false);
                return null;
            }
            if (r.Outcome != Reply.Ok || r.Json is not { } j
                || Str(j, "refresh_token") is not { Length: > 0 } next || Str(j, "access_token") is not { Length: > 0 } access)
                return null;   // network trouble or a hiccup: still signed in

            await _secrets.SetAsync(RefreshTokenKey, next).ConfigureAwait(false);
            if (NullIfBlank(Str(j, "display_name")) is { } n && n != DisplayName)
            {
                DisplayName = n;
                await _secrets.SetAsync(DisplayNameKey, n).ConfigureAwait(false);
            }
            SetAccess(access, Int(j, "expires_in"));
            return access;
        }
        finally { _refreshGate.Release(); }
    }

    private async Task SignedOutByWebsiteAsync()
    {
        lock (_gate) { if (_phase != AccountPhase.SignedIn) return; _phase = AccountPhase.SignedOut; }
        _accessToken = null;
        DisplayName = null;
        await ForgetStoredAsync().ConfigureAwait(false);
        Error = MsgRevoked;
        ErrorKind = AccountError.Revoked;
        Speak(MsgRevoked);
        Raise(AccountChange.Revoked);
    }

    // ── Plumbing ───────────────────────────────────────────────────────────────

    private bool TryBegin()
    {
        lock (_gate)
        {
            if (_phase != AccountPhase.SignedOut || _starting) return false;
            _starting = true;
            return true;
        }
    }

    private void Fail(AccountError kind, string message)
    {
        Error = message;
        ErrorKind = kind;
        Speak(message);
        Raise(AccountChange.Failed);
    }

    private void SetAccess(string token, int? expiresIn)
    {
        _accessToken = token;
        _accessExpires = _now() + TimeSpan.FromSeconds(expiresIn is > 0 ? expiresIn.Value : 600);
    }

    /// <summary>
    /// True when this instance speaks straight onto one event bus (the desktop head, which has a single
    /// bus). On the WebHost the bus is per browser window and this object is one per machine, so it is
    /// built without a bus and each window attaches a <see cref="Speaker"/> that puts the line on its own bus.
    /// </summary>
    public bool SpeaksDirectly => _bus != null;

    /// <summary>
    /// A window's way of hearing this account. Rule: a line is delivered to ONE speaker so it is spoken
    /// once with two windows open. That is the window whose Settings last called <see cref="Speaker.Claim"/>
    /// (opening Settings or pressing one of the account buttons), or else the newest window attached.
    /// </summary>
    public sealed class Speaker : IDisposable
    {
        private readonly DeviceSignIn _owner;
        internal readonly Action<string> Say;
        internal Speaker(DeviceSignIn owner, Action<string> say) { _owner = owner; Say = say; }
        public void Claim() { lock (_owner._gate) _owner._active = this; }
        public void Dispose()
        {
            lock (_owner._gate)
            {
                _owner._speakers.Remove(this);
                if (ReferenceEquals(_owner._active, this)) _owner._active = null;
            }
        }
    }

    /// <summary>The address of the website this account is signed in to (the relay is found from it).</summary>
    public Uri Site => _site;

    /// <summary>
    /// Says a line that is not about signing in (the sharing service's "Sharing paused, reconnecting."),
    /// the same way account lines are said: on the desktop head's one bus, or to the one window that
    /// <see cref="Speaker.Claim"/>ed, or else the newest.
    /// </summary>
    public void Announce(string text) => Speak(text);

    public Speaker AttachSpeaker(Action<string> say)
    {
        var s = new Speaker(this, say);
        lock (_gate) _speakers.Add(s);
        return s;
    }

    private void Speak(string text)
    {
        if (_bus != null)
        {
            _bus.Publish(new FeedbackRequestEvent(FeedbackType.StateChange, text, Interrupt: false, Channel: SpeechChannel.Interface));
            return;
        }
        Speaker? target;
        lock (_gate) target = _active != null && _speakers.Contains(_active) ? _active : _speakers.LastOrDefault();
        try { target?.Say(text); }
        catch { /* a window that is going away must not break signing in */ }
    }

    private void Raise(AccountChange change)
    {
        try { Changed?.Invoke(change); }
        catch { /* a failing listener must not break signing in */ }
    }

    private enum Reply { Ok, NoNetwork, Error }

    private readonly record struct Answer(Reply Outcome, JsonElement? Json, string? ErrorName);

    /// <summary>
    /// One form POST. A network failure, a timeout, a server error or a reply that is not JSON all come
    /// back as <see cref="Reply.NoNetwork"/>: none of them says anything about whether the sign-in is valid.
    /// </summary>
    private async Task<Answer> PostAsync(string path, CancellationToken ct, params (string Key, string Value)[] form)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var content = new FormUrlEncodedContent(form.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)));
            using var resp = await _http.PostAsync(AccountSite.Endpoint(_site, path), content, timeout.Token).ConfigureAwait(false);
            if ((int)resp.StatusCode >= 500 || resp.StatusCode == HttpStatusCode.TooManyRequests)
                return new Answer(Reply.NoNetwork, null, null);
            string text = await resp.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return new Answer(Reply.NoNetwork, null, null);
            var root = doc.RootElement.Clone();
            if (resp.IsSuccessStatusCode) return new Answer(Reply.Ok, root, null);
            return new Answer(Reply.Error, null, Str(root, "error") ?? "invalid_request");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            return new Answer(Reply.NoNetwork, null, null);
        }
    }

    private async Task RevokeQuietlyAsync(string refresh)
    {
        try { await PostAsync("/api/device/revoke", CancellationToken.None, ("token", refresh)).ConfigureAwait(false); }
        catch { }
    }

    private bool SameSite(string stored) =>
        string.Equals(stored.TrimEnd('/'), _site.AbsoluteUri.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

    internal static string Challenge(string verifier) =>
        Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    private static string RandomUrlSafe(int bytes) => Base64Url(RandomNumberGenerator.GetBytes(bytes));

    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out int v) ? v : null;

    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static string Clean(string value, int max)
    {
        var sb = new StringBuilder();
        foreach (char c in value) if (!char.IsControl(c)) sb.Append(c);
        string s = sb.ToString().Trim();
        if (s.Length > max) s = s[..max].TrimEnd();
        return s.Length == 0 ? "This computer" : s;
    }

    private static string SafeMachineName()
    {
        try { return Environment.MachineName; } catch { return "This computer"; }
    }

    private static string PlatformName() =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "Windows"
        : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "macOS"
        : RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? "Linux" : "Unknown";

    public void Dispose()
    {
        CancellationTokenSource? flow;
        lock (_gate) { flow = _flow; _flow = null; if (_phase is AccountPhase.WaitingForBrowser or AccountPhase.ShowingCode) _phase = AccountPhase.SignedOut; }
        if (flow != null) DisposeFlow(flow, listener: true);
        _refreshGate.Dispose();
    }
}
