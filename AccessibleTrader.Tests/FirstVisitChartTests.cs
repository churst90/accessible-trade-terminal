using System.Reactive.Linq;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests;

/// <summary>
/// <b>A first visit opens on a chart, and a chart that is already open is never replaced.</b>
///
/// <para>
/// With no saved session the terminal opens Crypto / Bitstamp / BTC/USD / 1d, loaded, in every
/// mode (<see cref="FirstVisitDefaults"/>). If Bitstamp or that symbol is not on offer, the
/// Welcome screen stays and nothing else is loaded. A saved session is restored, never replaced,
/// even when the Toolbar's own cascade finished first.
/// </para>
///
/// <para>
/// The blank-identity tests below came from the old public demo's "empty symbol box" bug
/// (2026-09-22): the store's first state carries <see cref="ChartIdentity.Empty"/> (provider
/// <c>"Bitstamp"</c>, symbol <c>""</c>) and a background sync wrote that empty symbol over what
/// the Toolbar's cascade had chosen. The race was never demo-specific, so they stay.
/// </para>
/// </summary>
public sealed class FirstVisitChartTests
{
    private static IDataService Data(
        List<string> markets,
        Func<string, List<string>> providersFor,
        Func<string, List<string>> symbolsFor,
        Task<List<MarketType>>? marketsForProvider = null,
        List<string>? timeframes = null)
    {
        var data = Substitute.For<IDataService>();
        data.LoadAvailableMarketsAsync().Returns(_ => Task.FromResult(new List<string>(markets)));
        data.LoadProvidersByMarketTypeAsync(Arg.Any<string>())
            .Returns(ci => Task.FromResult(providersFor(ci.Arg<string>())));
        data.GetSupportedSubTypesAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(_ => Task.FromResult(new List<string> { "Spot" }));
        data.LoadSymbolsAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(ci => Task.FromResult(symbolsFor(ci.ArgAt<string>(1))));
        data.GetSupportedTimeframesAsync(Arg.Any<string>())
            .Returns(_ => Task.FromResult(new List<string>(timeframes ?? new List<string> { "1h", "4h", "1d" })));
        data.ProviderRequiresApiKeyAsync(Arg.Any<string>()).Returns(_ => Task.FromResult(false));
        data.IsProviderConfiguredAsync(Arg.Any<string>()).Returns(_ => Task.FromResult(true));
        data.GetSupportedMarketsForProviderAsync(Arg.Any<string>())
            .Returns(_ => marketsForProvider ?? Task.FromResult(new List<MarketType> { MarketType.Crypto }));
        return data;
    }

    private static MarketOrchestrator Make(IDataService data, HostMode mode)
    {
        var store = new WorkspaceStore(
            new EventBus(), new ViewportRangeCalculator(),
            new ViewportNavigationService(), new VolumeStateService());
        return new MarketOrchestrator(
            data, Substitute.For<IDataManager>(), store,
            Substitute.For<IWorkspaceInitializer>(), new EventBus(), new DemoPolicy(mode));
    }

    /// <summary>Waits for a background write that should NOT happen, long enough that it would have.</summary>
    private static async Task SettleAsync(Func<bool> changed)
    {
        for (int i = 0; i < 30 && !changed(); i++) await Task.Delay(50);
    }

    [Fact]
    public async Task The_empty_tab_identity_does_not_blank_the_toolbar_after_the_cascade_chose()
    {
        // Hold the background sync at its first await, let the Toolbar's cascade choose, then
        // release it — the ordering the browser hit.
        var gate = new TaskCompletionSource<List<MarketType>>();
        var data = Data(
            new List<string> { "Crypto" },
            _ => new List<string> { "Bitstamp" },
            _ => new List<string> { "BTC/USD", "ETH/USD" },
            gate.Task);
        var orch = Make(data, HostMode.Full);

        await orch.RefreshPipelineAsync();
        Assert.Equal("BTC/USD", orch.SelectedSymbol);
        string timeframe = orch.SelectedTimeframe;

        gate.SetResult(new List<MarketType> { MarketType.Crypto });
        await SettleAsync(() => orch.SelectedSymbol != "BTC/USD");

        Assert.Equal("BTC/USD", orch.SelectedSymbol);
        Assert.Equal(timeframe, orch.SelectedTimeframe);
    }

