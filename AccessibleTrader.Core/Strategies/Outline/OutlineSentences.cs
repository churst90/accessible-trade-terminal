using System.Globalization;
using AccessibleTrader.Core.Services.Alerts;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies.Outline;

public enum OutlineSection
{
    Properties,
    Conditions,
    Entries,
    Exits,
    Limits
}

/// <summary>
/// One line of the outline as the builder shows and reads it.
/// </summary>
/// <param name="Place">The label Check starts its problems with ("Entry 1, exit 2").</param>
/// <param name="Sentence">The visible line and its accessible name. Starts with "Problem. " when Check found one for this place.</param>
/// <param name="Detail">What Space speaks: every member and rung, who uses a condition, any note.</param>
public sealed record OutlineLine(
    OutlineSection Section,
    string Place,
    string Sentence,
    string Detail,
    bool HasProblem);

/// <summary>
/// Every line of an outline as its full sentence (STRATEGY_DESIGN.md section 14). Plain English,
/// numbers as the rest of the app speaks them (<see cref="AlertDescriptions.FormatForSpeech"/>).
/// </summary>
public static class OutlineSentences
{
    /// <summary>Members of a list said in full, up to this many; past it the first three and "and N more".</summary>
    public const int MaxListedInFull = 4;

    public const string ProblemPrefix = "Problem. ";

    // ----- Summary ---------------------------------------------------------------------------

    /// <summary>"Trend Pullback. 3 conditions, 2 entries, 3 exits, 2 limits. Not checked."</summary>
    public static string Summary(StrategyOutline outline, OutlineCheckResult? checkedResult = null)
    {
        int exits = outline.Entries.Sum(e => e.Exits.Count);
        string state = checkedResult == null
            ? "Not checked."
            : checkedResult.Problems.Count == 0
                ? "No problems."
                : $"{Count(checkedResult.Problems.Count, "problem", "problems")}.";
        return $"{outline.Name}. {Count(outline.Conditions.Count, "condition", "conditions")}, " +
               $"{Count(outline.Entries.Count, "entry", "entries")}, " +
               $"{Count(exits, "exit", "exits")}, " +
               $"{Count(outline.Limits.Count, "limit", "limits")}. {state}";
    }

    // ----- Every line -------------------------------------------------------------------------

    /// <summary>All lines in section order. Pass the check result to mark lines that have a problem.</summary>
    public static IReadOnlyList<OutlineLine> Lines(StrategyOutline outline, OutlineCheckResult? checkResult = null, ISignalCatalog? catalog = null, TimeZoneInfo? clock = null)
    {
        var problemPlaces = new HashSet<string>(
            (checkResult?.Problems ?? Array.Empty<OutlineProblem>()).Select(p => p.Place),
            StringComparer.Ordinal);
        var lines = new List<OutlineLine>();

        OutlineLine Make(OutlineSection section, string place, string sentence, string detail)
        {
            bool problem = problemPlaces.Contains(place);
            return new OutlineLine(section, place, problem ? ProblemPrefix + sentence : sentence, detail, problem);
        }

        foreach (var (place, text) in PropertyLines(outline))
            lines.Add(new OutlineLine(OutlineSection.Properties, place, text, text, false));

        foreach (var condition in outline.Conditions)
            lines.Add(Make(
                OutlineSection.Conditions,
                OutlinePlaces.Condition(condition),
                ConditionSentence(outline, condition, catalog),
                ConditionDetail(outline, condition, catalog)));

        foreach (var entry in outline.Entries)
            lines.Add(Make(
                OutlineSection.Entries,
                OutlinePlaces.Entry(entry),
                EntrySentence(outline, entry),
                EntryDetail(outline, entry)));

        foreach (var entry in outline.Entries)
            for (int i = 0; i < entry.Exits.Count; i++)
                lines.Add(Make(
                    OutlineSection.Exits,
                    OutlinePlaces.Exit(entry, i + 1),
                    ExitSentence(entry, i + 1),
                    ExitDetail(entry, i + 1)));

        for (int i = 0; i < outline.Limits.Count; i++)
            lines.Add(Make(
                OutlineSection.Limits,
                OutlinePlaces.Limit(i + 1),
                LimitSentence(i + 1, outline.Limits[i], clock),
                LimitSentence(i + 1, outline.Limits[i], clock)));

        return lines;
    }

