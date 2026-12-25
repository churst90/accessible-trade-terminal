using System.Globalization;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies.Outline;

public sealed record OutlineProblem(string Place, string Message)
{
    public override string ToString() => $"{Place}: {Message}";
}

public sealed record OutlineNote(string Place, string Message)
{
    public override string ToString() => $"{Place}: {Message}";
}

public sealed record OutlineCheckResult(
    IReadOnlyList<OutlineProblem> Problems,
    IReadOnlyList<OutlineNote> Notes);

public sealed class OutlineChecker
{
    public OutlineCheckResult Check(StrategyOutline outline)
    {
        var problems = new List<OutlineProblem>();
        var notes = new List<OutlineNote>();

        var byName = new Dictionary<string, OutlineCondition>(StringComparer.OrdinalIgnoreCase);
        foreach (var condition in outline.Conditions)
        {
            if (!byName.ContainsKey(condition.Name)) byName[condition.Name] = condition;
            if (!string.IsNullOrWhiteSpace(condition.Note))
                notes.Add(new OutlineNote(OutlinePlaces.Condition(condition), condition.Note!));
        }
        foreach (var entry in outline.Entries)
        {
            if (!string.IsNullOrWhiteSpace(entry.Note))
                notes.Add(new OutlineNote(OutlinePlaces.Entry(entry), entry.Note!));
        }
        foreach (var note in outline.Notes)
        {
            if (!string.IsNullOrWhiteSpace(note))
                notes.Add(new OutlineNote("Strategy", note));
        }

        var firstWithName = new Dictionary<string, OutlineCondition>(StringComparer.OrdinalIgnoreCase);
        foreach (var condition in outline.Conditions)
        {
            if (string.IsNullOrWhiteSpace(condition.Name)) continue;
            if (!firstWithName.TryGetValue(condition.Name, out var first))
                firstWithName[condition.Name] = condition;
            else
                problems.Add(new OutlineProblem(
                    OutlinePlaces.Condition(condition),
                    $"the name is already used by {first.Name}; names must be different."));
        }

        for (int conditionIndex = 0; conditionIndex < outline.Conditions.Count; conditionIndex++)
        {
            var condition = outline.Conditions[conditionIndex];
            string place = OutlinePlaces.Condition(condition);

            if (string.IsNullOrWhiteSpace(condition.Name))
            {
                problems.Add(new OutlineProblem($"Condition {conditionIndex + 1}", "it has no name."));
                continue;
            }

            if (condition.Name.Length > 40)
                problems.Add(new OutlineProblem(place, "the name is longer than 40 characters."));
            if (condition.Name.IndexOfAny(new[] { ',', ':', ';' }) >= 0)
                problems.Add(new OutlineProblem(place, "a name cannot have a comma, colon or semicolon."));

            for (int memberIndex = 0; memberIndex < condition.Members.Count; memberIndex++)
            {
                var member = condition.Members[memberIndex];
                if (member.Signal == null && string.IsNullOrWhiteSpace(member.ConditionName))
                {
                    problems.Add(new OutlineProblem(place, $"member {memberIndex + 1} has nothing chosen."));
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(member.ConditionName))
                {
                    if (string.Equals(member.ConditionName, condition.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        problems.Add(new OutlineProblem(place, "it uses itself."));
                    }
                    else if (!byName.ContainsKey(member.ConditionName))
                    {
                        problems.Add(new OutlineProblem(
                            place,
                            $"it uses {member.ConditionName}, which does not exist."));
                    }
                }
            }

            if (condition.Kind == ConditionKind.InThisOrder)
            {
                if (condition.Members.Count < 2)
                    problems.Add(new OutlineProblem(place, "in this order needs at least 2 steps."));
                if (condition.Members.Any(m => !string.IsNullOrWhiteSpace(m.ConditionName)))
                    problems.Add(new OutlineProblem(place, "in this order takes signals only for now."));
            }

            if (condition.Kind == ConditionKind.AtLeastPoints && condition.PointsNeeded.HasValue)
            {
                double maxPossible = MaxConditionPoints(condition, byName, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                if (condition.PointsNeeded.Value > maxPossible + 1e-9)
                {
                    problems.Add(new OutlineProblem(
                        place,
                        $"needs {Number(condition.PointsNeeded.Value)} points but the most possible is {Number(maxPossible)}."));
                }
            }
        }

        if (outline.Entries.Count == 0)
            problems.Add(new OutlineProblem(OutlinePlaces.Entries, "there are no entries."));

        foreach (var entry in outline.Entries)
        {
            string entryPlace = OutlinePlaces.Entry(entry);
            if (string.IsNullOrWhiteSpace(entry.WhenCondition))
                problems.Add(new OutlineProblem(entryPlace, "no condition is chosen."));
            else if (!byName.ContainsKey(entry.WhenCondition))
                problems.Add(new OutlineProblem(
                    entryPlace,
                    $"it uses {entry.WhenCondition}, which does not exist."));

            if (entry.Size == null && outline.Properties.DefaultSizing == null)
                problems.Add(new OutlineProblem(entryPlace, "no size. Set a default size in Properties."));

            CheckEntryOrder(entry, entryPlace, problems);

            if (entry.PercentOfEquity is { } pct && (pct <= 0 || pct > 100))
                problems.Add(new OutlineProblem(entryPlace, "the percent of equity must be more than 0 and at most 100."));

            // Every entry needs some way out, and a size by risk needs a stop to measure the risk
            // against (14.11 item 3). No stop alone is fine: targets, a trail, an exit on a
            // condition or after N bars can close it.
            bool hasStop = entry.Exits.Any(x => x.Kind == OutlineExitKind.Stop && x.Stop != null);
            bool hasWayOut = hasStop || entry.Exits.Any(x =>
                (x.Kind == OutlineExitKind.Targets && x.Rungs is { Count: > 0 })
                || x.Kind is OutlineExitKind.TrailByAtr or OutlineExitKind.ExitOnCondition or OutlineExitKind.ExitAfterBars);
            if (!hasWayOut)
                problems.Add(new OutlineProblem(entryPlace, "no way out. Add a stop, a target, a trail or an exit."));
            var sizing = entry.Size ?? outline.Properties.DefaultSizing;
            if (!hasStop && entry.PercentOfEquity == null
                && sizing is { Mode: SizingMode.FixedRiskPercent or SizingMode.FixedRiskCash })
                problems.Add(new OutlineProblem(entryPlace, "sized by risk but has no stop."));

            for (int exitIndex = 0; exitIndex < entry.Exits.Count; exitIndex++)
            {
                var exit = entry.Exits[exitIndex];
                string exitPlace = OutlinePlaces.Exit(entry, exitIndex + 1);
                switch (exit.Kind)
                {
                    case OutlineExitKind.Targets when exit.Rungs != null:
                        CheckTargetOrder(entry, exitIndex + 1, exit.Rungs, problems);
                        if (!hasStop && exit.Rungs.Any(r => r.Kind == TargetSourceKind.RiskRewardMultiple))
                            problems.Add(new OutlineProblem(exitPlace, "a target in risk multiples needs a stop to measure from."));
                        // More than 100 percent in all is not a problem: the run scales each target
                        // to its share, and the sentence says the shares (RiskPlanResolver.ClosedShares).
                        if (exit.Rungs.Any(r => r.ClosePortion <= 0))
                            problems.Add(new OutlineProblem(exitPlace, "a target closes zero percent or less."));
                        break;
                    case OutlineExitKind.ExitOnCondition:
                        if (string.IsNullOrWhiteSpace(exit.ConditionName))
                            problems.Add(new OutlineProblem(exitPlace, "no condition is chosen."));
                        else if (!byName.ContainsKey(exit.ConditionName))
                            problems.Add(new OutlineProblem(exitPlace, $"it uses {exit.ConditionName}, which does not exist."));
                        break;
                    case OutlineExitKind.ExitAfterBars:
                        if (exit.Bars < 1)
                            problems.Add(new OutlineProblem(exitPlace, "the number of bars is zero or less."));
                        break;
                    case OutlineExitKind.Breakeven when !hasStop:
                        problems.Add(new OutlineProblem(exitPlace, "it moves the stop, and the entry has no stop."));
                        break;
                    case OutlineExitKind.TrailByAtr:
                        if (!hasStop)
                            problems.Add(new OutlineProblem(exitPlace, "it trails the stop, and the entry has no stop."));
                        if (exit.AtrMultiple is { } mult && mult <= 0)
                            problems.Add(new OutlineProblem(exitPlace, "the ATR multiple is zero or less."));
                        if (exit.AtrMultiple != null && exit.AtrPeriod < 1)
                            problems.Add(new OutlineProblem(exitPlace, "the ATR period is less than 1."));
                        break;
                }
            }
        }

        if (outline.Properties.PyramidingLimit < 1)
            problems.Add(new OutlineProblem("Pyramiding", "the limit is less than 1."));

        for (int limitIndex = 0; limitIndex < outline.Limits.Count; limitIndex++)
        {
            var limit = outline.Limits[limitIndex];
            string limitPlace = OutlinePlaces.Limit(limitIndex + 1);
            switch (limit.Kind)
            {
                case OutlineLimitKind.MinRewardRisk when limit.Value <= 0:
                    problems.Add(new OutlineProblem(limitPlace, "the minimum reward to risk is zero or less."));
                    break;
                case OutlineLimitKind.TradingHours:
                    if (limit.EndValue is not { } end)
                        problems.Add(new OutlineProblem(limitPlace, "the trading hours have no end."));
                    else if (limit.Value < 0 || limit.Value >= 1440 || end < 0 || end >= 1440)
                        problems.Add(new OutlineProblem(limitPlace, "the hours must be between 00:00 and 23:59."));
                    else if (Math.Abs(end - limit.Value) < 1e-9)
                        problems.Add(new OutlineProblem(limitPlace, "the trading hours start and end at the same time."));
                    break;
                case OutlineLimitKind.MaxDailyLoss when limit.Value <= 0 || limit.Value > 100:
                    problems.Add(new OutlineProblem(limitPlace, limit.Value <= 0
                        ? "maximum daily loss is zero or less."
                        : "maximum daily loss is more than 100 percent."));
                    break;
                case OutlineLimitKind.MaxDrawdownHalt when limit.Value <= 0 || limit.Value > 100:
                    problems.Add(new OutlineProblem(limitPlace, limit.Value <= 0
                        ? "maximum drawdown is zero or less."
                        : "maximum drawdown is more than 100 percent."));
                    break;
                case OutlineLimitKind.WaitBarsAfterLoss when limit.Value < 1 || limit.Value != Math.Floor(limit.Value):
                    problems.Add(new OutlineProblem(limitPlace, "the wait must be a whole number of bars, at least 1."));
                    break;
                case OutlineLimitKind.MaxTradesPerDay when limit.Value < 1 || limit.Value != Math.Floor(limit.Value):
                    problems.Add(new OutlineProblem(limitPlace, "trades a day must be a whole number, at least 1."));
                    break;
            }
        }

        ReportCircles(outline, byName, problems);

        if (outline.PreOutlineSpec != null)
        {
            // A library keeps a spec it could not migrate; it is a problem until someone fixes it.
            string reason = outline.Notes.FirstOrDefault(n => n.StartsWith(OutlineMigrator.NotMigratedPrefix, StringComparison.Ordinal))
                ?? OutlineMigrator.NotMigratedPrefix + "the old saved spec is kept as it was.";
            problems.Add(new OutlineProblem("Strategy", reason));
        }

        return new OutlineCheckResult(problems, notes);
    }

    public IReadOnlyList<OutlineProblem> Check(StrategyOutline outline, out IReadOnlyList<OutlineNote> notes)
    {
        var result = Check(outline);
        notes = result.Notes;
        return result.Problems;
    }

    private static void CheckEntryOrder(OutlineEntry entry, string place, List<OutlineProblem> problems)
    {
        bool needsOffset = entry.Order != OutlineOrderType.Market;
        if (needsOffset && entry.Offset == null)
            problems.Add(new OutlineProblem(place, "a limit or stop order needs a price offset."));
        if (entry.Offset is { } o && (o.Amount <= 0 || (o.Unit == OutlineOffsetUnit.Atr && o.AtrPeriod < 1)))
            problems.Add(new OutlineProblem(place, "the price offset must be more than zero."));
        if (entry.Order == OutlineOrderType.StopLimit)
        {
            if (entry.LimitOffset == null)
                problems.Add(new OutlineProblem(place, "a stop limit order needs a limit offset."));
            else if (entry.LimitOffset.Amount <= 0)
                problems.Add(new OutlineProblem(place, "the limit offset must be more than zero."));
        }
        else if (entry.LimitOffset != null)
            problems.Add(new OutlineProblem(place, "a limit offset only belongs to a stop limit order."));
        if (entry.Order == OutlineOrderType.Market && (entry.Offset != null || entry.CancelAfterBars != null))
            problems.Add(new OutlineProblem(place, "a market order has no price offset and no cancel time."));
        if (entry.CancelAfterBars is < 1)
            problems.Add(new OutlineProblem(place, "cancel after bars is zero or less."));
    }

    private static void CheckTargetOrder(
        OutlineEntry entry, int exitNumber, IReadOnlyList<TpLadderRung> rungs, List<OutlineProblem> problems)
    {
        for (int i = 1; i < rungs.Count; i++)
        {
            var before = rungs[i - 1];
            var after = rungs[i];
            if (before.Kind != after.Kind) continue;

            double? sign = before.Kind switch
            {
                TargetSourceKind.RiskRewardMultiple => Compare(after.Multiple, before.Multiple),
                TargetSourceKind.PercentOfPrice => Compare(after.PercentValue, before.PercentValue),
                TargetSourceKind.FibExtension => Compare(after.FibLevel, before.FibLevel),
                // A short's targets fall, so for a fixed price "further" is lower.
                TargetSourceKind.Fixed => entry.Side == OrderSide.Sell
                    ? Compare(before.FixedPrice, after.FixedPrice)
                    : Compare(after.FixedPrice, before.FixedPrice),
                _ => null
            };
            if (sign is < 0)
            {
                string word = before.Kind == TargetSourceKind.Fixed && entry.Side == OrderSide.Sell ? "above" : "below";
                problems.Add(new OutlineProblem(
                    OutlinePlaces.Exit(entry, exitNumber),
                    $"target {i + 1} is {word} target {i}."));
            }
        }
    }

    private static double Compare(double a, double b) => a < b - 1e-12 ? -1 : a > b + 1e-12 ? 1 : 0;

    private static void ReportCircles(
        StrategyOutline outline,
        Dictionary<string, OutlineCondition> byName,
        List<OutlineProblem> problems)
    {
        var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var path = new List<string>();

        void Visit(string name)
        {
            if (state.TryGetValue(name, out int current))
            {
                if (current == 1)
                {
                    int startIndex = path.FindIndex(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase));
                    if (startIndex >= 0 && path.Count - startIndex >= 2)
                    {
                        var cycle = path.Skip(startIndex).ToList();
                        string others = string.Join(" and ", cycle.Skip(1));
                        problems.Add(new OutlineProblem(
                            OutlinePlaces.Condition(cycle[0]),
                            $"it goes round in a circle through {others}."));
                    }
                }
                return;
            }

            if (!byName.TryGetValue(name, out var condition)) return;

            state[name] = 1;
            path.Add(name);
            foreach (var member in condition.Members)
            {
                if (!string.IsNullOrWhiteSpace(member.ConditionName))
                    Visit(member.ConditionName!);
            }
            path.RemoveAt(path.Count - 1);
            state[name] = 2;
        }

        foreach (var condition in outline.Conditions)
            Visit(condition.Name);
    }

    private static double MaxConditionPoints(
        OutlineCondition condition,
        Dictionary<string, OutlineCondition> byName,
        HashSet<string> visiting)
    {
        if (condition.Kind == ConditionKind.InThisOrder) return 0;
        if (!visiting.Add(condition.Name)) return 0;

        double total = 0;
        foreach (var member in condition.Members)
            total += MaxMemberPoints(condition, member, byName, visiting);

        visiting.Remove(condition.Name);
        return total;
    }

    private static double MaxMemberPoints(
        OutlineCondition parent,
        OutlineMember member,
        Dictionary<string, OutlineCondition> byName,
        HashSet<string> visiting)
    {
        if (member.Signal != null && string.IsNullOrWhiteSpace(member.ConditionName))
            return Math.Max(0.0, member.Points);

        if (!string.IsNullOrWhiteSpace(member.ConditionName) && member.Signal == null)
        {
            if (parent.PointsRule == PointsRule.WhenTrue)
                return Math.Max(0.0, member.Points);
            if (byName.TryGetValue(member.ConditionName, out var child))
                return MaxConditionPoints(child, byName, visiting);
        }

        return 0;
    }

    private static string Number(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);
}
