using AccessibleTrader.Sdk.Enums;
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
/// An outline's "max daily loss" and "max drawdown halt" are the broker's risk limits (STRATEGY_DESIGN 7.2
/// items 21 to 23, 14.11 item 2), end to end through the backtester on the golden 15-minute bars: reaching
/// one closes the trade, and the day (on the run's clock) or the run takes no more entries.
/// </summary>
public sealed class OutlineStrategyRiskLimitTests
{
    private static readonly IReadOnlyList<Ohlcv> Data = GoldenFixtures.Data(StrategyGoldenCases.Csv15);

    // Bar 20 is 2022-03-15 05:00 UTC; the long it opens at bar 21 goes against it at once. Bar 40 is the
    // same UTC and New York day. Bar 100 is 16 March 01:00 UTC: a new UTC day, still 15 March in New York
    // (summer time, UTC-4). Bar 120 is 16 March 06:00 UTC, 02:00 in New York: a new day on both clocks.
    private const int FirstSignal = 20;
    private const int SameDay = 40;
    private const int NextUtcDay = 100;
    private const int NextNewYorkDay = 120;

    private const string DayLabel = "Closed: daily loss limit reached";

    /// <summary>A long of 2 with a 0.3 percent stop and one limit; a hundredth of a percent of 10000 is 1.</summary>
    private static StrategyOutline Outline(OutlineLimit limit)
    {
        var leaf = GoldenStrategy.Leaf("m", "GOLDEN_MARKER.fire", LeafOperator.Fired);
        var risk = new RiskPlan(
            new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 0.3),
            new[] { new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 5.0, ClosePortion: 1.0) },
            new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 2),
            new EntryTrigger(EntryTriggerKind.Immediate),
            MinRewardRiskRatio: 0.2, StopAdjust: StopAdjustOnTp1.None, NotionalEquity: 10000);
        var outline = new OutlineMigrator().Migrate(GoldenStrategy.Spec("risk", OrderSide.Buy, leaf, risk));
        return outline with { Limits = outline.Limits.Append(limit).ToList() };
    }

    private static WorkspaceState StateFiringOn(MarketType market, params int[] bars)
    {
        var state = GoldenState.Build(Data) with { SelectedMarketType = market };
        var fire = state.ActiveSeries.First(s => s.Config.IndicatorCode == "GOLDEN_MARKER").Data.ComponentData["fire"];
        for (int i = 0; i < fire.Length; i++) fire[i] = bars.Contains(i) ? 1.0 : double.NaN;
        return state;
    }

    private static int BarOf(DateTime time)
    {
        for (int i = 0; i < Data.Count; i++) if (Data[i].Date == time) return i;
        return -1;
    }

    private static async Task<BacktestResult> Run(OutlineLimit limit, MarketType market, params int[] signals)
    {
        var strategy = new OutlineStrategy(
            Outline(limit),
            new OutlineConditionEvaluator(new ConditionEvaluator(new GoldenCatalog(), mtf: null, levels: null)),
            new RiskPlanResolver(null));
        return await new StrategyBacktester().RunAsync(
            strategy, Data, new BacktestConfig(WarmupBars: 0, ReplayProfiles: false), StateFiringOn(market, signals));
    }

    private static int[] Entries(BacktestResult r) => r.Trades.Select(t => BarOf(t.EntryTime)).ToArray();

    private static bool NewYorkKnown => ExchangeTime.UsEastern != TimeZoneInfo.Utc;

    [Fact]
    public async Task A_daily_loss_closes_the_trade_and_the_utc_day_takes_no_more_entries_on_a_crypto_run()
    {
        var result = await Run(new OutlineLimit(OutlineLimitKind.MaxDailyLoss, 0.01), MarketType.Crypto,
            FirstSignal, SameDay, NextUtcDay);

        Assert.Equal(DayLabel, result.Trades[0].ExitReason);
        Assert.Equal(new[] { FirstSignal + 1, NextUtcDay + 1 }, Entries(result));
        Assert.Contains(result.Notes!, n => n.Contains("dropped on a day the daily loss limit had been reached"));
    }

    [Fact]
    public async Task Without_the_limit_the_same_signals_all_trade()
    {
        // The vacuity check: the bars above are refused by the limit, not by anything else.
        var result = await Run(new OutlineLimit(OutlineLimitKind.MaxDailyLoss, 99), MarketType.Crypto,
            FirstSignal, SameDay, NextUtcDay);
        Assert.DoesNotContain(result.Trades, t => t.ExitReason == DayLabel);
        Assert.Contains(SameDay + 1, Entries(result));
    }

    [Fact]
    public async Task A_stock_run_counts_the_day_on_new_york_time()
    {
        if (!NewYorkKnown) return;
        var result = await Run(new OutlineLimit(OutlineLimitKind.MaxDailyLoss, 0.01), MarketType.Stock,
            FirstSignal, NextUtcDay, NextNewYorkDay);

        Assert.Equal(DayLabel, result.Trades[0].ExitReason);
        // 01:00 UTC on the 16th is still the 15th in New York: refused. 02:00 New York on the 16th: taken.
        Assert.Equal(new[] { FirstSignal + 1, NextNewYorkDay + 1 }, Entries(result));
    }

    [Fact]
    public async Task A_drawdown_halt_closes_and_stops_the_run_for_good()
    {
        var result = await Run(new OutlineLimit(OutlineLimitKind.MaxDrawdownHalt, 0.01), MarketType.Crypto,
            FirstSignal, NextUtcDay, NextNewYorkDay);

        // The first trade loses more than 1 of closed equity: nothing after it trades, on any day.
        Assert.Single(result.Trades);
        Assert.True(result.Trades[0].PnL < -1);
        Assert.Contains(result.Notes!, n => n.Contains("a risk limit stopped the run"));
    }
}
