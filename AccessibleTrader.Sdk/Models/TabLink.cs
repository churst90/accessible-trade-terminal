namespace AccessibleTrader.Sdk.Models
{
    /// <summary>What a linked tab is to the person looking at it.</summary>
    public enum TabLinkRole
    {
        /// <summary>The owner's own tab, shared under a link: what they commit reaches viewers.</summary>
        SharedOwner,
        /// <summary>Someone else's shared tab, followed read only.</summary>
        SharedViewer,
        /// <summary>A helper's copy of the chart of the person they are helping; what the helper
        /// commits on it reaches that person's chart, and theirs comes back.</summary>
        RemoteHelper,
    }

    /// <summary>
    /// Marks a tab as shared, followed or remote (docs/SHARED_CHARTS_DESIGN.md). Carried on the
    /// live state and on <see cref="TabSnapshot"/>, so it travels with its tab through switching
    /// and closing; a new tab has none. <paramref name="Key"/> is the share id or the remote
    /// session; <paramref name="PersonName"/> is whose chart it is, said in the tab's name (empty
    /// on the owner's own tab).
    /// </summary>
    public sealed record TabLink(TabLinkRole Role, string Key, string PersonName);
}