    // ----- Properties -------------------------------------------------------------------------

    public static IReadOnlyList<(string Place, string Sentence)> PropertyLines(StrategyOutline outline)
    {
        var p = outline.Properties;
        var lines = new List<(string, string)>
        {
            ("Execution mode", p.ExecutionMode == StrategyExecutionMode.Auto
                ? "Execution mode: auto, it places orders."
                : "Execution mode: suggestion, it only alerts you."),
            ("Start with the app", $"Start with the app: {(p.IsAutoActivate ? "yes" : "no")}."),
            ("Signals on Heikin Ashi", $"Signals on Heikin Ashi: {(p.SignalsOnHeikinAshi ? "yes" : "no")}."),
            ("Notional equity", $"Notional equity: {Num(p.NotionalEquity)}."),
            ("Default size", p.DefaultSizing == null
                ? "Default size: none."
                : $"Default size: {SizeWords(p.DefaultSizing)}."),
            ("Pyramiding", p.PyramidingLimit <= 1
                ? "Pyramiding: no adding, one entry open at a time on a side."
                : $"Pyramiding: up to {Count(p.PyramidingLimit, "entry", "entries")} open on a side."),
            ("Fill rules", p.FillRules == FillRules.TradingView
                ? "Fill rules: TradingView, an order fills on the bar after the signal bar closes, and a stop and a target in one bar fill the stop first."
                : "Fill rules: Terminal, as the app has always filled.")
        };
        return lines;
    }

    // ----- Conditions -------------------------------------------------------------------------

    /// <summary>"Long setup: all of Trend up, Pullback." (section 14.4, item 16)</summary>
    public static string ConditionSentence(StrategyOutline outline, OutlineCondition condition, ISignalCatalog? catalog = null) =>
        ConditionText(outline, condition, full: false, catalog);

    private static string ConditionText(StrategyOutline outline, OutlineCondition condition, bool full, ISignalCatalog? catalog)
    {
        var known = KnownNames(outline);
        string head = $"{condition.Name}: ";
        var members = condition.Members;

        string Member(OutlineMember m) => MemberText(m, known, showPoints: false, catalog: catalog);

        switch (condition.Kind)
        {
            case ConditionKind.AllOf:
                return head + "all of " + MemberList(members.Select(Member).ToList(), full) + ".";
            case ConditionKind.AnyOf:
                return head + "any of " + MemberList(members.Select(Member).ToList(), full) + ".";
            case ConditionKind.NoneOf:
                return head + "none of " + MemberList(members.Select(Member).ToList(), full) + ".";
            case ConditionKind.NotAllOf:
                return head + "not all of " + MemberList(members.Select(Member).ToList(), full) + ".";
            case ConditionKind.AtLeastPoints:
            {
                string needed = condition.PointsNeeded.HasValue ? Num(condition.PointsNeeded.Value) : "no";
                return head + $"at least {needed} points among: " +
                       MemberList(members.Select(m => MemberText(m, known, showPoints: true, rule: condition.PointsRule, catalog: catalog)).ToList(), full) + ".";
            }
            case ConditionKind.MoreThanZeroPoints:
                return head + "more than 0 points among: " +
                       MemberList(members.Select(m => MemberText(m, known, showPoints: true, rule: condition.PointsRule, catalog: catalog)).ToList(), full) + ".";
            case ConditionKind.InThisOrder:
                return head + "in this order: " + OrderSteps(members, known, full, catalog) + ".";
            default:
                return head + condition.Kind + ".";
        }
    }

