using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

public sealed class OutlineMigrationTests
{
    [Fact]
    public void Generated_condition_names_are_depth_first_in_child_order()
    {
        var leafA = OutlineTestSupport.Marker("a");
        var leafB = OutlineTestSupport.Osc("b", LeafOperator.GreaterThan, 50);
        var leafC = OutlineTestSupport.Marker("c");
        var leafD = OutlineTestSupport.Osc("d", LeafOperator.LessThan, 50);
        var leafE = OutlineTestSupport.Marker("e");

        var tree = OutlineTestSupport.And(
            OutlineTestSupport.Or(leafA, leafB),
            OutlineTestSupport.And(leafC, OutlineTestSupport.Or(leafD, leafE)));

        var spec = OutlineTestSupport.Spec(tree);
        var outline = new OutlineMigrator().Migrate(spec);

        Assert.Equal(
            new[] { "Entry condition", "Entry group 1", "Entry group 2", "Entry group 3" },
            outline.Conditions.Select(c => c.Name).ToArray());

        var root = outline.Conditions[0];
        Assert.Equal(ConditionKind.AllOf, root.Kind);
        Assert.Equal(
            new[] { "Entry group 1", "Entry group 2" },
            root.Members.Select(m => m.ConditionName).ToArray());

        var groupOne = outline.Conditions[1];
        Assert.Equal(ConditionKind.AnyOf, groupOne.Kind);
        Assert.Equal(new[] { "a", "b" }, groupOne.Members.Select(m => m.Signal!.Id).ToArray());

        var groupTwo = outline.Conditions[2];
        Assert.Equal(ConditionKind.AllOf, groupTwo.Kind);
        Assert.Equal("c", groupTwo.Members[0].Signal!.Id);
        Assert.Equal("Entry group 3", groupTwo.Members[1].ConditionName);

        var groupThree = outline.Conditions[3];
        Assert.Equal(ConditionKind.AnyOf, groupThree.Kind);
        Assert.Equal(new[] { "d", "e" }, groupThree.Members.Select(m => m.Signal!.Id).ToArray());
    }

    [Fact]
    public void Single_leaf_top_becomes_all_of_with_that_one_signal()
    {
        var leaf = OutlineTestSupport.Marker("only", score: 0.4);
        var spec = OutlineTestSupport.Spec(leaf);
        var outline = new OutlineMigrator().Migrate(spec);

        var condition = Assert.Single(outline.Conditions);
        Assert.Equal("Entry condition", condition.Name);
        Assert.Equal(ConditionKind.AllOf, condition.Kind);
        var member = Assert.Single(condition.Members);
        Assert.Equal(leaf, member.Signal);
        Assert.Null(member.ConditionName);
        Assert.Equal(0.4, member.Points);
        Assert.Equal(PointsRule.TrueSignalsInside, condition.PointsRule);
        Assert.Equal(OutlineMigrator.MigratedPointsNote, condition.Note);
    }

    [Fact]
    public void Logic_words_map_exactly()
    {
        var leafA = OutlineTestSupport.Marker("a", score: 0);
        var leafB = OutlineTestSupport.Osc("b", LeafOperator.GreaterThan, 50, score: 2.5);

        var notOne = OutlineTestSupport.Not(leafA);
        var notThree = OutlineTestSupport.Not(leafA, leafB, OutlineTestSupport.Marker("c"));
        var scoreThreshold = OutlineTestSupport.Score(3.5, leafA, leafB);
        var scoreNoThreshold = OutlineTestSupport.Score(null, leafA, leafB);
        var sequence = OutlineTestSupport.Sequence(
            OutlineTestSupport.Marker("s1", within: 5),
            OutlineTestSupport.Osc("s2", LeafOperator.GreaterThan, 50, within: 3),
            OutlineTestSupport.Marker("s3", within: 0));

        var outline = new OutlineMigrator().Migrate(
            OutlineTestSupport.Spec(OutlineTestSupport.And(
                notOne, notThree, scoreThreshold, scoreNoThreshold, sequence)));

        var byName = outline.Conditions.ToDictionary(c => c.Name);
        Assert.Equal(ConditionKind.NoneOf, byName["Entry group 1"].Kind);
        Assert.Single(byName["Entry group 1"].Members);

        Assert.Equal(ConditionKind.NotAllOf, byName["Entry group 2"].Kind);
        Assert.Equal(3, byName["Entry group 2"].Members.Count);

        Assert.Equal(ConditionKind.AtLeastPoints, byName["Entry group 3"].Kind);
        Assert.Equal(3.5, byName["Entry group 3"].PointsNeeded);

        Assert.Equal(ConditionKind.MoreThanZeroPoints, byName["Entry group 4"].Kind);
        Assert.Null(byName["Entry group 4"].PointsNeeded);
        Assert.Equal(0, byName["Entry group 4"].Members[0].Points);
        Assert.Equal(2.5, byName["Entry group 4"].Members[1].Points);

        Assert.Equal(ConditionKind.InThisOrder, byName["Entry group 5"].Kind);
        Assert.Equal(new[] { 5, 3, 0 }, byName["Entry group 5"].Members.Select(m => m.Bars).ToArray());

        Assert.All(outline.Conditions, c =>
        {
            Assert.Equal(PointsRule.TrueSignalsInside, c.PointsRule);
            Assert.False(string.IsNullOrWhiteSpace(c.Note));
        });
    }

