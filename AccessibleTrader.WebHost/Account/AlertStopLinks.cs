using Microsoft.AspNetCore.DataProtection;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// The "stop this alert" link in an away-alert email: a signed, time-limited token naming one
    /// alert of one account, so the person can turn off a noisy alert from their phone without
    /// signing in. It can do nothing but switch that one alert off, and only for 30 days.
    ///
    /// <para>
    /// The page that reads it (<c>/account/stopalert</c>) asks before acting, the same rule as
    /// the confirmation link: a mail scanner fetching the link must not switch anything off.
    /// </para>
    /// </summary>
    public sealed class AlertStopLinks
    {
        public const string PagePath = "/account/stopalert";
        public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

        private readonly ITimeLimitedDataProtector _protector;
        private readonly IConfiguration _config;

        public AlertStopLinks(IDataProtectionProvider protection, IConfiguration config)
        {
            _protector = protection.CreateProtector("att.alert-stop.v1").ToTimeLimitedDataProtector();
            _config = config;
        }

        public string LinkFor(string userKey, string alertId) =>
            $"{AccountLinks.PublicBaseUrl(_config)}{PagePath}?t={Uri.EscapeDataString(Token(userKey, alertId))}";

        internal string Token(string userKey, string alertId) =>
            _protector.Protect($"{userKey}\n{alertId}", Lifetime);

        /// <summary>The account and alert a token names, or null when it is forged, altered or expired.</summary>
        public (string UserKey, string AlertId)? Read(string? token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;
            try
            {
                var parts = _protector.Unprotect(token).Split('\n');
                return parts.Length == 2 && parts[0].Length > 0 && parts[1].Length > 0
                    ? (parts[0], parts[1])
                    : null;
            }
            catch (System.Security.Cryptography.CryptographicException) { return null; }
            catch (FormatException) { return null; }
        }
    }

    /// <summary>
    /// Who the website watches alerts for while they are away, and who it emails. One rule, used
    /// by the monitor and said in the alerts dialog, so the two cannot disagree.
    ///
    /// <para>
    /// Cody, 2026-12-29: "confirm email before creating alerts". Read as: alerts set in the
    /// browser work for everyone, guests included, while the page is open; the server keeps
    /// watching them after the browser closes, and emails them, only for an account whose
    /// address is confirmed. An unconfirmed address could be anybody's, and the site would be
    /// mailing a stranger on someone else's say-so.
    /// </para>
    /// </summary>
    public static class AwayAlertsEligibility
    {
        public const string NotSignedIn =
            "Sign in to keep your alerts working after you close the browser.";
        public const string NotConfirmed =
            "Confirm your email address on your account page to keep your alerts working after you close the browser.";
        public const string TurnedOff =
            "Watching your alerts after you close the browser is turned off in Delivery settings, under While you are away.";

        /// <summary>Null when the server watches this account's alerts; otherwise why not.</summary>
        public static string? WhyNot(AppUser? user, bool serverSideOn) =>
            user == null ? NotSignedIn
            : !user.EmailConfirmed ? NotConfirmed
            : !serverSideOn ? TurnedOff
            : null;
    }
}
