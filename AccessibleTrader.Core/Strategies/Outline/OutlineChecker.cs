using System.Globalization;
using AccessibleTrader.Core.Strategies.Outline;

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
                notes.Add(new OutlineNote($"Condition {condition.Name}", condition.Note!));
        }
        foreach (var entry in outline.Entries)
        {
            if (!string.IsNullOrWhiteSpace(entry.Note))
                notes.Add(new OutlineNote($"Entry {entry.Number}", entry.Note!));
        }
        foreach (var note in outline.Notes)
        {
            if (!string.IsNullOrWhiteSpace(note))
                notes.Add(new OutlineNote("Strategy", note));
        }

        var duplicateGroups = outline.Conditions
            .GroupBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1);
        foreach (var group in duplicateGroups)
            problems.Add(new OutlineProblem(
                "Condition names must be different",
                $"{group.First().Name} is used twice."));

        foreach (var condition in outline.Conditions)
        {
            string place = $"Condition {condition.Name}";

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

        foreach (var entry in outline.Entries)
        {
            if (!byName.ContainsKey(entry.WhenCondition))
                problems.Add(new OutlineProblem(
                    $"Entry {entry.Number}",
                    $"it uses {entry.WhenCondition}, which does not exist."));
        }

        ReportCircles(outline, byName, problems);

        return new OutlineCheckResult(problems, notes);
    }

    public IReadOnlyList<OutlineProblem> Check(StrategyOutline outline, out IReadOnlyList<OutlineNote> notes)
    {
        var result = Check(outline);
        notes = result.Notes;
        return result.Problems;
    }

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
                            $"Condition {cycle[0]}",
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