    private static string OrderSteps(IReadOnlyList<OutlineMember> members, HashSet<string> known, bool full, ISignalCatalog? catalog)
    {
        var steps = new List<string>(members.Count);
        for (int i = 0; i < members.Count; i++)
        {
            string name = MemberText(members[i], known, showPoints: false, catalog: catalog);
            int bars = Math.Max(1, members[i].Bars);
            if (i < members.Count - 1)
            {
                string next = MemberText(members[i + 1], known, showPoints: false, catalog: catalog);
                steps.Add($"{name} at most {Count(bars, "bar", "bars")} before {next}");
            }
            else if (members.Count == 1)
                steps.Add($"{name} within the last {Count(bars, "bar", "bars")}");
            else
                steps.Add($"{name} within the last {(bars == 1 ? "bar" : Count(bars, "bar", "bars"))}");
        }
        return MemberList(steps, full);
    }

    private static string MemberText(
        OutlineMember member,
        HashSet<string> known,
        bool showPoints,
        PointsRule rule = PointsRule.WhenTrue,
        ISignalCatalog? catalog = null)
    {
        string name;
        bool isNamed = false;
        if (member.Signal != null && string.IsNullOrWhiteSpace(member.ConditionName))
            name = LeafWords(member.Signal, catalog);
        else if (!string.IsNullOrWhiteSpace(member.ConditionName))
        {
            isNamed = true;
            name = known.Contains(member.ConditionName!) ? member.ConditionName! : $"{member.ConditionName}, missing";
        }
        else
            name = "nothing chosen";

        // A migrated condition member counts the points of its true signals, so its own number means nothing.
        if (showPoints && !(isNamed && rule == PointsRule.TrueSignalsInside))
            return $"{name} ({Count(member.Points, "point", "points")})";
        return name;
    }

    private static string MemberList(IReadOnlyList<string> items, bool full)
    {
        if (items.Count == 0) return "nothing yet";
        if (full || items.Count <= MaxListedInFull) return string.Join(", ", items);
        return string.Join(", ", items.Take(3)) + $", and {items.Count - 3} more";
    }

    private static string ConditionDetail(StrategyOutline outline, OutlineCondition condition, ISignalCatalog? catalog)
    {
        var parts = new List<string> { ConditionText(outline, condition, full: true, catalog) };

        var users = new List<string>();
        foreach (var other in outline.Conditions)
            if (!ReferenceEquals(other, condition) &&
                other.Members.Any(m => string.Equals(m.ConditionName, condition.Name, StringComparison.OrdinalIgnoreCase)))
                users.Add(other.Name);
        foreach (var entry in outline.Entries)
            if (string.Equals(entry.WhenCondition, condition.Name, StringComparison.OrdinalIgnoreCase))
                users.Add(OutlinePlaces.Entry(entry));
        parts.Add(users.Count == 0 ? "Used by: nothing." : $"Used by: {JoinAnd(users)}.");

        if (!string.IsNullOrWhiteSpace(condition.Note)) parts.Add($"Note: {condition.Note}");
        return string.Join(" ", parts);
    }

    // ----- Entries ----------------------------------------------------------------------------

    /// <summary>"Entry 1: when Long setup, go long, risking 0.5 percent of equity, market, at the next bar's open."</summary>
    public static string EntrySentence(StrategyOutline outline, OutlineEntry entry)
    {
        var known = KnownNames(outline);
        string when = string.IsNullOrWhiteSpace(entry.WhenCondition)
            ? "no condition is chosen"
            : known.Contains(entry.WhenCondition) ? entry.WhenCondition : $"{entry.WhenCondition}, missing";
        string side = entry.Side == OrderSide.Sell ? "go short" : "go long";
        var size = entry.Size ?? outline.Properties.DefaultSizing;
        string sizeText = entry.PercentOfEquity != null
            ? $"{Num(entry.PercentOfEquity.Value)} percent of equity"
            : size == null ? "no size" : SizeWords(size);
        return $"{EntryLabel(entry)}: when {when}, {side}, {sizeText}, {OrderWords(entry)}.";
    }

    private static string EntryDetail(StrategyOutline outline, OutlineEntry entry)
    {
        string text = EntrySentence(outline, entry);
        return string.IsNullOrWhiteSpace(entry.Note) ? text : $"{text} Note: {entry.Note}";
    }

