using AccessibleTrader.Core.Services;
using AccessibleTrader.Plugins.Fred;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using Bunit;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests;

/// <summary>
/// The Bonds market on the hosted chart: US Treasury yields from FRED, as daily lines, named in
/// plain words. Three doors have to be open at once, and each one failing leaves a different
/// dead end: the market has to be in the hosted whitelist (else it is never offered), FRED has to
/// declare it and be allowed to serve a single-value line there (else the provider list is
/// empty), and the plain-words symbol has to reach FRED as its series id (else the chart is
/// blank).
/// </summary>
[Collection("ProviderCredentialBridge")]
public class BondsMarketTests
{
    // InitializeAsync scans for plugins and creates the real app-data directory (process-wide
    // state that has raced other tests), so the "loaded" flag is set directly instead.
    private static DataService NewData()
    {
        var data = new DataService(
            Substitute.For<IPluginLoaderService>(), NullLogger<DataService>.Instance,
            Substitute.For<ICacheService>(), Substitute.For<IApiKeyService>(),
            new CredentialInUseRegistry());
        typeof(DataService).GetField("_isInitialized",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(data, true);
        return data;
    }

    private static IMarketDataProvider Provider(string name, ProviderDataShape shape, params MarketType[] markets)
    {
        var p = Substitute.For<IMarketDataProvider>();
        p.Name.Returns(name);
        p.DataShape.Returns(shape);
        p.SupportedMarkets.Returns(markets.ToList());
        return p;
    }

    [Fact]
    public void Hosted_OffersBonds_AndFredIsAllowedToServeIt()
    {
        var hosted = new DemoPolicy(HostMode.Hosted);
        Assert.Contains("Bonds", hosted.FilterMarkets(new[] { "Crypto", "Bonds" }));
        Assert.True(hosted.IsProviderAllowed("FRED"));
    }

    [Fact]
    public async Task BondsMarket_ListsASingleValueLineProvider_AndStillListsAnOhlcvOne()
    {
        var data = NewData();
        data.RegisterProvider(Provider("FRED", ProviderDataShape.SingleValueLine, MarketType.Economic, MarketType.Bonds));
        data.RegisterProvider(Provider("InteractiveBrokers", ProviderDataShape.Ohlcv, MarketType.Bonds));

        var bonds = await data.LoadProvidersByMarketTypeAsync("Bonds");
        Assert.Contains("FRED", bonds);
        Assert.Contains("InteractiveBrokers", bonds);

        // The shape rule is untouched everywhere else: a line provider still stays out of the
        // tradeable markets.
        data.RegisterProvider(Provider("LineOnStock", ProviderDataShape.SingleValueLine, MarketType.Stock));
        Assert.DoesNotContain("LineOnStock", await data.LoadProvidersByMarketTypeAsync("Stock"));
    }

    [Fact]
    public void Fred_DeclaresBonds_AndLeavesEconomicAlone()
    {
        using var fred = new FredProvider();
        Assert.Contains(MarketType.Bonds, fred.SupportedMarkets);
        Assert.Contains(MarketType.Economic, fred.SupportedMarkets);
    }

    [Fact]
    public async Task Fred_BondSymbols_AreTheFiveTreasuryYieldsInPlainWords()
    {
        using var fred = new FredProvider();
        var symbols = await fred.GetAvailableSymbolsAsync(MarketType.Bonds);

        Assert.Equal(5, symbols.Count);
        Assert.Contains("US 10-year Treasury yield", symbols);
        Assert.Contains("US 3-month Treasury yield", symbols);
        Assert.All(symbols, s => Assert.DoesNotContain("DGS", s));
        Assert.All(symbols, s => Assert.Equal(s, fred.GetSymbolDisplayName(s)));
        Assert.Equal("US 10-year Treasury yield", fred.GetSymbolDisplayName("DGS10"));
    }

    [Theory]
    [InlineData("US 3-month Treasury yield", "DGS3MO")]
    [InlineData("US 2-year Treasury yield", "DGS2")]
    [InlineData("US 5-year Treasury yield", "DGS5")]
    [InlineData("US 10-year Treasury yield", "DGS10")]
    [InlineData("US 30-year Treasury yield", "DGS30")]
    [InlineData("DGS10", "DGS10")]      // a saved workspace or alert that holds the raw id
    [InlineData("CPIAUCSL", "CPIAUCSL")] // Economic symbols are untouched
    public void TheRequest_AsksFredForTheSeriesId(string symbol, string seriesId)
    {
        var url = FredProvider.BuildObservationsUrl(
            new MarketDataRequest("Bonds", symbol, "1d"), "k", "d");
        Assert.Contains($"series_id={seriesId}&", url);
    }

    // FRED's terms of use ask every app that uses its API to carry this exact notice. The Help
    // dialog is where both the web chart and the desktop app show it; rendered, not read from the
    // source file, so a notice that is commented out or left unrendered still fails.
    [Fact]
    public void Help_CarriesTheNoticeFredsTermsAskFor()
    {
        using var h = new Blazor.BlazorTestHarness();
        var cut = Blazor.ModalCatalog.OpenDialog(h, Blazor.ModalCatalog.Dialog("HelpModal"));
        var notice = cut.Find("#help-fred-notice").TextContent.Trim();
        Assert.Equal("This product uses the FRED® API but is not endorsed or certified by the "
            + "Federal Reserve Bank of St. Louis.", notice);
        // The link to every publisher's credit leaves the app, so it says so, as the app's other
        // browser links do.
        var sources = cut.Find("a[href='https://accessibletrader.com/sources']");
        Assert.Equal("Data sources and credits page (opens in browser)", sources.TextContent);
        Assert.Equal("_blank", sources.GetAttribute("target"));
    }
}
