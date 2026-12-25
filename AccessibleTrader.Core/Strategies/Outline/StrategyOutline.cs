using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies.Outline;

public enum ConditionKind
{
    AllOf,
    AnyOf,
    NoneOf,
    NotAllOf,
    AtLeastPoints,
    MoreThanZeroPoints,
    InThisOrder
}

public enum PointsRule
{
    WhenTrue,
    TrueSignalsInside
}

/// <param name="PreOutlineSpec">
/// Set only on an outline that could not be migrated: the old saved spec exactly as it was in
/// strategies.json, so nothing is lost. Such an outline has no entries and a "Not migrated" note.
/// </param>
public sealed record StrategyOutline(
    string Id,
    string Name,
    string Description,
    OutlineProperties Properties,
    IReadOnlyList<OutlineCondition> Conditions,
    IReadOnlyList<OutlineEntry> Entries,
    IReadOnlyList<OutlineLimit> Limits,
    IReadOnlyList<string> Notes,
    string? RoslynSource,
    StrategyProvenance? Provenance,
    DateTime CreatedUtc,
    DateTime UpdatedUtc,
    string? PreOutlineSpec = null
);

/// <param name="NotionalEquity">The equity the size is worked out against (RiskPlan.NotionalEquity).</param>
/// <param name="DefaultSizing">The size an entry uses when it has none of its own (RiskPlan.Sizing).</param>
/// <param name="PyramidingLimit">The most entries open on one side at once (StrategyProperties.PyramidingLimit). 1 is no adding.</param>
/// <param name="FillRules">Terminal (the default) or TradingView (StrategyProperties.FillRules).</param>
public sealed record OutlineProperties(
    StrategyExecutionMode ExecutionMode,
    bool IsAutoActivate,
    bool SignalsOnHeikinAshi,
    double NotionalEquity = 10000.0,
    PositionSizing? DefaultSizing = null,
    int PyramidingLimit = 1,
    FillRules FillRules = FillRules.Terminal
);

/// <param name="LegacyId">The Id the old condition group had (migration renames groups to "Entry group N"); the spec view gives the group this Id back. Null on a condition that did not come from migration.</param>
/// <param name="LegacyIsLeaf">The old tree was one bare leaf (no group); the spec view gives it back as that leaf.</param>
public sealed record OutlineCondition(
    string Name,
    ConditionKind Kind,
    IReadOnlyList<OutlineMember> Members,
    double? PointsNeeded = null,
    PointsRule PointsRule = PointsRule.WhenTrue,
    string? Note = null,
    string? LegacyId = null,
    bool LegacyIsLeaf = false
);

public sealed record OutlineMember(
    ConditionLeaf? Signal,
    string? ConditionName,
    double Points = 0,
    int Bars = 0
);

public enum OutlineOrderType
{
    /// <summary>At the next bar's open.</summary>
    Market,
    /// <summary>Waits for the price to come back by the entry's offset from the signal close.</summary>
    Limit,
    /// <summary>Waits for the price to run on by the entry's offset from the signal close.</summary>
    Stop,
    /// <summary>A stop at the offset, then a limit beyond it by the limit offset.</summary>
    StopLimit
}

public enum OutlineOffsetUnit
{
    /// <summary>A percent of the signal bar's close.</summary>
    Percent,
    /// <summary>A multiple of the ATR at the signal bar.</summary>
    Atr
}

/// <summary>
/// How far a limit or stop price sits from the signal bar's close. Percent: Amount percent of
/// the close. Atr: Amount times the Wilder ATR(AtrPeriod) at the signal bar.
/// </summary>
public sealed record OutlinePriceOffset(OutlineOffsetUnit Unit, double Amount, int AtrPeriod = 14);

