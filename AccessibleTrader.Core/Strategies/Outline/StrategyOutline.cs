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

public sealed record OutlineProperties(
    StrategyExecutionMode ExecutionMode,
    bool IsAutoActivate,
    bool SignalsOnHeikinAshi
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

public sealed record OutlineEntry(
    int Number,
    string? Name,
    OrderSide Side,
    string WhenCondition,
    RiskPlan Exits,
    string? Note = null
);

public sealed record OutlineLimit();
