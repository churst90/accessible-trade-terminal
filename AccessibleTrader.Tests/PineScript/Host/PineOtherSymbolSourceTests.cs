using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

// The host side of another symbol (item 1, 2026-12-26): the venue is looked for in the background, then
// its bars are fetched the same way as the chart's own at other timeframes; the chart is calculated again
// after each. A venue found is kept; a symbol no venue lists is looked for again after a while.
public class PineOtherSymbolSourceTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    // Monday 2024-01-01 00:00 UTC.
    private static readonly DateTime Start = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static List<Ohlcv> Bars(int count, int minutes, double first = 0) =>
        Enumerable.Range(0, count)
            .Select(i => new Ohlcv(Start.AddMinutes(i * minutes), first + i, first + i + 2, first + i - 1, first + i, 10 + i))
            .ToList();

    // Venues the test sets up; a look waits on Gate until the test opens it.
    private sealed class Catalog : IPineVenueCatalog
    {
        public readonly Dictionary<string, string[]> Spot = new(StringComparer.OrdinalIgnoreCase);
        public TaskCompletionSource Gate = new();
        public int Looks;
        public Exception? Fail;

        public Catalog() => Gate.SetResult();

        public async Task<IReadOnlyList<string>> ConnectedVenuesAsync(string category, CancellationToken ct = default)
        {
            Looks++;
            await Gate.Task;
            if (Fail is not null) throw Fail;
            return Spot.Keys.ToList();
        }

        public Task<IReadOnlyList<string>> SubTypesAsync(string venue, string category, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(new[] { "Spot" });

        public Task<IReadOnlyList<string>> SymbolsAsync(string venue, string market, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(Spot[venue]);
    }

    private sealed class World
    {
        public readonly IMultiTimeframeDataService Data = Substitute.For<IMultiTimeframeDataService>();
        public readonly IEventBus Bus = Substitute.For<IEventBus>();
        public readonly Clock Clock = new();
        public readonly Catalog Venues = new();
        public readonly TaskCompletionSource<IReadOnlyList<Ohlcv>> Fetch = new();
        public IReadOnlyList<Ohlcv> Cached = Array.Empty<Ohlcv>();
        public readonly PineLowerBarSource Source;

        public World()
        {
            Venues.Spot["MEXC"] = new[] { "BTCUSDT" };
            Venues.Spot["Binance"] = new[] { "BTCUSDT", "ETHUSDT" };
            Data.GetBarsAsync("Crypto|Spot", "Binance", "ETHUSDT", "1h", PineLowerBarSource.BarCount).Returns(_ => Fetch.Task);
            Data.GetCachedBars("Binance", "ETHUSDT", "1h").Returns(_ => Cached);
            Source = new PineLowerBarSource(Data, Bus, Clock, Venues);
        }

        public PineSymbolAnswer Ask(string symbol = "BINANCE:ETHUSDT", string tf = "60") =>
            Source.Symbol("Crypto|Spot", "MEXC", symbol, tf);

        public void Arrive(List<Ohlcv> bars)
        {
            Cached = bars;
            Fetch.SetResult(bars);
        }

        public int Recalculations() => Bus.ReceivedCalls().Count(c =>
            c.GetArguments().FirstOrDefault() is IndicatorUpdatedEvent { SeriesId: PineLowerBarSource.RecalculateSeriesId });
    }

    [Fact]
    public async Task The_venue_is_found_then_its_bars_fetched_and_the_chart_calculated_again_after_each()
    {
        var w = new World();
        w.Venues.Gate = new();
        Assert.Equal(PineSymbolStatus.Pending, w.Ask().Status);
        Assert.Equal(PineSymbolStatus.Pending, w.Ask().Status);
        Assert.Equal(1, w.Venues.Looks);

        w.Venues.Gate.SetResult();
        await w.Source.Idle();
        Assert.Equal(1, w.Recalculations());
        // Found; its bars are on the way.
        Assert.Equal(PineSymbolStatus.Pending, w.Ask().Status);

        w.Arrive(Bars(3, 60, first: 2000));
        await w.Source.Idle();
        Assert.Equal(2, w.Recalculations());
        var answer = w.Ask();
        Assert.Equal(PineSymbolStatus.Found, answer.Status);
        Assert.Equal("Binance", answer.Venue);
        Assert.Equal(new double[] { 2000, 2001, 2002 }, answer.Bars!.Select(b => b.Close));
        Assert.Equal(1, w.Venues.Looks);
    }

    [Fact]
    public void Syminfo_on_the_other_symbol_names_it_as_the_script_wrote_it()
    {
        var info = PineLowerBarSource.InfoFor(new PineSymbolMatch(PineSymbolMatchStatus.Found, "BINANCE:ETHUSDT.P",
            "Binance", "Crypto|Futures", "ETHUSDT", new[] { "Binance" }));
        Assert.Equal("BINANCE:ETHUSDT.P", info.TickerId);
        Assert.Equal("BINANCE", info.Prefix);
        Assert.Equal("ETHUSDT.P", info.Ticker);
        Assert.Equal("USDT", info.Currency);
        Assert.Equal("ETH", info.BaseCurrency);
        Assert.Equal("crypto", info.Type);

        var stock = PineLowerBarSource.InfoFor(new PineSymbolMatch(PineSymbolMatchStatus.Found, "NASDAQ:AAPL",
            "Alpaca", "Stock|Spot", "AAPL", new[] { "Alpaca" }));
        Assert.Equal("stock", stock.Type);
        Assert.Null(stock.Currency);
    }

    [Fact]
    public async Task A_symbol_no_venue_lists_is_looked_for_again_after_five_minutes()
    {
        var w = new World();
        w.Venues.Gate = new();
        Assert.Equal(PineSymbolStatus.Pending, w.Ask("SOLUSDT").Status);
        w.Venues.Gate.SetResult();
        await w.Source.Idle();
        var answer = w.Ask("SOLUSDT");
        Assert.Equal(PineSymbolStatus.NotListed, answer.Status);
        Assert.Equal("No connected venue lists SOLUSDT: looked on MEXC (this chart's venue), Binance. " +
                     "Connect a venue that has it, or change the symbol.", answer.Message);
        Assert.Equal(1, w.Recalculations());

        w.Venues.Spot["Binance"] = new[] { "BTCUSDT", "ETHUSDT", "SOLUSDT" };
        w.Clock.Now += PineLowerBarSource.NotListedRetry - TimeSpan.FromSeconds(1);
        Assert.Equal(PineSymbolStatus.NotListed, w.Ask("SOLUSDT").Status);
        Assert.Equal(1, w.Venues.Looks);

        w.Clock.Now += TimeSpan.FromSeconds(1);
        // The old answer stands while the new look runs.
        w.Venues.Gate = new();
        Assert.Equal(PineSymbolStatus.NotListed, w.Ask("SOLUSDT").Status);
        Assert.Equal(2, w.Venues.Looks);
        w.Venues.Gate.SetResult();
        await w.Source.Idle();
        Assert.Equal(2, w.Recalculations());
        Assert.NotEqual(PineSymbolStatus.NotListed, w.Ask("SOLUSDT").Status);
    }

    // The terminal's catalog answers at once when its lists are cached: such a look has ended, and is
    // not left marked as running.
    [Fact]
    public void A_look_answered_at_once_is_still_looked_for_again_later()
    {
        var w = new World();
        Assert.Equal(PineSymbolStatus.NotListed, w.Ask("SOLUSDT").Status);
        Assert.Equal(1, w.Venues.Looks);
        w.Clock.Now += PineLowerBarSource.NotListedRetry;
        w.Ask("SOLUSDT");
        Assert.Equal(2, w.Venues.Looks);
    }

    [Fact]
    public async Task A_look_that_fails_is_tried_again_after_fifteen_seconds()
    {
        var w = new World();
        w.Venues.Fail = new HttpRequestException("down");
        w.Venues.Gate = new();
        Assert.Equal(PineSymbolStatus.Pending, w.Ask().Status);
        w.Venues.Gate.SetResult();
        await w.Source.Idle();
        Assert.Equal(PineSymbolStatus.Pending, w.Ask().Status);
        Assert.Equal(1, w.Venues.Looks);
        Assert.Equal(0, w.Recalculations());

        w.Venues.Fail = null;
        w.Clock.Now += TimeSpan.FromSeconds(14);
        w.Ask();
        Assert.Equal(1, w.Venues.Looks);
        w.Clock.Now += TimeSpan.FromSeconds(1);
        w.Venues.Gate = new();
        w.Ask();
        Assert.Equal(2, w.Venues.Looks);
        w.Venues.Gate.SetResult();
        await w.Source.Idle();
        Assert.Equal(1, w.Recalculations());
        w.Arrive(Bars(2, 60));
        Assert.Equal(PineSymbolStatus.Found, w.Ask().Status);
    }

    [Fact]
    public async Task A_script_on_a_chart_reads_another_symbol_once_its_bars_arrive()
    {
        var w = new World();
        var provider = new PineIndicatorProvider(
            "//@version=6\nindicator(\"ATT other\")\nplot(request.security(\"BINANCE:ETHUSDT\", \"60\", close), \"e\")",
            w.Bus, lowerBars: w.Source);
        var code = provider.GetIndicators().Single().Code;
        var parameters = new Dictionary<string, object>
        {
            ["__symbol"] = "BTCUSDT", ["__provider"] = "MEXC", ["__timeframe"] = "1h", ["__market"] = "Crypto|Spot",
        };

        var before = PineProviderTests.Calculate(provider, code, Bars(4, 60), new(parameters));
        Assert.All(before["p0"], v => Assert.True(double.IsNaN(v)));
        w.Arrive(Bars(4, 60, first: 2000));
        await w.Source.Idle();
        PineProviderTests.Calculate(provider, code, Bars(4, 60), new(parameters));
        await w.Source.Idle();

        var after = PineProviderTests.Calculate(provider, code, Bars(4, 60), new(parameters));
        // History shows each finished hour; the live last bar shows the hour forming.
        Assert.Equal(new double[] { 2000, 2001, 2002, 2003 }, after["p0"]);
    }

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    // Both heads register the library by type, so the container hands it the data service: a saved
    // script's request for another symbol then looks on the connected venues.
    [Fact]
    public void The_library_the_container_builds_looks_on_the_connected_venues()
    {
        var data = Substitute.For<IDataService>();
        data.LoadProvidersByMarketTypeAsync("Crypto").Returns(new List<string> { "MEXC" });
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<IMultiTimeframeDataService>());
        services.AddSingleton(data);
        services.AddSingleton(Substitute.For<IEventBus>());
        services.AddSingleton<IRuntimeIndicatorRegistry>(new RuntimeIndicatorRegistry());
        services.AddSingleton(new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-other-"))));
        services.AddSingleton<PineScriptLibrary>();
        var library = services.BuildServiceProvider().GetRequiredService<PineScriptLibrary>();

        var saved = library.Add("//@version=6\nindicator(\"ATT other di\")\n" +
            "plot(request.security(\"BINANCE:ETHUSDT\", \"60\", close), \"e\")");
        var provider = saved.Entry?.Provider;
        Assert.True(provider is not null, saved.Error);
        var parameters = new Dictionary<string, object>
        {
            ["__symbol"] = "BTCUSDT", ["__provider"] = "MEXC", ["__timeframe"] = "15m", ["__market"] = "Crypto|Spot",
        };
        PineProviderTests.Calculate(provider!, provider!.GetIndicators().Single().Code, Bars(4, 15), new(parameters));
        data.Received().LoadProvidersByMarketTypeAsync("Crypto");
    }
}
