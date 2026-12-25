using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

public sealed class OutlineSentencesTests
{
    private static OutlineMember N(string name, double points = 0, int bars = 0) =>
        OutlineTestSupport.NamedMember(name, points, bars);

    private static StrategyOutline One(OutlineCondition condition) =>
        OutlineTestSupport.Outline(new[] { condition }, entryCondition: condition.Name);

    /// <summary>The sentence with every name the members use existing, so none reads "missing".</summary>
    private static string Sentence(OutlineCondition condition)
    {
        var stubs = condition.Members
            .Where(m => !string.IsNullOrWhiteSpace(m.ConditionName) && m.ConditionName != condition.Name)
            .Select(m => new OutlineCondition(m.ConditionName!, ConditionKind.AllOf,
                new[] { OutlineTestSupport.SignalMember(OutlineTestSupport.Marker("m")) }))
            .DistinctBy(c => c.Name);
        var outline = OutlineTestSupport.Outline(
            new[] { condition }.Concat(stubs).ToArray(), entryCondition: condition.Name);
        return OutlineSentences.ConditionSentence(outline, condition);
    }

    private static string SentenceWithMissingNames(OutlineCondition condition) =>
        OutlineSentences.ConditionSentence(One(condition), condition);

    private static OutlineEntry Entry(
        int number = 1,
        string? name = "Entry",
        OrderSide side = OrderSide.Buy,
        string when = "Long setup",
        PositionSizing? size = null,
        IReadOnlyList<OutlineExit>? exits = null) =>
        new(number, name, side, when, exits ?? OutlineTestSupport.Exits(), Size: size);

    private static TpLadderRung R(double multiple, double portion) =>
        new(TargetSourceKind.RiskRewardMultiple, Multiple: multiple, ClosePortion: portion);

    private static OutlineEntry WithTargets(params TpLadderRung[] rungs) =>
        Entry(exits: new[]
        {
            new OutlineExit(OutlineExitKind.Stop, Stop: new StopSource(StopSourceKind.PercentOfPrice, PercentValue: 1)),
            new OutlineExit(OutlineExitKind.Targets, Rungs: rungs)
        });

    // ----- Section 14.4 item 16, verbatim ------------------------------------------------------

    [Fact]
    public void All_of() =>
        Assert.Equal("Long setup: all of Trend up, Pullback.",
            Sentence(new OutlineCondition("Long setup", ConditionKind.AllOf, new[] { N("Trend up"), N("Pullback") })));

    [Fact]
    public void Any_of() =>
        Assert.Equal("Breakout: any of Close above upper band, Volume spike.",
            Sentence(new OutlineCondition("Breakout", ConditionKind.AnyOf,
                new[] { N("Close above upper band"), N("Volume spike") })));

    [Fact]
    public void None_of() =>
        Assert.Equal("Calm: none of Gap up, Gap down.",
            Sentence(new OutlineCondition("Calm", ConditionKind.NoneOf, new[] { N("Gap up"), N("Gap down") })));

    [Fact]
    public void Not_all_of() =>
        Assert.Equal("Calm: not all of A, B.",
            Sentence(new OutlineCondition("Calm", ConditionKind.NotAllOf, new[] { N("A"), N("B") })));

    [Fact]
    public void At_least_points() =>
        Assert.Equal("Setup: at least 3 points among: A (2 points), B (1 point), C (1 point).",
            Sentence(new OutlineCondition("Setup", ConditionKind.AtLeastPoints,
                new[] { N("A", 2), N("B", 1), N("C", 1) }, PointsNeeded: 3)));

    [Fact]
    public void More_than_zero_points_comes_from_migration() =>
        Assert.Equal("Setup: more than 0 points among: A (2 points), B (0 points).",
            Sentence(new OutlineCondition("Setup", ConditionKind.MoreThanZeroPoints,
                new[] { N("A", 2), N("B", 0) })));

