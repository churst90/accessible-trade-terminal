namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// Who is at this browser tab, as far as the page needs to know: a signed-in user or a guest.
    ///
    /// <para>
    /// Scoped, one per circuit, and registered only on the hosted web head; the components look it
    /// up optionally, so a head that has no guests (desktop, the local terminal) carries nothing.
    /// <see cref="DemoPolicy"/> cannot answer this: it is one object for the whole process, and on
    /// the hosted head guests and signed-in users share that process.
    /// </para>
    ///
    /// <para>
    /// Set once, when the circuit opens and before the first render, by the web head's circuit
    /// handler. A guest's settings, workspaces and paper trades live in a folder tied to a
    /// browser-session cookie, so they last until the browser is closed and are never kept.
    /// </para>
    /// </summary>
    public sealed class VisitorSession
    {
        /// <summary>True for a visitor who is not signed in, on a server that lets guests in.</summary>
        public bool IsGuest { get; private set; }

        /// <summary>
        /// True when this is the first tab of the guest's browser session, so the startup
        /// notice is said once and not again on every reload.
        /// </summary>
        public bool AnnounceGuestSession { get; private set; }

        /// <summary>How long a guest's folder outlives the last tab, from <c>Accounts:GuestIdleHours</c>.</summary>
        public double IdleHours { get; private set; } = DefaultIdleHours;

        /// <summary>The hosted head's default for <c>Accounts:GuestIdleHours</c>.</summary>
        public const double DefaultIdleHours = 2;

        /// <summary>The sentence said at startup for this guest. One line; the details are in F12.</summary>
        public string StartupNotice => StartupNoticeFor(IdleHours);

        /// <summary>The footer's line for this guest; the same facts in the same order as the notice.</summary>
        public string FooterNotice => FooterNoticeFor(IdleHours);

        /// <summary>
        /// What happens to a guest's setup, said and shown in one wording (accessibility lead
        /// 2026-12-26). The cookie ends with the browser, and a folder with no tab open is
        /// cleared after the idle limit even while the browser stays open, so "until you close
        /// the browser" alone promised too much.
        /// </summary>
        public static string KeptClause(double idleHours) =>
            "your setup is kept until you close the browser, or " + IdleClause(idleHours);

        public static string StartupNoticeFor(double idleHours) =>
            "Guest session. Y" + KeptClause(idleHours)[1..] + ". Press F12 for Settings to sign in.";

        public static string FooterNoticeFor(double idleHours) =>
            "Guest session: " + KeptClause(idleHours) + ". Trading carries risk.";

        private static string IdleClause(double hours)
        {
            int minutes = (int)Math.Round(Math.Max(0, hours) * 60);
            if (minutes == 0) return "until no tab is open";
            string span = minutes % 60 == 0
                ? (minutes == 60 ? "1 hour" : $"{minutes / 60} hours")
                : minutes == 1 ? "1 minute" : $"{minutes} minutes";
            return $"after {span} with no tab open";
        }

        /// <summary>
        /// True when <paramref name="services"/> holds a guest's session. False on every head that
        /// registers none, which is every head but the hosted one with guests on.
        /// </summary>
        public static bool IsGuestIn(System.IServiceProvider services) =>
            services.GetService(typeof(VisitorSession)) is VisitorSession { IsGuest: true };

        public void MarkGuest(bool announce, double idleHours = DefaultIdleHours)
        {
            IsGuest = true;
            AnnounceGuestSession = announce;
            IdleHours = idleHours;
        }
    }
}
