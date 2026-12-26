using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

// The host side of request.security_lower_tf: the chart's lower-timeframe bars are fetched once in
// the background, the script gets na and empty arrays meanwhile, and the chart is calculated again
// when they arrive.
public class PineLowerBarSourceTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    // Monday 2024-01-01 00:00 UTC.
    private static readonly DateTime Start = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    // Bars with close i, every `minutes`.
    private static List<Ohlcv> Bars(int count, int minutes) =>
        Enumerable.Range(0, count).Select(i => new Ohlcv(Start.AddMinutes(i * minutes), i, i + 2, i - 1, i, 10 + i)).ToList();

    private sealed class Venue
    {
        public readonly IMultiTimeframeDataService Data = Substitute.For<IMultiTimeframeDataService>();
        public readonly IEventBus Bus = Substitute.For<IEventBus>();
        public readonly Clock Clock = new();
        public TaskCompletionSource<IReadOnlyList<Ohlcv>> Fetch = new();
        public IReadOnlyList<Ohlcv> Cached = Array.Empty<Ohlcv>();
        public int Fetches;

        public Venue()
        {
            Data.GetBarsAsync("Spot", "mexc", "BTC/USDT", "5m", PineLowerBarSource.BarCount)
                .Returns(_ => { Fetches++; return Fetch.Task; });
            Data.GetCachedBars("mexc", "BTC/USDT", "5m").Returns(_ => Cached);
        }

        public void Arrive(List<Ohlcv> bars)
        {
            Cached = bars;
            Fetch.SetResult(bars);
        }

        public int Recalculations() => Bus.ReceivedCalls().Count(c =>
            c.GetArguments().FirstOrDefault() is IndicatorUpdatedEvent { SeriesId: PineLowerBarSource.RecalculateSeriesId });
    }

    [Theory]
    [InlineData("1", "1m")]
    [InlineData("5", "5m")]
    [InlineData("60", "1h")]
    [InlineData("240", "4h")]
    [InlineData("90", "90m")]
    [InlineData("30S", "30s")]
    [InlineData("D", "1d")]
    [InlineData("1D", "1d")]
    [InlineData("W", "1w")]
    [InlineData("M", "1M")]
    public void PineTimeframesAreAskedForInTheTerminalsSpelling(string pine, string terminal) =>
        Assert.Equal(terminal, PineLowerBarSource.TerminalTimeframe(pine));

    [Fact]
    public void TicksHaveNoBars() => Assert.Null(PineLowerBarSource.TerminalTimeframe("1T"));

    [Fact]
    public async Task TheFirstAskStartsOneFetchAndTheChartIsCalculatedAgainWhenItArrives()
    {
        var venue = new Venue();
        var source = new PineLowerBarSource(venue.Data, venue.Bus, venue.Clock);
        var lookup = source.For("Spot", "mexc", "BTC/USDT");

        Assert.Null(lookup("5"));
        Assert.Null(lookup("5"));
        Assert.Equal(1, venue.Fetches);
        Assert.Equal(0, venue.Recalculations());

        venue.Arrive(Bars(6, 5));
        await source.Idle();
        var bars = lookup("5");
        Assert.NotNull(bars);
        Assert.Equal(6, bars!.Count);
        Assert.Equal(new DateTimeOffset(Start).ToUnixTimeMilliseconds() + 5 * 60_000, bars[1].Time);
        Assert.Equal(1, bars[1].Close);
        Assert.Equal(1, venue.Recalculations());
    }

    [Fact]
    public async Task TheBarsAreFetchedAgainOnceABarHasPassedWithoutAnotherRecalculation()
    {
        var venue = new Venue();
        var source = new PineLowerBarSource(venue.Data, venue.Bus, venue.Clock);
        Assert.Null(source.Bars("Spot", "mexc", "BTC/USDT", "5"));
        venue.Arrive(Bars(6, 5));
        await source.Idle();

        venue.Clock.Now += TimeSpan.FromMinutes(4);
        Assert.Equal(6, source.Bars("Spot", "mexc", "BTC/USDT", "5")!.Count);
        Assert.Equal(1, venue.Fetches);

        venue.Fetch = new();
        venue.Clock.Now += TimeSpan.FromMinutes(1);
        // The cache answers while the new fetch runs.
        Assert.Equal(6, source.Bars("Spot", "mexc", "BTC/USDT", "5")!.Count);
        Assert.Equal(2, venue.Fetches);
        venue.Arrive(Bars(7, 5));
        await source.Idle();
        Assert.Equal(7, source.Bars("Spot", "mexc", "BTC/USDT", "5")!.Count);
        Assert.Equal(1, venue.Recalculations());
    }

    // A service that answers from its cache at once ends the fetch before the source has noted it as
    // running; that fetch must not stay noted as running, or the bars are never fetched again.
    [Fact]
    public async Task AFetchAnsweredAtOnceIsStillFetchedAgainABarLater()
    {
        var venue = new Venue();
        venue.Arrive(Bars(6, 5));
        var source = new PineLowerBarSource(venue.Data, venue.Bus, venue.Clock);
        source.Bars("Spot", "mexc", "BTC/USDT", "5");
        await source.Idle();
        Assert.Equal(1, venue.Fetches);

        venue.Clock.Now += TimeSpan.FromMinutes(5);
        source.Bars("Spot", "mexc", "BTC/USDT", "5");
        await source.Idle();
        Assert.Equal(2, venue.Fetches);
    }

    [Fact]
    public async Task AFetchThatFailsGivesNoBarsRatherThanWaitingForever()
    {
        var venue = new Venue();
        var source = new PineLowerBarSource(venue.Data, venue.Bus, venue.Clock);
        Assert.Null(source.Bars("Spot", "mexc", "BTC/USDT", "5"));
        venue.Fetch.SetException(new HttpRequestException("down"));
        await source.Idle();
        Assert.Empty(source.Bars("Spot", "mexc", "BTC/USDT", "5")!);
        Assert.Equal(1, venue.Recalculations());
    }

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    // Both heads register the library by type (PineScriptStartupTests), so the container picks the
    // bar service for it: a saved script's lower-timeframe request then fetches from the chart's venue.
    [Fact]
    public void TheLibraryTheContainerBuildsFetchesLowerBars()
    {
        var venue = new Venue();
        var services = new ServiceCollection();
        services.AddSingleton(venue.Data);
        services.AddSingleton(venue.Bus);
        services.AddSingleton<IRuntimeIndicatorRegistry>(new RuntimeIndicatorRegistry());
        services.AddSingleton(new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-lower-"))));
        services.AddSingleton<PineScriptLibrary>();
        var library = services.BuildServiceProvider().GetRequiredService<PineScriptLibrary>();

        var saved = library.Add("//@version=6\nindicator(\"ATT lower di\")\n" +
            "plot(array.size(request.security_lower_tf(syminfo.tickerid, \"5\", close)), \"n\")");
        var provider = saved.Entry?.Provider;
        Assert.True(provider is not null, saved.Error);
        var parameters = new Dictionary<string, object>
        {
            ["__symbol"] = "BTC/USDT", ["__provider"] = "mexc", ["__timeframe"] = "15m", ["__market"] = "Spot",
        };
        PineProviderTests.Calculate(provider!, provider!.GetIndicators().Single().Code, Bars(4, 15), new(parameters));
        Assert.Equal(1, venue.Fetches);
    }

    [Fact]
    public async Task AScriptOnAChartGetsItsLowerBarsOnceTheyArrive()
    {
        var venue = new Venue();
        var library = new PineLowerBarSource(venue.Data, venue.Bus, venue.Clock);
        var provider = new PineIndicatorProvider(
            "//@version=6\nindicator(\"ATT lower\")\n" +
            "a = request.security_lower_tf(syminfo.tickerid, \"5\", close)\n" +
            "plot(array.size(a), \"n\")\nplot(request.security(syminfo.tickerid, \"5\", close), \"last\")",
            venue.Bus, lowerBars: library);
        var code = provider.GetIndicators().Single().Code;
        var chart = Bars(4, 15);
        var parameters = new Dictionary<string, object>
        {
            ["__symbol"] = "BTC/USDT", ["__provider"] = "mexc", ["__timeframe"] = "15m", ["__market"] = "Spot",
        };

        // Plots by their order: p0 the array's size, p1 the last five minutes' close.
        var before = PineProviderTests.Calculate(provider, code, chart, new(parameters));
        Assert.All(before["p0"], v => Assert.Equal(0, v));

        venue.Arrive(Bars(12, 5));
        await library.Idle();
        Assert.Equal(1, venue.Recalculations());
        var after = PineProviderTests.Calculate(provider, code, chart, new(parameters));
        Assert.Equal(new double[] { 3, 3, 3, 3 }, after["p0"]);
        Assert.Equal(new double[] { 2, 5, 8, 11 }, after["p1"]);
    }

    // A daily request on an hourly chart reaches back before the chart's first bar: the venue's days
    // are fetched the same way, and the chart is calculated again once they arrive.
    [Fact]
    public async Task ADailyRequestGetsTheVenuesDaysBeforeTheChartOnceTheyArrive()
    {
        var data = Substitute.For<IMultiTimeframeDataService>();
        var bus = Substitute.For<IEventBus>();
        var fetch = new TaskCompletionSource<IReadOnlyList<Ohlcv>>();
        IReadOnlyList<Ohlcv> cached = Array.Empty<Ohlcv>();
        data.GetBarsAsync("Spot", "mexc", "BTC/USDT", "1d", PineLowerBarSource.BarCount).Returns(_ => fetch.Task);
        data.GetCachedBars("mexc", "BTC/USDT", "1d").Returns(_ => cached);
        var source = new PineLowerBarSource(data, bus, new Clock());
        var provider = new PineIndicatorProvider(
            "//@version=6\nindicator(\"ATT days\")\nplot(request.security(syminfo.tickerid, \"D\", close), \"d\")",
            bus, lowerBars: source);
        var code = provider.GetIndicators().Single().Code;
        var parameters = new Dictionary<string, object>
        {
            ["__symbol"] = "BTC/USDT", ["__provider"] = "mexc", ["__timeframe"] = "1h", ["__market"] = "Spot",
        };

        var before = PineProviderTests.Calculate(provider, code, Bars(4, 60), new(parameters));
        // The last bar is live and shows the forming day.
        Assert.Equal(new[] { double.NaN, double.NaN, double.NaN, 3 }, before["p0"]);

        var days = Enumerable.Range(0, 3)
            .Select(i => new Ohlcv(Start.AddDays(i - 3), 100 + i, 110 + i, 90 + i, 100 + i, 5)).ToList();
        cached = days;
        fetch.SetResult(days);
        await source.Idle();
        var after = PineProviderTests.Calculate(provider, code, Bars(4, 60), new(parameters));
        Assert.Equal(new double[] { 102, 102, 102, 3 }, after["p0"]);
    }
}
