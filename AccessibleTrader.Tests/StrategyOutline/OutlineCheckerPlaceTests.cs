using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>Check names each problem by the label of its line (STRATEGY_DESIGN.md 14.4 to 14.7, section 9).</summary>
public sealed class OutlineCheckerPlaceTests
{
    private static readonly OutlineCondition Good = new(
        "Entry condition", ConditionKind.AllOf,
        new[] { OutlineTestSupport.SignalMember(OutlineTestSupport.Marker("m")) });

    private static OutlineCheckResult Check(StrategyOutline outline) => new OutlineChecker().Check(outline);

    private static OutlineExit Targets(params TpLadderRung[] rungs) => new(OutlineExitKind.Targets, Rungs: rungs);

    /// <summary>An entry with these exits, and a stop at the end unless one is given (an entry needs a way out and a size by risk needs a stop).</summary>
    private static OutlineEntry EntryWith(
        OrderSide side, params OutlineExit[] exits) =>
        new(1, "Entry", side, "Entry condition",
            exits.Any(x => x.Kind == OutlineExitKind.Stop)
                ? exits
                : exits.Append(new OutlineExit(OutlineExitKind.Stop, Stop: new StopSource(StopSourceKind.PercentOfPrice))).ToArray());

    private static StrategyOutline With(OutlineEntry entry) =>
        OutlineTestSupport.Outline(new[] { Good }, new[] { entry });

    private static TpLadderRung R(double m) => new(TargetSourceKind.RiskRewardMultiple, Multiple: m);

    private static string OnlyProblem(StrategyOutline outline) =>
        Assert.Single(Check(outline).Problems).ToString();

    [Fact]
    public void No_entries_is_a_problem_with_no_line()
    {
        var outline = OutlineTestSupport.Outline(new[] { Good }, Array.Empty<OutlineEntry>());
        Assert.Equal("Entries: there are no entries.", OnlyProblem(outline));
        Assert.DoesNotContain(OutlineSentences.Lines(outline), l => l.Place == OutlinePlaces.Entries);
    }

    [Fact]
    public void A_condition_with_no_name()
    {
        var outline = OutlineTestSupport.Outline(
            new[] { Good, new OutlineCondition("", ConditionKind.AllOf, Array.Empty<OutlineMember>()) });
        Assert.Equal("Condition 2: it has no name.", OnlyProblem(outline));
    }

    [Fact]
    public void An_entry_with_no_condition_chosen()
    {
        var entry = new OutlineEntry(1, "Entry", OrderSide.Buy, "", OutlineTestSupport.Exits());
        Assert.Equal("Entry 1: no condition is chosen.", OnlyProblem(With(entry)));
    }

    [Fact]
    public void An_entry_with_no_size_and_no_default()
    {
        var outline = With(EntryWith(OrderSide.Buy, new OutlineExit(OutlineExitKind.Breakeven))) with
        {
            Properties = new OutlineProperties(StrategyExecutionMode.Suggestion, false, false)
        };
        Assert.Equal("Entry 1: no size. Set a default size in Properties.", OnlyProblem(outline));
    }

    [Fact]
    public void An_entry_with_its_own_size_needs_no_default()
    {
        var entry = EntryWith(OrderSide.Buy, new OutlineExit(OutlineExitKind.Breakeven)) with
        {
            Size = new PositionSizing()
        };
        var outline = With(entry) with
        {
            Properties = new OutlineProperties(StrategyExecutionMode.Suggestion, false, false)
        };
        Assert.Empty(Check(outline).Problems);
    }