    [Fact]
    public void Group_inside_sequence_is_kept_marked_never_true()
    {
        var inner = OutlineTestSupport.And(
            OutlineTestSupport.Marker("a"),
            OutlineTestSupport.Osc("b", LeafOperator.GreaterThan, 50));
        var tree = OutlineTestSupport.Sequence(OutlineTestSupport.Marker("first"), inner);
        var outline = new OutlineMigrator().Migrate(OutlineTestSupport.Spec(tree));

        var sequence = outline.Conditions.Single(c => c.Kind == ConditionKind.InThisOrder);
        Assert.Equal(OutlineMigrator.GroupInSequenceNote, sequence.Note);
        Assert.Contains(sequence.Members, m => m.ConditionName == "Entry group 1");
        Assert.Equal(ConditionKind.AllOf, outline.Conditions.Single(c => c.Name == "Entry group 1").Kind);
    }

    [Fact]
    public void Properties_entry_and_non_immediate_trigger_are_migrated()
    {
        var risk = OutlineTestSupport.Risk() with
        {
            Entry = new EntryTrigger(EntryTriggerKind.OnPullbackToLevel, LevelPrice: 42.0)
        };
        var provenance = new StrategyProvenance(
            StrategyEvidenceLevel.WalkForward, "BTC daily", "split half", "Held up out of sample.", "lab/run-1");
        var spec = OutlineTestSupport.Spec(
            OutlineTestSupport.Marker("a"),
            risk,
            OrderSide.Sell,
            StrategyExecutionMode.Suggestion,
            autoActivate: true,
            heikin: true,
            roslyn: null,
            provenance: provenance);

        var outline = new OutlineMigrator().Migrate(spec);

        Assert.Equal(spec.Id, outline.Id);
        Assert.Equal(spec.Name, outline.Name);
        Assert.Equal(spec.Description, outline.Description);
        Assert.Equal(StrategyExecutionMode.Suggestion, outline.Properties.ExecutionMode);
        Assert.True(outline.Properties.IsAutoActivate);
        Assert.True(outline.Properties.SignalsOnHeikinAshi);
        Assert.Equal(spec.CreatedUtc, outline.CreatedUtc);
        Assert.Equal(spec.UpdatedUtc, outline.UpdatedUtc);
        Assert.Equal(provenance, outline.Provenance);
        Assert.Null(outline.RoslynSource);
        var limit = Assert.Single(outline.Limits);
        Assert.Equal(OutlineLimitKind.MinRewardRisk, limit.Kind);
        Assert.Equal(risk.MinRewardRiskRatio, limit.Value);
        Assert.Equal(risk.NotionalEquity, outline.Properties.NotionalEquity);
        Assert.Equal(risk.Sizing, outline.Properties.DefaultSizing);
        Assert.Empty(outline.Notes);

        var entry = Assert.Single(outline.Entries);
        Assert.Equal(1, entry.Number);
        Assert.Equal("Entry", entry.Name);
        Assert.Equal(OrderSide.Sell, entry.Side);
        Assert.Equal("Entry condition", entry.WhenCondition);
        Assert.Equal(risk.Entry, entry.LegacyTrigger);
        Assert.Equal(OutlineOrderType.Market, entry.Order);
        OutlineTestSupport.AssertSameRisk(risk, new OutlineMigrator().ToSpec(outline).Risk);
        Assert.Equal("The old strategy asked for entry on pullback; this was never applied.", entry.Note);
    }

    [Fact]
    public void Roslyn_source_and_provenance_survive()
    {
        var provenance = new StrategyProvenance(StrategyEvidenceLevel.Untested, "never run", "none", "Untested.");
        var spec = OutlineTestSupport.Spec(
            OutlineTestSupport.Marker("a"),
            roslyn: "public class X {}",
            provenance: provenance);
        var outline = new OutlineMigrator().Migrate(spec);

        Assert.Equal("public class X {}", outline.RoslynSource);
        Assert.Equal(provenance, outline.Provenance);
    }
}
