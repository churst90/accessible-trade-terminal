using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies.Outline;

public sealed class OutlineMigrator
{
    public const string EntryConditionName = "Entry condition";
    public const string MigratedPointsNote = "Migrated: a condition member counts the points of its true signals even when it is false.";
    public const string GroupInSequenceNote = "Never true: a group inside a sequence";

    public StrategyOutline Migrate(StrategySpec spec)
    {
        var built = new Dictionary<int, OutlineCondition>();
        int groupCounter = 0;
        int nextOrder = 1;

        string BuildNode(ConditionNode node, bool isRoot, bool insideSequence)
        {
            if (node is ConditionLeaf topLeaf)
            {
                string name = isRoot ? EntryConditionName : AllocateGroupName();
                int order = isRoot ? 0 : nextOrder++;
                built[order] = new OutlineCondition(
                    name,
                    ConditionKind.AllOf,
                    new[]
                    {
                        new OutlineMember(
                            topLeaf,
                            null,
                            topLeaf.Score,
                            insideSequence ? topLeaf.WithinNBars : 0)
                    },
                    null,
                    PointsRule.TrueSignalsInside,
                    MigratedPointsNote,
                    LegacyId: topLeaf.Id,
                    LegacyIsLeaf: true);
                return name;
            }

            var group = (ConditionGroup)node;
            string conditionName = isRoot ? EntryConditionName : AllocateGroupName();
            int conditionOrder = isRoot ? 0 : nextOrder++;

            var kind = group.Logic switch
            {
                LogicOperator.And => ConditionKind.AllOf,
                LogicOperator.Or => ConditionKind.AnyOf,
                LogicOperator.Not => group.Children.Count == 1 ? ConditionKind.NoneOf : ConditionKind.NotAllOf,
                LogicOperator.Score => group.ScoreThreshold.HasValue
                    ? ConditionKind.AtLeastPoints
                    : ConditionKind.MoreThanZeroPoints,
                LogicOperator.Sequence => ConditionKind.InThisOrder,
                _ => throw new InvalidOperationException($"Unsupported logic operator {group.Logic}.")
            };

            bool isSequence = group.Logic == LogicOperator.Sequence;
            var members = new List<OutlineMember>(group.Children.Count);
            bool hasGroupInsideSequence = false;

            foreach (var child in group.Children)
            {
                if (child is ConditionLeaf leaf)
                {
                    members.Add(new OutlineMember(
                        leaf,
                        null,
                        leaf.Score,
                        isSequence ? leaf.WithinNBars : 0));
                }
                else if (child is ConditionGroup childGroup)
                {
                    if (isSequence) hasGroupInsideSequence = true;
                    string childName = BuildNode(childGroup, isRoot: false, insideSequence: isSequence);
                    members.Add(new OutlineMember(null, childName, 0, 0));
                }
                else
                {
                    throw new InvalidOperationException($"Unsupported condition node {child.GetType().Name}.");
                }
            }

            string note = hasGroupInsideSequence ? GroupInSequenceNote : MigratedPointsNote;
            built[conditionOrder] = new OutlineCondition(
                conditionName,
                kind,
                members,
                group.Logic == LogicOperator.Score ? group.ScoreThreshold : null,
                PointsRule.TrueSignalsInside,
                note,
                LegacyId: group.Id);
            return conditionName;

            string AllocateGroupName() => $"Entry group {++groupCounter}";
        }

        BuildNode(spec.Conditions, isRoot: true, insideSequence: false);

        var conditions = Enumerable.Range(0, built.Count)
            .Select(i => built[i])
            .ToList();

        string? entryNote = spec.Risk.Entry.Kind switch
        {
            EntryTriggerKind.Immediate => null,
            EntryTriggerKind.OnPullbackToLevel => "The old strategy asked for entry on pullback; this was never applied.",
            EntryTriggerKind.OnBreakoutOf => "The old strategy asked for entry on breakout; this was never applied.",
            EntryTriggerKind.OnNextNCandleClose => "The old strategy asked for entry on the next N candle close; this was never applied.",
            _ => $"The old strategy asked for entry on {spec.Risk.Entry.Kind}; this was never applied."
        };

        var entries = new List<OutlineEntry>
        {
            new(1, "Entry", spec.Side, EntryConditionName, ExitsFrom(spec.Risk), entryNote,
                Size: null, Order: OutlineOrderType.Market, LegacyTrigger: spec.Risk.Entry)
        };

        var limits = new List<OutlineLimit>();
        if (spec.Risk.MinRewardRiskRatio != 0)
            limits.Add(new OutlineLimit(OutlineLimitKind.MinRewardRisk, spec.Risk.MinRewardRiskRatio));

        return new StrategyOutline(
            spec.Id,
            spec.Name,
            spec.Description,
            new OutlineProperties(
                spec.ExecutionMode, spec.IsAutoActivate, spec.SignalsOnHeikinAshi,
                spec.Risk.NotionalEquity, spec.Risk.Sizing),
            conditions,
            entries,
            limits,
            Array.Empty<string>(),
            spec.RoslynSource,
            spec.Provenance,
            spec.CreatedUtc,
            spec.UpdatedUtc);
    }

