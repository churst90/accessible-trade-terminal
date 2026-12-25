using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies;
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
/// Which engine a strategy runs on. The factory is the one place that chooses, and the registry, the
/// auto-loader, the library facade and a workspace restore all go through it. A migrated strategy runs as
/// its outline; a not-migrated outline, a script, an edited copy and a Strategy Lab variant run as the spec.
/// </summary>
public sealed class OutlineLivePathChoiceTests : IDisposable
{
    private readonly string _dir = TestTemp.NewDir("outline-choice-");
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string d) { AppDataDirectory = d; CacheDirectory = d; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private static StrategySpec Golden(string id, bool auto = false)
    {
        var c = StrategyGoldenCases.All().First();
        GoldenStrategy.TryOrigin(c.MakeStrategy(GoldenFixtures.Data(c.Csv)), out var s, out _);
        return s with { Id = id, Name = id, IsAutoActivate = auto, ExecutionMode = StrategyExecutionMode.Auto };
    }

    private static StrategySpec NotMigratable(string id) => Golden(id) with
    {
        Conditions = new ConditionGroup("g", (LogicOperator)99, new ConditionNode[] { OutlineTestSupport.Marker("m") })
    };

    private JsonStrategyLibrary Library() => new(new Paths(_dir));

    private static ConfigurableStrategyFactory Factory(IOutlineLibrary? outlines) =>
        new(new ConditionEvaluator(new GoldenCatalog(), mtf: null), new RiskPlanResolver(null), new GoldenCatalog(),
            new NullEventBus(), outlines: outlines);

    [Fact]
    public void The_factory_gives_a_migrated_strategy_as_its_outline()
    {
        var lib = Library();
        lib.Upsert(Golden("one"));
        var made = Factory(lib).Create(lib.GetById("one")!);
        Assert.IsType<OutlineStrategy>(made);
        Assert.Equal("one", made.Name);
    }

    [Fact]
    public void The_factory_keeps_the_spec_when_it_has_no_outline_library()
    {
        var lib = Library();
        lib.Upsert(Golden("one"));
        Assert.IsType<ConfigurableStrategy>(Factory(null).Create(lib.GetById("one")!));
    }

    [Fact]
    public void A_not_migrated_outline_runs_from_its_old_spec()
    {
        var lib = Library();
        lib.Upsert(NotMigratable("bad"));
        Assert.NotNull(lib.GetOutlineById("bad")!.PreOutlineSpec);
        var spec = lib.GetById("bad");
        Assert.NotNull(spec);
        Assert.IsType<ConfigurableStrategy>(Factory(lib).Create(spec!));
    }

    [Fact]
    public void An_edited_copy_or_a_lab_variant_of_a_migrated_spec_stays_on_the_spec()
    {
        var lib = Library();
        lib.Upsert(Golden("one"));
        var variant = lib.GetById("one")! with { Description = "an unsaved edit" };
        Assert.IsType<ConfigurableStrategy>(Factory(lib).Create(variant));
        var other = lib.GetById("one")! with { Risk = lib.GetById("one")!.Risk with { MinRewardRiskRatio = 9.0 } };
        Assert.IsType<ConfigurableStrategy>(Factory(lib).Create(other));
    }

    [Fact]
    public void A_script_strategy_stays_on_the_spec_path()
    {
        var lib = Library();
        var scripted = Golden("scr") with { RoslynSource = "// source" };
        lib.Upsert(scripted);
        Assert.IsType<ConfigurableStrategy>(Factory(lib).Create(lib.GetById("scr")!));
    }

    [Fact]
    public void CreateFromOutline_gives_null_for_a_not_migrated_outline_and_a_strategy_for_a_migrated_one()
    {
        var lib = Library();
        lib.Upsert(Golden("one"));
        lib.Upsert(NotMigratable("bad"));
        var f = Factory(lib);
        Assert.IsType<OutlineStrategy>(f.CreateFromOutline(lib.GetOutlineById("one")!));
        Assert.Null(f.CreateFromOutline(lib.GetOutlineById("bad")!));
    }

    private sealed class NoPlugins : IStrategyPluginRegistry
    {
        public IReadOnlyList<ITradingStrategy> Templates { get; } = Array.Empty<ITradingStrategy>();
        public IReadOnlyList<string> LoadedPluginNames { get; } = Array.Empty<string>();
        public void Initialize() { }
        public void UnloadAll() { }
    }

    [Fact]
    public void The_registry_makes_the_right_engine_for_each()
    {
        var lib = Library();
        lib.Upsert(Golden("one"));
        lib.Upsert(NotMigratable("bad"));
        var registry = new StrategyRegistry(lib, Factory(lib), new NoPlugins());
        Assert.IsType<OutlineStrategy>(registry.CreateInstance("one"));
        Assert.IsType<ConfigurableStrategy>(registry.CreateInstance("bad"));
    }

    [Fact]
    public async Task The_auto_loader_activates_the_right_engine_for_each()
    {
        var lib = Library();
        lib.Upsert(Golden("one", auto: true));
        lib.Upsert(NotMigratable("bad") with { IsAutoActivate = true });
        var added = new List<ITradingStrategy>();
        var engine = Substitute.For<IStrategyEngine>();
        engine.AddStrategy(Arg.Do<ITradingStrategy>(added.Add), Arg.Any<IDictionary<string, object>>(),
            Arg.Any<StrategyExecutionMode>(), Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<ChartIdentity?>()).Returns("x");
        var loader = new StrategyAutoLoader(lib, Factory(lib), engine, Substitute.For<IAppLogger>());
        await loader.LoadAllAsync();
        Assert.Equal(2, added.Count);
        Assert.Single(added, s => s is OutlineStrategy);
        Assert.Single(added, s => s is ConfigurableStrategy);
    }

    [Fact]
    public void A_live_bar_through_an_outline_gives_the_same_signal_as_the_spec_does()
    {
        var c = StrategyGoldenCases.All().First();
        var data = GoldenFixtures.Data(c.Csv);
        var lib = Library();
        lib.Upsert(Golden("one"));
        var spec = lib.GetById("one")!;
        var viaOutline = Factory(lib).Create(spec);
        var viaSpec = Factory(null).Create(spec);
        var state = c.MakeState(data) with { IsBacktesting = false, Identity = new ChartIdentity("Spot", "binance", "BTC/USDT", "1h") };
        viaOutline.Initialize(data.Take(1).ToList(), state, new Dictionary<string, object>());
        viaSpec.Initialize(data.Take(1).ToList(), state, new Dictionary<string, object>());
        int signals = 0;
        for (int n = 1; n <= 250; n++)
        {
            var h = data.Take(n).ToList();
            var a = viaSpec.OnBar(h[^1], h, state);
            var b = viaOutline.OnBar(h[^1], h, state);
            Assert.Equal(a == null, b == null);
            if (a == null || b == null) continue;
            signals++;
            Assert.Equal((a.Side, a.OrderType, a.Quantity, a.LimitPrice, a.StopLoss, a.TakeProfit),
                         (b.Side, b.OrderType, b.Quantity, b.LimitPrice, b.StopLoss, b.TakeProfit));
            Assert.Equal(a.TpLadder, b.TpLadder);
            Assert.Equal(a.TpClosePortions, b.TpClosePortions);
            Assert.Equal(a.StopAdjust, b.StopAdjust);
        }
        Assert.True(signals > 0, "no live signal in 250 bars; the comparison proved nothing");
    }
}
