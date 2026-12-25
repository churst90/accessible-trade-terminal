using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

public sealed class OutlineEquivalenceTests
{
    public static IEnumerable<object[]> Shapes()
    {
        yield return new object[]
        {
            "And",
            OutlineTestSupport.Spec(OutlineTestSupport.And(
                OutlineTestSupport.Osc("osc", LeafOperator.GreaterThan, 50),
                OutlineTestSupport.Marker("marker"))),
            false
        };

        yield return new object[]
        {
            "Or",
            OutlineTestSupport.Spec(OutlineTestSupport.Or(
                OutlineTestSupport.Osc("osc", LeafOperator.GreaterThan, 80),
                OutlineTestSupport.Marker("marker"))),
            false
        };

        yield return new object[]
        {
            "Not with one child",
            OutlineTestSupport.Spec(OutlineTestSupport.Not(
                OutlineTestSupport.Osc("osc", LeafOperator.GreaterThan, 50))),
            false
        };

        yield return new object[]
        {
            "Not with three",
            OutlineTestSupport.Spec(OutlineTestSupport.Not(
                OutlineTestSupport.Osc("osc", LeafOperator.GreaterThan, 50),
                OutlineTestSupport.Marker("marker"),
                OutlineTestSupport.Osc("low", LeafOperator.LessThan, 80))),
            false
        };

        yield return new object[]
        {
            "Score with threshold",
            OutlineTestSupport.Spec(OutlineTestSupport.Score(2,
                OutlineTestSupport.Marker("m1", score: 1),
                OutlineTestSupport.Osc("o1", LeafOperator.GreaterThan, 50, score: 1),
                OutlineTestSupport.Osc("o2", LeafOperator.LessThan, 80, score: 1))),
            false
        };

        yield return new object[]
        {
            "Score with no threshold and a 0-point leaf",
            OutlineTestSupport.Spec(OutlineTestSupport.Score(null,
                OutlineTestSupport.Leaf("zero", "GOLDEN_SLOW.value", LeafOperator.GreaterThan, 40, score: 0),
                OutlineTestSupport.Marker("one", score: 1))),
            false
        };

        yield return new object[]
        {
            "Score containing a nested Or group",
            OutlineTestSupport.Spec(OutlineTestSupport.Score(2,
                OutlineTestSupport.Or(
                    OutlineTestSupport.Osc("up", LeafOperator.GreaterThan, 50, score: 2),
                    OutlineTestSupport.Osc("down", LeafOperator.LessThan, 50, score: 2)))),
            false
        };

        yield return new object[]
        {
            "Sequence of three leaves with different bar counts",
            OutlineTestSupport.Spec(OutlineTestSupport.Sequence(
                OutlineTestSupport.Marker("first", within: 5),
                OutlineTestSupport.Marker("second", within: 3),
                OutlineTestSupport.Marker("third", within: 0))),
            false
        };

        yield return new object[]
        {
            "Group inside a Sequence",
            OutlineTestSupport.Spec(OutlineTestSupport.Sequence(
                OutlineTestSupport.Marker("first"),
                OutlineTestSupport.And(
                    OutlineTestSupport.Osc("a", LeafOperator.GreaterThan, 50),
                    OutlineTestSupport.Osc("b", LeafOperator.LessThan, 80)))),
            true
        };

        yield return new object[]
        {
            "Nesting three deep mixing And Or Not",
            OutlineTestSupport.Spec(OutlineTestSupport.And(
                OutlineTestSupport.Or(
                    OutlineTestSupport.Osc("osc", LeafOperator.GreaterThan, 60),
                    OutlineTestSupport.Not(
                        OutlineTestSupport.And(
                            OutlineTestSupport.Marker("marker"),
                            OutlineTestSupport.Osc("soft", LeafOperator.LessThan, 70)))),
                OutlineTestSupport.Osc("cap", LeafOperator.LessThan, 85))),
            false
        };

        yield return new object[]
        {
            "Score over a false And whose true signal still scores",
            OutlineTestSupport.Spec(OutlineTestSupport.Score(2,
                OutlineTestSupport.And(
                    OutlineTestSupport.Osc("up", LeafOperator.GreaterThan, 50, score: 2),
                    OutlineTestSupport.Marker("marker", score: 1)))),
            false
        };

        yield return new object[]
        {
            "Score over a Not, a nested Score and a Sequence",
            OutlineTestSupport.Spec(OutlineTestSupport.Score(2,
                OutlineTestSupport.Not(OutlineTestSupport.Osc("hi", LeafOperator.GreaterThan, 70, score: 1)),
                OutlineTestSupport.Score(1,
                    OutlineTestSupport.Marker("m", score: 1),
                    OutlineTestSupport.Osc("lo", LeafOperator.LessThan, 30, score: 1)),
                OutlineTestSupport.Sequence(
                    OutlineTestSupport.Marker("s1", within: 4, score: 5),
                    OutlineTestSupport.Marker("s2", within: 2, score: 5)))),
            false
        };

        yield return new object[]
        {
            "Score with a negative-point leaf, clamped to 0",
            OutlineTestSupport.Spec(OutlineTestSupport.Score(null,
                OutlineTestSupport.Osc("neg", LeafOperator.GreaterThan, 50, score: -1),
                OutlineTestSupport.Marker("one", score: 1))),
            false
        };

        yield return new object[]
        {
            "And with an empty Score of threshold 0",
            OutlineTestSupport.Spec(OutlineTestSupport.And(
                OutlineTestSupport.Marker("m"),
                OutlineTestSupport.Score(0))),
            true
        };

        yield return new object[]
        {
            "Single leaf at the top",
            OutlineTestSupport.Spec(OutlineTestSupport.Marker("only")),
            false
        };
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Bar_by_bar_equivalence_for_each_tree_shape(string shapeName, StrategySpec spec, bool allowAlwaysFalse)
    {
        OutlineTestSupport.AssertBarByBarEquivalent(spec, shapeName, allowAlwaysFalse);
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Round_trip_evaluates_the_same_on_every_bar_and_keeps_the_risk_plan(
        string shapeName, StrategySpec spec, bool _)
    {
        var outline = new OutlineMigrator().Migrate(spec);
        var rebuilt = new OutlineMigrator().ToSpec(outline);

        OutlineTestSupport.AssertSameRisk(spec.Risk, rebuilt.Risk);

        var inner = OutlineTestSupport.Evaluator();
        for (int i = 0; i < OutlineTestSupport.Bars.Count; i++)
        {
            var history = new PrefixHistory(OutlineTestSupport.Bars, i + 1);
            bool original = inner.Evaluate(spec.Conditions, history, OutlineTestSupport.State).OverallTrue;
            bool roundTripped = inner.Evaluate(rebuilt.Conditions, history, OutlineTestSupport.State).OverallTrue;
            if (original != roundTripped)
                Assert.Fail($"Round trip for shape {shapeName} differs first at bar {i}: original={original}, rebuilt={roundTripped}.");
        }
    }

    [Fact]
    public void Round_trip_copies_spec_properties_and_provenance()
    {
        var provenance = new StrategyProvenance(
            StrategyEvidenceLevel.ControlTested, "BTC daily", "random entries", "Beat the null.");
        var risk = OutlineTestSupport.Risk();
        var spec = OutlineTestSupport.Spec(
            OutlineTestSupport.And(
                OutlineTestSupport.Marker("a"),
                OutlineTestSupport.Osc("b", LeafOperator.GreaterThan, 50)),
            risk,
            OrderSide.Sell,
            StrategyExecutionMode.Suggestion,
            autoActivate: true,
            heikin: true,
            provenance: provenance);

        var rebuilt = new OutlineMigrator().ToSpec(new OutlineMigrator().Migrate(spec));

        Assert.Equal(spec.Id, rebuilt.Id);
        Assert.Equal(spec.Name, rebuilt.Name);
        Assert.Equal(spec.Description, rebuilt.Description);
        Assert.Equal(spec.Side, rebuilt.Side);
        Assert.Equal(spec.ExecutionMode, rebuilt.ExecutionMode);
        Assert.Equal(spec.CreatedUtc, rebuilt.CreatedUtc);
        Assert.Equal(spec.UpdatedUtc, rebuilt.UpdatedUtc);
        Assert.Equal(spec.IsAutoActivate, rebuilt.IsAutoActivate);
        Assert.Equal(spec.SignalsOnHeikinAshi, rebuilt.SignalsOnHeikinAshi);
        Assert.Equal(spec.RoslynSource, rebuilt.RoslynSource);
        Assert.Equal(spec.Provenance, rebuilt.Provenance);
        OutlineTestSupport.AssertSameRisk(risk, rebuilt.Risk);
    }

    // Outlines the migrator did not produce: their old-tree form must still mean the same thing.
    [Fact]
    public void ToSpec_of_none_of_several_signals_evaluates_the_same_on_every_bar()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Entry condition", ConditionKind.NoneOf, new[]
            {
                OutlineTestSupport.SignalMember(OutlineTestSupport.Osc("osc", LeafOperator.GreaterThan, 50), points: 1),
                OutlineTestSupport.SignalMember(OutlineTestSupport.Marker("marker"), points: 1),
            }, null, PointsRule.TrueSignalsInside, null),
        });
        AssertOutlineMatchesItsSpec(outline, "none of two signals");
    }

    [Fact]
    public void In_this_order_uses_the_member_bars_not_the_signal_own_count()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Entry condition", ConditionKind.InThisOrder, new[]
            {
                OutlineTestSupport.SignalMember(OutlineTestSupport.Marker("first", within: 1), points: 1, bars: 5),
                OutlineTestSupport.SignalMember(OutlineTestSupport.Marker("second", within: 1), points: 1, bars: 3),
                OutlineTestSupport.SignalMember(OutlineTestSupport.Marker("third", within: 1), points: 1, bars: 0),
            }, null, PointsRule.TrueSignalsInside, null),
        });
        AssertOutlineMatchesItsSpec(outline, "in this order with member bars");
    }

    private static void AssertOutlineMatchesItsSpec(StrategyOutline outline, string label)
    {
        var spec = new OutlineMigrator().ToSpec(outline);
        var inner = OutlineTestSupport.Evaluator();
        var outlineEvaluator = new OutlineConditionEvaluator(inner);
        int trues = 0, falses = 0;
        for (int i = 0; i < OutlineTestSupport.Bars.Count; i++)
        {
            var history = new PrefixHistory(OutlineTestSupport.Bars, i + 1);
            bool viaOutline = outlineEvaluator.Evaluate(outline, "Entry condition", history, OutlineTestSupport.State);
            bool viaTree = inner.Evaluate(spec.Conditions, history, OutlineTestSupport.State).OverallTrue;
            if (viaOutline != viaTree)
                Assert.Fail($"{label} differs first at bar {i}: outline={viaOutline}, tree={viaTree}.");
            if (viaTree) trues++; else falses++;
        }
        Assert.True(trues >= 3 && falses >= 3, $"{label}: true on {trues} bars, false on {falses}.");
    }

    [Fact]
    public void ToSpec_refuses_WhenTrue_points()
    {
        var leaf = OutlineTestSupport.Marker("a");
        var outline = OutlineTestSupport.Outline(
            new[]
            {
                new OutlineCondition(
                    "Entry condition",
                    ConditionKind.AtLeastPoints,
                    new[] { OutlineTestSupport.SignalMember(leaf, points: 1) },
                    PointsNeeded: 1,
                    PointsRule: PointsRule.WhenTrue)
            });

        var error = Assert.Throws<InvalidOperationException>(() => new OutlineMigrator().ToSpec(outline));
        Assert.Contains("WhenTrue", error.Message);
    }
}
