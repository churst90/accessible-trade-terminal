using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies.Outline;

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
        WorkspaceState state)
    {
        var byName = new Dictionary<string, OutlineCondition>(StringComparer.OrdinalIgnoreCase);
        foreach (var condition in outline.Conditions)
            byName[condition.Name] = condition;

        var memo = new Dictionary<string, ConditionResult>(StringComparer.OrdinalIgnoreCase);
        var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!byName.TryGetValue(conditionName, out var root)) return false;
        return EvalCondition(root).Result;

        ConditionResult EvalCondition(OutlineCondition condition)
        {
            if (memo.TryGetValue(condition.Name, out var cached)) return cached;
            if (!visiting.Add(condition.Name)) return new ConditionResult(false, 0);

            ConditionResult result;
            // A condition with no members is false whatever its kind, as an empty group is in the
            // old evaluator; without this "at least 0 points" of nothing would be true.
            if (condition.Members.Count == 0)
            {
                result = new ConditionResult(false, 0);
            }
            else if (condition.Kind == ConditionKind.InThisOrder)
            {
                result = EvalInThisOrder(condition);
            }
            else
            {
                var memberResults = new List<(OutlineMember Member, bool HasSignal, MemberResult Eval)>(condition.Members.Count);
                double trueSignalPoints = 0;

                foreach (var member in condition.Members)
                {
                    var eval = EvalMember(member);
                    memberResults.Add((member, member.Signal != null && string.IsNullOrWhiteSpace(member.ConditionName), eval));
                    trueSignalPoints += eval.TrueSignalPoints;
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

                result = new ConditionResult(isTrue, trueSignalPoints);
            }

            visiting.Remove(condition.Name);
            memo[condition.Name] = result;
            return result;
        }

        ConditionResult EvalInThisOrder(OutlineCondition condition)
        {
            if (condition.Members.Count == 0) return new ConditionResult(false, 0);

            var children = new List<ConditionNode>(condition.Members.Count);
            foreach (var member in condition.Members)
            {
                if (member.Signal == null || !string.IsNullOrWhiteSpace(member.ConditionName))
                    return new ConditionResult(false, 0);
                children.Add(member.Signal with { WithinNBars = member.Bars });
            }

            var tree = new ConditionGroup(condition.Name, LogicOperator.Sequence, children);
            bool fires = _inner.Evaluate(tree, history, state).OverallTrue;
            return new ConditionResult(fires, 0);
        }

        MemberResult EvalMember(OutlineMember member)
        {
            if (member.Signal != null && string.IsNullOrWhiteSpace(member.ConditionName))
            {
                bool signalTrue = _inner.Evaluate(member.Signal, history, state).OverallTrue;
                return new MemberResult(signalTrue, signalTrue ? Math.Max(0.0, member.Points) : 0, true);
            }

            if (!string.IsNullOrWhiteSpace(member.ConditionName) && member.Signal == null)
            {
                if (!byName.TryGetValue(member.ConditionName, out var child))
                    return new MemberResult(false, 0, false);
                var childResult = EvalCondition(child);
                return new MemberResult(childResult.Result, childResult.TrueSignalPoints, false);
            }

            return new MemberResult(false, 0, member.Signal != null);
        }
    }

    private readonly record struct ConditionResult(bool Result, double TrueSignalPoints);

    private readonly record struct MemberResult(bool Result, double TrueSignalPoints, bool IsSignal);
}