    [Fact]
    public async Task Opening_a_blank_tab_leaves_the_dropdowns_on_a_loadable_symbol()
    {
        // The OTHER caller of the sync: TabSwitchedEvent. A new tab's identity is
        // ChartIdentity.Empty too, and the switch path runs the sync without going through the
        // StateStream follower — so this is the case only the sync's own symbol guard covers.
        var bus = new EventBus();
        var store = new WorkspaceStore(
            bus, new ViewportRangeCalculator(),
            new ViewportNavigationService(), new VolumeStateService());
        var orch = new MarketOrchestrator(
            Data(new List<string> { "Crypto" },
                 _ => new List<string> { "Bitstamp", "Binance" },
                 _ => new List<string> { "BTC/USDT", "ETH/USDT" }),
            Substitute.For<IDataManager>(), store,
            Substitute.For<IWorkspaceInitializer>(), bus, new DemoPolicy(HostMode.Full));
        await orch.RefreshPipelineAsync();
        orch.SelectedSymbol = "ETH/USDT";

        store.Dispatch(new AddTabAction());
        await SettleAsync(() => orch.SelectedSymbol != "ETH/USDT");

        Assert.Equal("ETH/USDT", orch.SelectedSymbol);
    }

    [Fact]
    public async Task A_blank_identity_does_not_move_the_provider_either()
    {
        // The follower's own guard: without it AdoptIdentityIntoToolbar takes Empty's
        // "Bitstamp" as the provider while the symbol list is still Binance's — a provider and
        // a symbol that do not belong together, and Load would ask Bitstamp for it.
        var store = new WorkspaceStore(
            new EventBus(), new ViewportRangeCalculator(),
            new ViewportNavigationService(), new VolumeStateService());
        var orch = new MarketOrchestrator(
            Data(new List<string> { "Crypto" },
                 _ => new List<string> { "Bitstamp", "Binance" },
                 _ => new List<string> { "BTC/USDT", "ETH/USDT" }),
            Substitute.For<IDataManager>(), store,
            Substitute.For<IWorkspaceInitializer>(), new EventBus(), new DemoPolicy(HostMode.Full));
        store.Dispatch(new SetIdentityAction(new ChartIdentity
            { Market = "Crypto", Provider = "Binance", Symbol = "ETH/USDT", Timeframe = "1h" }));
        await SettleAsync(() => false);

        store.Dispatch(new SetIdentityAction(ChartIdentity.Empty));
        await SettleAsync(() => orch.SelectedProvider != "Binance");

        Assert.Equal("Binance", orch.SelectedProvider);
        Assert.Equal("ETH/USDT", orch.SelectedSymbol);
    }

    // ── The first visit ─────────────────────────────────────────────────────────────────────

    /// <summary>A venue list in which the defaults are NOT the first entries, so "take the first"
    /// cannot pass: Stock before Crypto, Binance before Bitstamp, ETH before BTC, 1h before 1d.</summary>
    private sealed class Rig
    {
        public WorkspaceStore Store { get; }
        public IDataManager DataManager { get; } = Substitute.For<IDataManager>();
        public MarketOrchestrator Orchestrator { get; }
        public List<string> Said { get; } = new();

        public Rig(HostMode mode, List<string>? cryptoProviders = null, List<string>? bitstampSymbols = null,
            List<string>? timeframes = null)
        {
            Store = new WorkspaceStore(
                new EventBus(), new ViewportRangeCalculator(),
                new ViewportNavigationService(), new VolumeStateService());
            var data = Data(
                new List<string> { "Stock", "Crypto", "Forex" },
                market => market == "Crypto"
                    ? cryptoProviders ?? new List<string> { "Binance", "Bitstamp" }
                    : new List<string> { "Twelve Data" },
                provider => provider == "Bitstamp"
                    ? bitstampSymbols ?? new List<string> { "BTCUSDT", "ETHUSDT", "BTCUSD" }   // the venue's own spelling; USDT first, so a loose match would take it
                    : new List<string> { "AAPL", "TSLA" },
                timeframes: timeframes);
            DataManager.RefreshDataAsync().Returns(_ =>
            {
                // A real refresh puts bars in the store; this one does the same.
                var bars = new List<Ohlcv>();
                for (int i = 0; i < 5; i++)
                    bars.Add(new Ohlcv(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(i), 100, 101, 99, 100, 1000));
                Store.Dispatch(new UpdateDataAction(new TimeSeriesBuffer<Ohlcv>(bars), IsInitialLoad: true));
                return Task.CompletedTask;
            });
            var bus = new EventBus();
            bus.Subscribe<FeedbackRequestEvent>(e => { lock (Said) Said.Add(e.Message ?? ""); });
            Orchestrator = new MarketOrchestrator(
                data, DataManager, Store, Substitute.For<IWorkspaceInitializer>(),
                bus, new DemoPolicy(mode));
        }

