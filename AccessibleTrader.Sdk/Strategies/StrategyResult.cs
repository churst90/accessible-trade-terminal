using AccessibleTrader.Sdk.Plugins;

namespace AccessibleTrader.Sdk.Strategies;

/// <summary>
/// One EXIT row. A position that closes in three rungs is three rows sharing an
/// <see cref="EntryId"/> and a <see cref="PositionId"/>; metrics group by position.
/// </summary>
public sealed record TradeRecord(
    string EntryId, string ExitId, OrderSide Side,
    DateTime EntryTime, double EntryPrice,
    DateTime ExitTime, double ExitPrice,
    double Quantity, double Pnl, double Commission,
    double Carry, double R, string ExitReason,
    int PositionId = 0, double? StopPrice = null, int BarsInTrade = 0,
    IReadOnlyDictionary<string, double>? FeatureSnapshot = null);

public sealed record EquityPoint(DateTime Date, double Equity);

public sealed record StrategyResult(
    FillRules RulesUsed, StrategyProperties PropertiesUsed,
    IReadOnlyList<TradeRecord> Trades,
    IReadOnlyList<EquityPoint> Equity,
    StrategyMetrics Metrics,
    IReadOnlyList<string> Notes,
    SameSideSignal SameSideSignalUsed = SameSideSignal.CloseAndReopen);
