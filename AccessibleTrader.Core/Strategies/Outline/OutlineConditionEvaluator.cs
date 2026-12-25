using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies.Outline;

/// <summary>
/// The answer for one condition. <see cref="Score"/> and <see cref="MaxScore"/> are the points of the
/// signals that were true and of all the signals looked at, counted along the condition's tree the
/// way the old evaluator counted a nested group: a condition used twice counts twice, and the
/// steps of an in-this-order condition count nothing. <see cref="LeafResults"/> holds each signal's
/// answer by its id, in the order the signals were looked at, as the old evaluator's leaf results did;
/// the setup events read it to say which signals dropped out.
/// </summary>
public sealed record OutlineEvaluation(bool Result, double Score, double MaxScore,
    IReadOnlyDictionary<string, bool>? LeafResults = null);

public sealed class OutlineConditionEvaluator
{
    private readonly IConditionEvaluator _inner;

    public OutlineConditionEvaluator(IConditionEvaluator inner)
    {
        _inner = inner;
    }

    public bool Evaluate(
        StrategyOutline outline,
        string conditionName,
        IReadOnlyList<Ohlcv> history,
        WorkspaceState state) => EvaluateDetailed(outline, conditionName, history, state).Result;

    public OutlineEvaluation EvaluateDetailed(
        StrategyOutline outline,
        string conditionName,
        IReadOnlyList<Ohlcv> history,
        WorkspaceState state)
    {
        var byName = new Dictionary<string, OutlineCondition>(StringComparer.OrdinalIgnoreCase);
        foreach (var condition in outline.Conditions)
            byName[condition.Name] = condition;

        var leaves = new Dictionary<string, bool>();
        var memo = new Dictionary<string, ConditionResult>(StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!byName.TryGetValue(conditionName, out var root)) return new OutlineEvaluation(false, 0, 0);
        var rootResult = EvalCondition(root);
        return new OutlineEvaluation(rootResult.Result, rootResult.Score, rootResult.MaxScore, leaves);

        ConditionResult EvalCondition(OutlineCondition condition)
        {
            if (memo.TryGetValue(condition.Name, out var cached)) return cached;
            if (!visiting.Add(condition.Name)) return new ConditionResult(false, 0, 0, 0);

            ConditionResult result;
            // A condition with no members is false whatever its kind, as an empty group is in the
            // old evaluator; without this "at least 0 points" of nothing would be true.
            if (condition.Members.Count == 0)
            {
                result = new ConditionResult(false, 0, 0, 0);
            }
            else if (condition.Kind == ConditionKind.InThisOrder)
            {
                result = EvalInThisOrder(condition);
            }
            else
            {
                var memberResults = new List<(OutlineMember Member, bool HasSignal, MemberResult Eval)>(condition.Members.Count);
                double trueSignalPoints = 0;
                double treeScore = 0, treeMax = 0;

                foreach (var member in condition.Members)
                {
                    var eval = EvalMember(member);
                    memberResults.Add((member, member.Signal != null && string.IsNullOrWhiteSpace(member.ConditionName), eval));
                    trueSignalPoints += eval.TrueSignalPoints;
                    treeScore += eval.Score;
                    treeMax += eval.MaxScore;
                }

                bool isTrue;
                switch (condition.Kind)
                {
                    case ConditionKind.AllOf:
                        isTrue = condition.Members.Count > 0 && memberResults.All(x => x.Eval.Result);
                        break;
                    case ConditionKind.AnyOf:
                        isTrue = memberResults.Any(x => x.Eval.Result);
                        break;
                    case ConditionKind.NoneOf:
                        isTrue = condition.Members.Count > 0 && memberResults.All(x => !x.Eval.Result);
                        break;
                    case ConditionKind.NotAllOf:
                        isTrue = !memberResults.All(x => x.Eval.Result) && condition.Members.Count > 0;
                        break;
                    case ConditionKind.AtLeastPoints:
                    case ConditionKind.MoreThanZeroPoints:
                    {
                        double score = 0;
                        foreach (var item in memberResults)
                        {
                            if (item.HasSignal)
                            {
                                score += item.Eval.TrueSignalPoints;
                            }
                            else if (condition.PointsRule == PointsRule.WhenTrue)
                            {
                                if (item.Eval.Result) score += Math.Max(0.0, item.Member.Points);
                            }
                            else
                            {
                                score += item.Eval.TrueSignalPoints;
                            }
                        }

                        isTrue = condition.Kind == ConditionKind.MoreThanZeroPoints
                            ? score > 0
                            : condition.PointsNeeded.HasValue && score >= condition.PointsNeeded.Value;
                        break;
                    }
                    default:
                        isTrue = false;
                        break;
                }

                result = new ConditionResult(isTrue, trueSignalPoints, treeScore, treeMax);
            }

            visiting.Remove(condition.Name);
            memo[condition.Name] = result;
            return result;
        }

        ConditionResult EvalInThisOrder(OutlineCondition condition)
        {
            if (condition.Members.Count == 0) return new ConditionResult(false, 0, 0, 0);

            var children = new List<ConditionNode>(condition.Members.Count);
            foreach (var member in condition.Members)
            {
                if (member.Signal == null || !string.IsNullOrWhiteSpace(member.ConditionName))
                    return new ConditionResult(false, 0, 0, 0);
                children.Add(member.Signal with { WithinNBars = member.Bars });
            }

            var tree = new ConditionGroup(condition.Name, LogicOperator.Sequence, children);
            var sequence = _inner.Evaluate(tree, history, state);
            foreach (var kv in sequence.LeafResults) leaves[kv.Key] = kv.Value;
            return new ConditionResult(sequence.OverallTrue, 0, 0, 0);
        }

        MemberResult EvalMember(OutlineMember member)
        {
            if (member.Signal != null && string.IsNullOrWhiteSpace(member.ConditionName))
            {
                var answer = _inner.Evaluate(member.Signal, history, state);
                foreach (var kv in answer.LeafResults) leaves[kv.Key] = kv.Value;
                bool signalTrue = answer.OverallTrue;
                double points = Math.Max(0.0, member.Points);
                return new MemberResult(signalTrue, signalTrue ? points : 0, true, signalTrue ? points : 0, points);
            }

            if (!string.IsNullOrWhiteSpace(member.ConditionName) && member.Signal == null)
            {
                if (!byName.TryGetValue(member.ConditionName, out var child))
                    return new MemberResult(false, 0, false, 0, 0);
                var childResult = EvalCondition(child);
                return new MemberResult(childResult.Result, childResult.TrueSignalPoints, false,
                    childResult.Score, childResult.MaxScore);
            }

            return new MemberResult(false, 0, member.Signal != null, 0, 0);
        }
    }

    private readonly record struct ConditionResult(bool Result, double TrueSignalPoints, double Score, double MaxScore);

    private readonly record struct MemberResult(bool Result, double TrueSignalPoints, bool IsSignal, double Score, double MaxScore);
}