public enum OutlineExitKind
{
    /// <summary>The protective stop (RiskPlan.Stop).</summary>
    Stop,
    /// <summary>The target ladder (RiskPlan.TpLadder).</summary>
    Targets,
    /// <summary>After target 1, move the stop to the entry (StopAdjustOnTp1.MoveToBreakeven).</summary>
    Breakeven,
    /// <summary>After target 1, trail the stop by ATR (StopAdjustOnTp1.TrailByAtr).</summary>
    TrailByAtr,
    /// <summary>Close the entry when the named condition is true.</summary>
    ExitOnCondition,
    /// <summary>Close the entry once it has been open this many bars.</summary>
    ExitAfterBars
}

/// <summary>
/// One exit of an entry. Stop holds <see cref="Stop"/>, Targets holds <see cref="Rungs"/>,
/// ExitOnCondition holds <see cref="ConditionName"/>, ExitAfterBars holds <see cref="Bars"/>.
/// TrailByAtr with <see cref="AtrMultiple"/> set trails by its own multiple and period; without it
/// the trail uses the stop's ATR numbers, as a migrated strategy always did.
/// </summary>
public sealed record OutlineExit(
    OutlineExitKind Kind,
    StopSource? Stop = null,
    IReadOnlyList<TpLadderRung>? Rungs = null,
    string? ConditionName = null,
    int Bars = 0,
    double? AtrMultiple = null,
    int AtrPeriod = 14
);

/// <param name="Exits">In order. Migration writes the stop, then the targets, then breakeven or trail.</param>
/// <param name="Size">This entry's own size; null uses <see cref="OutlineProperties.DefaultSizing"/>.</param>
/// <param name="LegacyTrigger">
/// The old RiskPlan.Entry exactly as saved, kept so nothing is lost. A trigger other than Immediate
/// arms the entry and waits for it, as the old strategy did. Null on an entry that did not come from migration.
/// </param>
/// <param name="Offset">For Limit, Stop and StopLimit: how far the price sits from the signal close.</param>
/// <param name="LimitOffset">For StopLimit: how far beyond the stop the limit sits.</param>
/// <param name="PercentOfEquity">A size of this percent of equity (a position worth that much). Wins over <paramref name="Size"/>.</param>
/// <param name="CancelAfterBars">A waiting limit or stop order is cancelled after this many bars. Null waits until it fills or the next signal replaces it.</param>
public sealed record OutlineEntry(
    int Number,
    string? Name,
    OrderSide Side,
    string WhenCondition,
    IReadOnlyList<OutlineExit> Exits,
    string? Note = null,
    PositionSizing? Size = null,
    OutlineOrderType Order = OutlineOrderType.Market,
    EntryTrigger? LegacyTrigger = null,
    OutlinePriceOffset? Offset = null,
    OutlinePriceOffset? LimitOffset = null,
    double? PercentOfEquity = null,
    int? CancelAfterBars = null
);

public enum OutlineLimitKind
{
    /// <summary>Skip a trade whose first target pays less than Value to 1 (RiskPlan.MinRewardRiskRatio).</summary>
    MinRewardRisk,
    /// <summary>Enter only on signals from bars that start from Value minutes after midnight up to, not including, EndValue. Past midnight when the end is earlier.</summary>
    TradingHours,
    /// <summary>No new entries for the rest of a day once the day's closed trades have lost Value percent of the day's starting equity.</summary>
    MaxDailyLoss,
    /// <summary>No new entries for the rest of the run once equity is Value percent below its best.</summary>
    MaxDrawdownHalt,
    /// <summary>No new entries for Value bars after a trade closes at a loss.</summary>
    WaitBarsAfterLoss,
    /// <summary>At most Value entries filled on one calendar day.</summary>
    MaxTradesPerDay
}

/// <summary>
/// A limit. <see cref="Value"/> is the number the kind names; <see cref="EndValue"/> is the end of
/// a trading-hours window (both in minutes after midnight, the bar's own clock).
/// </summary>
public sealed record OutlineLimit(OutlineLimitKind Kind, double Value, string? Note = null, double? EndValue = null);