        public ChartIdentity Identity => Store.State.Identity;
    }

    [Theory]
    [InlineData(HostMode.Full)]
    [InlineData(HostMode.Hosted)]
    public async Task A_first_visit_opens_bitstamp_btc_usd_one_day_and_loads_it(HostMode mode)
    {
        var rig = new Rig(mode);
        bool? readyWasQuiet = null;
        using var watch = rig.Store.StateStream
            .Where(s => s.InitStatus == InitializationStatus.Ready)
            .Subscribe(_ => readyWasQuiet ??= FirstVisitDefaults.LoadingQuietly);

        var outcome = await rig.Orchestrator.OpenFirstVisitChartAsync();

        Assert.Equal(FirstVisitOutcome.Opened, outcome);
        Assert.Equal("Crypto", rig.Identity.Market);
        Assert.Equal("Bitstamp", rig.Identity.Provider);
        Assert.Equal("BTCUSD", rig.Identity.Symbol);
        Assert.Equal("1d", rig.Identity.Timeframe);
        Assert.NotEmpty(rig.Store.State.MarketBars);
        // Its "Ready." is not said: the startup greeting names the chart instead, in one
        // utterance. Quiet for that load only.
        Assert.True(readyWasQuiet);
        Assert.False(FirstVisitDefaults.LoadingQuietly);
        Assert.Empty(rig.Said);
    }

    [Theory]
    [InlineData(false)]   // Bitstamp lists symbols, but not BTC/USD (BTC/USDT is not a stand-in)
    [InlineData(true)]    // Bitstamp lists nothing at all (unreachable)
    public async Task When_the_default_is_not_on_offer_the_welcome_screen_stays_and_nothing_loads(bool venueEmpty)
    {
        // The orchestrator always offers Bitstamp under Crypto (it is a built-in venue), so the
        // way the default goes missing in practice is the symbol: not listed, or no list at all.
        var rig = new Rig(HostMode.Full, bitstampSymbols: venueEmpty
            ? new List<string>()
            : new List<string> { "ETHUSDT", "XRPUSDT", "BTCUSDT" });

        var outcome = await rig.Orchestrator.OpenFirstVisitChartAsync();

        // The greeting then says "No chart is open..." (GuestStartupNoticeTests).
        Assert.Equal(FirstVisitOutcome.NotOffered, outcome);
        Assert.True(string.IsNullOrEmpty(rig.Identity.Symbol));
        Assert.Empty(rig.Store.State.MarketBars);
        await rig.DataManager.DidNotReceive().RefreshDataAsync();
    }

    [Fact]
    public async Task A_venue_without_a_daily_timeframe_does_not_get_some_other_timeframe()
    {
        // The cascade would put the venue's first timeframe in place of 1d; a first visit
        // opens the default chart or nothing, never a look-alike.
        var rig = new Rig(HostMode.Full, timeframes: new List<string> { "1h", "4h" });

        var outcome = await rig.Orchestrator.OpenFirstVisitChartAsync();

        Assert.Equal(FirstVisitOutcome.NotOffered, outcome);
        Assert.True(string.IsNullOrEmpty(rig.Identity.Symbol));
        await rig.DataManager.DidNotReceive().RefreshDataAsync();
    }

