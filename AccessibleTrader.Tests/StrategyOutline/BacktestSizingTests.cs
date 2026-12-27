using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Tests.StrategyGolden;
using NSubstitute;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>
/// A backtest sizes risk-percent trades from the strategy's notional equity, not the backtest's
/// starting capital, so the Results say "Trades were sized from the strategy's own account size, 25,000, not from Starting Capital." (Cody, 2026-12-27). The
/// coordinator says which strategies did, from the instance the backtest ran.
/// </summary>
public sealed class BacktestSizingTests : IDisposable
{
    private readonly string _dir = TestTemp.NewDir("backtest-sizing-");
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string d) { AppDataDirectory = d; CacheDirectory = d; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private static StrategySpec Golden(PositionSizing sizing)
    {
        var c = StrategyGoldenCases.All().First();
        GoldenStrategy.TryOrigin(c.MakeStrategy(GoldenFixtures.Data(c.Csv)), out var s, out _);
        return s with { Id = "s", Name = "s", Risk = s.Risk with { Sizing = sizing, NotionalEquity = 25000 } };
    }

    private static readonly PositionSizing RiskPercent = new(SizingMode.FixedRiskPercent, RiskPercent: 0.01);

    private async Task<double?> SizedFrom(StrategySpec spec, Func<StrategyOutline, StrategyOutline>? edit = null)
    {
        var library = new JsonStrategyLibrary(new Paths(_dir));
        library.Upsert(spec);
        var outline = library.GetOutlineById(spec.Id)!;
        if (edit != null) library.Upsert(edit(outline));
        ITradingStrategy? ran = null;
        var backtester = Substitute.For<IStrategyBacktester>();
        backtester.RunAsync(Arg.Do<ITradingStrategy>(s => ran = s), Arg.Any<IReadOnlyList<Ohlcv>>(), Arg.Any<BacktestConfig>(), Arg.Any<WorkspaceState>())
            .Returns(new BacktestResult(new StrategyMetrics(0, 0, 0, 0, 0, 0), Array.Empty<BacktestTrade>(), Array.Empty<(DateTime, double)>(), ""));
        var factory = new ConfigurableStrategyFactory(
            new ConditionEvaluator(new GoldenCatalog(), mtf: null), new RiskPlanResolver(null), new GoldenCatalog(),
            new NullEventBus(), outlines: library);
        var coordinator = new StrategyModalCoordinator(Substitute.For<IStrategyEngine>(), backtester,
            Substitute.For<IBacktestWarmupAnalyzer>(), library, factory, Substitute.For<IRoslynScriptingService>(), library);

        var bars = Enumerable.Range(0, 20).Select(i => new Ohlcv(new DateTime(2026, 1, 1).AddDays(i), 100, 101, 99, 100, 1)).ToList();
        var (result, status) = await coordinator.RunBacktestAsync(spec.Id, bars, new BacktestConfig(1000, 0, 0, 0), WorkspaceState.Initial);

        Assert.NotNull(result);
        Assert.True(status.IsSuccess, status.Message);
        Assert.IsType<OutlineStrategy>(ran);
        return status.SizedFromNotional;
    }

    [Fact]
    public async Task A_risk_percent_strategy_is_sized_from_its_notional_equity()
    {
        Assert.Equal(25000, await SizedFrom(Golden(RiskPercent)));
        Assert.Equal("Trades were sized from the strategy's own account size, 25,000, not from Starting Capital.", BacktestSizing.Line(25000));
    }

    [Fact]
    public async Task A_fixed_quantity_or_cash_risk_is_not_sized_from_equity()
    {
        Assert.Null(await SizedFrom(Golden(new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 2))));
        Assert.Null(await SizedFrom(Golden(new PositionSizing(SizingMode.FixedRiskCash, RiskCash: 50))));
    }

    [Fact]
    public async Task A_percent_of_equity_position_is_sized_from_the_runs_own_equity()
    {
        Assert.Null(await SizedFrom(Golden(RiskPercent), o => o with { Entries = new[] { o.Entries[0] with { PercentOfEquity = 10 } } }));
    }

    [Fact]
    public async Task One_risk_percent_entry_of_two_is_enough()
    {
        Assert.Equal(25000, await SizedFrom(Golden(new PositionSizing(SizingMode.FixedQuantity)), o => o with
        {
            Entries = new[] { o.Entries[0], o.Entries[0] with { Number = 2, Size = RiskPercent } },
        }));
    }

    [Fact]
    public void A_spec_run_as_itself_is_sized_from_the_notional_until_an_account_reports_a_balance()
    {
        var spec = Golden(RiskPercent);
        ConfigurableStrategy Make(Func<double?>? equity) => new(spec,
            new ConditionEvaluator(new GoldenCatalog(), mtf: null), new RiskPlanResolver(null), new GoldenCatalog(),
            new NullEventBus(), "i", accountEquity: equity);

        Assert.Equal(25000, BacktestSizing.NotionalEquity(Make(null)));
        Assert.Equal(25000, BacktestSizing.NotionalEquity(Make(() => null)));
        Assert.Null(BacktestSizing.NotionalEquity(Make(() => 500)));
        Assert.Null(BacktestSizing.NotionalEquity(new ConfigurableStrategy(spec with { Risk = spec.Risk with { Sizing = new PositionSizing(SizingMode.FixedQuantity) } },
            new ConditionEvaluator(new GoldenCatalog(), mtf: null), new RiskPlanResolver(null), new GoldenCatalog(), new NullEventBus(), "i")));
    }
}
