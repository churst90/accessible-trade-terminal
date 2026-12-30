using System.Security.Cryptography;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// Single sign-on with the central account system at codyhurst.com, from the <c>Sso:*</c>
    /// settings. <b>Off unless <c>Sso:TerminalSecret</c> is set</b> (and then only on the hosted
    /// head, because only <see cref="AccountsServiceExtensions.AddHostedAccounts"/> reads it): a
    /// self-hosted server that turned accounts on keeps its own login pages and an upgrade must
    /// not change that.
    ///
    /// <para>
    /// The secret is the base64 of 32 random bytes shared with the PHP side, which signs a
    /// short-lived token that <see cref="SsoTokenValidator"/> checks. A secret that is set but is
    /// not valid base64 fails the boot rather than quietly falling back to password login, so a
    /// typo in the env file is noticed at deploy time and not by the first user.
    /// </para>
    /// </summary>
    public sealed class SsoOptions
    {
        public const string LoginProvider = "codyhurst";
        public const string LoginProviderDisplayName = "Cody Hurst account";

        public byte[]? Key { get; init; }
        public bool Enabled => Key != null;

        public string Issuer { get; init; } = "https://codyhurst.com";
        public string Audience { get; init; } = "terminal";
        public string LoginUrl { get; init; } = "https://codyhurst.com/account/sso/terminal";
        public string RegisterUrl { get; init; } = "https://codyhurst.com/account/register";
        public string LogoutUrl { get; init; } = "https://codyhurst.com/account/logout";
        public string AccountUrl { get; init; } = "https://codyhurst.com/account/";

        /// <summary>
        /// Where the account is deleted. The terminal account and the codyhurst.com account are one
        /// account, so the terminal sends people here instead of deleting its half alone; this site
        /// then calls <see cref="SsoEndpoints.AccountDeletedPath"/> to have the terminal's half removed.
        /// </summary>
        public string DeleteUrl { get; init; } = "https://codyhurst.com/account/delete";

        /// <summary>The terminal's own public address, which the central pages send people back to.</summary>
        public string TerminalUrl { get; init; } = "https://trade.codyhurst.com/terminal/";

        /// <summary>
        /// How long a terminal session lasts before the visitor is silently sent back through
        /// single sign-on. Absolute, not sliding, so a ban on the central side bites within hours.
        /// </summary>
        public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);

        public static SsoOptions From(IConfiguration config)
        {
            string? secret = config["Sso:TerminalSecret"];
            byte[]? key = null;
            if (!string.IsNullOrWhiteSpace(secret))
            {
                var buffer = new byte[secret.Length];
                if (!Convert.TryFromBase64String(secret.Trim(), buffer, out int written) || written < 16)
                    throw new InvalidOperationException(
                        "Sso:TerminalSecret is set but is not the base64 of at least 16 bytes.");
                key = buffer.AsSpan(0, written).ToArray();
            }

            string Pick(string name, string fallback)
                => string.IsNullOrWhiteSpace(config["Sso:" + name]) ? fallback : config["Sso:" + name]!.Trim();

            var d = new SsoOptions();
            return new SsoOptions
            {
                Key = key,
                Issuer = Pick("Issuer", d.Issuer),
                LoginUrl = Pick("LoginUrl", d.LoginUrl),
                RegisterUrl = Pick("RegisterUrl", d.RegisterUrl),
                LogoutUrl = Pick("LogoutUrl", d.LogoutUrl),
                AccountUrl = Pick("AccountUrl", d.AccountUrl),
                DeleteUrl = Pick("DeleteUrl", d.DeleteUrl),
                TerminalUrl = Pick("TerminalUrl", d.TerminalUrl),
            };
        }

        /// <summary>
        /// The central login address that returns the visitor to <paramref name="returnPath"/>, with
        /// why they were sent (<see cref="GuestFullReason"/>) when there is a reason to say.
        /// </summary>
        public string LoginRedirect(string returnPath, string? reason = null)
            => Join(LoginUrl) + "return_to=" + Uri.EscapeDataString(returnPath)
                + (reason == null ? "" : "&reason=" + Uri.EscapeDataString(reason));

        /// <summary>The guest places were full: the central sign-in says so (codyhurst.com, cody-79).</summary>
        public const string GuestFullReason = "guest-full";

        /// <summary>Three guests were already using the chart from the visitor's network: the central sign-in says so.</summary>
        public const string GuestNetworkReason = "guest-network";

        /// <summary>The central delete page, which returns the visitor to the terminal's account page.</summary>
        public string DeleteRedirect()
            => Join(DeleteUrl) + "return_to=" + Uri.EscapeDataString(TerminalUrl.TrimEnd('/') + "/account/manage");

        public string RegisterRedirect()
            => Join(RegisterUrl) + "return_to=" + Uri.EscapeDataString(TerminalUrl);

        public string LogoutRedirect()
            => Join(LogoutUrl) + "return_to=" + Uri.EscapeDataString(TerminalUrl);

        private static string Join(string url) => url + (url.Contains('?') ? "&" : "?");
    }
}
