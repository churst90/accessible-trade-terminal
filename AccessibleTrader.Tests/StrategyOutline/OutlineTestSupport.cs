using System.Collections;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Tests.StrategyGolden;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

internal static class OutlineTestSupport
{
    public static readonly IReadOnlyList<Ohlcv> Bars =
        GoldenFixtures.Data("bitstamp_BTC_USDT_1d.csv");

    public static readonly WorkspaceState State =
        GoldenState.Build(Bars, includeComp: true, includeCloud: true, includeSpy: true);

    public static ConditionEvaluator Evaluator(string? levels = null) =>
        new(
            new GoldenCatalog(),
            mtf: null,
            levels: levels == null
                ? null
                : new LevelService(new ILevelProvider[] { new GoldenLevelProvider(levels) }));

    public static RiskPlan Risk() => new(
        Stop: new StopSource(StopSourceKind.AtrMultiple, AtrPeriod: 21, AtrMultiple: 2.5),
        TpLadder: new[]
        {
            new TpLadderRung(
                TargetSourceKind.PercentOfPrice,
                Multiple: 1.75,
                PercentValue: 2.5,
                FixedPrice: 123.45,
                FibLevel: 1.272,
                ClosePortion: 0.4,
                IndicatorCode: "GOLDEN_COMP",
                ComponentName: "targetLine")
        },
        Sizing: new PositionSizing(SizingMode.FixedRiskCash, RiskPercent: 0.0075, FixedQuantity: 3, RiskCash: 321.5),
        Entry: new EntryTrigger(EntryTriggerKind.Immediate),
        MinRewardRiskRatio: 2.25,
        StopAdjust: StopAdjustOnTp1.TrailByAtr,
        NotionalEquity: 54321.0);

    /// <summary>The exits of <see cref="Risk"/> as an entry holds them.</summary>
    public static IReadOnlyList<OutlineExit> Exits() => OutlineMigrator.ExitsFrom(Risk());

    /// <summary>RiskPlan has list members, so two equal plans are not Equal(); compare them field by field.</summary>
    public static void AssertSameRisk(RiskPlan expected, RiskPlan actual)
    {
        Assert.Equal(expected.Stop, actual.Stop);
        Assert.Equal(expected.TpLadder.ToArray(), actual.TpLadder.ToArray());
        Assert.Equal(expected.Sizing, actual.Sizing);
        Assert.Equal(expected.Entry, actual.Entry);
        Assert.Equal(expected.MinRewardRiskRatio, actual.MinRewardRiskRatio);
        Assert.Equal(expected.StopAdjust, actual.StopAdjust);
        Assert.Equal(expected.NotionalEquity, actual.NotionalEquity);
    }

    public static StrategySpec Spec(
        ConditionNode conditions,
        RiskPlan? risk = null,
        OrderSide side = OrderSide.Buy,
        StrategyExecutionMode mode = StrategyExecutionMode.Auto,
        bool autoActivate = true,
        bool heikin = true,
        string? roslyn = null,
        StrategyProvenance? provenance = null)
    {
        return new StrategySpec(
            Id: "spec-outline-test",
            Name: "Outline test",
            Description: "Outline migration test",
            Side: side,
            Conditions: conditions,
            Risk: risk ?? Risk(),
            ExecutionMode: mode,
            CreatedUtc: new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            UpdatedUtc: new DateTime(2026, 12, 21, 11, 0, 0, DateTimeKind.Utc),
            IsAutoActivate: autoActivate,
            RoslynSource: roslyn,
            Provenance: provenance,
            SignalsOnHeikinAshi: heikin);
    }

    public static ConditionLeaf Leaf(
        string id,
        string descriptor,
        LeafOperator op,
        double value = 0,
        double? value2 = null,
        int within = 1,
        double score = 1.0,
        string? second = null)
    {
        return new ConditionLeaf(
            id,
            descriptor,
            op,
            Value: value,
            Value2: value2,
            WithinNBars: within,
            Score: score,
            SecondSignalDescriptorId: second);
    }

    public static ConditionLeaf Osc(
        string id,
        LeafOperator op,
        double value = 50,
        double? value2 = null,
        int within = 1,
        double score = 1.0) =>
        Leaf(id, "GOLDEN_OSC.value", op, value, value2, within, score);

    public static ConditionLeaf Marker(string id, LeafOperator op = LeafOperator.Fired, int within = 1, double score = 1.0) =>
        Leaf(id, "GOLDEN_MARKER.fire", op, within: within, score: score);

    public static ConditionGroup And(params ConditionNode[] children) =>
        new("and", LogicOperator.And, children);

    public static ConditionGroup Or(params ConditionNode[] children) =>
        new("or", LogicOperator.Or, children);

