using AccessibleTrader.Sdk.Plugins;

namespace AccessibleTrader.Sdk.Strategies;

/// <param name="StopPrice">Original stop price from the entry signal (for R-multiple math).</param>
/// <param name="BarsInTrade">Number of bars between entry and exit (for hold-time stats).</param>
/// <param name="FeatureSnapshot">v11 diagnostic: snapshot of every numeric indicator component
/// value from the workspace's active series at the entry decision bar. Keyed by
/// "{IndicatorCode}.{ComponentName}". Null when no indicators are loaded or capture is disabled.
/// Used by the trade-level CSV export to find which features discriminate winners from losers
/// without having to instrument the strategy spec itself.</param>
public record BacktestTrade(
    DateTime EntryTime,
    double EntryPrice,
    OrderSide Side,
    double Quantity,
    DateTime? ExitTime,
    double? ExitPrice,
    double? PnL,
    string ExitReason,
    double? StopPrice = null,
    int BarsInTrade = 0,
    IReadOnlyDictionary<string, double>? FeatureSnapshot = null,

    /// <summary>
    /// Which POSITION this row belongs to. Rows sharing a value are exits from one entry.
    ///
    /// <para>Every row here is an EXIT, not a trade — a 3-rung take-profit ladder emits three
    /// rows for one entry. Counting rows as trades made win rate and profit factor
    /// incomparable to any external number: a ladder that fills TP1 and then stops out at
    /// breakeven reported 1 win / 1 loss = 50% WR on what was a small net win, and one that
    /// filled all three rungs reported three wins from a single entry.</para>
    ///
    /// <para>Zero means "not attributed", which is what a hand-built row or an older
    /// deserialised result carries. Metrics fall back to per-row counting for those, so an
    /// unattributed result is scored exactly as it was before rather than collapsing into one
    /// giant position.</para>
    /// </summary>
    int PositionId = 0
);

/// <param name="WarmupBars">Bars at the start of the input that were fed-only (no signals taken).</param>
/// <param name="EvaluatedBars">Bars evaluated for signals after warmup (max(0, TotalBars - WarmupBars - 1)); the final bar is reserved for closing an open position.</param>
/// <param name="AverageR">Mean reward/risk multiple actually achieved across closed trades that
/// had a known stop. NaN if no trades had stops.</param>
/// <param name="Expectancy">Average R per trade (same as AverageR — kept as a separate field
/// because the discretionary trader vocabulary uses both names).</param>
/// <param name="ProfitFactor">Sum(winning P&amp;L) / Sum(|losing P&amp;L|). NaN when no losers.</param>
/// <param name="AverageBarsInTrade">Mean hold time across all closed trades.</param>
/// <param name="LongestLosingStreak">Largest run of consecutive losing trades.</param>
public partial record BacktestResult(
    StrategyMetrics Metrics,
    IReadOnlyList<BacktestTrade> Trades,
    IReadOnlyList<(DateTime Date, double EquityValue)> EquityCurve,
    string SpeechSummary,
    int WarmupBars = 0,
    int EvaluatedBars = 0,
    double AverageR = double.NaN,
    double Expectancy = double.NaN,
    double ProfitFactor = double.NaN,
    double AverageBarsInTrade = 0.0,
    int LongestLosingStreak = 0,
    SameSideSignal SameSideSignalUsed = SameSideSignal.CloseAndReopen,
    IReadOnlyList<string>? Notes = null
);
