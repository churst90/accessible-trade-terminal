using System.Collections;
using System.Reflection;
using System.Text.Json;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.StrategyLab.Catalogue;
using AccessibleTrader.Tests.StrategyGolden;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>
/// Saving in the outline form must lose nothing the old builder could make: for every spec,
/// ToSpec(Migrate(spec)) is the same spec (compared as the library's own JSON), and an outline
/// is the same outline after a save and a reload.
/// </summary>
public sealed class OutlineLosslessProjectionTests
{
    private static readonly OutlineMigrator Migrator = new();

    private static string Json(StrategySpec spec) => JsonSerializer.Serialize(spec, JsonStrategyLibrary._options);

    private static void AssertLossless(string label, StrategySpec spec)
    {
        var back = Migrator.ToSpec(Migrator.Migrate(spec));
        Assert.True(Json(spec) == Json(back), $"{label}: the spec changed on the way through the outline.");
    }

    [Fact]
    public void Every_golden_spec_case_comes_back_unchanged()
    {
        int checkedCases = 0;
        foreach (var c in StrategyGoldenCases.All())
        {
            if (!GoldenStrategy.TryOrigin(c.MakeStrategy(GoldenFixtures.Data(c.Csv)), out var spec, out _)) continue;
            AssertLossless(c.Name, spec);
            checkedCases++;
        }
        Assert.Equal(18, checkedCases);
    }

    [Fact]
    public void Every_catalogue_spec_comes_back_unchanged()
    {
        var specs = StrategyCatalogue.AllSpecs().ToList();
        Assert.True(specs.Count >= 10, "the catalogue should hold specs; found " + specs.Count);
        foreach (var spec in specs) AssertLossless(spec.Id, spec);
    }

    public static IEnumerable<object[]> HandShapes() =>
        OutlineEquivalenceTests.Shapes().Select(s => new[] { s[0], s[1] });

    [Theory]
    [MemberData(nameof(HandShapes))]
    public void Hand_made_shapes_come_back_unchanged(string name, StrategySpec spec) => AssertLossless(name, spec);

    [Fact]
    public void A_bare_leaf_at_the_top_comes_back_as_a_bare_leaf()
    {
        var spec = OutlineTestSupport.Spec(OutlineTestSupport.Osc("only", LeafOperator.GreaterThan, 61, score: 0.3, within: 4));
        var back = Migrator.ToSpec(Migrator.Migrate(spec));
        Assert.IsType<ConditionLeaf>(back.Conditions);
        AssertLossless("leaf", spec);
    }

    [Fact]
    public void Groups_keep_their_own_ids_even_when_they_repeat()
    {
        // Every group in the test builders is called "and", "or" and so on, whatever its depth.
        var tree = OutlineTestSupport.And(
            OutlineTestSupport.And(OutlineTestSupport.Marker("a"), OutlineTestSupport.Or(OutlineTestSupport.Marker("b"), OutlineTestSupport.Marker("c"))),
            OutlineTestSupport.Or(OutlineTestSupport.Not(OutlineTestSupport.Marker("d")), OutlineTestSupport.Marker("e")));
        AssertLossless("three deep", OutlineTestSupport.Spec(tree));
    }

    [Fact]
    public void Nesting_three_deep_with_every_logic_word_comes_back_unchanged()
    {
        var tree = OutlineTestSupport.Or(
            OutlineTestSupport.And(
                OutlineTestSupport.Score(2,
                    OutlineTestSupport.Marker("m1", score: 0.5),
                    OutlineTestSupport.Osc("o1", LeafOperator.GreaterThan, 50, score: 1.5),
                    OutlineTestSupport.Not(OutlineTestSupport.Marker("n1"), OutlineTestSupport.Marker("n2"))),
                OutlineTestSupport.Sequence(
                    OutlineTestSupport.Marker("s1", within: 6),
                    OutlineTestSupport.Osc("s2", LeafOperator.LessThan, 20, within: 2),
                    OutlineTestSupport.Marker("s3", within: 0))),
            OutlineTestSupport.Score(null, OutlineTestSupport.Marker("z1", score: 0), OutlineTestSupport.Marker("z2")));
        AssertLossless("deep", OutlineTestSupport.Spec(tree));
    }

    [Fact]
    public void Roslyn_source_provenance_dates_and_every_mode_and_flag_come_back_unchanged()
    {
        var provenance = new StrategyProvenance(StrategyEvidenceLevel.ControlTested, "BTC daily", "shuffled", "no edge", "a video");
        foreach (var mode in Enum.GetValues<StrategyExecutionMode>())
            foreach (var heikin in new[] { false, true })
                foreach (var auto in new[] { false, true })
                    AssertLossless($"{mode} {heikin} {auto}", OutlineTestSupport.Spec(
                        OutlineTestSupport.Marker("m"), mode: mode, autoActivate: auto, heikin: heikin,
                        roslyn: "public class S { }", provenance: provenance));
    }

