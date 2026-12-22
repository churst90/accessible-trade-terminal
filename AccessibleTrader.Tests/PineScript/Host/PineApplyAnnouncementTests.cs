using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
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

// Phase 6: after Apply on a script's inputs the user hears one thing, once the new values are in:
// "{Name} recalculated." or the sentence saying where the script stopped. Never both, never
// nothing, and a stop already heard on an earlier run is heard again when the user asked.
public class PineApplyAnnouncementTests
{
    private const string Script = """
        //@version=6
        indicator("Apply check")
        empty = input.bool(false, "Empty array")
        a = array.new<float>(empty ? 0 : 1, 1.0)
        plot(array.get(a, 0), "v")
        """;

    private sealed class Chart
    {
        public readonly SpyEventBus Bus = new();
        public readonly PineIndicatorProvider Provider;
        public readonly IndicatorOrchestrator Orchestrator;
        public readonly ChartSeries Series;
        public readonly Ohlcv[] Bars;

        public Chart()
        {
            Provider = new PineIndicatorProvider(Script, eventBus: Bus);
            var providers = new List<IIndicatorProvider> { Provider };
            var engine = new IndicatorEngine(new IndicatorService(providers, NullLogger<IndicatorService>.Instance),
                new CustomIndicatorRegistry(), providers);
            var store = new MockWorkspaceStore();
            store.EmitState(WorkspaceState.Initial with { Identity = new ChartIdentity("Spot", "MEXC", "BTC_USDT", "1h") });
            Orchestrator = new IndicatorOrchestrator(engine, new IndicatorStateMapper(),
                Substitute.For<IDrawingService>(), Substitute.For<IProfileService>(), Substitute.For<IHeatmapService>(),
                store, new MockNotificationHub(), NullLogger<IndicatorOrchestrator>.Instance, eventBus: Bus);
            var factory = new IndicatorModelFactory(
                new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()),
                new MockIndicatorPreferencesService());
            var meta = Provider.GetIndicators().Single();
            Series = factory.CreateSeriesFromMetadata(meta, meta.Name, "Pane_X",
                SeriesManagementService.DefaultParameterList(meta), componentOverrides: null);
            Series.Config.FriendlyName = "Apply check";
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Bars = Enumerable.Range(0, 5)
                .Select(i => new Ohlcv(start.AddHours(i), 100 + i, 103 + i, 98 + i, 101 + i, 10)).ToArray();
        }

        public void SetEmpty(bool empty) => Series.Config.StringParameters["in_0"] = empty ? "true" : "false";

        public Task Recalculate(CancellationToken ct = default) =>
            Orchestrator.RecalculateAllAsync(Bars, new[] { Series }, ct);