    private static OutlineEntry Bare(params OutlineExit[] exits) => new(1, "Entry", OrderSide.Buy, "Entry condition", exits) { Size = new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 1) };

    [Fact]
    public void An_entry_with_no_way_out()
    {
        Assert.Equal("Entry 1: no way out. Add a stop, a target, a trail or an exit.", OnlyProblem(With(Bare())));
        Assert.Contains(Check(With(Bare(new OutlineExit(OutlineExitKind.Breakeven)))).Problems, p => p.ToString().Contains("no way out"));
    }

    [Fact]
    public void A_target_a_trail_or_an_exit_is_a_way_out_with_no_stop()
    {
        Assert.Empty(Check(With(Bare(Targets(new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: 2))))).Problems);
        Assert.Empty(Check(With(Bare(new OutlineExit(OutlineExitKind.ExitAfterBars, Bars: 5)))).Problems);
        Assert.Empty(Check(With(Bare(new OutlineExit(OutlineExitKind.ExitOnCondition, ConditionName: "Entry condition")))).Problems);
        Assert.Empty(Check(With(Bare(new OutlineExit(OutlineExitKind.Stop, Stop: new StopSource(StopSourceKind.PercentOfPrice))))).Problems);
    }

    [Fact]
    public void Sized_by_risk_with_no_stop()
    {
        var entry = Bare(new OutlineExit(OutlineExitKind.ExitAfterBars, Bars: 5)) with { Size = new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.01) };
        Assert.Equal("Entry 1: sized by risk but has no stop.", OnlyProblem(With(entry)));
        var cash = entry with { Size = new PositionSizing(SizingMode.FixedRiskCash, RiskCash: 50) };
        Assert.Equal("Entry 1: sized by risk but has no stop.", OnlyProblem(With(cash)));
        var fixedSize = entry with { Size = new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 1) };
        Assert.Empty(Check(With(fixedSize)).Problems);
    }

    [Fact]
    public void Things_that_need_a_stop_to_measure_from()
    {
        var multiple = Bare(Targets(R(2)));
        Assert.Contains(Check(With(multiple)).Problems, p => p.ToString().Contains("risk multiples needs a stop"));
        var breakeven = Bare(new OutlineExit(OutlineExitKind.ExitAfterBars, Bars: 5), new OutlineExit(OutlineExitKind.Breakeven));
        Assert.Contains(Check(With(breakeven)).Problems, p => p.ToString().Contains("it moves the stop"));
        var trail = Bare(new OutlineExit(OutlineExitKind.TrailByAtr));
        Assert.Contains(Check(With(trail)).Problems, p => p.ToString().Contains("it trails the stop"));
    }

    [Fact]
    public void Target_2_below_target_1()
    {
        var outline = With(EntryWith(OrderSide.Buy,
            new OutlineExit(OutlineExitKind.Stop, Stop: new StopSource(StopSourceKind.PercentOfPrice)),
            Targets(R(2), R(1))));
        Assert.Equal("Entry 1, exit 2: target 2 is below target 1.", OnlyProblem(outline));
    }

    [Fact]
    public void Only_the_pair_that_is_out_of_order_is_named()
    {
        var outline = With(EntryWith(OrderSide.Buy, Targets(R(1) with { ClosePortion = 0.25 }, R(3) with { ClosePortion = 0.25 }, R(2) with { ClosePortion = 0.25 }, R(4) with { ClosePortion = 0.25 })));
        Assert.Equal("Entry 1, exit 1: target 3 is below target 2.", OnlyProblem(outline));
    }

    [Fact]
    public void Percent_targets_are_ordered_too()
    {
        var outline = With(EntryWith(OrderSide.Buy, Targets(
            new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: 3),
            new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: 1))));
        Assert.Equal("Entry 1, exit 1: target 2 is below target 1.", OnlyProblem(outline));
    }

    [Fact]
    public void Fixed_price_targets_rise_for_a_long_and_fall_for_a_short()
    {
        var up = Targets(new TpLadderRung(TargetSourceKind.Fixed, FixedPrice: 100), new TpLadderRung(TargetSourceKind.Fixed, FixedPrice: 110));
        var down = Targets(new TpLadderRung(TargetSourceKind.Fixed, FixedPrice: 100), new TpLadderRung(TargetSourceKind.Fixed, FixedPrice: 90));

        Assert.Empty(Check(With(EntryWith(OrderSide.Buy, up))).Problems);
        Assert.Empty(Check(With(EntryWith(OrderSide.Sell, down))).Problems);
        Assert.Equal("Entry 1, exit 1: target 2 is below target 1.", OnlyProblem(With(EntryWith(OrderSide.Buy, down))));
        Assert.Equal("Entry 1, exit 1: target 2 is above target 1.", OnlyProblem(With(EntryWith(OrderSide.Sell, up))));
    }

    [Fact]
    public void Targets_of_different_kinds_are_not_compared()
    {
        var outline = With(EntryWith(OrderSide.Buy, Targets(
            new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: 5), R(1))));
        Assert.Empty(Check(outline).Problems);
    }

    [Fact]
    public void Limit_with_zero_or_less()
    {
        var outline = OutlineTestSupport.Outline(new[] { Good }, limits: new[]
        {
            new OutlineLimit(OutlineLimitKind.MinRewardRisk, 1.5),
            new OutlineLimit(OutlineLimitKind.MinRewardRisk, 0)
        });
        Assert.Equal("Limit 2: the minimum reward to risk is zero or less.", OnlyProblem(outline));
    }

    [Fact]
    public void Every_problem_starts_with_the_label_of_a_line_or_a_section()
    {
        var outline = OutlineTestSupport.Outline(
            new[]
            {
                new OutlineCondition("A", ConditionKind.AllOf, new[] { OutlineTestSupport.NamedMember("B"), OutlineTestSupport.NamedMember("A"), OutlineTestSupport.NamedMember("Gone"), new OutlineMember(null, null) }),
                new OutlineCondition("B", ConditionKind.AllOf, new[] { OutlineTestSupport.NamedMember("A") }),
                new OutlineCondition("a", ConditionKind.AllOf, Array.Empty<OutlineMember>()),
                new OutlineCondition("x,y", ConditionKind.AllOf, Array.Empty<OutlineMember>())
            },
            new[] { EntryWith(OrderSide.Buy, Targets(R(2), R(1))) with { WhenCondition = "Gone" } },
            new[] { new OutlineLimit(OutlineLimitKind.MinRewardRisk, -1) });
        var result = Check(outline);
        Assert.True(result.Problems.Count >= 8);

        var labels = OutlineSentences.Lines(outline).Select(l => l.Place).ToHashSet();
        labels.Add(OutlinePlaces.Entries);
        foreach (var problem in result.Problems)
        {
            Assert.Contains(problem.Place, labels);
            Assert.StartsWith(problem.Place + ": ", problem.ToString());
        }
    }

    [Fact]
    public void A_problem_in_an_exit_marks_that_exit_line_and_not_the_entry_line()
    {
        var outline = With(EntryWith(OrderSide.Buy, new OutlineExit(OutlineExitKind.Breakeven), Targets(R(2), R(1))));
        var lines = OutlineSentences.Lines(outline, Check(outline));
        Assert.True(lines.Single(l => l.Place == "Entry 1, exit 2").HasProblem);
        Assert.False(lines.Single(l => l.Place == "Entry 1, exit 1").HasProblem);
        Assert.False(lines.Single(l => l.Place == "Entry 1").HasProblem);
    }

    [Fact]
    public void A_clean_migrated_outline_has_no_problems()
    {
        var outline = new OutlineMigrator().Migrate(OutlineTestSupport.Spec(OutlineTestSupport.Marker("a")));
        Assert.Empty(Check(outline).Problems);
    }

    [Fact]
    public void Migration_round_trip_keeps_exits_limits_and_properties()
    {
        var risk = OutlineTestSupport.Risk() with { StopAdjust = StopAdjustOnTp1.MoveToBreakeven, MinRewardRiskRatio = 0 };
        var spec = OutlineTestSupport.Spec(OutlineTestSupport.Marker("a"), risk);
        var outline = new OutlineMigrator().Migrate(spec);
        Assert.Empty(outline.Limits);
        Assert.Equal(
            new[] { OutlineExitKind.Stop, OutlineExitKind.Targets, OutlineExitKind.Breakeven },
            outline.Entries[0].Exits.Select(e => e.Kind).ToArray());
        OutlineTestSupport.AssertSameRisk(risk, new OutlineMigrator().ToSpec(outline).Risk);

        var noLadder = OutlineTestSupport.Risk() with { TpLadder = Array.Empty<TpLadderRung>(), StopAdjust = StopAdjustOnTp1.None };
        var outline2 = new OutlineMigrator().Migrate(OutlineTestSupport.Spec(OutlineTestSupport.Marker("a"), noLadder));
        Assert.Equal(new[] { OutlineExitKind.Stop }, outline2.Entries[0].Exits.Select(e => e.Kind).ToArray());
        OutlineTestSupport.AssertSameRisk(noLadder, new OutlineMigrator().ToSpec(outline2).Risk);
    }

    [Fact]
    public void ToSpec_refuses_an_entry_with_no_size_or_no_stop()
    {
        var entry = EntryWith(OrderSide.Buy, new OutlineExit(OutlineExitKind.Breakeven));
        var noSize = With(entry) with { Properties = new OutlineProperties(StrategyExecutionMode.Suggestion, false, false) };
        Assert.Throws<InvalidOperationException>(() => new OutlineMigrator().ToSpec(noSize));
        Assert.Throws<InvalidOperationException>(() => new OutlineMigrator().ToSpec(With(entry)));
    }
}
