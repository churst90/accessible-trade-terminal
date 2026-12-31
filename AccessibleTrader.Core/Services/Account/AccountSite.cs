namespace AccessibleTrader.Core.Services.Account;

/// <summary>
/// Where the desktop app signs in: the website's terminal address, the same site the updater uses
/// (<see cref="Updates.UpdateChecker.LatestUri"/>). Tests give <see cref="DeviceSignIn"/> their own
/// base, a loopback address of an in-process host; nothing else changes it, so no setting or
/// environment variable can send a refresh token somewhere else.
/// </summary>
public static class AccountSite
{
    /// <summary>The terminal's address on the website, with no trailing slash.</summary>
    public static readonly Uri Default = new("https://accessibletrader.com/terminal");

    /// <summary>What the Account tab shows as the place to type a code (plain text, never a link).</summary>
    public const string CodeAddress = "accessibletrader.com/terminal/device";

    /// <summary>
    /// A base is allowed when it is https, or plain http to this computer (a test host). Anything
    /// else would send tokens in the clear.
    /// </summary>
    public static bool IsAcceptable(Uri site) =>
        site.IsAbsoluteUri
        && string.IsNullOrEmpty(site.Query) && string.IsNullOrEmpty(site.Fragment)
        && (site.Scheme == Uri.UriSchemeHttps
            || (site.Scheme == Uri.UriSchemeHttp && (site.IsLoopback || site.Host == "localhost")));

    /// <summary>The address of <paramref name="path"/> (such as <c>/device/authorize</c>) under <paramref name="site"/>.</summary>
    public static Uri Endpoint(Uri site, string path) =>
        new(site.AbsoluteUri.TrimEnd('/') + path);
}
