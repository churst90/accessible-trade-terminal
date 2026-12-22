using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Workspace;

/// <summary>A chart tab's spoken and shown name ("BTC/USD 1h on kraken"). One rule, so a panel that
/// names the charts a script is on says them the way the tab bar does.</summary>
public static class TabLabel
{
    public static string For(ChartIdentity identity) =>
        string.IsNullOrEmpty(identity.Symbol)   ? "New Tab" :
        string.IsNullOrEmpty(identity.Provider) ? $"{identity.Symbol} {identity.Timeframe}" :
        $"{identity.Symbol} {identity.Timeframe} on {identity.Provider}";
}
