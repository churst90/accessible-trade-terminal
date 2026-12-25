using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies.Outline;

/// <summary>What a rename touched, so the window can say it.</summary>
public sealed record OutlineRenameResult(StrategyOutline Outline, int Conditions, int Entries);

/// <summary>
/// Pure edits of a <see cref="StrategyOutline"/>: each takes an outline and returns a new one.
/// The Strategies window keeps the old one on its undo stack. Nothing here speaks or saves.
/// </summary>
public static class OutlineEdits
{
    public static string NewConditionName(StrategyOutline o)
    {
        for (int i = o.Conditions.Count + 1; ; i++)
        {
            string name = $"New condition {i}";
            if (!o.Conditions.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))) return name;
        }
    }

    public static StrategyOutline AddCondition(StrategyOutline o, out OutlineCondition added)
    {
        added = new OutlineCondition(NewConditionName(o), ConditionKind.AllOf, Array.Empty<OutlineMember>());
        return o with { Conditions = o.Conditions.Append(added).ToList() };
    }

    public static StrategyOutline AddEntry(StrategyOutline o, out OutlineEntry added)
    {
        int number = o.Entries.Count == 0 ? 1 : o.Entries.Max(e => e.Number) + 1;
        string when = o.Conditions.Count > 0 ? o.Conditions[0].Name : "";
        added = new OutlineEntry(number, null, OrderSide.Buy, when, Array.Empty<OutlineExit>());
        return o with { Entries = o.Entries.Append(added).ToList() };
    }

    public static StrategyOutline AddExit(StrategyOutline o, int entryIndex, OutlineExit exit)
    {
        var entries = o.Entries.ToList();
        var e = entries[entryIndex];
        entries[entryIndex] = e with { Exits = e.Exits.Append(exit).ToList() };
        return o with { Entries = entries };
    }

    public static StrategyOutline AddLimit(StrategyOutline o, OutlineLimit limit) =>
        o with { Limits = o.Limits.Append(limit).ToList() };

    public static StrategyOutline ReplaceCondition(StrategyOutline o, int index, OutlineCondition c)
    {
        var list = o.Conditions.ToList(); list[index] = c; return o with { Conditions = list };
    }

    public static StrategyOutline ReplaceEntry(StrategyOutline o, int index, OutlineEntry e)
    {
        var list = o.Entries.ToList(); list[index] = e; return o with { Entries = list };
    }

    public static StrategyOutline ReplaceLimit(StrategyOutline o, int index, OutlineLimit l)
    {
        var list = o.Limits.ToList(); list[index] = l; return o with { Limits = list };
    }

    public static StrategyOutline ReplaceExit(StrategyOutline o, int entryIndex, int exitIndex, OutlineExit x)
    {
        var exits = o.Entries[entryIndex].Exits.ToList(); exits[exitIndex] = x;
        return ReplaceEntry(o, entryIndex, o.Entries[entryIndex] with { Exits = exits });
    }

    public static StrategyOutline DeleteCondition(StrategyOutline o, int index) =>
        o with { Conditions = o.Conditions.Where((_, i) => i != index).ToList() };

    public static StrategyOutline DeleteEntry(StrategyOutline o, int index) =>
        o with { Entries = o.Entries.Where((_, i) => i != index).ToList() };

    public static StrategyOutline DeleteExit(StrategyOutline o, int entryIndex, int exitIndex)
    {
        var e = o.Entries[entryIndex];
        return ReplaceEntry(o, entryIndex, e with { Exits = e.Exits.Where((_, i) => i != exitIndex).ToList() });
    }

    public static StrategyOutline DeleteLimit(StrategyOutline o, int index) =>
        o with { Limits = o.Limits.Where((_, i) => i != index).ToList() };

    /// <summary>Moves an item one place; returns the same list when it is already at the edge.</summary>
    public static IReadOnlyList<T> Move<T>(IReadOnlyList<T> list, int index, int delta)
    {
        int to = index + delta;
        if (index < 0 || index >= list.Count || to < 0 || to >= list.Count) return list;
        var copy = list.ToList();
        (copy[index], copy[to]) = (copy[to], copy[index]);
        return copy;
    }

    public static StrategyOutline MoveCondition(StrategyOutline o, int index, int delta) =>
        o with { Conditions = Move(o.Conditions, index, delta) };

    public static StrategyOutline MoveEntry(StrategyOutline o, int index, int delta) =>
        o with { Entries = Move(o.Entries, index, delta) };

    public static StrategyOutline MoveExit(StrategyOutline o, int entryIndex, int exitIndex, int delta)
    {
        var e = o.Entries[entryIndex];
        return ReplaceEntry(o, entryIndex, e with { Exits = Move(e.Exits, exitIndex, delta) });
    }

    public static StrategyOutline MoveLimit(StrategyOutline o, int index, int delta) =>
        o with { Limits = Move(o.Limits, index, delta) };

    /// <summary>Renames a condition and every place that names it.</summary>
    public static OutlineRenameResult RenameCondition(StrategyOutline o, int index, string newName)
    {
        string old = o.Conditions[index].Name;
        bool Same(string? s) => string.Equals(s, old, StringComparison.OrdinalIgnoreCase);
        int conditions = 0, entries = 0;
        var cs = new List<OutlineCondition>();
        for (int i = 0; i < o.Conditions.Count; i++)
        {
            var c = o.Conditions[i];
            bool touched = false;
            var members = c.Members.Select(m =>
            {
                if (!Same(m.ConditionName)) return m;
                touched = true; return m with { ConditionName = newName };
            }).ToList();
            if (touched) conditions++;
            cs.Add(c with { Members = members, Name = i == index ? newName : c.Name });
        }
        var es = o.Entries.Select(e =>
        {
            bool touched = Same(e.WhenCondition);
            var exits = e.Exits.Select(x =>
            {
                if (!Same(x.ConditionName)) return x;
                touched = true; return x with { ConditionName = newName };
            }).ToList();
            if (touched) entries++;
            return e with { WhenCondition = Same(e.WhenCondition) ? newName : e.WhenCondition, Exits = exits };
        }).ToList();
        return new OutlineRenameResult(o with { Conditions = cs, Entries = es }, conditions, entries);
    }

    public static string RenameSentence(string oldName, string newName, OutlineRenameResult r) =>
        $"Renamed {oldName} to {newName}. Updated {r.Conditions} {(r.Conditions == 1 ? "condition" : "conditions")} " +
        $"and {r.Entries} {(r.Entries == 1 ? "entry" : "entries")}.";

    /// <summary>The next-line, else previous-line, else none rule for a list of <paramref name="countAfter"/> lines.</summary>
    public static int FocusAfterDelete(int deletedIndex, int countAfter) =>
        countAfter == 0 ? -1 : Math.Min(deletedIndex, countAfter - 1);

    /// <summary>Everything that uses a condition, for the delete question.</summary>
    public static IReadOnlyList<string> UsersOf(StrategyOutline o, string conditionName)
    {
        bool Same(string? s) => string.Equals(s, conditionName, StringComparison.OrdinalIgnoreCase);
        var users = new List<string>();
        foreach (var c in o.Conditions)
            if (c.Members.Any(m => Same(m.ConditionName))) users.Add(OutlinePlaces.Condition(c));
        foreach (var e in o.Entries)
        {
            if (Same(e.WhenCondition) || e.Exits.Any(x => Same(x.ConditionName))) users.Add(OutlinePlaces.Entry(e));
        }
        return users;
    }
}
