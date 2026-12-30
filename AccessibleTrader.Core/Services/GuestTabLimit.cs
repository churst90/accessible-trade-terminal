using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// A guest on the hosted chart can have two chart tabs of their own (Cody 2026-12-29). Signed-in
    /// users and the download have no limit. The rule and its words, in one place.
    ///
    /// <para>
    /// Enforced by <see cref="WorkspaceStore"/> on <see cref="AddTabAction"/>, the one door every
    /// way of opening a tab goes through (Ctrl+T, the + button, Insert on the bar, the Go bar), so
    /// a new path cannot get round it. A tab opened for a shared chart's link or a helper's copy
    /// goes through <see cref="OpenLinkedTabAction"/> instead and neither counts nor is refused.
    /// A restored session or loaded workspace is trimmed by <see cref="WorkspaceInitializer"/>
    /// before it adds anything, so it says what it left out once, not one refusal per tab.
    /// </para>
    /// </summary>
    public static class GuestTabLimit
    {
        public const int MaxOwnTabs = 2;

        /// <summary>Said once when a guest asks for a third tab. Key fact first, for braille.</summary>
        public const string Refusal =
            "Guests can have two chart tabs. Sign in for more: open Settings with F12 and choose Sign in.";

        /// <summary>The visible note beside the + button at the limit; the + button's description says the same.</summary>
        public const string LimitReachedNote = "Guest limit reached. Press for how to sign in.";

        /// <summary>The + button's description while a slot is free: "Guest: 1 of 2 chart tabs".</summary>
        public static string CountNote(int own) => $"Guest: {own} of {MaxOwnTabs} chart tabs";

        /// <summary>
        /// What the + button's hidden description says: the note, then the shortcut. The
        /// description replaces the button's title hint for a screen reader, so the shortcut the
        /// title carried ("New tab (Alt+Shift+N)") is said here.
        /// </summary>
        public static string ButtonDescription(string note) => note.TrimEnd('.') + ". Alt+Shift+N";

        /// <summary>
        /// Said after a restore or a load left tabs out. Says only what is true: they were not
        /// opened. A guest's folder is cleared after a while, so nothing is promised about them later.
        /// </summary>
        public static string TrimmedNote(int opened, int notOpened) =>
            "Guests can have two chart tabs. " + (opened <= 0
                ? (notOpened == 1 ? "The tab was not opened." : $"The {Words(notOpened)} tabs were not opened.")
                : $"Opened the first {Words(opened)}; "
                  + (notOpened == 1 ? "one other was not opened." : $"{Words(notOpened)} others were not opened."));

        private static string Words(int n) => n switch
        {
            1 => "one", 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six",
            7 => "seven", 8 => "eight", 9 => "nine", 10 => "ten", _ => n.ToString(),
        };

        /// <summary>Tabs that count: the guest's own, shared or not. A followed or helper's tab is not.</summary>
        public static int OwnTabCount(WorkspaceState state)
        {
            int n = IsOwn(state.ActiveTabLink) ? 1 : 0;
            if (state.TabSnapshots != null)
                foreach (var t in state.TabSnapshots)
                    if (IsOwn(t.Link)) n++;
            return n;
        }

        private static bool IsOwn(TabLink? link) => link is null or { Role: TabLinkRole.SharedOwner };
    }

    /// <summary>
    /// Opens a tab for something that is not the visitor's own chart: a shared chart's link, a
    /// helper's copy of the other person's tab, the blank tab a taken-down share leaves. It does
    /// what <see cref="AddTabAction"/> does and is not held to <see cref="GuestTabLimit"/>.
    /// </summary>
    public sealed record OpenLinkedTabAction : WorkspaceAction;
}
