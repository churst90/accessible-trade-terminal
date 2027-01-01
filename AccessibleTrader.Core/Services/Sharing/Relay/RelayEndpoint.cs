using AccessibleTrader.Core.Services.Account;

namespace AccessibleTrader.Core.Services.Sharing.Relay;

/// <summary>
/// Where the desktop app publishes a shared chart: the sharing service on the account site's own
/// address. The environment variable named by <see cref="EnvironmentName"/> can point the app
/// somewhere else (a test copy); it is honoured only for a secure address, or a plain one on this
/// computer, so it can never send a sign-in token across the network in the clear.
/// </summary>
public static class RelayEndpoint
{
    /// <summary>The environment variable that overrides the address.</summary>
    public const string EnvironmentName = "ACCESSIBLETRADER_RELAY_URL";

    public const string OwnerPath = "/relay/v1/owner";

    /// <summary>The address to connect to for <paramref name="site"/>, or the override when it is acceptable.</summary>
    public static Uri Resolve(Uri site, Func<string, string?>? environment = null)
    {
        string? over = (environment ?? Environment.GetEnvironmentVariable)(EnvironmentName);
        if (!string.IsNullOrWhiteSpace(over) && Uri.TryCreate(over.Trim(), UriKind.Absolute, out var given) && IsAcceptable(given))
            return given;
        var b = new UriBuilder(site) { Scheme = site.Scheme == Uri.UriSchemeHttps ? "wss" : "ws", Path = OwnerPath, Query = "" };
        return b.Uri;
    }

    /// <summary>Secure (wss), or plain ws to this computer only.</summary>
    public static bool IsAcceptable(Uri u) =>
        u.IsAbsoluteUri && string.IsNullOrEmpty(u.Query) && string.IsNullOrEmpty(u.Fragment)
        && (u.Scheme == "wss" || (u.Scheme == "ws" && (u.IsLoopback || u.Host == "localhost")));

    /// <summary>The address anyone opens a share at: the account site's terminal plus <c>/s/{id}</c>.</summary>
    public static string LinkFor(Uri site, string shareId) => site.AbsoluteUri.TrimEnd('/') + "/s/" + shareId;
}

/// <summary>What the sharing client needs of the account: whether someone is signed in, a token to prove it, a way to speak.</summary>
public interface IRelayAccount
{
    bool SignedIn { get; }
    string? DisplayName { get; }
    /// <summary>The account site (the share link and the relay address come from it).</summary>
    Uri Site { get; }
    Task<string?> GetAccessTokenAsync(CancellationToken ct);
    /// <summary>Says a line the way account lines are said (one window hears it, on the Interface channel).</summary>
    void Announce(string text);
    /// <summary>A window's way of being spoken to: lines go to one attached window (the one that last claimed).</summary>
    IRelaySpeaker AttachSpeaker(Action<string> say);
    /// <summary>Raised when the person signs in or out.</summary>
    event Action? Changed;
}

public interface IRelaySpeaker : IDisposable
{
    void Claim();
}

/// <summary><see cref="DeviceSignIn"/> as the sharing client's account.</summary>
public sealed class DeviceSignInRelayAccount : IRelayAccount, IDisposable
{
    private readonly DeviceSignIn _s;
    public DeviceSignInRelayAccount(DeviceSignIn s) { _s = s; _s.Changed += OnChanged; }
    public bool SignedIn => _s.Phase == AccountPhase.SignedIn;
    public string? DisplayName => _s.DisplayName;
    public Uri Site => _s.Site;
    public Task<string?> GetAccessTokenAsync(CancellationToken ct) => _s.GetAccessTokenAsync(ct);
    public void Announce(string text) => _s.Announce(text);
    public IRelaySpeaker AttachSpeaker(Action<string> say) => new Wrapped(_s.AttachSpeaker(say));
    private sealed class Wrapped(DeviceSignIn.Speaker s) : IRelaySpeaker
    {
        public void Claim() => s.Claim();
        public void Dispose() => s.Dispose();
    }
    public event Action? Changed;
    private void OnChanged(AccountChange _) => Changed?.Invoke();
    public void Dispose() => _s.Changed -= OnChanged;
}
