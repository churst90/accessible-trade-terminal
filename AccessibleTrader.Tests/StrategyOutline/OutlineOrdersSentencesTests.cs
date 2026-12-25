using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

public sealed class OutlineOrdersSentencesTests
{
    private static OutlineEntry Entry(Func<OutlineEntry, OutlineEntry>? change = null, OrderSide side = OrderSide.Buy)
    {
        var entry = new OutlineEntry(1, "Entry", side, "Entry condition", OutlineTestSupport.Exits(),
            Size: new PositionSizing(SizingMode.FixedQuantity, FixedQuantity: 2));
        return change?.Invoke(entry) ?? entry;
    }

    private static StrategyOutline Outline(OutlineEntry entry, params OutlineLimit[] limits)
    {
        var condition = new OutlineCondition("Entry condition", ConditionKind.AllOf,
            new[] { OutlineTestSupport.SignalMember(OutlineTestSupport.Marker("m")) });
        return OutlineTestSupport.Outline(new[] { condition }, new[] { entry }, limits);
    }

    private static string EntryLine(OutlineEntry entry) => OutlineSentences.EntrySentence(Outline(entry), entry);

    private static IReadOnlyList<OutlineProblem> Problems(StrategyOutline outline) => new OutlineChecker().Check(outline).Problems;

    private static string Only(StrategyOutline outline) => Assert.Single(Problems(outline)).ToString();

    // ----- Sentences ------------------------------------------------------------------------------