    /// <summary>"Entry 1", or "Entry 1, Trend" when the user named it. The default name "Entry" is not said twice.</summary>
    private static string EntryLabel(OutlineEntry entry) =>
        string.IsNullOrWhiteSpace(entry.Name) || string.Equals(entry.Name, "Entry", StringComparison.OrdinalIgnoreCase)
            ? OutlinePlaces.Entry(entry)
            : $"{OutlinePlaces.Entry(entry)}, {entry.Name}";

    private static string OrderWords(OutlineEntry entry)
    {
        string cancel = entry.CancelAfterBars is { } n ? $", cancelled after {Count(n, "bar", "bars")}" : "";
        bool buy = entry.Side != OrderSide.Sell;
        switch (entry.Order)
        {
            case OutlineOrderType.Market:
                return "market, at the next bar's open";
            case OutlineOrderType.Limit:
                return $"limit order {OffsetWords(entry.Offset, buy ? "below" : "above")} the signal close{cancel}";
            case OutlineOrderType.Stop:
                return $"stop order {OffsetWords(entry.Offset, buy ? "above" : "below")} the signal close{cancel}";
            case OutlineOrderType.StopLimit:
                return $"stop limit order, stop {OffsetWords(entry.Offset, buy ? "above" : "below")} the signal close, " +
                       $"limit {OffsetWords(entry.LimitOffset, buy ? "above" : "below")} the stop{cancel}";
            default:
                return entry.Order.ToString();
        }
    }

    /// <summary>"0.5 percent below", "1.5 times the 14 bar ATR above"; "not set" when there is no offset.</summary>
    private static string OffsetWords(OutlinePriceOffset? offset, string direction)
    {
        if (offset == null) return $"price not set, {direction}";
        return offset.Unit == OutlineOffsetUnit.Atr
            ? $"{Num(offset.Amount)} times the {offset.AtrPeriod} bar ATR {direction}"
            : $"{Num(offset.Amount)} percent {direction}";
    }

    /// <summary>
    /// The clock the hours are read on, in words: "New York time" for the US exchange zone, "UTC" for
    /// UTC, and "market time" when the run's market is not known where the line is said.
    /// </summary>
    public static string ClockName(TimeZoneInfo? clock)
    {
        if (clock == null) return "market time";
        if (clock.Id == TimeZoneInfo.Utc.Id) return "UTC";
        if (clock.Id == AccessibleTrader.Sdk.Models.ExchangeTime.UsEastern.Id) return "New York time";
        return "market time";
    }

    /// <summary>Minutes after midnight as a clock time with no leading zero on the hour: 570 reads "9:30", 0 reads "0:00".</summary>
    public static string Clock(double minutes)
    {
        int m = (int)Math.Round(minutes);
        return $"{m / 60}:{m % 60:00}";
    }

    public static string SizeWords(PositionSizing sizing) => sizing.Mode switch
    {
        SizingMode.FixedRiskPercent => $"risking {Num(Math.Round(sizing.RiskPercent * 100, 4))} percent of equity",
        SizingMode.FixedQuantity => $"a fixed size of {Num(sizing.FixedQuantity)}",
        SizingMode.FixedRiskCash => $"risking {Num(sizing.RiskCash)} in cash",
        _ => sizing.Mode.ToString()
    };

    // ----- Exits ------------------------------------------------------------------------------

    /// <summary>"Entry 1, exit 2: ..."</summary>
    public static string ExitSentence(OutlineEntry entry, int exitNumber) =>
        $"{OutlinePlaces.Exit(entry, exitNumber)}: {ExitText(entry, entry.Exits[exitNumber - 1], full: false)}";

    private static string ExitDetail(OutlineEntry entry, int exitNumber) =>
        $"{OutlinePlaces.Exit(entry, exitNumber)}: {ExitText(entry, entry.Exits[exitNumber - 1], full: true)}";

