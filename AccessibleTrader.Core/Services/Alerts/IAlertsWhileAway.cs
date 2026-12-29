namespace AccessibleTrader.Core.Services.Alerts
{
    /// <summary>
    /// Whether the website keeps watching this person's alerts after their browser closes, and
    /// emails them. Registered on the website only; the desktop app has its own background
    /// monitor and no such service, so a null resolve means "not this kind of head".
    /// </summary>
    public interface IAlertsWhileAway
    {
        Task<AlertsWhileAwayStatus> StatusAsync();

        /// <summary>
        /// The reason alerts are not watched while away, the first time it is asked for in this
        /// session and null after: the alerts dialog adds it to "Alert added" once, not on every
        /// alert, so a guest is told once and then left to work.
        /// </summary>
        Task<string?> NoteOnceAsync();
    }

    /// <param name="WhyNot">Null when alerts are watched while away; otherwise the sentence saying why not.</param>
    /// <param name="Email">The address emails go to (null for a guest).</param>
    /// <param name="EmailsOn">The person's "email me" switch.</param>
    /// <param name="CanEmail">False when the site has no mail relay configured.</param>
    /// <param name="EmailsPerDay">The site's daily limit on these emails.</param>
    /// <param name="AccountReady">Signed in with a confirmed address: the "keep watching" switch is theirs to set.</param>
    /// <param name="WatchOn">The person's "keep watching my alerts after I close the browser" switch.</param>
    public sealed record AlertsWhileAwayStatus(string? WhyNot, string? Email, bool EmailsOn, bool CanEmail, int EmailsPerDay,
        bool AccountReady = false, bool WatchOn = true);
}