    public static ConditionGroup Not(params ConditionNode[] children) =>
        new("not", LogicOperator.Not, children);

    public static ConditionGroup Score(double? threshold, params ConditionNode[] children) =>
        new("score", LogicOperator.Score, children, threshold);

    public static ConditionGroup Sequence(params ConditionNode[] children) =>
        new("sequence", LogicOperator.Sequence, children);

    public static void AssertBarByBarEquivalent(
        StrategySpec spec,
        string shapeName,
        bool allowAlwaysFalse = false,
        bool requireBoth = true,
        string? levels = null)
    {
        var outline = new OutlineMigrator().Migrate(spec);
        var inner = Evaluator(levels);
        var outlineEvaluator = new OutlineConditionEvaluator(inner);

        int trueCount = 0;
        int falseCount = 0;
        int? firstDiff = null;
        bool oldAtDiff = false;
        bool newAtDiff = false;

        for (int i = 0; i < Bars.Count; i++)
        {
            var history = new PrefixHistory(Bars, i + 1);
            bool oldResult = inner.Evaluate(spec.Conditions, history, State).OverallTrue;
            bool newResult = outlineEvaluator.Evaluate(outline, "Entry condition", history, State);
            if (oldResult) trueCount++; else falseCount++;
            if (oldResult != newResult && firstDiff == null)
            {
                firstDiff = i;
                oldAtDiff = oldResult;
                newAtDiff = newResult;
            }
        }

        if (firstDiff.HasValue)
        {
            Assert.Fail(
                $"Shape {shapeName} differs first at bar {firstDiff.Value}: old={oldAtDiff}, new={newAtDiff}.");
        }

        if (allowAlwaysFalse)
        {
            Assert.True(trueCount == 0, $"Shape {shapeName} was expected always false but was true on {trueCount} bars.");
            Assert.True(falseCount == Bars.Count, $"Shape {shapeName} was true on {trueCount} bars.");
        }
        else if (requireBoth)
        {
            Assert.True(trueCount >= 3, $"Shape {shapeName} was true on only {trueCount} bars.");
            Assert.True(falseCount >= 3, $"Shape {shapeName} was false on only {falseCount} bars.");
        }
    }

    public static (int TrueCount, int FalseCount) CountBars(
        ConditionNode conditions,
        string? levels = null)
    {
        var inner = Evaluator(levels);
        int trueCount = 0;
        int falseCount = 0;
        for (int i = 0; i < Bars.Count; i++)
        {
            if (inner.Evaluate(conditions, new PrefixHistory(Bars, i + 1), State).OverallTrue)
                trueCount++;
            else
                falseCount++;
        }
        return (trueCount, falseCount);
    }

    public static OutlineCondition Condition(
        string name,
        ConditionKind kind,
        params OutlineMember[] members) =>
        new(name, kind, members);

    public static OutlineMember SignalMember(ConditionLeaf leaf, double points = 0, int bars = 0) =>
        new(leaf, null, points, bars);

    public static OutlineMember NamedMember(string name, double points = 0, int bars = 0) =>
        new(null, name, points, bars);

    public static StrategyOutline Outline(
        IReadOnlyList<OutlineCondition> conditions,
        IReadOnlyList<OutlineEntry>? entries = null,
        IReadOnlyList<OutlineLimit>? limits = null,
        IReadOnlyList<string>? notes = null,
        string? roslyn = null,
        StrategyProvenance? provenance = null,
        string entryCondition = "Entry condition")
    {
        return new StrategyOutline(
            "outline-1",
            "Outline",
            "Test outline",
            new OutlineProperties(StrategyExecutionMode.Suggestion, false, false, 10000.0, Risk().Sizing),
            conditions,
            entries ?? new[] { new OutlineEntry(1, "Entry", OrderSide.Buy, entryCondition, Exits()) },
            limits ?? Array.Empty<OutlineLimit>(),
            notes ?? Array.Empty<string>(),
            roslyn,
            provenance,
            new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 12, 21, 11, 0, 0, DateTimeKind.Utc));
    }
}

internal sealed class PrefixHistory : IReadOnlyList<Ohlcv>
{
    private readonly IReadOnlyList<Ohlcv> _all;
    private readonly int _count;

    public PrefixHistory(IReadOnlyList<Ohlcv> all, int count)
    {
        _all = all;
        _count = count;
    }

    public int Count => _count;

    public Ohlcv this[int index] =>
        index >= 0 && index < _count ? _all[index] : throw new ArgumentOutOfRangeException(nameof(index));

    public IEnumerator<Ohlcv> GetEnumerator()
    {
        for (int i = 0; i < _count; i++) yield return _all[i];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