    [Fact]
    public void Every_stop_target_sizing_and_adjust_kind_comes_back_unchanged()
    {
        var leaf = OutlineTestSupport.Marker("m");
        foreach (var kind in Enum.GetValues<StopSourceKind>())
            AssertLossless("stop " + kind, OutlineTestSupport.Spec(leaf, OutlineTestSupport.Risk() with
            {
                Stop = new StopSource(kind, 1.5, 9, 3.5, 11, 99.5, 4, "EMA", "Ema")
            }));
        foreach (var kind in Enum.GetValues<TargetSourceKind>())
            AssertLossless("target " + kind, OutlineTestSupport.Spec(leaf, OutlineTestSupport.Risk() with
            {
                TpLadder = new[]
                {
                    new TpLadderRung(kind, 1.2, 3.4, 56.7, 1.5, 0.3, "EMA", "Ema"),
                    new TpLadderRung(TargetSourceKind.RiskRewardMultiple, 3, ClosePortion: 0.7)
                }
            }));
        foreach (var mode in Enum.GetValues<SizingMode>())
            AssertLossless("sizing " + mode, OutlineTestSupport.Spec(leaf, OutlineTestSupport.Risk() with
            {
                Sizing = new PositionSizing(mode, 0.011, 7, 222)
            }));
        foreach (var adjust in Enum.GetValues<StopAdjustOnTp1>())
            AssertLossless("adjust " + adjust, OutlineTestSupport.Spec(leaf, OutlineTestSupport.Risk() with { StopAdjust = adjust }));
        foreach (var trigger in Enum.GetValues<EntryTriggerKind>())
            AssertLossless("trigger " + trigger, OutlineTestSupport.Spec(leaf, OutlineTestSupport.Risk() with
            {
                Entry = new EntryTrigger(trigger, 123.5, 3)
            }));
        AssertLossless("no ladder, no reward ratio", OutlineTestSupport.Spec(leaf, OutlineTestSupport.Risk() with
        {
            TpLadder = Array.Empty<TpLadderRung>(), MinRewardRiskRatio = 0
        }));
        AssertLossless("sell side", OutlineTestSupport.Spec(leaf, side: OrderSide.Sell));
    }

    [Fact]
    public void A_leaf_with_every_field_set_comes_back_unchanged()
    {
        var leaf = new ConditionLeaf("full", "GOLDEN_OSC.value", LeafOperator.CrossesAboveLine,
            Value: 1.5, Value2: 2.5, WithinNBars: 7, Score: 0.25, Timeframe: "4h",
            SecondSignalDescriptorId: "GOLDEN_OSC.signal", MinLevelStrength: 3,
            Parameters: new Dictionary<string, double> { ["length"] = 21 },
            SecondParameters: new Dictionary<string, double> { ["length"] = 55 },
            SecondTimeframe: "1d");
        AssertLossless("full leaf", OutlineTestSupport.Spec(OutlineTestSupport.And(leaf, OutlineTestSupport.Marker("m"))));
    }

    // ---- an outline survives a save and a reload ----

