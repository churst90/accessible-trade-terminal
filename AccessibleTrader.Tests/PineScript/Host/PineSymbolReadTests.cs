using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

// Which venue answered a script's request for another symbol (item 1 part 3, 2026-12-26): once per chart,
// symbol and venue. The focused chart says it; another chart puts it in the Journal, unless a venue other
// than the one the script names answered. Speech names two venues at most.
public class PineSymbolReadTests
{
    private static readonly DateTime Start = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static Ohlcv[] Chart(int n) => Enumerable.Range(0, n)
        .Select(i => new Ohlcv(Start.AddHours(i), 100 + i, 102 + i, 99 + i, 101 + i, 10)).ToArray();

    private static IReadOnlyList<PineBar> Other(int n) => Enumerable.Range(0, n)
        .Select(i => new PineBar((long)(Start.AddHours(i) - DateTime.UnixEpoch).TotalMilliseconds, 5, 6, 4, 5 + i, 1))
        .ToList();

    // symbol as the script writes it -> (venue, the venue's spelling)
    private static Func<string, string, PineSymbolAnswer> Venues(Dictionary<string, (string Venue, string Spelling)> found) =>
        (symbol, tf) => found.TryGetValue(symbol, out var v)
            ? new PineSymbolAnswer(PineSymbolStatus.Found, Other(10), new PineSymbolInfo { TickerId = symbol, Type = "crypto" },
                v.Venue, VenueSymbol: v.Spelling)
            : PineSymbolAnswer.Pending;

    private static string Script(params string[] symbols) =>
        "//@version=6\nindicator(\"Compare\")\n" +
        string.Concat(symbols.Select((s, i) => $"plot(request.security(\"{s}\", timeframe.period, close), \"p{i}\")\n"));

    private sealed class World
    {
        public readonly SpyEventBus Bus = new();
        public readonly IJournalService Journal = Substitute.For<IJournalService>();
        public readonly PineIndicatorProvider Provider;
        // While false every symbol is still being looked for.
        public bool Ready = true;
        // Symbols still being looked for while the rest are found.
        public readonly HashSet<string> Waiting = new();

        public World(string source, Dictionary<string, (string, string)> found)
        {
            var venues = Venues(found);
            Provider = new PineIndicatorProvider(source, Bus, Journal,
                new PineRuntimeOptions { SymbolBars = (s, tf) => Ready && !Waiting.Contains(s) ? venues(s, tf) : PineSymbolAnswer.Pending });
        }