        public List<FeedbackRequestEvent> Spoken() => Bus.Log.OfType<FeedbackRequestEvent>().ToList();
    }

    [Fact]
    public async Task Apply_says_recalculated_once_the_new_values_are_in()
    {
        var c = new Chart();
        c.Orchestrator.AnnounceWhenRecalculated(c.Series.Id, "Apply check");
        await c.Recalculate();
        var said = Assert.Single(c.Spoken());
        Assert.Equal("Apply check recalculated.", said.Message);
        Assert.Equal(SpeechChannel.Interface, said.Channel);
        Assert.False(said.Interrupt);
    }

    [Fact]
    public async Task It_is_said_once_not_on_every_later_recalculation()
    {
        var c = new Chart();
        c.Orchestrator.AnnounceWhenRecalculated(c.Series.Id, "Apply check");
        await c.Recalculate();
        await c.Recalculate();
        Assert.Single(c.Spoken());
    }

    [Fact]
    public async Task A_recalculation_nobody_asked_for_says_nothing()
    {
        var c = new Chart();
        await c.Recalculate();
        Assert.Empty(c.Spoken());
    }

    [Fact]
    public async Task A_stop_is_said_instead_of_recalculated()
    {
        var c = new Chart();
        c.SetEmpty(true);
        c.Orchestrator.AnnounceWhenRecalculated(c.Series.Id, "Apply check");
        await c.Recalculate();
        var said = Assert.Single(c.Spoken());
        Assert.Contains("stopped", said.Message);
        Assert.DoesNotContain("recalculated", said.Message);
    }

    [Fact]
    public async Task A_stop_heard_before_is_heard_again_when_the_user_applies()
    {
        var c = new Chart();
        c.SetEmpty(true);
        await c.Recalculate();
        Assert.Single(c.Spoken());
        await c.Recalculate();
        Assert.Single(c.Spoken());

        c.Orchestrator.AnnounceWhenRecalculated(c.Series.Id, "Apply check");
        await c.Recalculate();
        Assert.Equal(2, c.Spoken().Count);
        Assert.Contains("stopped", c.Spoken()[^1].Message);
    }

    [Fact]
    public async Task A_cancelled_run_keeps_the_announcement_for_the_run_that_finishes()
    {
        var c = new Chart();
        c.Orchestrator.AnnounceWhenRecalculated(c.Series.Id, "Apply check");
        await c.Recalculate(new CancellationToken(canceled: true));
        Assert.Empty(c.Spoken());
        await c.Recalculate();
        Assert.Equal("Apply check recalculated.", Assert.Single(c.Spoken()).Message);
    }

    // An orchestrator over an engine that runs `calculate` for every series, with no Pine provider.
    private static (IndicatorOrchestrator Orchestrator, SpyEventBus Bus, ChartSeries Series, Ohlcv[] Bars) Stubbed(
        Func<IndicatorOrchestrator, CancellationToken, Dictionary<string, double[]>> calculate)
    {
        var bus = new SpyEventBus();
        var engine = Substitute.For<IIndicatorEngine>();
        IndicatorOrchestrator? orchestrator = null;
        engine.CalculateWithBandsAsync(default!, default!, default!, default).ReturnsForAnyArgs(call =>
            Task.FromResult<(Dictionary<string, double[]>, IReadOnlyList<ZoneBandConfig>)>(
                (calculate(orchestrator!, call.ArgAt<CancellationToken>(3)), Array.Empty<ZoneBandConfig>())));
        orchestrator = new IndicatorOrchestrator(engine, new IndicatorStateMapper(),
            Substitute.For<IDrawingService>(), Substitute.For<IProfileService>(), Substitute.For<IHeatmapService>(),
            new MockWorkspaceStore(), new MockNotificationHub(), NullLogger<IndicatorOrchestrator>.Instance, eventBus: bus);
        var series = new ChartSeries(new SeriesConfig { Id = "s", Name = "s", IndicatorCode = "X", Pane = "Main" },
            new SeriesDataBuffer { SeriesId = "s" });
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var bars = Enumerable.Range(0, 3).Select(i => new Ohlcv(start.AddHours(i), 100, 101, 99, 100, 10)).ToArray();
        return (orchestrator, bus, series, bars);
    }

    [Fact]
    public async Task An_apply_pressed_during_a_run_is_said_after_the_run_that_has_its_values()
    {
        bool pressed = false;
        var (orchestrator, bus, series, bars) = Stubbed((o, _) =>
        {
            if (!pressed) { pressed = true; o.AnnounceWhenRecalculated("s", "Later"); }
            return new();
        });
        orchestrator.AnnounceWhenRecalculated("s", "Earlier");
        await orchestrator.RecalculateAllAsync(bars, new[] { series }, default);
        Assert.Empty(bus.Log.OfType<FeedbackRequestEvent>());
        await orchestrator.RecalculateAllAsync(bars, new[] { series }, default);
        Assert.Equal("Later recalculated.", Assert.Single(bus.Log.OfType<FeedbackRequestEvent>()).Message);
    }

    [Fact]
    public async Task A_run_that_fails_says_so_instead()
    {
        var (orchestrator, bus, series, bars) = Stubbed((_, _) => throw new InvalidOperationException("boom"));
        orchestrator.AnnounceWhenRecalculated("s", "Mine");
        await orchestrator.RecalculateAllAsync(bars, new[] { series }, default);
        var said = Assert.Single(bus.Log.OfType<FeedbackRequestEvent>());
        Assert.Equal("Mine could not be recalculated.", said.Message);
        Assert.Equal(SpeechChannel.Interface, said.Channel);
    }

    [Fact]
    public async Task A_run_cancelled_part_way_waits_for_the_next()
    {
        using var cts = new CancellationTokenSource();
        bool cancel = true;
        var (orchestrator, bus, series, bars) = Stubbed((_, ct) =>
        {
            if (cancel) { cancel = false; cts.Cancel(); ct.ThrowIfCancellationRequested(); }
            return new();
        });
        orchestrator.AnnounceWhenRecalculated("s", "Mine");
        await orchestrator.RecalculateAllAsync(bars, new[] { series }, cts.Token);
        Assert.Empty(bus.Log.OfType<FeedbackRequestEvent>());
        await orchestrator.RecalculateAllAsync(bars, new[] { series }, default);
        Assert.Equal("Mine recalculated.", Assert.Single(bus.Log.OfType<FeedbackRequestEvent>()).Message);
    }

    [Fact]
    public void The_event_from_apply_reaches_the_orchestrator()
    {
        var bus = new SpyEventBus();
        var orchestrator = Substitute.For<IIndicatorOrchestrator>();
        using var service = new DataOrchestrationService(new MockWorkspaceStore(), Substitute.For<IDataManager>(),
            orchestrator, Substitute.For<IOrderBookHistoryService>(), bus,
            NullLogger<DataOrchestrationService>.Instance);
        bus.Publish(new IndicatorUpdatedEvent("s1", AnnounceAs: "My script"));
        orchestrator.Received(1).AnnounceWhenRecalculated("s1", "My script");
        bus.Publish(new IndicatorUpdatedEvent("s1"));
        orchestrator.Received(1).AnnounceWhenRecalculated(Arg.Any<string>(), Arg.Any<string>());
    }
}
