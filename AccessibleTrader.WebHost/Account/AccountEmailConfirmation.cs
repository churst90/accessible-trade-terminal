using System.Collections.Concurrent;
using Microsoft.AspNetCore.Identity;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// Proving an account owns its email address, so the site can send mail to it unasked.
    ///
    /// <para>
    /// <b>Why this exists.</b> Sign-up never asked (<c>RequireConfirmedAccount = false</c>, "no
    /// transactional email wired yet"), and that was harmless while the site only mailed people
    /// who asked for a reset. Alerts while away change it: the server emails an account's address
    /// whenever an alert fires. Without proof of ownership anyone could sign up with a
    /// stranger's address, set alerts, and have this domain mail that stranger every day, which
    /// also costs the domain the relay's trust for every other email it sends. Cody, 2026-12-29:
    /// "confirm email before creating alerts". Sign-in still works unconfirmed; only the
    /// server's alert mail and alert watching wait for it.
    /// </para>
    ///
    /// <para>
    /// A link goes out at sign-up and on request from the account page, at most one per account
    /// per <see cref="Window"/> (in memory, like <see cref="PasswordResetEmailThrottle"/>: it
    /// stops the button being used to make the relay send on demand). Changing the address
    /// through <c>/account/confirmemail</c> confirms the new one too, because Identity's
    /// <c>ChangeEmailAsync</c> sets <c>EmailConfirmed</c>.
    /// </para>
    /// </summary>
    public sealed class AccountEmailConfirmation
    {
        public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

        /// <summary>Where the link lands, under the public base address.</summary>
        public const string PagePath = "/account/confirmaddress";

        private readonly IAccountEmailSender _email;
        private readonly IConfiguration _config;
        private readonly TimeProvider _time;
        private readonly ConcurrentDictionary<string, DateTimeOffset> _lastSent = new(StringComparer.Ordinal);

        public AccountEmailConfirmation(IAccountEmailSender email, IConfiguration config, TimeProvider time)
        {
            _email = email;
            _config = config;
            _time = time;
        }

        public enum Outcome { Sent, AlreadyConfirmed, TooSoon, NotSent }

        /// <summary>Whether the site can send mail at all; without it there is no link to send.</summary>
        public bool CanSend => _email.IsConfigured;

        public async Task<Outcome> SendLinkAsync(UserManager<AppUser> users, AppUser user, CancellationToken ct)
        {
            if (user.EmailConfirmed) return Outcome.AlreadyConfirmed;
            if (string.IsNullOrWhiteSpace(user.Email) || !_email.IsConfigured) return Outcome.NotSent;
            if (!TryBegin(user.Id)) return Outcome.TooSoon;

            var token = await users.GenerateEmailConfirmationTokenAsync(user);
            var link = AccountLinks.PublicBaseUrl(_config) + PagePath
                + $"?userId={Uri.EscapeDataString(user.Id)}"
                + $"&code={Uri.EscapeDataString(token)}";

            bool sent = await _email.SendAsync(
                user.Email!,
                "Confirm your Accessible Trader email address",
                "Open this link to confirm this is your email address:"
                + Environment.NewLine + link
                + Environment.NewLine + Environment.NewLine
                + "Once it is confirmed, your alerts keep working after you close the browser, "
                + "and the site can email you when they fire.",
                ct);
            if (!sent) _lastSent.TryRemove(user.Id, out _);   // a failed send must not block a retry
            return sent ? Outcome.Sent : Outcome.NotSent;
        }

        private bool TryBegin(string userId)
        {
            var now = _time.GetUtcNow();
            bool allowed = false;
            _lastSent.AddOrUpdate(
                userId,
                _ => { allowed = true; return now; },
                (_, previous) =>
                {
                    if (now - previous < Window) return previous;
                    allowed = true;
                    return now;
                });
            return allowed;
        }
    }

    /// <summary>The site's public address, for links in mail. One definition, read by every page that mails one.</summary>
    public static class AccountLinks
    {
        public static string PublicBaseUrl(IConfiguration config) =>
            (config["Accounts:PublicBaseUrl"] ?? "https://accessibletrader.com/terminal").TrimEnd('/');
    }
}
