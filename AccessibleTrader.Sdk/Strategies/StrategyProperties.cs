namespace AccessibleTrader.Sdk.Strategies;

public enum SizeMode { FixedQuantity, FixedCash, PercentOfEquity, RiskToStop }
public enum FillRules { Terminal, TradingView }

/// <summary>How <see cref="StrategyProperties.CommissionRate"/> is read.</summary>
public enum CommissionKind
{
    /// <summary>A fraction of each fill's value: 0.001 is 0.1 percent. Today's behaviour.</summary>
    Percent,
    /// <summary>A cash amount per fill, whatever its size.</summary>
    PerOrder,
    /// <summary>A cash amount per unit traded.</summary>
    PerUnit,
}

/// <summary>How <see cref="StrategyProperties.SlippagePercent"/> is read.</summary>
public enum SlippageUnit
{
    /// <summary>A fraction of the price: 0.0005 is 0.05 percent. Today's behaviour.</summary>
    Percent,
    /// <summary>A distance in price units, the same on every fill.</summary>
    PriceUnits,
}

/// <summary>
/// What a same-side signal does while a position is open. The backtest and live differ today and
/// the result says which was used.
/// </summary>
public enum SameSideSignal
{
    /// <summary>Close the position and open a new one at the next open. Today's backtest.</summary>
    CloseAndReopen,
    /// <summary>Keep the position, add nothing, and re-arm the stop and targets. Today's live engine.</summary>
    RearmOnly,
}

public sealed record StrategyProperties(
    double Capital = 10000,
    SizeMode SizeMode = SizeMode.RiskToStop,
    double SizeValue = 1.0,
    double CommissionRate = 0,
    double SlippagePercent = 0,
    double SpreadPercent = 0,
    int PyramidingLimit = 1,
    bool FillOnBarClose = false,
    FillRules FillRules = FillRules.Terminal,
    CommissionKind CommissionKind = CommissionKind.Percent,
    SlippageUnit SlippageUnit = SlippageUnit.Percent)
{
    /// <summary>
    /// Margin percent for long and short entries (TradingView's margin_long and margin_short). At
    /// 100 under the TradingView rules an entry that costs more than the free equity is not filled;
    /// at 0 it always fills. Init-only so the constructor signature of earlier releases is kept.
    /// </summary>
    public double MarginLong { get; init; } = 100;
    public double MarginShort { get; init; } = 100;

    /// <summary>
    /// The symbol's tick size. Under the TradingView rules fill prices are rounded to it; zero (the
    /// default) rounds nothing. An init property, not a constructor parameter, so the released
    /// constructor keeps its shape.
    /// </summary>
    public double Mintick { get; init; }

    /// <summary>
    /// Which trades a close or an exit that names one entry takes its contracts from. False (the
    /// default): from that entry. True, TradingView's <c>close_entries_rule="FIFO"</c> (its default):
    /// the size is still worked out from the named entry, but the contracts come off the oldest open
    /// trades first, whatever their names (TradingView probe p5, 2026-12-26).
    /// </summary>
    public bool CloseOldestFirst { get; init; }
}
