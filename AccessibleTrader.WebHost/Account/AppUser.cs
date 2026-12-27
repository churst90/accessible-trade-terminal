using Microsoft.AspNetCore.Identity;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// The hosted-multi-user account. Extends ASP.NET Core Identity's user with the
    /// account fields the product needs. Persisted in <see cref="AuthDbContext"/>
    /// (auth.db). Only used when accounts are enabled (Accounts:Enabled = true) — the
    /// local/demo WebHost modes and the MAUI head never touch this.
    /// </summary>
    public class AppUser : IdentityUser
    {
        /// <summary>When the account was created (UTC).</summary>
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>Last sign-in (UTC), for housekeeping / inactive-account cleanup.</summary>
        public DateTime? LastSeenUtc { get; set; }

        /// <summary>
        /// Feature tier: "free" | "supporter" | … . Gates premium built-in indicators
        /// and history depth per docs/archive/HOSTED_ACCOUNTS_STRATEGY.md. Defaults to free.
        /// </summary>
        public string Tier { get; set; } = "free";

        /// <summary>
        /// Public name on the leaderboard. Never an email address, and never required:
        /// null/empty means the account has no display name. Unique regardless of case
        /// (the SQLite column uses COLLATE NOCASE, with a partial unique index that
        /// ignores NULLs).
        /// </summary>
        public string? DisplayName { get; set; }

        /// <summary>
        /// Whether this account has chosen to appear on the public leaderboard.
        /// Defaults to false: nobody appears without choosing to. Turning it on
        /// requires a <see cref="DisplayName"/>; clearing the display name clears this.
        /// </summary>
        public bool LeaderboardOptIn { get; set; }

        /// <summary>
        /// The markets this account follows and its morning email choices, as JSON
        /// (<see cref="AccessibleTrader.Core.Services.MarketsBrief.MarketsPreferences"/>). Null until
        /// the first choice: read as the defaults, which send no email.
        /// </summary>
        public string? MarketsPreferences { get; set; }
    }
}
