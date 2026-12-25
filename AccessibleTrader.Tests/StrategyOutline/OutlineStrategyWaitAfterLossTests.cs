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
/// "Wait N bars after a loss", end to end through the backtester, in both fill modes. The rule: N
/// whole bars pass after the bar the loss closed on, so the first entry that can FILL is on bar
/// loss + N + 1 whether orders fill at the next open or at the signal bar's close.
/// </summary>
public sealed class OutlineStrategyWaitAfterLossTests
{
    private static readonly IReadOnlyList<Ohlcv> Data = GoldenFixtures.Data(StrategyGoldenCases.Csv15);

    /// <summary>The first signal, which opens a long a stop of 0.3 percent loses on bar <see cref="LossBar"/> in both fill modes.</summary>
    private const int FirstSignal = 20;
    private const int LossBar = 28;

    private static StrategyOutline Outline(int wait)
    {
        var leaf = GoldenStrategy.Leaf("m", "GOLDEN_MARKER.fire", LeafOperator.Fired);
        var risk = new RiskPlan(
            new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 0.3),
            new[] { new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 5.0, ClosePortion: 1.0) },
            new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 2),
            new EntryTrigger(EntryTriggerKind.Immediate),
            MinRewardRiskRatio: 0.2, StopAdjust: StopAdjustOnTp1.None, NotionalEquity: 10000);
        var outline = new OutlineMigrator().Migrate(GoldenStrategy.Spec("wait", OrderSide.Buy, leaf, risk));
        return outline with { Limits = outline.Limits.Append(new OutlineLimit(OutlineLimitKind.WaitBarsAfterLoss, wait)).ToList() };
    }

    /// <summary>The marker fires on exactly these bars, so the entry condition is true on these and false on every other.</summary>
    private static WorkspaceState StateFiringOn(params int[] bars)
    {
        var state = GoldenState.Build(Data);
        var fire = state.ActiveSeries.First(s => s.Config.IndicatorCode == "GOLDEN_MARKER").Data.ComponentData["fire"];
        for (int i = 0; i < fire.Length; i++) fire[i] = bars.Contains(i) ? 1.0 : double.NaN;
        return state;
    }

    private static int BarOf(DateTime time)
    {
        for (int i = 0; i < Data.Count; i++) if (Data[i].Date == time) return i;
        return -1;
    }

    /// <summary>The bars the trades were entered on and exited on.</summary>
    private static async Task<(int[] Entries, int[] Exits)> Run(int wait, bool fillOnBarClose, int secondSignal)
    {
        var strategy = new OutlineStrategy(
            Outline(wait),
            new OutlineConditionEvaluator(new ConditionEvaluator(new GoldenCatalog(), mtf: null, levels: null)),
            new RiskPlanResolver(null));
        strategy.UseFillOnBarClose(fillOnBarClose);
        var result = await new StrategyBacktester().RunAsync(
            strategy, Data, new BacktestConfig(WarmupBars: 0, ReplayProfiles: false), StateFiringOn(FirstSignal, secondSignal));
        return (result.Trades.Select(t => BarOf(t.EntryTime)).ToArray(), result.Trades.Select(t => BarOf(t.ExitTime ?? default)).ToArray());
    }

    [Fact]
    public async Task The_first_trade_loses_on_the_same_bar_in_both_modes()
    {
        var (nextOpen, nextOpenExits) = await Run(3, false, FirstSignal + 1);
        var (atClose, atCloseExits) = await Run(3, true, FirstSignal + 1);
        Assert.Equal(FirstSignal + 1, nextOpen[0]);
        Assert.Equal(FirstSignal, atClose[0]);
        Assert.Equal(LossBar, nextOpenExits[0]);
        Assert.Equal(LossBar, atCloseExits[0]);
    }

    // Wait 3 after the loss on bar 28: bars 29, 30 and 31 pass, so the first fill is on bar 32.

    [Fact]
    public async Task Next_open_fills_wait_3_blocks_a_signal_on_bar_30()
    {
        var (entries, _) = await Run(3, false, LossBar + 2);
        Assert.Single(entries);
    }

    [Fact]
    public async Task Next_open_fills_wait_3_lets_a_signal_on_bar_31_fill_on_bar_32()
    {
        var (entries, _) = await Run(3, false, LossBar + 3);
        Assert.Equal(new[] { FirstSignal + 1, LossBar + 4 }, entries);
    }

    [Fact]
    public async Task Bar_close_fills_wait_3_blocks_a_signal_on_bar_31()
    {
        var (entries, _) = await Run(3, true, LossBar + 3);
        Assert.Single(entries);
    }

    [Fact]
    public async Task Bar_close_fills_wait_3_lets_a_signal_on_bar_32_fill_on_bar_32()
    {
        var (entries, _) = await Run(3, true, LossBar + 4);
        Assert.Equal(new[] { FirstSignal, LossBar + 4 }, entries);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public async Task The_first_fill_is_wait_plus_1_bars_after_the_loss_in_both_modes(int wait)
    {
        // The signal that fills on bar loss + wait + 1: one bar earlier at the next open, on it at the close.
        var (nextOpen, _) = await Run(wait, false, LossBar + wait);
        var (atClose, _) = await Run(wait, true, LossBar + wait + 1);
        Assert.Equal(LossBar + wait + 1, nextOpen[1]);
        Assert.Equal(LossBar + wait + 1, atClose[1]);

        // One bar sooner is refused in each mode.
        Assert.Single((await Run(wait, false, LossBar + wait - 1)).Entries);
        Assert.Single((await Run(wait, true, LossBar + wait)).Entries);
    }
}
