using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

public sealed class OutlineCheckerTests
{
    private static OutlineCheckResult Check(StrategyOutline outline) =>
        new OutlineChecker().Check(outline);

    private static void AssertOnlyProblem(StrategyOutline outline, string sentence)
    {
        var result = Check(outline);
        Assert.Equal(sentence, Assert.Single(result.Problems).ToString());
    }

    private static ConditionLeaf Leaf(string id = "leaf") =>
        OutlineTestSupport.Leaf(id, "GOLDEN_SLOW.value", LeafOperator.GreaterThan, 40);

    [Fact]
    public void Missing_condition_used_by_condition()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Pullback", ConditionKind.AnyOf, new[] { OutlineTestSupport.NamedMember("Trend up") })
        }, entryCondition: "Pullback");
        AssertOnlyProblem(outline, "Condition Pullback: it uses Trend up, which does not exist.");
    }

    [Fact]
    public void Condition_uses_itself()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Trend up", ConditionKind.AnyOf, new[] { OutlineTestSupport.NamedMember("Trend up") })
        }, entryCondition: "Trend up");
        AssertOnlyProblem(outline, "Condition Trend up: it uses itself.");
    }

    [Fact]
    public void Circle_names_the_others_in_path_order()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("A", ConditionKind.AnyOf, new[] { OutlineTestSupport.NamedMember("B") }),
            new OutlineCondition("B", ConditionKind.AnyOf, new[] { OutlineTestSupport.NamedMember("C") }),
            new OutlineCondition("C", ConditionKind.AnyOf, new[] { OutlineTestSupport.NamedMember("A") })
        }, entryCondition: "A");
        AssertOnlyProblem(outline, "Condition A: it goes round in a circle through B and C.");
    }

    [Fact]
    public void Points_threshold_above_most_possible()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition(
                "Setup",
                ConditionKind.AtLeastPoints,
                new[] { OutlineTestSupport.SignalMember(Leaf(), points: 2) },
                PointsNeeded: 3,
                PointsRule: PointsRule.WhenTrue)
        }, entryCondition: "Setup");
        AssertOnlyProblem(outline, "Condition Setup: needs 3 points but the most possible is 2.");
    }

    [Fact]
    public void In_this_order_needs_at_least_two_steps()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition(
                "Setup",
                ConditionKind.InThisOrder,
                new[] { OutlineTestSupport.SignalMember(Leaf(), points: 1, bars: 1) })
        }, entryCondition: "Setup");
        AssertOnlyProblem(outline, "Condition Setup: in this order needs at least 2 steps.");
    }

    [Fact]
    public void Member_with_nothing_chosen()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition(
                "Setup",
                ConditionKind.AllOf,
                new[] { OutlineTestSupport.SignalMember(Leaf()), new OutlineMember(null, null) })
        }, entryCondition: "Setup");
        AssertOnlyProblem(outline, "Condition Setup: member 2 has nothing chosen.");
    }

    [Fact]
    public void Entry_uses_missing_condition()
    {
        var outline = OutlineTestSupport.Outline(
            new[] { new OutlineCondition("Entry condition", ConditionKind.AnyOf, Array.Empty<OutlineMember>()) },
            new[] { new OutlineEntry(1, "Entry", AccessibleTrader.Sdk.Plugins.OrderSide.Buy, "Trend up", OutlineTestSupport.Exits()) });
        AssertOnlyProblem(outline, "Entry 1: it uses Trend up, which does not exist.");
    }

    [Fact]
    public void Duplicate_names_are_case_insensitive()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Trend up", ConditionKind.AnyOf, Array.Empty<OutlineMember>()),
            new OutlineCondition("trend UP", ConditionKind.AnyOf, Array.Empty<OutlineMember>())
        }, entryCondition: "Trend up");
        AssertOnlyProblem(outline, "Condition trend UP: the name is already used by Trend up; names must be different.");
    }

    [Fact]
    public void Name_longer_than_40_characters()
    {
        string name = new string('x', 41);
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition(name, ConditionKind.AnyOf, Array.Empty<OutlineMember>())
        }, entryCondition: name);
        AssertOnlyProblem(outline, $"Condition {name}: the name is longer than 40 characters.");
    }

    [Theory]
    [InlineData("Trend, up")]
    [InlineData("Trend: up")]
    [InlineData("Trend; up")]
    public void Name_cannot_have_comma_colon_or_semicolon(string name)
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition(name, ConditionKind.AnyOf, Array.Empty<OutlineMember>())
        }, entryCondition: name);
        AssertOnlyProblem(outline, $"Condition {name}: a name cannot have a comma, colon or semicolon.");
    }

    [Fact]
    public void In_this_order_takes_signals_only_for_now()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Setup", ConditionKind.InThisOrder, new[]
            {
                OutlineTestSupport.SignalMember(Leaf("a"), points: 1, bars: 1),
                OutlineTestSupport.NamedMember("Other")
            }),
            new OutlineCondition("Other", ConditionKind.AnyOf, Array.Empty<OutlineMember>())
        }, entryCondition: "Setup");
        AssertOnlyProblem(outline, "Condition Setup: in this order takes signals only for now.");
    }

    [Fact]
    public void Notes_come_back_separately_from_problems()
    {
        var outline = OutlineTestSupport.Outline(
            new[]
            {
                new OutlineCondition(
                    "Entry condition",
                    ConditionKind.AllOf,
                    new[] { OutlineTestSupport.SignalMember(Leaf()) },
                    Note: "A condition note.")
            },
            new[]
            {
                new OutlineEntry(
                    1,
                    "Entry",
                    AccessibleTrader.Sdk.Plugins.OrderSide.Buy,
                    "Entry condition",
                    OutlineTestSupport.Exits(),
                    Note: "An entry note.")
            });
        var result = Check(outline);
        Assert.Empty(result.Problems);
        Assert.Contains(result.Notes, n => n.ToString() == "Condition Entry condition: A condition note.");
        Assert.Contains(result.Notes, n => n.ToString() == "Entry 1: An entry note.");
    }

    [Fact]
    public void Migrated_group_in_sequence_is_reported_and_noted()
    {
        var tree = OutlineTestSupport.Sequence(
            OutlineTestSupport.Marker("first"),
            OutlineTestSupport.And(
                OutlineTestSupport.Marker("inside"),
                OutlineTestSupport.Osc("osc", LeafOperator.GreaterThan, 50)));
        var outline = new OutlineMigrator().Migrate(OutlineTestSupport.Spec(tree));
        var result = Check(outline);

        Assert.Contains(result.Problems, p =>
            p.ToString() == "Condition Entry condition: in this order takes signals only for now.");
        Assert.Contains(result.Notes, n =>
            n.Place == "Condition Entry condition" &&
            n.Message == "Never true: a group inside a sequence");
    }
}
