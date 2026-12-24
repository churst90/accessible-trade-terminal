using System.Text.Json;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

public sealed class OutlineModelTests
{
    private static readonly ConditionLeaf AlwaysTrue =
        OutlineTestSupport.Leaf("true", "GOLDEN_SLOW.value", LeafOperator.GreaterThan, 40, score: 1);
    private static readonly ConditionLeaf AlwaysFalse =
        OutlineTestSupport.Leaf("false", "GOLDEN_SLOW.value", LeafOperator.LessThan, 40, score: 1);

    private static StrategyOutline PointsOutline(PointsRule rule)
    {
        return OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition(
                "Trend up",
                ConditionKind.AllOf,
                new[]
                {
                    OutlineTestSupport.SignalMember(AlwaysTrue, points: 1),
                    OutlineTestSupport.SignalMember(AlwaysFalse, points: 1)
                }),
            new OutlineCondition(
                "Entry condition",
                ConditionKind.AtLeastPoints,
                new[] { OutlineTestSupport.NamedMember("Trend up", points: 1) },
                PointsNeeded: 1,
                PointsRule: rule)
        });
    }

    private static bool Evaluate(StrategyOutline outline)
    {
        var inner = OutlineTestSupport.Evaluator();
        var evaluator = new OutlineConditionEvaluator(inner);
        var history = new PrefixHistory(OutlineTestSupport.Bars, OutlineTestSupport.Bars.Count);
        return evaluator.Evaluate(outline, "Entry condition", history, OutlineTestSupport.State);
    }

    [Fact]
    public void WhenTrue_condition_member_scores_nothing_when_it_is_false()
    {
        var outline = PointsOutline(PointsRule.WhenTrue);
        Assert.False(Evaluate(outline));
    }

    [Fact]
    public void TrueSignalsInside_condition_member_scores_its_true_signals_when_it_is_false()
    {
        var outline = PointsOutline(PointsRule.TrueSignalsInside);
        Assert.True(Evaluate(outline));
    }

    [Fact]
    public void Missing_condition_name_evaluates_false_without_throwing()
    {
        var inner = OutlineTestSupport.Evaluator();
        var evaluator = new OutlineConditionEvaluator(inner);
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Entry condition", ConditionKind.AllOf,
                new[] { OutlineTestSupport.NamedMember("Missing") })
        });
        var history = new PrefixHistory(OutlineTestSupport.Bars, OutlineTestSupport.Bars.Count);
        Assert.False(evaluator.Evaluate(outline, "Missing", history, OutlineTestSupport.State));
        Assert.False(evaluator.Evaluate(outline, "Entry condition", history, OutlineTestSupport.State));
    }

    [Fact]
    public void Circle_evaluates_false_without_looping()
    {
        var inner = OutlineTestSupport.Evaluator();
        var evaluator = new OutlineConditionEvaluator(inner);
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Entry condition", ConditionKind.AnyOf,
                new[] { OutlineTestSupport.NamedMember("A") }),
            new OutlineCondition("A", ConditionKind.AnyOf,
                new[] { OutlineTestSupport.NamedMember("B") }),
            new OutlineCondition("B", ConditionKind.AnyOf,
                new[] { OutlineTestSupport.NamedMember("A") })
        });
        var history = new PrefixHistory(OutlineTestSupport.Bars, OutlineTestSupport.Bars.Count);
        Assert.False(evaluator.Evaluate(outline, "Entry condition", history, OutlineTestSupport.State));
    }

    [Fact]
    public void Outline_survives_json_serialise_and_deserialise_unchanged()
    {
        var leaf = new ConditionLeaf(
            "leaf-1",
            "GOLDEN_OSC.value",
            LeafOperator.Between,
            Value: 20,
            Value2: 80,
            WithinNBars: 3,
            Score: 0.75,
            Timeframe: "1d",
            SecondSignalDescriptorId: "GOLDEN_SLOW.value",
            MinLevelStrength: 0.5,
            Parameters: new Dictionary<string, double> { ["period"] = 14 },
            SecondParameters: new Dictionary<string, double> { ["length"] = 21 },
            SecondTimeframe: "1w");
        var provenance = new StrategyProvenance(
            StrategyEvidenceLevel.InSampleOnly, "BTC daily", "none", "In sample only.", "run-7");
        var outline = new StrategyOutline(
            "json-id",
            "Json outline",
            "JSON round trip",
            new OutlineProperties(StrategyExecutionMode.Auto, true, true),
            new[]
            {
                new OutlineCondition(
                    "Entry condition",
                    ConditionKind.AtLeastPoints,
                    new[]
                    {
                        OutlineTestSupport.SignalMember(leaf, points: 0.75, bars: 3),
                        OutlineTestSupport.NamedMember("Other", points: 1, bars: 2)
                    },
                    PointsNeeded: 1.5,
                    PointsRule: PointsRule.TrueSignalsInside,
                    Note: "A note."),
                new OutlineCondition(
                    "Other",
                    ConditionKind.InThisOrder,
                    new[]
                    {
                        OutlineTestSupport.SignalMember(
                            OutlineTestSupport.Marker("m1"), points: 1, bars: 5),
                        OutlineTestSupport.SignalMember(
                            OutlineTestSupport.Marker("m2"), points: 1, bars: 0)
                    },
                    null,
                    PointsRule.TrueSignalsInside,
                    null)
            },
            new[]
            {
                new OutlineEntry(
                    1, "Entry", OrderSide.Sell, "Entry condition", OutlineTestSupport.Risk(), "Entry note.")
            },
            Array.Empty<OutlineLimit>(),
            new[] { "Strategy note." },
            "public class JsonTest {}",
            provenance,
            new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 12, 21, 11, 0, 0, DateTimeKind.Utc));

        string json = JsonSerializer.Serialize(outline);
        var back = JsonSerializer.Deserialize<StrategyOutline>(json);
        Assert.NotNull(back);
        string jsonAgain = JsonSerializer.Serialize(back!);
        Assert.Equal(json, jsonAgain);

        Assert.Equal(outline.Id, back!.Id);
        Assert.Equal(outline.Conditions.Count, back.Conditions.Count);
        var leafBack = back.Conditions[0].Members[0].Signal;
        Assert.NotNull(leafBack);
        Assert.Equal(leaf.Id, leafBack!.Id);
        Assert.Equal(14, leafBack.Parameters!["period"]);
        Assert.Equal(21, leafBack.SecondParameters!["length"]);
        Assert.Equal("1w", leafBack.SecondTimeframe);
        Assert.Equal(provenance, back.Provenance);
        Assert.Equal(outline.Entries[0].Exits.MinRewardRiskRatio, back.Entries[0].Exits.MinRewardRiskRatio);
        Assert.Equal(outline.Entries[0].Exits.Stop, back.Entries[0].Exits.Stop);
        Assert.Equal(outline.Entries[0].Exits.Sizing, back.Entries[0].Exits.Sizing);
        Assert.Equal(outline.Entries[0].Exits.Entry, back.Entries[0].Exits.Entry);
        Assert.Equal(outline.Entries[0].Exits.TpLadder[0], back.Entries[0].Exits.TpLadder[0]);
    }
}
