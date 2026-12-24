using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

public sealed class OutlineLeafOperatorTests
{
    public static IEnumerable<object[]> Leaves()
    {
        ConditionLeaf Marker(LeafOperator op, int within = 1) =>
            OutlineTestSupport.Marker("leaf", op, within);
        ConditionLeaf Osc(LeafOperator op, double value = 50, double? value2 = null, int within = 1) =>
            OutlineTestSupport.Osc("leaf", op, value, value2, within);

        yield return new object[] { LeafOperator.Fired, Marker(LeafOperator.Fired), null! };
        yield return new object[] { LeafOperator.FiredWithin, Marker(LeafOperator.FiredWithin, within: 1), null! };
        yield return new object[] { LeafOperator.GreaterThan, Osc(LeafOperator.GreaterThan, 50), null! };
        yield return new object[] { LeafOperator.LessThan, Osc(LeafOperator.LessThan, 50), null! };
        yield return new object[] { LeafOperator.Between, Osc(LeafOperator.Between, 20, 80), null! };
        yield return new object[] { LeafOperator.CrossesAbove, Osc(LeafOperator.CrossesAbove, 50), null! };
        yield return new object[] { LeafOperator.CrossesBelow, Osc(LeafOperator.CrossesBelow, 50), null! };
        yield return new object[]
        {
            LeafOperator.CrossesAboveLine,
            OutlineTestSupport.Leaf("leaf", "GOLDEN_FAST.value", LeafOperator.CrossesAboveLine, second: "GOLDEN_SLOW.value"),
            null!
        };
        yield return new object[]
        {
            LeafOperator.CrossesBelowLine,
            OutlineTestSupport.Leaf("leaf", "GOLDEN_FAST.value", LeafOperator.CrossesBelowLine, second: "GOLDEN_SLOW.value"),
            null!
        };
        yield return new object[] { LeafOperator.ChangesDirection, Osc(LeafOperator.ChangesDirection), null! };
        yield return new object[]
        {
            LeafOperator.InsideCloud,
            OutlineTestSupport.Leaf("leaf", "GOLDEN_CLOUD.top", LeafOperator.InsideCloud),
            null!
        };
        yield return new object[]
        {
            LeafOperator.AboveCloud,
            OutlineTestSupport.Leaf("leaf", "GOLDEN_CLOUD.top", LeafOperator.AboveCloud),
            null!
        };
        yield return new object[]
        {
            LeafOperator.BelowCloud,
            OutlineTestSupport.Leaf("leaf", "GOLDEN_CLOUD.top", LeafOperator.BelowCloud),
            null!
        };
        yield return new object[]
        {
            LeafOperator.PriceRejectsLevel,
            OutlineTestSupport.Leaf("leaf", "CANDLES.body", LeafOperator.PriceRejectsLevel, 0.002, within: 1),
            "leaves"
        };
        yield return new object[]
        {
            LeafOperator.PriceBreaksLevel,
            OutlineTestSupport.Leaf("leaf", "CANDLES.body", LeafOperator.PriceBreaksLevel, 0.0),
            "leaves"
        };
        yield return new object[]
        {
            LeafOperator.BarClosesAbovePoc,
            OutlineTestSupport.Leaf("leaf", "CANDLES.body", LeafOperator.BarClosesAbovePoc),
            "leaves"
        };
        yield return new object[]
        {
            LeafOperator.BarClosesBelowPoc,
            OutlineTestSupport.Leaf("leaf", "CANDLES.body", LeafOperator.BarClosesBelowPoc),
            "leaves"
        };
        yield return new object[]
        {
            LeafOperator.PriceInsideValueArea,
            OutlineTestSupport.Leaf("leaf", "CANDLES.body", LeafOperator.PriceInsideValueArea),
            "leaves"
        };
        yield return new object[]
        {
            LeafOperator.PriceOutsideValueArea,
            OutlineTestSupport.Leaf("leaf", "CANDLES.body", LeafOperator.PriceOutsideValueArea),
            "leaves"
        };
        yield return new object[]
        {
            LeafOperator.WickIntoLvn,
            OutlineTestSupport.Leaf("leaf", "CANDLES.body", LeafOperator.WickIntoLvn),
            "leaves"
        };
        yield return new object[] { LeafOperator.GreaterThanWithin, Osc(LeafOperator.GreaterThanWithin, 90, within: 3), null! };
        yield return new object[] { LeafOperator.LessThanWithin, Osc(LeafOperator.LessThanWithin, 10, within: 3), null! };
        yield return new object[] { LeafOperator.BetweenWithin, Osc(LeafOperator.BetweenWithin, 40, 60, within: 3), null! };
        yield return new object[] { LeafOperator.PercentileBelow, Osc(LeafOperator.PercentileBelow, 30, within: 10), null! };
        yield return new object[] { LeafOperator.PercentileAbove, Osc(LeafOperator.PercentileAbove, 70, within: 10), null! };
    }

    public static IEnumerable<object[]> Operators() =>
        Leaves().Select(x => new[] { x[0] });

    [Fact]
    public void Every_LeafOperator_is_covered()
    {
        var covered = Leaves().Select(x => (LeafOperator)x[0]).ToHashSet();
        var missing = Enum.GetValues<LeafOperator>().Where(op => !covered.Contains(op)).ToList();
        Assert.True(missing.Count == 0, "Missing LeafOperator coverage: " + string.Join(", ", missing));
    }

    [Theory]
    [MemberData(nameof(Leaves))]
    public void Bar_by_bar_equivalence_for_leaf_operator(LeafOperator op, ConditionLeaf leaf, string? levels)
    {
        var spec = OutlineTestSupport.Spec(leaf);
        OutlineTestSupport.AssertBarByBarEquivalent(spec, $"LeafOperator.{op}", levels: levels);
    }
}
