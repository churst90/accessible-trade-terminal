using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Logging;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Tests.StrategyGolden;
using NSubstitute;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>
/// An outline the old spec cannot hold (here: two entries) has no spec view, so the old coordinator and
/// auto-loader never saw it. They now run it through <c>CreateFromOutline</c>: start, stop, backtest,
/// warm-up, and coming back after a restart, without ever loading a strategy twice.
/// </summary>
public sealed class OutlineOnlyStrategyTests : IDisposable
{
    private readonly string _dir = TestTemp.NewDir("outline-only-");
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string d) { AppDataDirectory = d; CacheDirectory = d; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private sealed class RecordingEngine : IStrategyEngine
    {
        private readonly List<ActiveStrategy> _active = new();
        public IReadOnlyList<ActiveStrategy> ActiveStrategies => _active;
        public string AddStrategy(ITradingStrategy strategy, IDictionary<string, object>? parameters = null,
            StrategyExecutionMode mode = StrategyExecutionMode.Suggestion,
            string? specId = null, string? bindSymbol = null, ChartIdentity? bindChart = null)
        {
            string id = Guid.NewGuid().ToString("N");
            _active.Add(new ActiveStrategy(id, strategy, parameters ?? new Dictionary<string, object>(),
                mode, IsPaused: false, bindSymbol, specId));
            return id;
        }
        public void RemoveStrategy(string instanceId) => _active.RemoveAll(a => a.InstanceId == instanceId);
        public void PauseStrategy(string instanceId, bool paused) { }
        public void SetExecutionMode(string instanceId, StrategyExecutionMode mode) { }
    }

    private sealed class Rig
    {
        public readonly JsonStrategyLibrary Library;
        public readonly RecordingEngine Engine = new();
        public readonly IConfigurableStrategyFactory Factory;
        public readonly IBacktestWarmupAnalyzer Warmup = Substitute.For<IBacktestWarmupAnalyzer>();
        public readonly IStrategyBacktester Backtester = Substitute.For<IStrategyBacktester>();
        public readonly StrategyModalCoordinator Coordinator;

        public Rig(string dir)
        {
            Library = new JsonStrategyLibrary(new Paths(dir));
            Factory = new ConfigurableStrategyFactory(
                new ConditionEvaluator(new GoldenCatalog(), mtf: null), new RiskPlanResolver(null), new GoldenCatalog(),
                new NullEventBus(), outlines: Library);
            Coordinator = new StrategyModalCoordinator(Engine, Backtester, Warmup, Library, Factory,
                Substitute.For<IRoslynScriptingService>(), Library);
        }

        public StrategyAutoLoader Loader() =>
            new(Library, Factory, Engine, Substitute.For<IAppLogger>(), outlines: Library);
    }

    private static StrategySpec Golden(string id)
    {
        var c = StrategyGoldenCases.All().First();
        GoldenStrategy.TryOrigin(c.MakeStrategy(GoldenFixtures.Data(c.Csv)), out var s, out _);
        return s with { Id = id, Name = id, ExecutionMode = StrategyExecutionMode.Suggestion };
    }

    /// <summary>A runnable outline with two entries: the old spec holds one, so it has no spec view.</summary>
    private static Rig WithOutlineOnly(string dir, string id = "two", bool auto = false)
    {
        var rig = new Rig(dir);
        rig.Library.Upsert(Golden(id));
        var o = rig.Library.GetOutlineById(id)!;
        rig.Library.Upsert(o with
        {
            Entries = new[] { o.Entries[0], o.Entries[0] with { Number = 2 } },
            Properties = o.Properties with { IsAutoActivate = auto },
        });
        Assert.Null(rig.Library.GetById(id));
        Assert.NotNull(rig.Library.GetOutlineById(id));
        return rig;
    }

    [Fact]
    public void Start_runs_an_outline_with_no_spec_view_and_arms_it_for_the_next_launch()
    {
        var rig = WithOutlineOnly(_dir);

        var r = rig.Coordinator.StartSpec("two");

        Assert.True(r.IsSuccess, r.Message);
        var running = Assert.Single(rig.Engine.ActiveStrategies);
        Assert.Equal("two", running.SpecId);
        Assert.IsType<OutlineStrategy>(running.Strategy);
        Assert.True(rig.Library.GetOutlineById("two")!.Properties.IsAutoActivate);
    }

    [Fact]
    public void The_armed_flag_is_saved_to_disk()
    {
        var rig = WithOutlineOnly(_dir);
        rig.Coordinator.StartSpec("two");
        var reloaded = new JsonStrategyLibrary(new Paths(_dir));
        Assert.True(reloaded.GetOutlineById("two")!.Properties.IsAutoActivate);
    }

    [Fact]
    public void Starting_twice_leaves_one_instance()
    {
        var rig = WithOutlineOnly(_dir);
        rig.Coordinator.StartSpec("two");
        rig.Coordinator.StartSpec("two");
        Assert.Single(rig.Engine.ActiveStrategies);
    }

    [Fact]
    public void Stop_removes_the_instance_and_disarms_it()
    {
        var rig = WithOutlineOnly(_dir);
        rig.Coordinator.StartSpec("two");

        Assert.True(rig.Coordinator.StopSpec("two").IsSuccess);

        Assert.Empty(rig.Engine.ActiveStrategies);
        Assert.False(rig.Library.GetOutlineById("two")!.Properties.IsAutoActivate);
    }

    [Fact]
    public void Removing_the_running_instance_disarms_it()
    {
        var rig = WithOutlineOnly(_dir);
        rig.Coordinator.StartSpec("two");

        rig.Coordinator.RemoveActive(rig.Engine.ActiveStrategies[0].InstanceId);

        Assert.Empty(rig.Engine.ActiveStrategies);
        Assert.False(rig.Library.GetOutlineById("two")!.Properties.IsAutoActivate);
    }

    [Fact]
    public void Start_keeps_the_outline_execution_mode()
    {
        var rig = WithOutlineOnly(_dir);
        var o = rig.Library.GetOutlineById("two")!;
        rig.Library.Upsert(o with { Properties = o.Properties with { ExecutionMode = StrategyExecutionMode.Auto } });
        rig.Coordinator.StartSpec("two");
        Assert.Equal(StrategyExecutionMode.Auto, rig.Engine.ActiveStrategies[0].ExecutionMode);
    }

    [Fact]
    public void An_outline_the_factory_refuses_gets_a_plain_error_and_nothing_starts()
    {
        var rig = WithOutlineOnly(_dir);
        var o = rig.Library.GetOutlineById("two")!;
        rig.Library.Upsert(o with { Entries = Array.Empty<OutlineEntry>() });

        var r = rig.Coordinator.StartSpec("two");

        Assert.False(r.IsSuccess);
        Assert.Contains("cannot be run", r.Message);
        Assert.Empty(rig.Engine.ActiveStrategies);
        Assert.False(rig.Library.GetOutlineById("two")!.Properties.IsAutoActivate);
    }

    [Fact]
    public void An_unknown_id_is_still_not_found()
    {
        var rig = WithOutlineOnly(_dir);
        Assert.False(rig.Coordinator.StartSpec("nope").IsSuccess);
    }

    [Fact]
    public void Without_an_outline_library_an_outline_only_id_is_not_found()
    {
        var rig = WithOutlineOnly(_dir);
        var plain = new StrategyModalCoordinator(rig.Engine, rig.Backtester, rig.Warmup, rig.Library, rig.Factory,
            Substitute.For<IRoslynScriptingService>());
        Assert.False(plain.StartSpec("two").IsSuccess);
        Assert.Empty(rig.Engine.ActiveStrategies);
    }

    [Fact]
    public void Warm_up_for_an_outline_with_no_spec_view_is_the_default_floor()
    {
        var rig = WithOutlineOnly(_dir);

        var (bars, r) = rig.Coordinator.RecommendedWarmup("two");

        Assert.True(r.IsSuccess, r.Message);
        Assert.Equal(BacktestConfig.DefaultWarmupBars, bars);
    }

    [Fact]
    public async Task Backtest_runs_the_outline_strategy()
    {
        var rig = WithOutlineOnly(_dir);
        ITradingStrategy? ran = null;
        var expected = new BacktestResult(null!, Array.Empty<BacktestTrade>(), Array.Empty<(DateTime, double)>(), "done");
        rig.Backtester.RunAsync(Arg.Do<ITradingStrategy>(s => ran = s), Arg.Any<IReadOnlyList<Ohlcv>>(),
            Arg.Any<BacktestConfig>(), Arg.Any<WorkspaceState>()).Returns(Task.FromResult(expected));
        var c = StrategyGoldenCases.All().First();
        var data = GoldenFixtures.Data(c.Csv);

        var (result, status) = await rig.Coordinator.RunBacktestAsync("two", data, new BacktestConfig(), c.MakeState(data));

        Assert.True(status.IsSuccess, status.Message);
        Assert.Same(expected, result);
        Assert.IsType<OutlineStrategy>(ran);
    }

    [Fact]
    public async Task Backtest_of_an_outline_the_factory_refuses_says_so()
    {
        var rig = WithOutlineOnly(_dir);
        var o = rig.Library.GetOutlineById("two")!;
        rig.Library.Upsert(o with { Entries = Array.Empty<OutlineEntry>() });
        var c = StrategyGoldenCases.All().First();
        var data = GoldenFixtures.Data(c.Csv);

        var (result, status) = await rig.Coordinator.RunBacktestAsync("two", data, new BacktestConfig(), c.MakeState(data));

        Assert.Null(result);
        Assert.False(status.IsSuccess);
        Assert.Contains("cannot be run", status.Message);
    }

    [Fact]
    public async Task The_auto_loader_brings_an_armed_outline_only_strategy_back_once()
    {
        var rig = WithOutlineOnly(_dir, auto: true);
        var loader = rig.Loader();

        await loader.LoadAllAsync();
        await loader.LoadAllAsync();

        var running = Assert.Single(rig.Engine.ActiveStrategies);
        Assert.Equal("two", running.SpecId);
        Assert.IsType<OutlineStrategy>(running.Strategy);
    }

    // A restart must not change who places the orders: a Suggestion strategy that came back as
    // Auto would trade the account by itself. Both modes, so neither can be a fixed default.
    [Theory]
    [InlineData(StrategyExecutionMode.Suggestion)]
    [InlineData(StrategyExecutionMode.Auto)]
    public async Task The_auto_loader_keeps_the_outline_execution_mode(StrategyExecutionMode mode)
    {
        var rig = WithOutlineOnly(_dir, auto: true);
        var o = rig.Library.GetOutlineById("two")!;
        rig.Library.Upsert(o with { Properties = o.Properties with { ExecutionMode = mode } });

        await rig.Loader().LoadAllAsync();

        Assert.Equal(mode, Assert.Single(rig.Engine.ActiveStrategies).ExecutionMode);
    }

    [Fact]
    public async Task The_auto_loader_leaves_an_unarmed_outline_only_strategy_alone()
    {
        var rig = WithOutlineOnly(_dir, auto: false);
        await rig.Loader().LoadAllAsync();
        Assert.Empty(rig.Engine.ActiveStrategies);
    }

    [Fact]
    public async Task A_strategy_with_a_spec_view_is_loaded_once_not_twice()
    {
        var rig = new Rig(_dir);
        rig.Library.Upsert(Golden("one") with { IsAutoActivate = true });
        Assert.NotNull(rig.Library.GetById("one"));

        await rig.Loader().LoadAllAsync();

        Assert.Single(rig.Engine.ActiveStrategies);
    }

    [Fact]
    public async Task An_armed_outline_the_factory_refuses_is_announced_not_loaded()
    {
        var rig = WithOutlineOnly(_dir, auto: true);
        var o = rig.Library.GetOutlineById("two")!;
        rig.Library.Upsert(o with { Entries = Array.Empty<OutlineEntry>() });
        var bus = new EventBus();
        var heard = new List<FeedbackRequestEvent>();
        using var sub = bus.Subscribe<FeedbackRequestEvent>(heard.Add);
        var loader = new StrategyAutoLoader(rig.Library, rig.Factory, rig.Engine, Substitute.For<IAppLogger>(),
            eventBus: bus, outlines: rig.Library);

        await loader.LoadAllAsync();

        Assert.Empty(rig.Engine.ActiveStrategies);
        Assert.Single(heard, e => e.Message!.Contains("did not load"));
    }
}