        public void Calc(bool focused = true, string symbol = "BTC_USDT", int bars = 10, bool tick = false)
        {
            var parameters = new Dictionary<string, object>
            {
                ["__symbol"] = symbol, ["__provider"] = "MEXC", ["__timeframe"] = "1h", ["__market"] = "Crypto|Spot",
            };
            if (focused) parameters[PineIndicatorProvider.FocusedChartKey] = true;
            var data = Chart(bars);
            var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), data.Length);
            if (tick) Provider.UpdateLast(Provider.Code, data.AsSpan(), parameters, buffer);
            else Provider.Calculate(Provider.Code, data.AsSpan(), parameters, buffer);
        }

        public List<FeedbackRequestEvent> Spoken() => Bus.Log.OfType<FeedbackRequestEvent>().ToList();

        public List<JournalEntry> Journaled() => Journal.ReceivedCalls()
            .Select(c => c.GetArguments().FirstOrDefault()).OfType<JournalEntry>().ToList();
    }

    [Fact]
    public void The_focused_chart_says_which_venue_answered_once()
    {
        var w = new World(Script("ETHUSDT"), new() { ["ETHUSDT"] = ("Binance", "ETHUSDT") });
        w.Calc();
        var said = Assert.Single(w.Spoken());
        Assert.Equal("Compare reads ETHUSDT from Binance.", said.Message);
        Assert.Equal(FeedbackType.Info, said.Type);
        Assert.Equal(SpeechChannel.Interface, said.Channel);
        Assert.False(said.Interrupt);
        Assert.False(said.IsUserInitiated);

        var entry = Assert.Single(w.Journaled());
        Assert.Equal(JournalEntryKind.Info, entry.Kind);
        Assert.Equal("On BTC_USDT 1h, Compare reads ETHUSDT from Binance.", entry.Text);
        Assert.Equal("BTC_USDT", entry.Symbol);

        w.Calc();
        w.Calc(bars: 11);
        Assert.Single(w.Spoken());
        Assert.Single(w.Journaled());
    }

    [Fact]
    public void A_symbol_first_found_on_a_tick_is_said_then()
    {
        var w = new World(Script("ETHUSDT"), new() { ["ETHUSDT"] = ("Binance", "ETHUSDT") }) { Ready = false };
        w.Calc();
        Assert.Empty(w.Spoken());
        w.Ready = true;
        w.Calc(bars: 11, tick: true);
        Assert.Equal("Compare reads ETHUSDT from Binance.", Assert.Single(w.Spoken()).Message);
    }

    [Fact]
    public void Symbols_from_one_venue_are_said_together_and_the_charts_own_venue_is_named_as_such()
    {
        var w = new World(Script("ETHUSDT", "SOLUSDT", "PEPE_USDT"), new()
        {
            ["ETHUSDT"] = ("Binance", "ETHUSDT"),
            ["SOLUSDT"] = ("Binance", "SOLUSDT"),
            ["PEPE_USDT"] = ("MEXC", "PEPEUSDT"),
        });
        w.Calc();
        Assert.Equal("Compare reads ETHUSDT and SOLUSDT from Binance, and PEPEUSDT from MEXC, this chart's venue.",
            Assert.Single(w.Spoken()).Message);
    }

    [Fact]
    public void Another_chart_writes_it_in_the_Journal_naming_the_chart_and_says_nothing()
    {
        var w = new World(Script("ETHUSDT"), new() { ["ETHUSDT"] = ("Binance", "ETHUSDT") });
        w.Calc(focused: false);
        Assert.Empty(w.Spoken());
        Assert.Equal("On BTC_USDT 1h, Compare reads ETHUSDT from Binance.", Assert.Single(w.Journaled()).Text);
    }

    // On the switch to it, its first focused run says what it read in the background, as something
    // earlier, once (the accessibility lead, 2026-12-26). The Journal has it once, from the background.
    [Fact]
    public void A_background_charts_reads_are_said_as_earlier_on_the_switch_to_it_once()
    {
        var w = new World(Script("ETHUSDT"), new() { ["ETHUSDT"] = ("Binance", "ETHUSDT") });
        w.Calc(focused: false);
        Assert.Empty(w.Spoken());
        w.Calc(bars: 11, tick: true);
        var said = Assert.Single(w.Spoken());
        Assert.Equal("Earlier, Compare read ETHUSDT from Binance.", said.Message);
        Assert.Equal(FeedbackType.Info, said.Type);
        Assert.False(said.Interrupt);
        Assert.False(said.IsUserInitiated);

        w.Calc(focused: false);
        w.Calc();
        Assert.Single(w.Spoken());
        Assert.Single(w.Journaled());
    }

    // Another chart's held reads stay with it: this chart says only its own, and that chart says its
    // own when it is switched to.
    [Fact]
    public void A_charts_held_reads_are_said_on_that_chart_only()
    {
        var w = new World(Script("ETHUSDT"), new() { ["ETHUSDT"] = ("Binance", "ETHUSDT") });
        w.Calc(focused: false, symbol: "SOL_USDT");
        w.Calc();
        Assert.Equal("Compare reads ETHUSDT from Binance.", Assert.Single(w.Spoken()).Message);
        w.Calc(symbol: "SOL_USDT");
        Assert.Equal("Earlier, Compare read ETHUSDT from Binance.", w.Spoken()[1].Message);
    }

    // A background chart says the substituted venue at once, so the switch says only the rest.
    [Fact]
    public void The_switch_does_not_say_a_substituted_venue_again()
    {
        var w = new World(Script("BYBIT:ETHUSDT", "SOLUSDT"), new()
        {
            ["BYBIT:ETHUSDT"] = ("Binance", "ETHUSDT"),
            ["SOLUSDT"] = ("Binance", "SOLUSDT"),
        });
        w.Calc(focused: false);
        Assert.Equal("On BTC_USDT 1h, Compare asked for ETHUSDT on Bybit, but reads it from Binance.",
            Assert.Single(w.Spoken()).Message);
        w.Calc();
        Assert.Equal("Earlier, Compare read SOLUSDT from Binance.", w.Spoken()[1].Message);
    }

    // Earlier reads first, then the ones found on the switch, two venues in all and the rest counted.
    [Fact]
    public void Earlier_and_new_reads_share_the_two_venues_said()
    {
        var w = new World(Script("ETHUSDT", "SOL-USD", "XBT/USD"), new()
        {
            ["ETHUSDT"] = ("Binance", "ETHUSDT"),
            ["SOL-USD"] = ("Coinbase", "SOL-USD"),
            ["XBT/USD"] = ("Kraken", "XBT/USD"),
        });
        w.Waiting.Add("SOL-USD");
        w.Waiting.Add("XBT/USD");
        w.Calc(focused: false);
        w.Waiting.Clear();
        w.Calc();
        Assert.Equal("Earlier, Compare read ETHUSDT from Binance. Compare reads SOL-USD from Coinbase. " +
                     "It reads 1 more symbol. The Journal names it. Control Alt Shift J opens the Journal.",
            Assert.Single(w.Spoken()).Message);
    }

    [Fact]
    public void A_venue_other_than_the_one_the_script_names_is_said_on_any_chart()
    {
        var w = new World(Script("BYBIT:BTCUSDT"), new() { ["BYBIT:BTCUSDT"] = ("MEXC", "BTCUSDT") });
        w.Calc(focused: false);
        Assert.Equal("On BTC_USDT 1h, Compare asked for BTCUSDT on Bybit, but reads it from MEXC.",
            Assert.Single(w.Spoken()).Message);

        // Said already, so the switch to that chart does not say it again.
        w.Calc();
        Assert.Single(w.Spoken());
    }

    [Theory]
    [InlineData("BINANCE:BTCUSDT", true)]
    [InlineData("MEXC:BTCUSDT", false)]
    [InlineData("NASDAQ:BTCUSDT", false)]
    [InlineData("BTC/USDT", false)]
    public void The_charts_ticker_with_another_venues_prefix_is_another_symbol(string requested, bool other)
    {
        var asked = new List<string>();
        var p = new PineIndicatorProvider(Script(requested), new SpyEventBus(), Substitute.For<IJournalService>(),
            new PineRuntimeOptions
            {
                SymbolBars = (s, tf) =>
                {
                    asked.Add(s);
                    return new PineSymbolAnswer(PineSymbolStatus.Found, Other(10),
                        new PineSymbolInfo { TickerId = s, Type = "crypto" }, "Binance", VenueSymbol: "BTCUSDT");
                },
            });
        var data = Chart(10);
        var parameters = new Dictionary<string, object> { ["__symbol"] = "BTC_USDT", ["__provider"] = "MEXC", ["__timeframe"] = "1h" };
        var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), data.Length);
        p.Calculate(p.Code, data.AsSpan(), parameters, buffer);
        Assert.Equal(other, asked.Contains(requested));
        // The chart's own close (101 + i) or the other venue's (5 + i).
        Assert.Equal(other ? "5,6,7,8,9,10,11,12,13,14" : "101,102,103,104,105,106,107,108,109,110", string.Join(",", Assert.Single(buffer.GetResults()).Value));
    }

    [Theory]
    [InlineData("BINANCE:ETHUSDT")]
    [InlineData("NASDAQ:ETHUSDT")]
    public void The_named_venue_or_a_market_prefix_is_not_a_fallback(string requested)
    {
        var w = new World(Script(requested), new() { [requested] = ("Binance", "ETHUSDT") });
        w.Calc(focused: false);
        Assert.Empty(w.Spoken());
    }

    [Fact]
    public void Speech_names_two_venues_and_counts_the_rest_and_the_Journal_has_them_all()
    {
        var w = new World(Script("ETHUSDT", "SOL-USD", "XBT/USD", "DOGE-USD"), new()
        {
            ["ETHUSDT"] = ("Binance", "ETHUSDT"),
            ["SOL-USD"] = ("Coinbase", "SOL-USD"),
            ["XBT/USD"] = ("Kraken", "XBT/USD"),
            ["DOGE-USD"] = ("Coinbase", "DOGE-USD"),
        });
        w.Calc();
        Assert.Equal("Compare reads ETHUSDT from Binance, and SOL-USD and DOGE-USD from Coinbase. " +
                     "It reads 1 more symbol. The Journal names it. Control Alt Shift J opens the Journal.",
            Assert.Single(w.Spoken()).Message);
        Assert.Equal("On BTC_USDT 1h, Compare reads ETHUSDT from Binance, SOL-USD and DOGE-USD from Coinbase, " +
                     "and XBT/USD from Kraken.", Assert.Single(w.Journaled()).Text);

        // The key is said the first time only.
        w.Calc(symbol: "SOL_USDT");
        Assert.Equal("Compare reads ETHUSDT from Binance, and SOL-USD and DOGE-USD from Coinbase. " +
                     "It reads 1 more symbol. The Journal names it.", w.Spoken()[1].Message);
    }

    [Fact]
    public void The_focused_chart_says_a_substituted_venue_first_then_the_rest()
    {
        var w = new World(Script("BYBIT:ETHUSDT", "SOLUSDT"), new()
        {
            ["BYBIT:ETHUSDT"] = ("Binance", "ETHUSDT"),
            ["SOLUSDT"] = ("Binance", "SOLUSDT"),
        });
        w.Calc();
        Assert.Equal("Compare asked for ETHUSDT on Bybit, but reads it from Binance. Compare reads SOLUSDT from Binance.",
            Assert.Single(w.Spoken()).Message);
    }

    [Fact]
    public void Another_chart_of_the_same_script_says_it_again()
    {
        var w = new World(Script("ETHUSDT"), new() { ["ETHUSDT"] = ("Binance", "ETHUSDT") });
        w.Calc();
        w.Calc(symbol: "SOL_USDT");
        Assert.Equal(2, w.Spoken().Count);
    }

    [Fact]
    public async Task The_focused_charts_orchestrator_says_it_so_the_user_hears_it()
    {
        var bus = new SpyEventBus();
        var provider = new PineIndicatorProvider(Script("ETHUSDT"), bus, Substitute.For<IJournalService>(),
            new PineRuntimeOptions { SymbolBars = Venues(new() { ["ETHUSDT"] = ("Binance", "ETHUSDT") }) });
        var providers = new List<IIndicatorProvider> { provider };
        var engine = new IndicatorEngine(new IndicatorService(providers, NullLogger<IndicatorService>.Instance),
            new CustomIndicatorRegistry(), providers);
        var store = new MockWorkspaceStore();
        store.EmitState(WorkspaceState.Initial with { Identity = new ChartIdentity("Spot", "MEXC", "BTC_USDT", "1h") });
        var orchestrator = new IndicatorOrchestrator(engine, new IndicatorStateMapper(),
            Substitute.For<IDrawingService>(), Substitute.For<IProfileService>(), Substitute.For<IHeatmapService>(),
            store, new MockNotificationHub(), NullLogger<IndicatorOrchestrator>.Instance, eventBus: bus);
        var factory = new IndicatorModelFactory(
            new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()),
            new MockIndicatorPreferencesService());
        var meta = provider.GetIndicators().Single();
        var series = factory.CreateSeriesFromMetadata(meta, meta.Name, "Pane_X",
            SeriesManagementService.DefaultParameterList(meta), componentOverrides: null);

        await orchestrator.RecalculateAllAsync(Chart(10), new[] { series }, CancellationToken.None);
        Assert.Contains(bus.Log.OfType<FeedbackRequestEvent>(), e => e.Message == "Compare reads ETHUSDT from Binance.");
    }
}