    private static StrategyOutline EveryRecordOutline()
    {
        var provenance = new StrategyProvenance(StrategyEvidenceLevel.ControlTested, "BTC", "none", "ok", "src");
        var leaf = new ConditionLeaf("sig", "GOLDEN_OSC.value", LeafOperator.GreaterThan, Value: 55,
            Parameters: new Dictionary<string, double> { ["length"] = 14 });
        var conditions = new List<OutlineCondition>();
        int i = 0;
        foreach (var kind in Enum.GetValues<ConditionKind>())
            foreach (var rule in Enum.GetValues<PointsRule>())
                conditions.Add(new OutlineCondition(
                    "Condition " + (++i), kind,
                    new[]
                    {
                        new OutlineMember(leaf, null, 1.5, 3),
                        new OutlineMember(null, "Entry condition", 0, 0)
                    },
                    kind == ConditionKind.AtLeastPoints ? 2.5 : null, rule, "a note",
                    LegacyId: "old id", LegacyIsLeaf: i % 2 == 0));
        var entries = new List<OutlineEntry>();
        int n = 0;
        foreach (var order in Enum.GetValues<OutlineOrderType>())
        {
            var exits = new List<OutlineExit>
            {
                new(OutlineExitKind.Stop, Stop: new StopSource(StopSourceKind.AtrMultiple, AtrPeriod: 21, AtrMultiple: 2.5)),
                new(OutlineExitKind.Targets, Rungs: new[] { new TpLadderRung(TargetSourceKind.FibExtension, ClosePortion: 0.5) }),
                new(OutlineExitKind.Breakeven),
                new(OutlineExitKind.TrailByAtr, AtrMultiple: 3, AtrPeriod: 10),
                new(OutlineExitKind.ExitOnCondition, ConditionName: "Entry condition"),
                new(OutlineExitKind.ExitAfterBars, Bars: 12),
            };
            entries.Add(new OutlineEntry(++n, "Entry " + n, n % 2 == 0 ? OrderSide.Sell : OrderSide.Buy,
                "Entry condition", exits, "entry note",
                Size: new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 2),
                Order: order,
                LegacyTrigger: new EntryTrigger(EntryTriggerKind.OnBreakoutOf, 10, 2),
                Offset: new OutlinePriceOffset(OutlineOffsetUnit.Atr, 1.5, 20),
                LimitOffset: new OutlinePriceOffset(OutlineOffsetUnit.Percent, 0.25),
                PercentOfEquity: 12.5,
                CancelAfterBars: 4));
        }
        var limits = Enum.GetValues<OutlineLimitKind>()
            .Select(k => new OutlineLimit(k, 3.5, "limit note", k == OutlineLimitKind.TradingHours ? 960 : null))
            .ToList();
        return new StrategyOutline(
            "id-1", "Every record", "describes", 
            new OutlineProperties(StrategyExecutionMode.Auto, true, true, 25000, 
                new PositionSizing(SizingMode.FixedRiskCash, RiskCash: 50), 3, FillRules.TradingView),
            conditions, entries, limits, new[] { "note one", "note two" },
            "public class S { }", provenance,
            new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc),
            PreOutlineSpec: "{\"Id\":\"x\"}");
    }

    /// <summary>Compares two object graphs field by field, so a field a serializer drops on both sides still shows.</summary>
    private static void AssertDeepEqual(object? expected, object? actual, string path)
    {
        if (expected == null || actual == null)
        {
            Assert.True(expected == null && actual == null, $"{path}: one side is null");
            return;
        }
        var type = expected.GetType();
        // A list may come back as another list type (array in, List out); everything else must be the same type.
        if (expected is not IEnumerable || expected is string) Assert.Equal(type, actual.GetType());
        if (type.IsPrimitive || type.IsEnum || expected is string || expected is decimal || expected is DateTime)
        {
            Assert.True(expected.Equals(actual), $"{path}: {expected} != {actual}");
            return;
        }
        if (expected is IDictionary dict)
        {
            var other = (IDictionary)actual;
            Assert.Equal(dict.Count, other.Count);
            foreach (var key in dict.Keys) AssertDeepEqual(dict[key], other[key], path + "[" + key + "]");
            return;
        }
        if (expected is IEnumerable seq)
        {
            var a = seq.Cast<object?>().ToList();
            var b = ((IEnumerable)actual).Cast<object?>().ToList();
            Assert.True(a.Count == b.Count, $"{path}: {a.Count} items != {b.Count}");
            for (int k = 0; k < a.Count; k++) AssertDeepEqual(a[k], b[k], $"{path}[{k}]");
            return;
        }
        foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0) continue;
            AssertDeepEqual(p.GetValue(expected), p.GetValue(actual), path + "." + p.Name);
        }
    }

    [Fact]
    public void An_outline_with_every_record_type_survives_a_save_and_a_reload()
    {
        var outline = EveryRecordOutline();
        string json = JsonSerializer.Serialize(outline, JsonStrategyLibrary._outlineOptions);
        var back = JsonSerializer.Deserialize<StrategyOutline>(json, JsonStrategyLibrary._outlineOptions)!;
        AssertDeepEqual(outline, back, "outline");
        Assert.Equal(json, JsonSerializer.Serialize(back, JsonStrategyLibrary._outlineOptions));
    }

    [Fact]
    public void Enums_are_written_as_names()
    {
        string json = JsonSerializer.Serialize(EveryRecordOutline(), JsonStrategyLibrary._outlineOptions);
        Assert.Contains("\"Kind\": \"AllOf\"", json);
        Assert.Contains("\"Order\": \"StopLimit\"", json);
        Assert.Contains("\"FillRules\": \"TradingView\"", json);
    }

    [Fact]
    public void A_migrated_strategy_survives_a_save_and_a_reload_and_still_projects_to_its_spec()
    {
        foreach (var c in StrategyGoldenCases.All())
        {
            if (!GoldenStrategy.TryOrigin(c.MakeStrategy(GoldenFixtures.Data(c.Csv)), out var spec, out _)) continue;
            var outline = Migrator.Migrate(spec);
            string json = JsonSerializer.Serialize(outline, JsonStrategyLibrary._outlineOptions);
            var back = JsonSerializer.Deserialize<StrategyOutline>(json, JsonStrategyLibrary._outlineOptions)!;
            AssertDeepEqual(outline, back, c.Name);
            Assert.Equal(Json(spec), Json(Migrator.ToSpec(back)));
        }
    }
}