    [Fact]
    public void Entry_sentences_say_the_order_type_and_the_price_rule()
    {
        Assert.Equal("Entry 1: when Entry condition, go long, a fixed size of 2, market, at the next bar's open.", EntryLine(Entry()));
        Assert.Contains("limit order 2 percent below the signal close", EntryLine(Entry(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 2) })));
        Assert.Contains("limit order 2 percent above the signal close", EntryLine(Entry(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 2) }, OrderSide.Sell)));
        Assert.Contains("stop order 1.5 times the 14 bar ATR above the signal close", EntryLine(Entry(e => e with { Order = OutlineOrderType.Stop, Offset = new(OutlineOffsetUnit.Atr, 1.5) })));
        Assert.Contains("stop limit order, stop 1 percent above the signal close, limit 0.5 percent above the stop",
            EntryLine(Entry(e => e with { Order = OutlineOrderType.StopLimit, Offset = new(OutlineOffsetUnit.Percent, 1), LimitOffset = new(OutlineOffsetUnit.Percent, 0.5) })));
        Assert.Contains("cancelled after 3 bars", EntryLine(Entry(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 2), CancelAfterBars = 3 })));
        Assert.Contains("price not set", EntryLine(Entry(e => e with { Order = OutlineOrderType.Limit })));
    }

    [Fact]
    public void A_percent_of_equity_size_is_said_in_the_entry_sentence()
    {
        Assert.Contains(", 25 percent of equity", EntryLine(Entry(e => e with { PercentOfEquity = 25 })));
        Assert.DoesNotContain("sized at", EntryLine(Entry(e => e with { PercentOfEquity = 25 })));
    }

    [Fact]
    public void The_daily_loss_sentence_says_it_counts_open_loss_closes_everything_and_resumes_next_day()
    {
        string s = OutlineSentences.LimitSentence(1, new(OutlineLimitKind.MaxDailyLoss, 3));
        Assert.Contains("open trade's loss counts", s);
        Assert.Contains("close everything", s);
        Assert.Contains("until the next day", s);
        Assert.DoesNotContain("for good", s);
    }

    [Fact]
    public void The_drawdown_sentence_says_only_closed_trades_count_and_it_is_for_good()
    {
        string s = OutlineSentences.LimitSentence(1, new(OutlineLimitKind.MaxDrawdownHalt, 15));
        Assert.Contains("Only closed trades count", s);
        Assert.Contains("close everything", s);
        Assert.Contains("for good", s);
        Assert.DoesNotContain("counts.", s.Replace("Only closed trades count", ""));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(5, "0:05")]
    [InlineData(540, "9:00")]
    [InlineData(570, "9:30")]
    [InlineData(605, "10:05")]
    [InlineData(960, "16:00")]
    [InlineData(1439, "23:59")]
    public void Clock_times_have_no_leading_zero_on_the_hour_and_two_digit_minutes(double minutes, string expected)
    {
        Assert.Equal(expected, OutlineSentences.Clock(minutes));
        Assert.DoesNotMatch(@"^0\d", expected);
    }

    [Fact]
    public void Hours_under_ten_are_said_without_a_leading_zero_in_the_sentence_and_the_check()
    {
        var hours = new OutlineLimit(OutlineLimitKind.TradingHours, 485, EndValue: 545);
        string s = OutlineSentences.LimitSentence(1, hours, TimeZoneInfo.Utc);
        Assert.Contains("between 8:05 and 9:05 UTC", s);
        Assert.DoesNotMatch(@"\b0\d:\d\d", s);
        Assert.DoesNotMatch(@"\b0\d:\d\d", Only(Outline(Entry(), new OutlineLimit(OutlineLimitKind.TradingHours, 600, EndValue: 1500))));
    }

    [Fact]
    public void Exit_sentences()
    {
        var entry = Entry(e => e with
        {
            Exits = new[]
            {
                new OutlineExit(OutlineExitKind.TrailByAtr, AtrMultiple: 3, AtrPeriod: 10),
                new OutlineExit(OutlineExitKind.ExitOnCondition, ConditionName: "Out"),
                new OutlineExit(OutlineExitKind.ExitOnCondition),
                new OutlineExit(OutlineExitKind.ExitAfterBars, Bars: 4)
            }
        });
        var lines = Enumerable.Range(1, 4).Select(n => OutlineSentences.ExitSentence(entry, n)).ToArray();
        Assert.Contains("after target 1, trail the stop by 3 times the 10 bar ATR.", lines[0]);
        Assert.Contains("close the entry when Out is true.", lines[1]);
        Assert.Contains("close the entry when no condition is chosen.", lines[2]);
        Assert.Contains("close the entry after 4 bars.", lines[3]);
    }

    [Fact]
    public void Limit_sentences()
    {
        string S(OutlineLimit l) => OutlineSentences.LimitSentence(1, l);
        Assert.Contains("enter only between 9:30 and 16:00 market time.", S(new(OutlineLimitKind.TradingHours, 570, EndValue: 960)));
        Assert.Contains("past midnight", S(new(OutlineLimitKind.TradingHours, 1320, EndValue: 360)));
        Assert.Contains("if the day's loss reaches 3 percent of the equity at the start of the day, close everything and take no more entries until the next day. An open trade's loss counts.", S(new(OutlineLimitKind.MaxDailyLoss, 3)));
        Assert.Contains("if closed equity falls 15 percent below its best, close everything and take no more entries for good. Only closed trades count, an open trade's loss does not.", S(new(OutlineLimitKind.MaxDrawdownHalt, 15)));
        Assert.Contains("after a losing trade, wait 5 bars before entering again.", S(new(OutlineLimitKind.WaitBarsAfterLoss, 5)));
        Assert.Contains("at most 4 trades a day.", S(new(OutlineLimitKind.MaxTradesPerDay, 4)));
    }

    [Fact]
    public void The_hours_sentence_names_the_clock()
    {
        var hours = new OutlineLimit(OutlineLimitKind.TradingHours, 570, EndValue: 960);
        Assert.Contains("between 9:30 and 16:00 UTC.", OutlineSentences.LimitSentence(1, hours, TimeZoneInfo.Utc));
        Assert.Contains("between 9:30 and 16:00 market time.", OutlineSentences.LimitSentence(1, hours, null));
        Assert.Equal("market time", OutlineSentences.ClockName(null));
        Assert.Equal("UTC", OutlineSentences.ClockName(TimeZoneInfo.Utc));
        if (AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern != TimeZoneInfo.Utc)
        {
            Assert.Equal("New York time", OutlineSentences.ClockName(AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern));
            Assert.Contains("between 9:30 and 16:00 New York time.", OutlineSentences.LimitSentence(1, hours, AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern));
        }
    }

    [Fact]
    public void Pyramiding_and_fill_rule_property_lines()
    {
        var outline = Outline(Entry());
        outline = outline with { Properties = outline.Properties with { PyramidingLimit = 3, FillRules = FillRules.TradingView } };
        var lines = OutlineSentences.PropertyLines(outline).Select(l => l.Sentence).ToArray();
        Assert.Contains("Pyramiding: up to 3 entries open on a side.", lines);
        Assert.Contains(lines, l => l.StartsWith("Fill rules: TradingView, an order fills on the bar after the signal bar closes"));
    }

    // ----- Checks ---------------------------------------------------------------------------------

    [Fact]
    public void Nonsense_order_values_are_problems_in_the_entry_place()
    {
        string P(Func<OutlineEntry, OutlineEntry> change) => Only(Outline(Entry(change)));
        Assert.Equal("Entry 1: a limit or stop order needs a price offset.", P(e => e with { Order = OutlineOrderType.Limit }));
        Assert.Equal("Entry 1: the price offset must be more than zero.", P(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 0) }));
        Assert.Equal("Entry 1: a stop limit order needs a limit offset.", P(e => e with { Order = OutlineOrderType.StopLimit, Offset = new(OutlineOffsetUnit.Percent, 1) }));
        Assert.Equal("Entry 1: a limit offset only belongs to a stop limit order.", P(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 1), LimitOffset = new(OutlineOffsetUnit.Percent, 1) }));
        Assert.Equal("Entry 1: a market order has no price offset and no cancel time.", P(e => e with { CancelAfterBars = 2 }));
        Assert.Equal("Entry 1: cancel after bars is zero or less.", P(e => e with { Order = OutlineOrderType.Limit, Offset = new(OutlineOffsetUnit.Percent, 1), CancelAfterBars = 0 }));
        Assert.Equal("Entry 1: the percent of equity must be more than 0 and at most 100.", P(e => e with { PercentOfEquity = 150 }));
    }

    [Fact]
    public void Nonsense_exit_values_are_problems_in_the_exit_place()
    {
        string P(OutlineExit exit) => Only(Outline(Entry(e => e with { Exits = e.Exits.Append(exit).ToList() })));
        Assert.Equal("Entry 1, exit 4: the number of bars is zero or less.", P(new(OutlineExitKind.ExitAfterBars, Bars: -2)));
        Assert.Equal("Entry 1, exit 4: no condition is chosen.", P(new(OutlineExitKind.ExitOnCondition)));
        Assert.Equal("Entry 1, exit 4: it uses Nowhere, which does not exist.", P(new(OutlineExitKind.ExitOnCondition, ConditionName: "Nowhere")));
        Assert.Equal("Entry 1, exit 4: the ATR multiple is zero or less.", P(new(OutlineExitKind.TrailByAtr, AtrMultiple: 0)));
    }

    [Fact]
    public void Targets_set_past_the_whole_position_are_no_problem_and_say_the_shares_they_close()
    {
        // Today's builder: the first target is 34 percent and Add target gives 33, so four targets
        // are set to 133 percent. The run scales each to its share (RiskPlanResolver.ClosedShares);
        // the sentence says those shares, and Check has nothing to say.
        var exit = new OutlineExit(OutlineExitKind.Targets, Rungs: new[]
        {
            new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 1, ClosePortion: 0.34),
            new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 2, ClosePortion: 0.33),
            new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 3, ClosePortion: 0.33),
            new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 4, ClosePortion: 0.33),
        });
        var entry = Entry(e => e with { Exits = new[] { e.Exits.First(x => x.Kind == OutlineExitKind.Stop), exit } });
        Assert.Empty(Problems(Outline(entry)));
        Assert.Equal(
            "Entry 1, exit 2: 4 targets at 1, 2, 3 and 4 R, set to 133 percent in all, so each closes its share: 25.6, 24.8, 24.8 and 24.8 percent.",
            OutlineSentences.ExitSentence(entry, 2));

        // A ladder at or under 100 percent reads as it is set.
        var even = new OutlineExit(OutlineExitKind.Targets, Rungs: new[]
        {
            new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 1, ClosePortion: 0.5),
            new TpLadderRung(TargetSourceKind.RiskRewardMultiple, Multiple: 2, ClosePortion: 0.5),
        });
        var evenEntry = Entry(e => e with { Exits = new[] { e.Exits.First(x => x.Kind == OutlineExitKind.Stop), even } });
        Assert.Equal("Entry 1, exit 2: 2 targets of 50 percent each, at 1 and 2 R.", OutlineSentences.ExitSentence(evenEntry, 2));
    }

    [Fact]
    public void Nonsense_limits_are_problems_in_the_limit_place()
    {
        string P(OutlineLimit l) => Only(Outline(Entry(), l));
        Assert.Equal("Limit 1: the trading hours have no end.", P(new(OutlineLimitKind.TradingHours, 600)));
        Assert.Equal("Limit 1: the hours must be between 0:00 and 23:59.", P(new(OutlineLimitKind.TradingHours, 600, EndValue: 1500)));
        Assert.Equal("Limit 1: the trading hours start and end at the same time.", P(new(OutlineLimitKind.TradingHours, 600, EndValue: 600)));
        Assert.Equal("Limit 1: maximum daily loss is zero or less.", P(new(OutlineLimitKind.MaxDailyLoss, 0)));
        Assert.Equal("Limit 1: maximum daily loss is more than 100 percent.", P(new(OutlineLimitKind.MaxDailyLoss, 120)));
        Assert.Equal("Limit 1: maximum drawdown is zero or less.", P(new(OutlineLimitKind.MaxDrawdownHalt, -1)));
        Assert.Equal("Limit 1: the wait must be a whole number of bars, at least 1.", P(new(OutlineLimitKind.WaitBarsAfterLoss, 1.5)));
        Assert.Equal("Limit 1: trades a day must be a whole number, at least 1.", P(new(OutlineLimitKind.MaxTradesPerDay, 0)));
    }

    [Fact]
    public void Overnight_hours_are_allowed()
    {
        Assert.Empty(Problems(Outline(Entry(), new OutlineLimit(OutlineLimitKind.TradingHours, 1320, EndValue: 360))));
    }

    [Fact]
    public void A_pyramiding_limit_below_one_is_a_problem()
    {
        var outline = Outline(Entry());
        outline = outline with { Properties = outline.Properties with { PyramidingLimit = 0 } };
        Assert.Contains(Problems(outline), p => p.Message == "the limit is less than 1.");
    }
}
