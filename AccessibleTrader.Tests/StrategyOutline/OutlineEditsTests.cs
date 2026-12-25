using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

public class OutlineEditsTests
{
    private static StrategyOutline Empty() => new(
        "id", "Test", "", new OutlineProperties(StrategyExecutionMode.Suggestion, false, false),
        Array.Empty<OutlineCondition>(), Array.Empty<OutlineEntry>(), Array.Empty<OutlineLimit>(),
        Array.Empty<string>(), null, null, DateTime.UtcNow, DateTime.UtcNow);

    private static StrategyOutline Sample()
    {
        var o = OutlineEdits.AddCondition(Empty(), out _);
        o = OutlineEdits.AddCondition(o, out _);
        o = OutlineEdits.ReplaceCondition(o, 1, o.Conditions[1] with
        {
            Members = new[] { new OutlineMember(null, o.Conditions[0].Name) }
        });
        o = OutlineEdits.AddEntry(o, out _);
        return OutlineEdits.AddExit(o, 0, new OutlineExit(OutlineExitKind.ExitOnCondition, ConditionName: o.Conditions[0].Name));
    }

    [Fact]
    public void Adds_get_unique_names_and_numbers()
    {
        var o = Sample();
        Assert.Equal(2, o.Conditions.Count);
        Assert.NotEqual(o.Conditions[0].Name, o.Conditions[1].Name);
        o = OutlineEdits.AddEntry(o, out var second);
        Assert.Equal(2, second.Number);
        Assert.Equal(o.Conditions[0].Name, second.WhenCondition);
    }

    [Fact]
    public void Rename_updates_every_user_and_counts_them()
    {
        var o = Sample();
        string old = o.Conditions[0].Name;
        var r = OutlineEdits.RenameCondition(o, 0, "Trend up");
        Assert.Equal("Trend up", r.Outline.Conditions[0].Name);
        Assert.Equal("Trend up", r.Outline.Conditions[1].Members[0].ConditionName);
        Assert.Equal("Trend up", r.Outline.Entries[0].WhenCondition);
        Assert.Equal("Trend up", r.Outline.Entries[0].Exits[0].ConditionName);
        Assert.Equal(1, r.Conditions);
        Assert.Equal(1, r.Entries);
        Assert.Equal($"Renamed {old} to Trend up. Updated 1 condition and 1 entry.",
            OutlineEdits.RenameSentence(old, "Trend up", r));
    }

    [Fact]
    public void Move_swaps_neighbours_and_stops_at_the_edges()
    {
        var o = Sample();
        string first = o.Conditions[0].Name;
        var moved = OutlineEdits.MoveCondition(o, 0, +1);
        Assert.Equal(first, moved.Conditions[1].Name);
        Assert.Same(o.Conditions, OutlineEdits.MoveCondition(o, 0, -1).Conditions);
        Assert.Same(o.Conditions, OutlineEdits.MoveCondition(o, 1, +1).Conditions);
    }

    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(2, 2, 1)]
    [InlineData(0, 0, -1)]
    public void Focus_after_delete_is_next_else_previous_else_none(int deleted, int countAfter, int expected) =>
        Assert.Equal(expected, OutlineEdits.FocusAfterDelete(deleted, countAfter));

    [Fact]
    public void Users_of_a_condition_are_named_by_place()
    {
        var o = Sample();
        var users = OutlineEdits.UsersOf(o, o.Conditions[0].Name);
        Assert.Contains(OutlinePlaces.Condition(o.Conditions[1]), users);
        Assert.Contains("Entry 1", users);
    }

    [Fact]
    public void Delete_removes_one_item()
    {
        var o = Sample();
        Assert.Single(OutlineEdits.DeleteCondition(o, 0).Conditions);
        Assert.Empty(OutlineEdits.DeleteExit(o, 0, 0).Entries[0].Exits);
        Assert.Empty(OutlineEdits.DeleteEntry(o, 0).Entries);
    }
}
