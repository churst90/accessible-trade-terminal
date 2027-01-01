using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Workspace;

/// <summary>A chart tab's spoken and shown name ("BTC/USD 1h on kraken"). One rule, so a panel that
/// names the charts a script is on says them the way the tab bar does.</summary>
public static class TabLabel
{
    public static string For(ChartIdentity identity)
    {
        if (string.IsNullOrEmpty(identity.Symbol)) return "New Tab";
        string symbol = SymbolShown(identity), provider = ProviderShown(identity);
        return provider.Length == 0 ? $"{symbol} {identity.Timeframe}" : $"{symbol} {identity.Timeframe} on {provider}";
    }

    /// <summary>The symbol as a person hears and reads it. A chart opened from a desktop share holds a
    /// key after its name ("BTCUSDT~Kraken~..."); only the name is ever said or shown.</summary>
    public static string SymbolShown(ChartIdentity identity) =>
        DemoPolicy.IsSharedFeed(identity.Provider) ? Sharing.Feed.SharedFeedStore.Shown(identity.Symbol) : identity.Symbol;

    /// <summary>The provider as a person hears and reads it. For a desktop share it is the owner's venue
    /// ("Kraken"), and nothing when the share names none: it is never "Shared chart".</summary>
    public static string ProviderShown(ChartIdentity identity) =>
        DemoPolicy.IsSharedFeed(identity.Provider) ? Sharing.Feed.SharedFeedStore.VenueOf(identity.Symbol) : (identity.Provider ?? "");

    /// <summary>"BTCUSDT on Kraken" or, with no venue, "BTCUSDT".</summary>
    public static string SymbolOnProvider(ChartIdentity identity)
    {
        string provider = ProviderShown(identity);
        return provider.Length == 0 ? SymbolShown(identity) : $"{SymbolShown(identity)} on {provider}";
    }

    /// <summary>The name with whose chart it is when the tab is linked: "BTCUSDT 1h on binance,
    /// Cody's chart, read only", "..., shared", "Sam's chart, remote". The link's part is what a
    /// screen reader says on switching to the tab, so it is never dropped.</summary>
    public static string For(ChartIdentity identity, TabLink? link) =>
        link is null ? For(identity) : $"{For(identity)}, {LinkSuffix(link)}";

    /// <summary>The words a linked tab's name ends with.</summary>
    public static string LinkSuffix(TabLink link) => link.Role switch
    {
        TabLinkRole.SharedOwner  => "shared",
        TabLinkRole.SharedViewer => $"{Possessive(link.PersonName)} chart, read only",
        TabLinkRole.RemoteHelper => $"{Possessive(link.PersonName)} chart, remote",
        _ => "",
    };

    /// <summary>
    /// The page title of a shared chart someone follows (shared charts piece 6, lead rule 1): whose
    /// it is first, "(shared)" after the chart, so a title read alone says it is not the reader's.
    /// The name is cut to 40 characters and has no control characters. "" around an own tab.
    /// </summary>
    public static (string Before, string After) SharedTitle(TabLink? link)
    {
        if (link is not { Role: TabLinkRole.SharedViewer }) return ("", "");
        string name = new string(link.PersonName.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length > 40) name = name[..40].TrimEnd();
        return (Possessive(name) + " ", " (shared)");
    }

    /// <summary>"Cody's", "James'" is not attempted: "James's" reads correctly aloud.</summary>
    public static string Possessive(string name) =>
        string.IsNullOrWhiteSpace(name) ? "Someone's" : name + "'s";
}