    public const string NotMigratedPrefix = "Not migrated: ";

    /// <summary>
    /// What a library keeps for a saved spec Migrate could not take: the id and name, no entries, a
    /// "Not migrated: reason" note, and the spec's JSON exactly as it was. Nothing is dropped.
    /// </summary>
    public static StrategyOutline NotMigrated(
        string id, string name, string description, string reason, string originalJson,
        DateTime createdUtc = default, DateTime updatedUtc = default)
    {
        return new StrategyOutline(
            id, name, description,
            new OutlineProperties(StrategyExecutionMode.Suggestion, false, false),
            Array.Empty<OutlineCondition>(),
            Array.Empty<OutlineEntry>(),
            Array.Empty<OutlineLimit>(),
            new[] { NotMigratedPrefix + reason },
            null, null,
            createdUtc, updatedUtc,
            originalJson);
    }

    /// <summary>The exits a RiskPlan holds: stop, targets, then breakeven or trail.</summary>
    public static IReadOnlyList<OutlineExit> ExitsFrom(RiskPlan risk)
    {
        var exits = new List<OutlineExit> { new(OutlineExitKind.Stop, Stop: risk.Stop) };
        if (risk.TpLadder.Count > 0)
            exits.Add(new OutlineExit(OutlineExitKind.Targets, Rungs: risk.TpLadder));
        if (risk.StopAdjust == StopAdjustOnTp1.MoveToBreakeven)
            exits.Add(new OutlineExit(OutlineExitKind.Breakeven));
        else if (risk.StopAdjust == StopAdjustOnTp1.TrailByAtr)
            exits.Add(new OutlineExit(OutlineExitKind.TrailByAtr));
        return exits;
    }

