using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

// Finding a venue for a symbol a script asks for (Cody, 2026-12-26): a connected venue the prefix
// names, then the chart's venue, then the others; say where it looked when none lists it.
public class PineSymbolResolverTests
{
    private sealed class Catalog : IPineVenueCatalog
    {
        // venue -> category -> sub-type -> symbols
        public readonly Dictionary<string, Dictionary<string, Dictionary<string, string[]>>> Venues =
            new(StringComparer.OrdinalIgnoreCase);
        public readonly List<string> Asked = new();

        public Catalog Add(string venue, string category, string subType, params string[] symbols)
        {
            if (!Venues.TryGetValue(venue, out var cats)) Venues[venue] = cats = new();
            if (!cats.TryGetValue(category, out var subs)) cats[category] = subs = new();
            subs[subType] = symbols;
            return this;
        }

        public Task<IReadOnlyList<string>> ConnectedVenuesAsync(string category, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(Venues.Where(v => v.Value.ContainsKey(category)).Select(v => v.Key).ToList());

        public Task<IReadOnlyList<string>> SubTypesAsync(string venue, string category, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(Venues[venue][category].Keys.ToList());

        public Task<IReadOnlyList<string>> SymbolsAsync(string venue, string market, CancellationToken ct = default)
        {
            Asked.Add(venue + " " + market);
            var parts = market.Split('|');
            string sub = parts.Length > 1 ? parts[1] : parts[0];
            return Task.FromResult<IReadOnlyList<string>>(Venues[venue][parts[0]].TryGetValue(sub, out var s) ? s : Array.Empty<string>());
        }
    }

    private static Catalog Crypto() => new Catalog()
        .Add("Binance", "Crypto", "Spot", "BTCUSDT", "ETHUSDT", "SOLUSDT")
        .Add("Binance", "Crypto", "Futures", "BTCUSDT", "ETHUSDT")
        .Add("Coinbase", "Crypto", "Spot", "BTC-USD", "ETH-USD", "ETH-BTC")
        .Add("Kraken", "Crypto", "Spot", "XBT/USD", "ETH/USD")
        .Add("MEXC", "Crypto", "Spot", "BTCUSDT", "PEPEUSDT")
        .Add("Alpaca", "Stock", "Spot", "AAPL", "MSFT");

    private static Task<PineSymbolMatch> Resolve(Catalog c, string requested, string chartVenue = "MEXC") =>
        new PineSymbolResolver(c).ResolveAsync(requested, chartVenue, "Crypto|Spot");

    [Fact]
    public async Task The_charts_venue_is_asked_first()
    {
        var m = await Resolve(Crypto(), "ETHUSDT", chartVenue: "Binance");
        Assert.True(m.Found);
        Assert.Equal("Binance", m.Venue);
        Assert.Equal("ETHUSDT", m.VenueSymbol);
        Assert.Equal("Crypto|Spot", m.Market);
        Assert.Equal(new[] { "Binance" }, m.LookedOn);
    }

    [Fact]
    public async Task A_symbol_the_charts_venue_lacks_comes_from_another_connected_venue()
    {
        var m = await Resolve(Crypto(), "ETHUSDT");
        Assert.Equal("Binance", m.Venue);
        Assert.Equal(new[] { "MEXC", "Binance" }, m.LookedOn);
    }

    [Fact]
    public async Task A_prefix_that_names_a_connected_venue_is_asked_before_the_chart()
    {
        // MEXC lists BTCUSDT too; the script asked for Binance's.
        var m = await Resolve(Crypto(), "BINANCE:BTCUSDT");
        Assert.Equal("Binance", m.Venue);
        Assert.Equal(new[] { "Binance" }, m.LookedOn);
    }

    [Fact]
    public async Task A_prefix_for_a_venue_that_is_not_connected_falls_back_to_the_chart()
    {
        var m = await Resolve(Crypto(), "BYBIT:BTCUSDT");
        Assert.Equal("MEXC", m.Venue);
    }

    [Theory]
    [InlineData("COINBASE:BTCUSD", "Coinbase", "BTC-USD")]
    [InlineData("ETH/USD", "Coinbase", "ETH-USD")]
    [InlineData("KRAKEN:XBTUSD", "Kraken", "XBT/USD")]
    [InlineData("KRAKEN:BTCUSD", "Kraken", "XBT/USD")]
    [InlineData("pepe_usdt", "MEXC", "PEPEUSDT")]
    public async Task Separators_case_and_Krakens_XBT_do_not_matter(string requested, string venue, string venueSymbol)
    {
        var m = await Resolve(Crypto(), requested);
        Assert.Equal(venue, m.Venue);
        Assert.Equal(venueSymbol, m.VenueSymbol);
    }

    [Fact]
    public async Task USD_and_USDT_are_different_quotes()
    {
        // Nobody lists SOLUSD, though Binance lists SOLUSDT.
        var m = await Resolve(Crypto(), "SOLUSD");
        Assert.False(m.Found);
        Assert.Equal(new[] { "MEXC", "Binance", "Coinbase", "Kraken" }, m.LookedOn);
    }

    [Fact]
    public async Task A_perpetual_looks_in_futures_and_skips_venues_without_them()
    {
        var m = await Resolve(Crypto(), "BINANCE:ETHUSDT.P");
        Assert.Equal("Binance", m.Venue);
        Assert.Equal("Crypto|Futures", m.Market);

        var c = Crypto();
        var none = await Resolve(c, "PEPEUSDT.P");
        Assert.False(none.Found);
        Assert.DoesNotContain(c.Asked, a => a.StartsWith("MEXC", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_plain_symbol_looks_in_spot_even_when_a_venue_lists_futures_first()
    {
        var c = new Catalog()
            .Add("Hyper", "Crypto", "Futures", "BTCUSDT")
            .Add("Hyper", "Crypto", "Spot", "BTCUSDT");
        var m = await Resolve(c, "BTCUSDT", chartVenue: "Hyper");
        Assert.Equal("Crypto|Spot", m.Market);
    }

    [Fact]
    public async Task A_stock_exchange_prefix_looks_in_stocks_from_a_crypto_chart()
    {
        var m = await Resolve(Crypto(), "NASDAQ:AAPL");
        Assert.Equal("Alpaca", m.Venue);
        Assert.Equal("Stock|Spot", m.Market);
        Assert.Equal("AAPL", m.VenueSymbol);
    }

    [Fact]
    public async Task A_stock_with_no_prefix_is_looked_for_in_the_charts_market()
    {
        var m = await Resolve(Crypto(), "AAPL");
        Assert.False(m.Found);
        Assert.DoesNotContain("Alpaca", m.LookedOn);
    }

    [Fact]
    public async Task Not_listed_says_what_was_asked_for_and_where_it_looked()
    {
        var m = await Resolve(Crypto(), "NASDAQ:TSLA");
        Assert.Equal(
            "request.security asked for NASDAQ:TSLA. No connected venue lists TSLA: looked on Alpaca. " +
            "Connect a venue that has it, or change the symbol.",
            PineSymbolResolver.NotListedSentence("request.security", m, "MEXC"));

        var c = await Resolve(Crypto(), "DOGEUSDT");
        Assert.Equal(
            "request.security asked for DOGEUSDT. No connected venue lists DOGEUSDT: looked on MEXC (this " +
            "chart's venue), Binance, Coinbase, Kraken. Connect a venue that has it, or change the symbol.",
            PineSymbolResolver.NotListedSentence("request.security", c, "MEXC"));
    }

    [Fact]
    public async Task No_connected_venue_in_the_market_says_so()
    {
        var m = await Resolve(Crypto(), "FX:EURUSD");
        Assert.Empty(m.LookedOn);
        Assert.Equal(
            "request.security asked for FX:EURUSD. No venue is connected for it to look on. " +
            "Connect a venue that has it, or change the symbol.",
            PineSymbolResolver.NotListedSentence("request.security", m, "MEXC"));
    }

    [Fact]
    public async Task The_terminals_catalog_counts_set_up_venues_only()
    {
        var data = Substitute.For<IDataService>();
        data.LoadProvidersByMarketTypeAsync("Crypto").Returns(new List<string> { "Binance", "Coinbase", "MEXC" });
        data.IsProviderConfigured("Binance").Returns(true);
        data.IsProviderConfigured("Coinbase").Returns(false);
        data.IsProviderConfigured("MEXC").Returns(true);
        data.GetSupportedSubTypesAsync("Coinbase", "Crypto").Returns(new List<string> { "Spot" });
        data.LoadSymbolsAsync("Crypto|Spot", "Binance").Returns(new List<string> { "BTCUSDT" });

        var catalog = new DataServiceVenueCatalog(data);
        Assert.Equal(new[] { "Binance", "MEXC" }, await catalog.ConnectedVenuesAsync("Crypto"));
        Assert.Equal(new[] { "Spot" }, await catalog.SubTypesAsync("Coinbase", "Crypto"));
        Assert.Equal(new[] { "BTCUSDT" }, await catalog.SymbolsAsync("Binance", "Crypto|Spot"));
    }
}
