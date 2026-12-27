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

        /// <summary>The sentence said at startup for a guest. One line; the details are in F12.</summary>
        public const string GuestStartupNotice =
            "Guest session. Your setup is kept until you close the browser. Press F12 for Settings to sign in.";

        /// <summary>
        /// True when <paramref name="services"/> holds a guest's session. False on every head that
        /// registers none, which is every head but the hosted one with guests on.
        /// </summary>
        public static bool IsGuestIn(System.IServiceProvider services) =>
            services.GetService(typeof(VisitorSession)) is VisitorSession { IsGuest: true };

        public void MarkGuest(bool announce)
        {
            IsGuest = true;
            AnnounceGuestSession = announce;
        }
    }
}