    [Fact]
    public async Task A_chart_that_is_already_open_is_never_replaced()
    {
        var rig = new Rig(HostMode.Full);
        rig.Store.Dispatch(new SetIdentityAction(new ChartIdentity
            { Market = "Crypto", Provider = "Binance", Symbol = "ETHUSDT", Timeframe = "4h" }));

        var outcome = await rig.Orchestrator.OpenFirstVisitChartAsync();

        Assert.Equal(FirstVisitOutcome.None, outcome);
        Assert.Equal("Binance", rig.Identity.Provider);
        Assert.Equal("ETHUSDT", rig.Identity.Symbol);
        Assert.Equal("4h", rig.Identity.Timeframe);
        await rig.DataManager.DidNotReceive().RefreshDataAsync();
    }

    // ── Through the real startup ────────────────────────────────────────────────────────────

    private sealed class FakeSession : AccessibleTrader.Core.Services.Workspace.ISessionAutosaveService
    {
        private readonly Func<bool> _resume;
        public FakeSession(Func<bool> resume, bool enabled = true) { _resume = resume; IsEnabled = enabled; }
        public bool IsEnabled { get; }
        public void SaveNow() { }
        public bool TryResumeAtStartup() => _resume();
        public void Dispose() { }
    }

    private static async Task StartAsync(Rig rig, FakeSession session)
    {
        var services = new ServiceCollection();
        services.AddSingleton(Substitute.For<IDataService>());
        services.AddSingleton(Substitute.For<IPluginLoaderService>());
        services.AddSingleton(Substitute.For<IIndicatorService>());
        services.AddSingleton(Substitute.For<IDataOrchestrationService>());
        services.AddSingleton(Substitute.For<IInputRouter>());
        services.AddSingleton(Substitute.For<IChartCommandManager>());
        services.AddSingleton(Substitute.For<IHistoryBufferCoordinator>());
        services.AddSingleton(Substitute.For<IAccessibilityFeedbackCoordinator>());
        services.AddSingleton(Substitute.For<IWorkspaceInitializer>());
        services.AddSingleton<IEventBus>(new EventBus());
        services.AddSingleton<IMarketOrchestrator>(rig.Orchestrator);
        services.AddSingleton<AccessibleTrader.Core.Services.Workspace.ISessionAutosaveService>(session);
        await new AppStartupService(services.BuildServiceProvider(),
            NullLogger<AppStartupService>.Instance).InitializeAsync();
    }

    [Theory]
    [InlineData(HostMode.Full)]
    [InlineData(HostMode.Hosted)]
    public async Task Startup_with_no_saved_session_opens_the_default_chart(HostMode mode)
    {
        var rig = new Rig(mode);

        await StartAsync(rig, new FakeSession(() => false));

        Assert.Equal("Bitstamp", rig.Identity.Provider);
        Assert.Equal("BTCUSD", rig.Identity.Symbol);
        Assert.Equal("1d", rig.Identity.Timeframe);
        Assert.NotEmpty(rig.Store.State.MarketBars);
    }

    [Fact]
    public async Task Startup_restores_a_saved_session_even_when_the_toolbar_cascade_finished_first()
    {
        var rig = new Rig(HostMode.Full);
        // The Toolbar's own cascade ran first and chose the venue's first entries...
        await rig.Orchestrator.RefreshPipelineAsync();
        Assert.NotEqual("Bitstamp", rig.Orchestrator.SelectedProvider);
        // ...(not the default), then the resume put the saved chart in the store.
        var session = new FakeSession(() =>
        {
            rig.Store.Dispatch(new SetIdentityAction(new ChartIdentity
                { Market = "Crypto", Provider = "Binance", Symbol = "ETHUSDT", Timeframe = "4h" }));
            return true;
        });

        await StartAsync(rig, session);

        Assert.Equal("Binance", rig.Identity.Provider);
        Assert.Equal("ETHUSDT", rig.Identity.Symbol);
        Assert.Equal("4h", rig.Identity.Timeframe);
    }

    [Fact]
    public async Task Startup_leaves_the_welcome_screen_when_resume_is_switched_off()
    {
        var rig = new Rig(HostMode.Full);

        await StartAsync(rig, new FakeSession(() => false, enabled: false));

        Assert.True(string.IsNullOrEmpty(rig.Identity.Symbol));
        await rig.DataManager.DidNotReceive().RefreshDataAsync();
    }
}