    private static string ExitText(OutlineEntry entry, OutlineExit exit, bool full)
    {
        switch (exit.Kind)
        {
            case OutlineExitKind.Stop:
                return exit.Stop == null ? "stop, not set." : $"stop {StopWords(exit.Stop, entry.Side)}.";
            case OutlineExitKind.Targets:
                return TargetsWords(exit.Rungs ?? Array.Empty<TpLadderRung>(), full) + ".";
            case OutlineExitKind.Breakeven:
                return "after target 1, move the stop to the entry price.";
            case OutlineExitKind.TrailByAtr:
                return exit.AtrMultiple is { } mult
                    ? $"after target 1, trail the stop by {Num(mult)} times the {exit.AtrPeriod} bar ATR."
                    : "after target 1, trail the stop by ATR.";
            case OutlineExitKind.ExitOnCondition:
                return string.IsNullOrWhiteSpace(exit.ConditionName)
                    ? "close the entry when no condition is chosen."
                    : $"close the entry when {exit.ConditionName} is true.";
            case OutlineExitKind.ExitAfterBars:
                return $"close the entry after {Count(exit.Bars, "bar", "bars")}.";
            default:
                return exit.Kind + ".";
        }
    }

    private static string StopWords(StopSource stop, OrderSide side)
    {
        bool isLong = side != OrderSide.Sell;
        string text = stop.Kind switch
        {
            StopSourceKind.PercentOfPrice => $"{Num(stop.PercentValue)} percent from the entry",
            StopSourceKind.AtrMultiple => $"{Num(stop.AtrMultiple)} times the {stop.AtrPeriod} bar ATR from the entry",
            StopSourceKind.BelowSwingLow => isLong
                ? $"below the lowest low of the last {Count(stop.LookbackBars, "bar", "bars")}"
                : $"above the highest high of the last {Count(stop.LookbackBars, "bar", "bars")}",
            StopSourceKind.Fixed => $"at {Num(stop.FixedPrice)}",
            StopSourceKind.BelowSupport => isLong ? "below the nearest support" : "above the nearest resistance",
            StopSourceKind.BelowKijun => isLong ? "below the Kijun line" : "above the Kijun line",
            StopSourceKind.BelowKumo => isLong ? "below the Kumo cloud" : "above the Kumo cloud",
            StopSourceKind.BelowLvn => isLong ? "below the nearest low volume node" : "above the nearest low volume node",
            StopSourceKind.BelowComponent => $"{(isLong ? "below" : "above")} {stop.IndicatorCode} {stop.ComponentName}".TrimEnd(),
            _ => stop.Kind.ToString()
        };
        if (stop.BufferTicks > 0) text += $", with {Num(stop.BufferTicks)} of room";
        return text;
    }

    private static string TargetsWords(IReadOnlyList<TpLadderRung> rungs, bool full)
    {
        if (rungs.Count == 0) return "no targets";
        if (rungs.Count == 1) return "1 target: " + RungWords(rungs[0]);

        // Set to more than the whole position: the run scales every target down to its share
        // (RiskPlanResolver.ClosedShares), so say the shares it really closes.
        double setTotal = rungs.Sum(r => Math.Clamp(r.ClosePortion, 0.0, 1.0));
        if (setTotal > 1.0 + 1e-9)
        {
            var shares = AccessibleTrader.Core.Services.Strategies.RiskPlanResolver
                .ClosedShares(rungs.Select(r => r.ClosePortion));
            string at = rungs.All(r => r.Kind == rungs[0].Kind) && CollapseWords(rungs) is { } p
                ? p
                : "at " + AndList(rungs.Select(RungWhere).ToList());
            return $"{rungs.Count} targets {at}, set to {Percent(setTotal)} in all, so each closes its share: "
                + AndList(shares.Select(s => Num(Math.Round(s * 100, 1))).ToList()) + " percent";
        }

        // Equal portions and one kind: "4 targets of 25 percent each, at 1, 2, 3 and 4 R".
        bool sameKind = rungs.All(r => r.Kind == rungs[0].Kind);
        bool samePortion = rungs.All(r => Math.Abs(r.ClosePortion - rungs[0].ClosePortion) < 1e-9);
        if (sameKind && samePortion && CollapseWords(rungs) is { } positions)
            return $"{rungs.Count} targets of {Percent(rungs[0].ClosePortion)} each, {positions}";

        var words = rungs.Select(RungWords).ToList();
        if (full || words.Count <= MaxListedInFull)
            return $"{rungs.Count} targets: " + AndList(words);
        return $"{rungs.Count} targets: " + string.Join(", ", words.Take(3)) + $", and {words.Count - 3} more";
    }

