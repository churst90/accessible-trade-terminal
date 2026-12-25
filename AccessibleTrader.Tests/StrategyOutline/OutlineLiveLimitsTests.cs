using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Tests.StrategyGolden;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>
/// What a live suggestion from an outline does that the old spec could not say or hold: it names the
/// limits it cannot apply (they need the account's fills), gives limit orders with a price, and says plainly
/// that it does not place stop orders. Deliberate differences from the spec path, so no parity is claimed.
/// </summary>
public sealed class OutlineLiveLimitsTests
{
    private static readonly IReadOnlyList<Ohlcv> Data = GoldenFixtures.Data(StrategyGoldenCases.Csv15);
    private const int Fire = 20;

    private static StrategyOutline Outline(Func<OutlineEntry, OutlineEntry>? entry = null, params OutlineLimit[] limits)
    {
        var leaf = GoldenStrategy.Leaf("m", "GOLDEN_MARKER.fire", LeafOperator.Fired);
        var risk = new RiskPlan(
            new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 0.3),
            new[] { new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 5.0, ClosePortion: 1.0) },
            new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 2),
            new EntryTrigger(EntryTriggerKind.Immediate),
            MinRewardRiskRatio: 0.2, StopAdjust: StopAdjustOnTp1.None, NotionalEquity: 10000);
        var o = new OutlineMigrator().Migrate(GoldenStrategy.Spec("live", OrderSide.Buy, leaf, risk));
        if (entry != null) o = o with { Entries = o.Entries.Select(entry).ToList() };
        return o with { Limits = o.Limits.Concat(limits).ToList() };
    }

    private static WorkspaceState State(bool backtesting = false)
    {
        var state = GoldenState.Build(Data);
        var fire = state.ActiveSeries.First(s => s.Config.IndicatorCode == "GOLDEN_MARKER").Data.ComponentData["fire"];
        for (int i = 0; i < fire.Length; i++) fire[i] = i == Fire ? 1.0 : double.NaN;
        return state with { IsBacktesting = backtesting, Identity = new ChartIdentity("Spot", "binance", "BTC/USDT", "15m") };
    }

    private static (List<StrategySignal?> Signals, OutlineLiveParityTests.Bus Bus) Drive(StrategyOutline outline, bool backtesting = false)
    {
        var bus = new OutlineLiveParityTests.Bus();
        var s = new OutlineStrategy(outline,
            new OutlineConditionEvaluator(new ConditionEvaluator(new GoldenCatalog(), mtf: null)),
            new RiskPlanResolver(null), bus, "live", null, new GoldenCatalog(), 0);
        var state = State(backtesting);
        s.Initialize(Data.Take(1).ToList(), state, new Dictionary<string, object>());
        var signals = new List<StrategySignal?>();
        for (int n = 1; n <= Fire + 3; n++)
        {
            var h = Data.Take(n).ToList();
            bus.Bar = n;
            signals.Add(s.OnBar(h[^1], h, state));
        }
        return (signals, bus);
    }

    [Fact]
    public void A_live_suggestion_names_the_limits_it_cannot_apply_once()
    {
        var (_, bus) = Drive(Outline(null,
            new OutlineLimit(OutlineLimitKind.MaxDailyLoss, 2), new OutlineLimit(OutlineLimitKind.WaitBarsAfterLoss, 3)));
        var line = Assert.Single(bus.Lines, l => l.Contains("applied in backtests only"));
        Assert.Contains("the daily loss limit, the wait after a loss are applied in backtests only", line);
        Assert.DoesNotContain("—", line);
    }

    [Fact]
    public void A_backtest_and_an_outline_without_those_limits_say_nothing_about_them()
    {
        Assert.DoesNotContain(Drive(Outline(null, new OutlineLimit(OutlineLimitKind.MaxDailyLoss, 2)), backtesting: true).Bus.Lines,
            l => l.Contains("backtests only"));
        Assert.DoesNotContain(Drive(Outline()).Bus.Lines, l => l.Contains("backtests only"));
    }

    [Fact]
    public void A_market_entry_gives_a_signal_with_its_stop_and_target()
    {
        var (signals, _) = Drive(Outline());
        var given = signals.Where(s => s != null).ToList();
        Assert.NotEmpty(given);
        var sig = given[0]!;
        Assert.Equal(OrderType.Market, sig.OrderType);
        Assert.Equal(OrderSide.Buy, sig.Side);
        Assert.NotNull(sig.StopLoss);
        Assert.Single(sig.TpLadder!);
    }

    [Fact]
    public void A_limit_entry_gives_a_limit_signal_with_its_price()
    {
        var (signals, _) = Drive(Outline(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 2.0) }));
        var sig = signals.First(s => s != null)!;
        Assert.Equal(OrderType.Limit, sig.OrderType);
        Assert.NotNull(sig.LimitPrice);
    }

    [Fact]
    public void A_stop_entry_is_not_given_live_and_the_strategy_says_why_once()
    {
        var (signals, bus) = Drive(Outline(e => e with { Order = OutlineOrderType.Stop, Offset = new(OutlineOffsetUnit.Percent, 1.5) }));
        Assert.All(signals, s => Assert.Null(s));
        var said = Assert.Single(bus.Lines, l => l.Contains("is a stop order"));
        Assert.Contains("Live suggestions place market and limit orders only", said);
    }
}