    /// <summary>
    /// What an outline can say that the old saved spec cannot. ToSpec refuses it by name instead of
    /// dropping it: an outline with these items runs only through <see cref="OutlineStrategy"/>.
    /// </summary>
    private static void RefuseWhatTheOldSpecCannotHold(StrategyOutline outline)
    {
        var entry = outline.Entries[0];
        if (!entry.Exits.Any(e => e.Kind == OutlineExitKind.Stop && e.Stop != null))
            throw new InvalidOperationException("The old condition tree needs a stop on its entry.");
        if (outline.Limits.Any(l => l.Kind != OutlineLimitKind.MinRewardRisk))
            throw new InvalidOperationException("The old condition tree cannot hold hours, loss, drawdown, cool-down or trades a day limits.");
        if (entry.Order != OutlineOrderType.Market)
            throw new InvalidOperationException("The old condition tree places market orders only.");
        if (entry.PercentOfEquity != null)
            throw new InvalidOperationException("The old condition tree cannot size by percent of equity.");
        if (entry.CancelAfterBars != null)
            throw new InvalidOperationException("The old condition tree cannot cancel a waiting order.");
        if (outline.Properties.PyramidingLimit != 1 || outline.Properties.FillRules != FillRules.Terminal)
            throw new InvalidOperationException("The old condition tree cannot hold a pyramiding limit or the TradingView fill rules.");
        foreach (var exit in entry.Exits)
        {
            if (exit.Kind is OutlineExitKind.ExitOnCondition or OutlineExitKind.ExitAfterBars)
                throw new InvalidOperationException($"The old condition tree cannot hold the exit {exit.Kind}.");
            if (exit.Kind == OutlineExitKind.TrailByAtr && exit.AtrMultiple != null)
                throw new InvalidOperationException("The old condition tree trails with the stop's own ATR numbers.");
        }
    }