    [Fact]
    public void In_this_order() =>
        Assert.Equal(
            "Setup: in this order: A at most 5 bars before B, B at most 3 bars before C, C within the last 2 bars.",
            Sentence(new OutlineCondition("Setup", ConditionKind.InThisOrder,
                new[] { N("A", bars: 5), N("B", bars: 3), N("C", bars: 2) })));

    [Fact]
    public void In_this_order_count_of_zero_means_one_bar() =>
        Assert.Equal(
            "Setup: in this order: A at most 1 bar before B, B within the last bar.",
            Sentence(new OutlineCondition("Setup", ConditionKind.InThisOrder,
                new[] { N("A", bars: 0), N("B", bars: 0) })));

    [Fact]
    public void A_migrated_condition_member_does_not_show_its_own_points()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Setup", ConditionKind.AtLeastPoints, new[] { N("Inner", 9) }, 1,
                PointsRule.TrueSignalsInside),
            new OutlineCondition("Inner", ConditionKind.AllOf, new[] { N("Inner") })
        });
        Assert.Equal("Setup: at least 1 points among: Inner.",
            OutlineSentences.ConditionSentence(outline, outline.Conditions[0]));
    }

    [Fact]
    public void A_signal_member_reads_its_signal_and_operator()
    {
        var leaf = OutlineTestSupport.Osc("rsi", LeafOperator.GreaterThan, 70);
        Assert.Equal("Hot: all of GOLDEN_OSC.value is above 70.",
            Sentence(new OutlineCondition("Hot", ConditionKind.AllOf, new[] { OutlineTestSupport.SignalMember(leaf) })));
    }

    [Fact]
    public void Numbers_are_spoken_the_way_the_app_speaks_them()
    {
        var leaf = OutlineTestSupport.Osc("o", LeafOperator.GreaterThan, 64250.5);
        Assert.Contains("is above 64,250.5",
            Sentence(new OutlineCondition("Hot", ConditionKind.AllOf, new[] { OutlineTestSupport.SignalMember(leaf) })));
    }

    // ----- Missing names, problems -------------------------------------------------------------

    [Fact]
    public void A_name_that_no_longer_exists_reads_missing() =>
        Assert.Equal("Pullback: any of Trend up, missing.",
            SentenceWithMissingNames(new OutlineCondition("Pullback", ConditionKind.AnyOf, new[] { N("Trend up") })));

    [Fact]
    public void A_member_with_nothing_chosen_says_so() =>
        Assert.Equal("Setup: all of nothing chosen.",
            SentenceWithMissingNames(new OutlineCondition("Setup", ConditionKind.AllOf, new[] { new OutlineMember(null, null) })));

    [Fact]
    public void A_line_with_a_problem_starts_with_Problem_and_others_do_not()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Pullback", ConditionKind.AnyOf, new[] { N("Trend up") }),
            new OutlineCondition("Fine", ConditionKind.AnyOf, new[] { N("Pullback") })
        }, entryCondition: "Fine");
        var lines = OutlineSentences.Lines(outline, new OutlineChecker().Check(outline));

        var bad = lines.Single(l => l.Place == "Condition Pullback");
        Assert.True(bad.HasProblem);
        Assert.Equal("Problem. Pullback: any of Trend up, missing.", bad.Sentence);
        var good = lines.Single(l => l.Place == "Condition Fine");
        Assert.False(good.HasProblem);
        Assert.Equal("Fine: any of Pullback.", good.Sentence);
    }

    [Fact]
    public void Without_a_check_no_line_is_marked()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Pullback", ConditionKind.AnyOf, new[] { N("Trend up") })
        }, entryCondition: "Pullback");
        Assert.All(OutlineSentences.Lines(outline), l => Assert.False(l.HasProblem));
    }

    // ----- Lists -------------------------------------------------------------------------------

    [Fact]
    public void Four_members_are_said_in_full() =>
        Assert.Equal("Setup: all of A, B, C, D.",
            Sentence(new OutlineCondition("Setup", ConditionKind.AllOf, new[] { N("A"), N("B"), N("C"), N("D") })));

    [Fact]
    public void Past_four_members_the_first_three_and_N_more() =>
        Assert.Equal("Setup: all of A, B, C, and 3 more.",
            Sentence(new OutlineCondition("Setup", ConditionKind.AllOf,
                new[] { N("A"), N("B"), N("C"), N("D"), N("E"), N("F") })));

    [Fact]
    public void Detail_says_every_member()
    {
        var condition = new OutlineCondition("Setup", ConditionKind.AllOf,
            new[] { N("A"), N("B"), N("C"), N("D"), N("E") });
        var outline = OutlineTestSupport.Outline(
            new[] { condition }.Concat(new[] { "A", "B", "C", "D", "E" }.Select(n =>
                new OutlineCondition(n, ConditionKind.AllOf, new[] { OutlineTestSupport.SignalMember(OutlineTestSupport.Marker(n)) }))).ToArray(),
            entryCondition: "Setup");
        var line = OutlineSentences.Lines(outline).Single(l => l.Place == "Condition Setup");
        Assert.Equal("Setup: all of A, B, C, and 2 more.", line.Sentence);
        Assert.StartsWith("Setup: all of A, B, C, D, E.", line.Detail);
    }

    [Fact]
    public void Equal_target_rungs_collapse() =>
        Assert.Equal(
            "Entry 1, exit 2: 4 targets of 25 percent each, at 1, 2, 3 and 4 R.",
            OutlineSentences.ExitSentence(
                WithTargets(R(1, 0.25), R(2, 0.25), R(3, 0.25), R(4, 0.25)), 2));

    [Fact]
    public void Unequal_target_rungs_up_to_four_are_said_in_full() =>
        Assert.Equal(
            "Entry 1, exit 2: 3 targets: 1 R for 40 percent, 2 R for 30 percent and 3 R for 30 percent.",
            OutlineSentences.ExitSentence(WithTargets(R(1, 0.4), R(2, 0.3), R(3, 0.3)), 2));

    [Fact]
    public void Unequal_target_rungs_past_four_say_the_first_three_and_N_more()
    {
        var entry = WithTargets(R(1, 0.3), R(2, 0.2), R(3, 0.2), R(4, 0.1), R(5, 0.1), R(6, 0.1));
        Assert.Equal(
            "Entry 1, exit 2: 6 targets: 1 R for 30 percent, 2 R for 20 percent, 3 R for 20 percent, and 3 more.",
            OutlineSentences.ExitSentence(entry, 2));
        string detail = OutlineSentences.Lines(OutlineTestSupport.Outline(
                Array.Empty<OutlineCondition>(), new[] { entry }))
            .Single(l => l.Place == "Entry 1, exit 2").Detail;
        Assert.Equal(
            "Entry 1, exit 2: 6 targets: 1 R for 30 percent, 2 R for 20 percent, 3 R for 20 percent, 4 R for 10 percent, 5 R for 10 percent and 6 R for 10 percent.",
            detail);
    }

    [Fact]
    public void Percent_targets_collapse_too() =>
        Assert.Equal(
            "Entry 1, exit 2: 2 targets of 50 percent each, at 1 and 2 percent.",
            OutlineSentences.ExitSentence(WithTargets(
                new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: 1, ClosePortion: 0.5),
                new TpLadderRung(TargetSourceKind.PercentOfPrice, PercentValue: 2, ClosePortion: 0.5)), 2));

    [Fact]
    public void One_target() =>
        Assert.Equal("Entry 1, exit 2: 1 target: 2 R for 100 percent.",
            OutlineSentences.ExitSentence(WithTargets(R(2, 1.0)), 2));

    // ----- Entries and exits -------------------------------------------------------------------

    [Fact]
    public void Entry_sentence_matches_the_design_example()
    {
        var entry = Entry(size: new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.01));
        var outline = OutlineTestSupport.Outline(Array.Empty<OutlineCondition>(), new[] { entry });
        Assert.Equal(
            "Entry 1: when Long setup, missing, go long, risking 1 percent of equity, market, at the next bar's open.",
            OutlineSentences.EntrySentence(outline, entry));
    }

    [Fact]
    public void Entry_sentence_with_an_existing_condition_and_a_short_side()
    {
        var entry = Entry(side: OrderSide.Sell, size: new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.01));
        var outline = OutlineTestSupport.Outline(
            new[] { new OutlineCondition("Long setup", ConditionKind.AllOf, new[] { N("x") }) },
            new[] { entry });
        Assert.Equal(
            "Entry 1: when Long setup, go short, risking 1 percent of equity, market, at the next bar's open.",
            OutlineSentences.EntrySentence(outline, entry));
    }

    [Fact]
    public void A_named_entry_says_its_name_after_the_number()
    {
        var entry = Entry(name: "Trend");
        var outline = OutlineTestSupport.Outline(Array.Empty<OutlineCondition>(), new[] { entry });
        Assert.StartsWith("Entry 1, Trend: when ", OutlineSentences.EntrySentence(outline, entry));
    }

    [Fact]
    public void Entry_size_falls_back_to_the_property_default()
    {
        var entry = Entry();
        var outline = OutlineTestSupport.Outline(Array.Empty<OutlineCondition>(), new[] { entry });
        Assert.Contains("risking 321.5 in cash", OutlineSentences.EntrySentence(outline, entry));
        var own = entry with { Size = new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 3) };
        Assert.Contains("a fixed size of 3", OutlineSentences.EntrySentence(outline, own));
    }

    [Fact]
    public void Sizing_words_for_every_mode()
    {
        Assert.Equal("risking 0.5 percent of equity",
            OutlineSentences.SizeWords(new PositionSizing(SizingMode.FixedRiskPercent, RiskPercent: 0.005)));
        Assert.Equal("a fixed size of 3",
            OutlineSentences.SizeWords(new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 3)));
        Assert.Equal("risking 321.5 in cash",
            OutlineSentences.SizeWords(new PositionSizing(SizingMode.FixedRiskCash, RiskCash: 321.5)));
    }

    [Fact]
    public void An_entry_with_no_size_says_no_size()
    {
        var entry = Entry();
        var outline = OutlineTestSupport.Outline(Array.Empty<OutlineCondition>(), new[] { entry }) with
        {
            Properties = new OutlineProperties(StrategyExecutionMode.Suggestion, false, false)
        };
        Assert.Contains(", no size, market", OutlineSentences.EntrySentence(outline, entry));
    }

    [Theory]
    [InlineData(StopSourceKind.PercentOfPrice, "Entry 1, exit 1: stop 0.5 percent from the entry.")]
    [InlineData(StopSourceKind.AtrMultiple, "Entry 1, exit 1: stop 1.5 times the 14 bar ATR from the entry.")]
    [InlineData(StopSourceKind.BelowSwingLow, "Entry 1, exit 1: stop below the lowest low of the last 20 bars.")]
    [InlineData(StopSourceKind.Fixed, "Entry 1, exit 1: stop at 0.")]
    public void Stop_sentences(StopSourceKind kind, string expected)
    {
        var entry = Entry(exits: new[] { new OutlineExit(OutlineExitKind.Stop, Stop: new StopSource(kind)) });
        Assert.Equal(expected, OutlineSentences.ExitSentence(entry, 1));
    }

    [Fact]
    public void A_short_swing_stop_is_above_the_highest_high()
    {
        var entry = Entry(side: OrderSide.Sell,
            exits: new[] { new OutlineExit(OutlineExitKind.Stop, Stop: new StopSource(StopSourceKind.BelowSwingLow, LookbackBars: 1)) });
        Assert.Equal("Entry 1, exit 1: stop above the highest high of the last 1 bar.",
            OutlineSentences.ExitSentence(entry, 1));
    }

    [Fact]
    public void Breakeven_and_trail_sentences()
    {
        var entry = Entry(exits: new[]
        {
            new OutlineExit(OutlineExitKind.Breakeven),
            new OutlineExit(OutlineExitKind.TrailByAtr)
        });
        Assert.Equal("Entry 1, exit 1: after target 1, move the stop to the entry price.",
            OutlineSentences.ExitSentence(entry, 1));
        Assert.Equal("Entry 1, exit 2: after target 1, trail the stop by ATR.",
            OutlineSentences.ExitSentence(entry, 2));
    }

    [Fact]
    public void Exit_lines_name_their_entry_in_entry_order()
    {
        var outline = OutlineTestSupport.Outline(Array.Empty<OutlineCondition>(), new[]
        {
            Entry(1, exits: OutlineTestSupport.Exits()),
            Entry(2, exits: new[] { new OutlineExit(OutlineExitKind.Breakeven) })
        });
        var exits = OutlineSentences.Lines(outline).Where(l => l.Section == OutlineSection.Exits).ToList();
        Assert.Equal(
            new[] { "Entry 1, exit 1", "Entry 1, exit 2", "Entry 1, exit 3", "Entry 2, exit 1" },
            exits.Select(l => l.Place).ToArray());
        Assert.All(exits, l => Assert.StartsWith(l.Place + ": ", l.Sentence));
    }

    // ----- Limits, properties, summary ---------------------------------------------------------

    [Fact]
    public void Limit_sentence() =>
        Assert.Equal("Limit 1: skip trades below 1.5 to 1 reward to risk.",
            OutlineSentences.LimitSentence(1, new OutlineLimit(OutlineLimitKind.MinRewardRisk, 1.5)));

    [Fact]
    public void Property_lines()
    {
        var outline = OutlineTestSupport.Outline(Array.Empty<OutlineCondition>()) with
        {
            Properties = new OutlineProperties(StrategyExecutionMode.Auto, true, true, 54321, new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 2))
        };
        Assert.Equal(new[]
        {
            "Execution mode: auto, it places orders.",
            "Start with the app: yes.",
            "Signals on Heikin Ashi: yes.",
            "Notional equity: 54,321.",
            "Default size: a fixed size of 2.",
            "Pyramiding: no adding, one entry open at a time on a side.",
            "Fill rules: Terminal, as the app has always filled."
        }, OutlineSentences.PropertyLines(outline).Select(p => p.Sentence).ToArray());
    }

    [Fact]
    public void Summary_paragraph_matches_the_design()
    {
        var outline = OutlineTestSupport.Outline(
            new[]
            {
                new OutlineCondition("A", ConditionKind.AllOf, new[] { N("B") }),
                new OutlineCondition("B", ConditionKind.AllOf, new[] { N("C") }),
                new OutlineCondition("C", ConditionKind.AllOf, new[] { N("A") })
            },
            new[]
            {
                Entry(1, exits: OutlineTestSupport.Exits().Take(2).ToArray()),
                Entry(2, exits: OutlineTestSupport.Exits().Take(1).ToArray())
            },
            new[]
            {
                new OutlineLimit(OutlineLimitKind.MinRewardRisk, 1.5),
                new OutlineLimit(OutlineLimitKind.MinRewardRisk, 2)
            }) with { Name = "Trend Pullback" };
        Assert.Equal("Trend Pullback. 3 conditions, 2 entries, 3 exits, 2 limits. Not checked.",
            OutlineSentences.Summary(outline));
    }

    [Fact]
    public void Summary_uses_singular_and_reports_a_check()
    {
        var outline = OutlineTestSupport.Outline(
            new[] { new OutlineCondition("Entry condition", ConditionKind.AllOf, new[] { N("Missing") }) },
            new[] { Entry(when: "Entry condition", exits: OutlineTestSupport.Exits().Take(1).ToArray()) },
            new[] { new OutlineLimit(OutlineLimitKind.MinRewardRisk, 2) }) with { Name = "Solo" };
        Assert.Equal("Solo. 1 condition, 1 entry, 1 exit, 1 limit. Not checked.", OutlineSentences.Summary(outline));
        Assert.Equal("Solo. 1 condition, 1 entry, 1 exit, 1 limit. 1 problem.",
            OutlineSentences.Summary(outline, new OutlineChecker().Check(outline)));
        var ok = OutlineTestSupport.Outline(
            new[] { new OutlineCondition("Entry condition", ConditionKind.AllOf,
                new[] { OutlineTestSupport.SignalMember(OutlineTestSupport.Marker("m")) }) });
        Assert.EndsWith("No problems.", OutlineSentences.Summary(ok, new OutlineChecker().Check(ok)));
    }

    // ----- Detail -----------------------------------------------------------------------------

    [Fact]
    public void Condition_detail_says_who_uses_it_and_the_migration_note()
    {
        var outline = OutlineTestSupport.Outline(new[]
        {
            new OutlineCondition("Trend up", ConditionKind.AllOf,
                new[] { OutlineTestSupport.SignalMember(OutlineTestSupport.Marker("m")) }, Note: "Migrated note."),
            new OutlineCondition("Pullback", ConditionKind.AnyOf, new[] { N("Trend up") }),
            new OutlineCondition("Long setup", ConditionKind.AllOf, new[] { N("Trend up"), N("Pullback") }),
            new OutlineCondition("Unused", ConditionKind.AllOf, new[] { N("Pullback") })
        }, new[] { Entry(when: "Trend up") });
        var lines = OutlineSentences.Lines(outline);
        Assert.EndsWith("Used by: Pullback, Long setup and Entry 1. Note: Migrated note.",
            lines.Single(l => l.Place == "Condition Trend up").Detail);
        Assert.EndsWith("Used by: nothing.", lines.Single(l => l.Place == "Condition Unused").Detail);
    }

    [Fact]
    public void Entry_detail_adds_the_migration_note()
    {
        var outline = new OutlineMigrator().Migrate(OutlineTestSupport.Spec(
            OutlineTestSupport.Marker("a"),
            OutlineTestSupport.Risk() with { Entry = new EntryTrigger(EntryTriggerKind.OnPullbackToLevel, 42) }));
        var line = OutlineSentences.Lines(outline).Single(l => l.Section == OutlineSection.Entries);
        Assert.EndsWith("Note: The old strategy asked for entry on pullback; this was never applied.", line.Detail);
        Assert.DoesNotContain("Note", line.Sentence);
    }

    [Fact]
    public void Migrated_outline_reads_end_to_end()
    {
        var outline = new OutlineMigrator().Migrate(OutlineTestSupport.Spec(OutlineTestSupport.Marker("a")));
        var sentences = OutlineSentences.Lines(outline).Select(l => l.Sentence).ToArray();
        Assert.Contains("Entry 1: when Entry condition, go long, risking 321.5 in cash, market, at the next bar's open.", sentences);
        Assert.Contains("Entry 1, exit 1: stop 2.5 times the 21 bar ATR from the entry.", sentences);
        Assert.Contains("Entry 1, exit 2: 1 target: 2.5 percent for 40 percent.", sentences);
        Assert.Contains("Entry 1, exit 3: after target 1, trail the stop by ATR.", sentences);
        Assert.Contains("Limit 1: skip trades below 2.25 to 1 reward to risk.", sentences);
        Assert.DoesNotContain(sentences, s => s.Contains('—'));
    }
}
