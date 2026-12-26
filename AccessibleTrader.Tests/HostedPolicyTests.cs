using AccessibleTrader.Core.Services;

namespace AccessibleTrader.Tests;

/// <summary>
/// Pins the host policy: Full restricts nothing, Hosted (--accounts) curates DATA (providers,
/// markets, live streams) but keeps the full breadth of the app. The old public demo head is
/// gone (2026-12-26); <see cref="DemoPolicy"/> keeps its name but knows only Full and Hosted.
/// </summary>
public class HostedPolicyTests
{
    private static readonly DemoPolicy Full = new(HostMode.Full);
    private static readonly DemoPolicy Hosted = new(HostMode.Hosted);

    [Fact]
    public void Full_EverythingIsAllowed()
    {
        Assert.True(Full.IsProviderAllowed("Binance"));
        Assert.True(Full.AllowsLiveStream("Twelve Data"));
        Assert.True(Full.AllowTrading && Full.AllowCustomScripts && Full.AllowSettingsModal);
    }

    [Fact]
    public void TheBottomLineIsTheSameEverywhere()
    {
        Assert.Equal("Accessible Trade Terminal © 2026. Trading carries risk.", Full.FooterText);
        Assert.Equal(Full.FooterText, Hosted.FooterText);
    }

    [Fact]
    public void TheAppFooterSaysThePolicysLine()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.File.Exists(System.IO.Path.Combine(dir.FullName, "AccessibleTrader.slnx")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        string layout = System.IO.File.ReadAllText(System.IO.Path.Combine(
            dir!.FullName, "AccessibleTrader.BlazorClient.Components", "Layout", "MainLayout.razor"));
        Assert.Contains("<span>@Demo.FooterText</span>", layout);
    }

    [Theory]
    [InlineData(HostMode.Full, false)]
    [InlineData(HostMode.Hosted, true)]
    public void RestrictsData_TrueForServerKeyedBuilds(HostMode mode, bool restricts)
    {
        Assert.Equal(restricts, new DemoPolicy(mode).RestrictsData);
    }

    [Fact]
    public void Hosted_OffersEveryProviderThatNeedsNoUserKey()
    {
        Assert.True(Hosted.IsProviderAllowed("Bitstamp"));
        Assert.True(Hosted.IsProviderAllowed("Twelve Data"));   // server-seeded key
        Assert.True(Hosted.IsProviderAllowed("FRED"));          // server-seeded key
        Assert.True(Hosted.IsProviderAllowed("MEXC"));          // keyless public data
        Assert.True(Hosted.IsProviderAllowed("Binance"));
        Assert.True(Hosted.IsProviderAllowed("Kraken"));
        Assert.True(Hosted.IsProviderAllowed("CoinGecko"));

        Assert.False(Hosted.IsProviderAllowed("Coinbase"));
        Assert.False(Hosted.IsProviderAllowed("Alpaca"));
        Assert.False(Hosted.IsProviderAllowed("Polygon"));
        Assert.False(Hosted.IsProviderAllowed("Glassnode"));

        Assert.Equal(new[] { "Bitstamp", "Binance", "MEXC" },
            Hosted.FilterProviders(new[] { "Bitstamp", "Binance", "MEXC", "Coinbase" }).ToArray());
        Assert.Equal(new[] { "Crypto", "Stock", "Forex", "OnChain", "Economic" },
            Hosted.FilterMarkets(new[] { "Crypto", "Stock", "Forex", "OnChain", "Economic" }).ToArray());
    }

    [Fact]
    public void Hosted_StreamsOnlyWhereAPublicWebSocketExists()
    {
        Assert.True(Hosted.AllowsLiveStream("Bitstamp"));
        Assert.True(Hosted.AllowsLiveStream("MEXC"));
        Assert.True(Hosted.AllowsLiveStream("Binance"));
        Assert.True(Hosted.AllowsLiveStream("Kraken"));

        Assert.False(Hosted.AllowsLiveStream("Twelve Data"));
        Assert.False(Hosted.AllowsLiveStream("FRED"));
        Assert.False(Hosted.AllowsLiveStream("Gemini"));
    }
}