    /// <summary>
    /// The risk plan one entry stands for: its stop, targets, size, trigger and trail, the
    /// outline's minimum reward to risk and notional equity. ToSpec saves it; OutlineStrategy
    /// resolves it. Throws when the entry has no size, or no stop unless <paramref name="allowNoStop"/>
    /// (a run of the outline; the old saved form needs a stop).
    /// </summary>
    public static RiskPlan BuildRiskPlan(StrategyOutline outline, OutlineEntry entry, bool allowNoStop = false)
    {
        var sizing = entry.Size ?? outline.Properties.DefaultSizing
            ?? (entry.PercentOfEquity != null ? new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 1.0) : null)
            ?? throw new InvalidOperationException("The entry has no size and the properties have no default size.");
        var stopExit = entry.Exits.FirstOrDefault(e => e.Kind == OutlineExitKind.Stop);
        if (stopExit?.Stop == null && !allowNoStop)
            throw new InvalidOperationException("The entry has no stop, which the old condition tree needs.");
        var ladder = entry.Exits.Where(e => e.Kind == OutlineExitKind.Targets)
            .SelectMany(e => e.Rungs ?? Array.Empty<TpLadderRung>()).ToList();
        var adjust = entry.Exits.Any(e => e.Kind == OutlineExitKind.TrailByAtr) ? StopAdjustOnTp1.TrailByAtr
            : entry.Exits.Any(e => e.Kind == OutlineExitKind.Breakeven) ? StopAdjustOnTp1.MoveToBreakeven
            : StopAdjustOnTp1.None;
        var minRewardRisk = outline.Limits.Where(l => l.Kind == OutlineLimitKind.MinRewardRisk).ToList();
        return new RiskPlan(
            // With no stop (a run only, allowNoStop) the plan carries a stop the run never reads:
            // OutlineStrategy resolves it with hasStop false and places no stop order.
            stopExit?.Stop ?? new StopSource(StopSourceKind.PercentOfPrice),
            ladder,
            sizing,
            entry.LegacyTrigger ?? new EntryTrigger(),
            minRewardRisk.Count >= 1 ? minRewardRisk.Max(l => l.Value) : 0,
            adjust,
            outline.Properties.NotionalEquity);
    }

    public StrategySpec ToSpec(StrategyOutline outline)
    {
        if (outline.PreOutlineSpec != null)
            throw new InvalidOperationException("The outline was not migrated; it only holds the old saved spec.");
        var minRewardRisk = outline.Limits.Where(l => l.Kind == OutlineLimitKind.MinRewardRisk).ToList();
        if (minRewardRisk.Count > 1)
            throw new InvalidOperationException("The old condition tree holds one reward to risk limit.");
        if (outline.Entries.Count != 1)
            throw new InvalidOperationException("A migrated outline has exactly one entry.");

        RefuseWhatTheOldSpecCannotHold(outline);

        var entry = outline.Entries[0];
        var byName = new Dictionary<string, OutlineCondition>(StringComparer.OrdinalIgnoreCase);
        foreach (var condition in outline.Conditions)
            byName[condition.Name] = condition;

        var cache = new Dictionary<string, ConditionNode>(StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        ConditionNode BuildCondition(string conditionName)
        {
            if (!byName.TryGetValue(conditionName, out var condition))
                throw new InvalidOperationException($"Condition {conditionName} does not exist.");
            if (condition.PointsRule == PointsRule.WhenTrue)
                throw new InvalidOperationException(
                    $"Condition {condition.Name} uses WhenTrue points, which the old condition tree cannot represent.");
            if (cache.TryGetValue(condition.Name, out var cached)) return cached;
            if (!visiting.Add(condition.Name))
                throw new InvalidOperationException($"Condition {condition.Name} goes round in a circle.");

            string nodeId = condition.LegacyId ?? condition.Name;
            var children = new List<ConditionNode>(condition.Members.Count);
            foreach (var member in condition.Members)
            {
                if (member.Signal != null && member.ConditionName != null)
                    throw new InvalidOperationException(
                        $"Condition {condition.Name} has a member with both a signal and a condition.");
                if (member.Signal != null)
                {
                    var leaf = member.Signal with
                    {
                        Score = member.Points,
                        WithinNBars = condition.Kind == ConditionKind.InThisOrder
                            ? member.Bars
                            : member.Signal.WithinNBars
                    };
                    children.Add(leaf);
                }
                else if (!string.IsNullOrWhiteSpace(member.ConditionName))
                {
                    children.Add(BuildCondition(member.ConditionName));
                }
                else
                {
                    throw new InvalidOperationException(
                        $"Condition {condition.Name} has a member with nothing chosen.");
                }
            }

            if (condition.LegacyIsLeaf && children.Count == 1 && children[0] is ConditionLeaf onlyLeaf
                && condition.Kind == ConditionKind.AllOf)
            {
                visiting.Remove(condition.Name);
                cache[condition.Name] = onlyLeaf;
                return onlyLeaf;
            }

            ConditionNode node = condition.Kind switch
            {
                ConditionKind.AllOf => new ConditionGroup(nodeId, LogicOperator.And, children),
                ConditionKind.AnyOf => new ConditionGroup(nodeId, LogicOperator.Or, children),
                ConditionKind.NoneOf => children.Count <= 1
                    ? new ConditionGroup(nodeId, LogicOperator.Not, children)
                    : new ConditionGroup(
                        nodeId,
                        LogicOperator.Not,
                        new ConditionNode[]
                        {
                            new ConditionGroup(nodeId + " any", LogicOperator.Or, children)
                        }),
                ConditionKind.NotAllOf => new ConditionGroup(nodeId, LogicOperator.Not, children),
                ConditionKind.AtLeastPoints => new ConditionGroup(
                    nodeId,
                    LogicOperator.Score,
                    children,
                    condition.PointsNeeded),
                ConditionKind.MoreThanZeroPoints => new ConditionGroup(
                    nodeId,
                    LogicOperator.Score,
                    children,
                    null),
                ConditionKind.InThisOrder => new ConditionGroup(
                    nodeId,
                    LogicOperator.Sequence,
                    children),
                _ => throw new InvalidOperationException($"Unsupported condition kind {condition.Kind}.")
            };

            visiting.Remove(condition.Name);
            cache[condition.Name] = node;
            return node;
        }

        var root = BuildCondition(entry.WhenCondition);

        var risk = BuildRiskPlan(outline, entry);

        return new StrategySpec(
            outline.Id,
            outline.Name,
            outline.Description,
            entry.Side,
            root,
            risk,
            outline.Properties.ExecutionMode,
            outline.CreatedUtc,
            outline.UpdatedUtc,
            outline.Properties.IsAutoActivate,
            outline.RoslynSource,
            outline.Provenance,
            outline.Properties.SignalsOnHeikinAshi);
    }
}
