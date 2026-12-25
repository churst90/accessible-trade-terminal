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
    DateTime UpdatedUtc
);

/// <param name="NotionalEquity">The equity the size is worked out against (RiskPlan.NotionalEquity).</param>
/// <param name="DefaultSizing">The size an entry uses when it has none of its own (RiskPlan.Sizing).</param>
public sealed record OutlineProperties(
    StrategyExecutionMode ExecutionMode,
    bool IsAutoActivate,
    bool SignalsOnHeikinAshi,
    double NotionalEquity = 10000.0,
    PositionSizing? DefaultSizing = null
);

public sealed record OutlineCondition(
    string Name,
    ConditionKind Kind,
    IReadOnlyList<OutlineMember> Members,
    double? PointsNeeded = null,
    PointsRule PointsRule = PointsRule.WhenTrue,
    string? Note = null
);

public sealed record OutlineMember(
    ConditionLeaf? Signal,
    string? ConditionName,
    double Points = 0,
    int Bars = 0
);

public enum OutlineOrderType
{
    /// <summary>At the next bar's open. The only order type the engine places today.</summary>
    Market
}

public enum OutlineExitKind
{
    /// <summary>The protective stop (RiskPlan.Stop).</summary>
    Stop,
    /// <summary>The target ladder (RiskPlan.TpLadder).</summary>
    Targets,
    /// <summary>After target 1, move the stop to the entry (StopAdjustOnTp1.MoveToBreakeven).</summary>
    Breakeven,
    /// <summary>After target 1, trail the stop by ATR (StopAdjustOnTp1.TrailByAtr).</summary>
    TrailByAtr
}

/// <summary>One exit of an entry. Stop holds <see cref="Stop"/>, Targets holds <see cref="Rungs"/>.</summary>
public sealed record OutlineExit(
    OutlineExitKind Kind,
    StopSource? Stop = null,
    IReadOnlyList<TpLadderRung>? Rungs = null
);

/// <param name="Exits">In order. Migration writes the stop, then the targets, then breakeven or trail.</param>
/// <param name="Size">This entry's own size; null uses <see cref="OutlineProperties.DefaultSizing"/>.</param>
/// <param name="LegacyTrigger">
/// The old RiskPlan.Entry exactly as saved, kept so nothing is lost. It was never applied: the
/// entry is a market order. Null on an entry that did not come from migration.
/// </param>
public sealed record OutlineEntry(
    int Number,
    string? Name,
    OrderSide Side,
    string WhenCondition,
    IReadOnlyList<OutlineExit> Exits,
    string? Note = null,
    PositionSizing? Size = null,
    OutlineOrderType Order = OutlineOrderType.Market,
    EntryTrigger? LegacyTrigger = null
);

public enum OutlineLimitKind
{
    /// <summary>Skip a trade whose first target pays less than Value to 1 (RiskPlan.MinRewardRiskRatio).</summary>
    MinRewardRisk
}

/// <summary>
/// A limit. Only the limits today's spec holds exist here (the reward to risk gate). Hours,
/// daily loss, drawdown halt, cool-down and trades a day are not in the model yet because the
/// engine cannot enforce them.
/// </summary>
public sealed record OutlineLimit(OutlineLimitKind Kind, double Value, string? Note = null);