    private static string? CollapseWords(IReadOnlyList<TpLadderRung> rungs)
    {
        switch (rungs[0].Kind)
        {
            case TargetSourceKind.RiskRewardMultiple:
                return "at " + AndList(rungs.Select(r => Num(r.Multiple)).ToList()) + " R";
            case TargetSourceKind.PercentOfPrice:
                return "at " + AndList(rungs.Select(r => Num(r.PercentValue)).ToList()) + " percent";
            case TargetSourceKind.Fixed:
                return "at prices " + AndList(rungs.Select(r => Num(r.FixedPrice)).ToList());
            case TargetSourceKind.FibExtension:
                return "at Fibonacci extensions " + AndList(rungs.Select(r => Num(r.FibLevel)).ToList());
            default:
                return null;
        }
    }

    private static string RungWords(TpLadderRung rung) => $"{RungWhere(rung)} for {Percent(rung.ClosePortion)}";

    private static string RungWhere(TpLadderRung rung)
    {
        return rung.Kind switch
        {
            TargetSourceKind.RiskRewardMultiple => $"{Num(rung.Multiple)} R",
            TargetSourceKind.PercentOfPrice => $"{Num(rung.PercentValue)} percent",
            TargetSourceKind.Fixed => $"price {Num(rung.FixedPrice)}",
            TargetSourceKind.NextResistance => "next resistance",
            TargetSourceKind.NextHvn => "next high volume node",
            TargetSourceKind.Poc => "point of control",
            TargetSourceKind.Vah => "value area high",
            TargetSourceKind.FibExtension => $"Fibonacci extension {Num(rung.FibLevel)}",
            TargetSourceKind.AtComponent => $"{rung.IndicatorCode} {rung.ComponentName}".Trim(),
            _ => rung.Kind.ToString()
        };
    }

    // ----- Limits -----------------------------------------------------------------------------

    public static string LimitSentence(int limitNumber, OutlineLimit limit, TimeZoneInfo? clock = null) =>
        $"{OutlinePlaces.Limit(limitNumber)}: " + limit.Kind switch
        {
            OutlineLimitKind.MinRewardRisk => $"skip trades below {Num(limit.Value)} to 1 reward to risk.",
            OutlineLimitKind.TradingHours => limit.EndValue is { } end
                ? $"enter only between {Clock(limit.Value)} and {Clock(end)} {ClockName(clock)}{(end < limit.Value ? ", past midnight" : "")}."
                : $"enter only from {Clock(limit.Value)} {ClockName(clock)}, no end set.",
            OutlineLimitKind.MaxDailyLoss => $"if the day's loss reaches {Num(limit.Value)} percent of the equity at the start of the day, close everything and take no more entries until the next day. An open trade's loss counts.",
            OutlineLimitKind.MaxDrawdownHalt => $"if closed equity falls {Num(limit.Value)} percent below its best, close everything and take no more entries for good. Only closed trades count, an open trade's loss does not.",
            OutlineLimitKind.WaitBarsAfterLoss => $"after a losing trade, wait {Count(limit.Value, "bar", "bars")} before entering again.",
            OutlineLimitKind.MaxTradesPerDay => $"at most {Count(limit.Value, "trade", "trades")} a day.",
            _ => limit.Kind.ToString() + "."
        };

    // ----- Signals ----------------------------------------------------------------------------

