using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

public class RuntimeIndicatorRegistryTests
{
    private const string Code = "PINE_TEST01";

    private static IIndicatorProvider Provider(string code = Code, int window = 321)
    {
        var p = Substitute.For<IIndicatorProvider>();
        p.Name.Returns("Pine Stub");
        p.GetIndicators().Returns(new List<IndicatorMetadata>
        {
            new()
            {
                Code = code, Name = "Pine Stub", Category = "Pine Script",
                Causality = ComponentCausality.Causal,
                Components = new List<IndicatorComponentMetadata>
                {
                    new() { Name = "p0", DisplayName = "Line", DisplayType = ComponentDisplayType.Line,
                            Causality = ComponentCausality.Causal },
                },
            },
        });
        p.GetStabilityWindow(code, Arg.Any<Dictionary<string, object>>()).Returns(window);
        return p;
    }

    private static StrategySpec Spec(string descriptorId) => new(
        Id: "spec.test", Name: "Test", Description: "test", Side: OrderSide.Buy,
        Conditions: new ConditionGroup("root", LogicOperator.And,
            new[] { (ConditionNode)new ConditionLeaf("leaf", descriptorId, LeafOperator.GreaterThan, 0) }),
        Risk: new RiskPlan(
            Stop: new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 1.0),
            TpLadder: Array.Empty<TpLadderRung>(),
            Sizing: new PositionSizing(Mode: SizingMode.FixedRiskPercent, RiskPercent: 0.005),
            Entry: new EntryTrigger(EntryTriggerKind.Immediate)));

    [Fact]
    public void IndicatorServiceSeesRegisteredAndStopsAfterUnregister()
    {
        var registry = new RuntimeIndicatorRegistry();
        var service = new IndicatorService(Array.Empty<IIndicatorProvider>(), NullLogger<IndicatorService>.Instance,
            runtimeIndicators: registry);
        var provider = Provider();
        registry.Register(provider);

        Assert.Contains(service.GetAvailableIndicators(), m => m.Code == Code);
        Assert.Equal(321, service.GetStabilityWindow(Code, new Dictionary<string, object>()));

        registry.Unregister(Code);
        Assert.DoesNotContain(service.GetAvailableIndicators(), m => m.Code == Code);
        Assert.Equal(200, service.GetStabilityWindow(Code, new Dictionary<string, object>()));
    }

    [Fact]
    public void IndicatorEngineSeesRegisteredAndStopsAfterUnregister()
    {
        var registry = new RuntimeIndicatorRegistry();
        var engine = new IndicatorEngine(
            Substitute.For<IIndicatorService>(), Substitute.For<ICustomIndicatorRegistry>(),
            Array.Empty<IIndicatorProvider>(), registry);
        var provider = Provider();
        registry.Register(provider);

        Assert.Same(provider, engine.GetProvider(Code));
        registry.Unregister(Code);
        Assert.Null(engine.GetProvider(Code));
    }

    [Fact]
    public void SignalCatalogRefreshesOnChangeAndDropsAfterUnregister()
    {
        var registry = new RuntimeIndicatorRegistry();
        var catalog = new SignalCatalog(Array.Empty<IIndicatorProvider>(), registry);
        registry.Register(Provider());

        Assert.Contains(catalog.All, d => d.IndicatorCode == Code);

        registry.Unregister(Code);
        Assert.DoesNotContain(catalog.All, d => d.IndicatorCode == Code);
    }

    [Fact]
    public void BacktestWarmupAnalyzerSeesRegisteredAndStopsAfterUnregister()
    {
        var registry = new RuntimeIndicatorRegistry();
        var catalog = new SignalCatalog(Array.Empty<IIndicatorProvider>(), registry);
        var analyzer = new BacktestWarmupAnalyzer(catalog, Array.Empty<IIndicatorProvider>(), registry);
        registry.Register(Provider(window: 500));
        var descriptor = catalog.All.First(d => d.IndicatorCode == Code);

        Assert.Equal(600, analyzer.RecommendedWarmup(Spec(descriptor.Id)));

        registry.Unregister(Code);
        Assert.Equal(60, analyzer.RecommendedWarmup(Spec(descriptor.Id)));
    }

    [Fact]
    public void TwoScopesAreSeparate()
    {
        var first = new RuntimeIndicatorRegistry();
        var second = new RuntimeIndicatorRegistry();
        first.Register(Provider());

        Assert.True(first.TryGet(Code, out _));
        Assert.False(second.TryGet(Code, out _));
        Assert.Empty(second.All);
    }

    [Fact]
    public void TwoScriptsWithTheSameTitleAreBothListedAndUnregisterOnlyDropsOne()
    {
        // Both stubs are named "Pine Stub": two imported scripts may share a title.
        var registry = new RuntimeIndicatorRegistry();
        var a = Provider("PINE_AAAA0001");
        var b = Provider("PINE_BBBB0002");
        registry.Register(a);
        registry.Register(b);
        Assert.Equal(2, registry.All.Count);
        registry.Unregister("PINE_AAAA0001");
        Assert.Same(b, Assert.Single(registry.All));
        Assert.True(registry.TryGet("PINE_BBBB0002", out var left));
        Assert.Same(b, left);
    }

    [Fact]
    public void RegisterRaisesChangedAndUnregisterRaisesItAgain()
    {
        var registry = new RuntimeIndicatorRegistry();
        int changes = 0;
        registry.Changed += () => changes++;
        registry.Register(Provider());
        registry.Unregister(Code);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void WebHostRegistersRuntimeRegistryPerScopeAndDesktopPerProcess()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "AccessibleTrader.slnx"))) root = Path.GetDirectoryName(root)!;
        string web = File.ReadAllText(Path.Combine(root, "AccessibleTrader.WebHost/ServiceCollectionExtensions.cs"));
        string desktop = File.ReadAllText(Path.Combine(root, "AccessibleTrader.BlazorClient/ServiceCollectionExtensions.cs"));
        Assert.Contains("AddScoped<IRuntimeIndicatorRegistry, RuntimeIndicatorRegistry>", web);
        Assert.Contains("AddSingleton<IRuntimeIndicatorRegistry, RuntimeIndicatorRegistry>", desktop);
    }
}