    /// <summary>
    /// A signal member in words. With a catalog the line is named as the builder names it
    /// ("SMA (period 50) crosses above Price close on the weekly chart"); an id the catalog does
    /// not know reads "RSI.value, missing". Without a catalog the id is said as saved
    /// ("RSI.value is above 70"). No em dash reaches the sentence.
    /// </summary>
    public static string LeafWords(ConditionLeaf leaf, ISignalCatalog? catalog = null)
    {
        string id = LineWords(catalog, leaf.SignalDescriptorId, leaf.Parameters);
        string second = string.IsNullOrWhiteSpace(leaf.SecondSignalDescriptorId)
            ? "its second line"
            : LineWords(catalog, leaf.SecondSignalDescriptorId, leaf.SecondParameters)
              + (!string.IsNullOrWhiteSpace(leaf.SecondTimeframe)
                 && !string.Equals(leaf.SecondTimeframe, leaf.Timeframe, StringComparison.Ordinal)
                    ? $", {SignalLineNames.TimeframeWord(leaf.SecondTimeframe)}" : "");
        string v = Num(leaf.Value);
        string v2 = leaf.Value2.HasValue ? Num(leaf.Value2.Value) : "?";
        string bars = Count(leaf.WithinNBars, "bar", "bars");
        string what = leaf.Operator switch
        {
            LeafOperator.Fired => "fires",
            LeafOperator.FiredWithin => $"fired within the last {bars}",
            LeafOperator.GreaterThan => $"is above {v}",
            LeafOperator.LessThan => $"is below {v}",
            LeafOperator.Between => $"is between {v} and {v2}",
            LeafOperator.CrossesAbove => $"crosses above {v}",
            LeafOperator.CrossesBelow => $"crosses below {v}",
            LeafOperator.CrossesAboveLine => $"crosses above {second}",
            LeafOperator.CrossesBelowLine => $"crosses below {second}",
            LeafOperator.ChangesDirection => "changes direction",
            LeafOperator.InsideCloud => "is inside the cloud",
            LeafOperator.AboveCloud => "is above the cloud",
            LeafOperator.BelowCloud => "is below the cloud",
            LeafOperator.PriceRejectsLevel => "rejects a level",
            LeafOperator.PriceBreaksLevel => "breaks a level",
            LeafOperator.BarClosesAbovePoc => "closes above the point of control",
            LeafOperator.BarClosesBelowPoc => "closes below the point of control",
            LeafOperator.PriceInsideValueArea => "is inside the value area",
            LeafOperator.PriceOutsideValueArea => "is outside the value area",
            LeafOperator.WickIntoLvn => "wicks into a low volume node",
            LeafOperator.GreaterThanWithin => $"was above {v} within the last {bars}",
            LeafOperator.LessThanWithin => $"was below {v} within the last {bars}",
            LeafOperator.BetweenWithin => $"was between {v} and {v2} within the last {bars}",
            LeafOperator.PercentileBelow => $"is at or below the {v} percentile of the last {bars}",
            LeafOperator.PercentileAbove => $"is at or above the {v} percentile of the last {bars}",
            _ => leaf.Operator.ToString()
        };
        string tf = string.IsNullOrWhiteSpace(leaf.Timeframe) ? ""
            : $" on the {SignalLineNames.TimeframeWord(leaf.Timeframe)} chart";
        return NoEmDash($"{id} {what}{tf}");
    }

    private static string LineWords(ISignalCatalog? catalog, string? id, IReadOnlyDictionary<string, double>? parameters) =>
        catalog == null ? id ?? "" : SignalLineNames.Name(catalog, id, parameters) ?? $"{id}, missing";

    /// <summary>Speech never gets a dash: " — " (as in an indicator label) becomes a space.</summary>
    private static string NoEmDash(string text) => text.Replace(" — ", " ").Replace("—", " ");

    // ----- Helpers ----------------------------------------------------------------------------

    private static HashSet<string> KnownNames(StrategyOutline outline) =>
        new(outline.Conditions.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);

    private static string Num(double value) => AlertDescriptions.FormatForSpeech(value);

    private static string Percent(double fraction) =>
        $"{AlertDescriptions.FormatForSpeech(Math.Round(fraction * 100, 2))} percent";

    private static string Count(double count, string one, string many) =>
        $"{Num(count)} {(Math.Abs(count - 1) < 1e-9 ? one : many)}";

    private static string AndList(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Join("", items)
        : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];

    private static string JoinAnd(IReadOnlyList<string> items) => AndList(items);
}
