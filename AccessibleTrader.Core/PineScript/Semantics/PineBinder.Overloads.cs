using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public sealed partial class PineBinder
{
    internal sealed class BoundArgument
    {
        public PineCallArgument? CallArgument { get; init; }
        public string? Name { get; init; }
        public required PineValueType Type { get; init; }
        public SourceSpan ArgSpan { get; init; }
        public SourceSpan ValueSpan { get; init; }
        public PineExpression? Expr { get; init; }
        public bool IsReceiver { get; init; }
    }

    internal sealed class CallableParam
    {
        public required string Name { get; init; }
        public required PineValueType Type { get; init; }
        public bool Optional { get; init; }
        public bool Variadic { get; init; }
        public bool Untyped { get; init; }
        public int Index { get; init; }
    }

    internal sealed class CallableForm
    {
        public required IReadOnlyList<CallableParam> Parameters { get; init; }
        public required string DisplayName { get; init; }
        public PineValueType ReturnTemplate { get; init; } = PineValueType.ErrorType;
        public object? Payload { get; init; }
        public bool IsUserFunction { get; init; }
    }

    internal sealed class MatchOutcome
    {
        public required CallableForm Form { get; init; }
        public required Dictionary<string, PineValueType> Bindings { get; init; }
        public required List<(BoundArgument Arg, CallableParam Param, int ArgIndex, int ParamIndex)> Pairs { get; init; }
        public required List<PineValueType> DerivedParamTypes { get; init; }
        public required PineValueType SubstitutedReturn { get; init; }
    }

    private sealed class ArgFailure
    {
        public required TypeFailure Failure { get; init; }
        public required CallableParam Param { get; init; }
        public required PineValueType Expected { get; init; }
        public required PineValueType Actual { get; init; }
        public required PineQualifier ExpectedQualifier { get; init; }
    }

    private sealed class FormFailure
    {
        public required CallableForm Form { get; init; }
        public required Dictionary<int, ArgFailure> Failures { get; init; }
    }

    internal List<BoundArgument> BindArguments(PineCallExpression call)
    {
        var result = new List<BoundArgument>();
        foreach (var arg in call.Arguments)
        {
            var type = BindExpression(arg.Value, valueContext: true);
            result.Add(new BoundArgument
            {
                CallArgument = arg,
                Name = arg.Name,
                Type = type,
                ArgSpan = arg.Span,
                ValueSpan = arg.Value.Span,
                Expr = arg.Value,
            });
        }
        return result;
    }

    internal BoundArgument MakeReceiver(PineExpression target, PineValueType type) => new()
    {
        Name = null,
        Type = type,
        ArgSpan = target.Span,
        ValueSpan = target.Span,
        Expr = target,
        IsReceiver = true,
    };

    internal static CallableParam ParamFromBuiltin(PineBuiltinParameter p, int index) => new()
    {
        Name = p.Name,
        Type = p.Type,
        Optional = p.Optional,
        Variadic = p.Variadic,
        Index = index,
    };

    internal static CallableParam ParamFromUser(PineParameterInfo p, int index) => new()
    {
        Name = p.Name,
        Type = p.DeclaredType ?? PineValueType.AnyType,
        Optional = p.HasDefault,
        Variadic = false,
        Untyped = p.DeclaredType is null,
        Index = index,
    };

    internal List<MatchOutcome>? MatchForms(
        IReadOnlyList<CallableForm> forms,
        List<BoundArgument> args,
        PineExpression calleeNode,
        string displayName)
    {
        if (forms.Count == 0) return new List<MatchOutcome>();

        if (_version == 6)
        {
            var seenNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var arg in args)
            {
                if (arg.Name is null) continue;
                if (!seenNames.Add(arg.Name))
                {
                    Report(PineDiagnosticCodes.DuplicateArgument,
                        $"In version 6, the {arg.Name} argument cannot be given twice.",
                        arg.ArgSpan);
                    return null;
                }
            }
        }

        if (_version == 6)
        {
            foreach (var arg in args)
            {
                if (arg.Name is null) continue;
                if (arg.Name == "when" && displayName.StartsWith("strategy.", StringComparison.Ordinal))
                {
                    Report(PineDiagnosticCodes.RemovedArgument,
                        "The when argument was removed in version 6. Put the call inside an if block instead.",
                        arg.ArgSpan);
                    return null;
                }
                if (arg.Name == "transp" && displayName is
                    "plot" or "bgcolor" or "fill" or "plotarrow" or "plotchar" or "plotshape")
                {
                    Report(PineDiagnosticCodes.RemovedArgument,
                        "The transp argument was removed in version 6. Use color.new with the colour and the transparency instead.",
                        arg.ArgSpan);
                    return null;
                }
            }
        }

        var allParamNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var form in forms)
            foreach (var p in form.Parameters) allParamNames.Add(p.Name);
        foreach (var arg in args)
        {
            if (arg.Name is null) continue;
            if (!allParamNames.Contains(arg.Name))
            {
                Report(PineDiagnosticCodes.UnknownArgument,
                    $"{displayName} has no argument called {arg.Name}.",
                    arg.ArgSpan);
                return null;
            }
        }

        var positional = args.Where(a => a.Name is null).ToList();
        int maxParams = 0;
        bool anyVariadic = false;
        foreach (var form in forms)
        {
            if (form.Parameters.Count > maxParams) maxParams = form.Parameters.Count;
            if (form.Parameters.Count > 0 && form.Parameters[^1].Variadic) anyVariadic = true;
        }
        if (!anyVariadic && positional.Count > maxParams)
        {
            var extra = positional[maxParams];
            Report(PineDiagnosticCodes.TooManyArguments,
                $"{displayName} takes at most {maxParams} arguments, but this call gives {positional.Count}.",
                extra.ValueSpan);
            return null;
        }

        var mapped = new List<(CallableForm Form, List<(BoundArgument Arg, CallableParam Param, int ArgIndex, int ParamIndex)> Pairs,
            List<CallableParam> Missing)>();
        foreach (var form in forms)
        {
            var pairs = new List<(BoundArgument, CallableParam, int, int)>();
            var supplied = new bool[form.Parameters.Count];
            bool valid = true;
            int posIndex = 0;
            for (int argIndex = 0; argIndex < args.Count; argIndex++)
            {
                var arg = args[argIndex];
                int paramIndex = -1;
                if (arg.Name is null)
                {
                    if (posIndex < form.Parameters.Count)
                    {
                        paramIndex = posIndex;
                        if (form.Parameters[paramIndex].Variadic && paramIndex == form.Parameters.Count - 1)
                        {
                        }
                        else
                        {
                            posIndex++;
                        }
                    }
                    else if (form.Parameters.Count > 0 && form.Parameters[^1].Variadic)
                    {
                        paramIndex = form.Parameters.Count - 1;
                    }
                    else
                    {
                        valid = false;
                        break;
                    }
                }
                else
                {
                    for (int i = 0; i < form.Parameters.Count; i++)
                    {
                        if (form.Parameters[i].Name == arg.Name)
                        {
                            paramIndex = i;
                            break;
                        }
                    }
                    if (paramIndex < 0)
                    {
                        valid = false;
                        break;
                    }
                }
                supplied[paramIndex] = true;
                pairs.Add((arg, form.Parameters[paramIndex], argIndex, paramIndex));
            }
            if (!valid) continue;
            var missing = new List<CallableParam>();
            for (int i = 0; i < form.Parameters.Count; i++)
            {
                if (!supplied[i] && !form.Parameters[i].Optional)
                    missing.Add(form.Parameters[i]);
            }
            mapped.Add((form, pairs, missing));
        }

        if (mapped.Count == 0)
        {
            ReportNoMatchingForm(displayName, args, calleeNode);
            return null;
        }

        var complete = mapped.Where(m => m.Missing.Count == 0).ToList();
        if (complete.Count == 0)
        {
            var first = mapped[0];
            var missing = first.Missing[0];
            Report(PineDiagnosticCodes.MissingArgument,
                missing.Type.Kind == PineTypeKind.Any
                    ? $"{displayName} needs the {missing.Name} argument."
                    : $"{displayName} needs the {missing.Name} argument, which is {PineTypeWords.Describe(missing.Type)}.",
                calleeNode.Span);
            return null;
        }

        var outcomes = new List<MatchOutcome>();
        var failures = new List<FormFailure>();
        foreach (var entry in complete)
        {
            var form = entry.Form;
            var bindings = new Dictionary<string, PineValueType>(StringComparer.Ordinal);
            var argFailures = new Dictionary<int, ArgFailure>();
            foreach (var (arg, param, argIndex, paramIndex) in entry.Pairs)
            {
                if (param.Untyped) continue;
                var expected = param.Type;
                if (ContainsTypeVariable(expected))
                {
                    if (!Unify(expected, arg.Type, bindings))
                    {
                        argFailures[argIndex] = new ArgFailure
                        {
                            Failure = TypeFailure.Type,
                            Param = param,
                            Expected = Substitute(expected, bindings),
                            Actual = arg.Type,
                            ExpectedQualifier = expected.Qualifier ?? PineQualifier.Series,
                        };
                        continue;
                    }
                    expected = Substitute(expected, bindings);
                }
                if (!TypeFits(arg.Type, expected, out var failure))
                {
                    argFailures[argIndex] = new ArgFailure
                    {
                        Failure = failure,
                        Param = param,
                        Expected = expected,
                        Actual = arg.Type,
                        ExpectedQualifier = expected.Qualifier ?? param.Type.Qualifier ?? PineQualifier.Series,
                    };
                }
            }
            if (argFailures.Count > 0)
            {
                failures.Add(new FormFailure { Form = form, Failures = argFailures });
                continue;
            }

            var derived = new List<PineValueType>();
            for (int i = 0; i < form.Parameters.Count; i++)
            {
                var param = form.Parameters[i];
                var supplied = entry.Pairs.FirstOrDefault(p => p.ParamIndex == i);
                var argType = supplied.Arg?.Type;
                PineValueType derivedType;
                if (param.Untyped)
                {
                    derivedType = argType ?? PineValueType.AnyType;
                }
                else if (argType is not null && param.Type.Kind != PineTypeKind.TypeVariable &&
                         param.Type.Qualifier is null && !ContainsTypeVariable(param.Type))
                {
                    derivedType = PineValueType.With(param.Type, argType.Qualifier ?? PineQualifier.Series);
                }
                else if (param.Type.Qualifier is null && argType is not null &&
                         param.Type.Kind != PineTypeKind.TypeVariable)
                {
                    derivedType = PineValueType.With(param.Type, argType.Qualifier ?? PineQualifier.Series);
                }
                else
                {
                    derivedType = param.Type;
                }
                derived.Add(derivedType);
            }

            outcomes.Add(new MatchOutcome
            {
                Form = form,
                Bindings = bindings,
                Pairs = entry.Pairs,
                DerivedParamTypes = derived,
                SubstitutedReturn = Substitute(form.ReturnTemplate, bindings),
            });
        }

        if (outcomes.Count > 0) return outcomes;

        if (failures.Count > 0)
        {
            int? common = null;
            foreach (int key in failures[0].Failures.Keys)
            {
                if (failures.All(f => f.Failures.ContainsKey(key)))
                {
                    common = key;
                    break;
                }
            }
            if (common is { } commonIndex)
            {
                var fail = failures[0].Failures[commonIndex];
                var arg = args[commonIndex];
                ReportArgumentFailure(displayName, fail, arg);
                return null;
            }
        }

        ReportNoMatchingForm(displayName, args, calleeNode);
        return null;
    }

    private void ReportNoMatchingForm(string displayName, List<BoundArgument> args, PineExpression calleeNode)
    {
        var relevant = args.Where(a => !a.IsReceiver).ToList();
        if (relevant.Count == 0) relevant = args;
        string types = PineTypeWords.JoinAnd(relevant.Select(a => PineTypeWords.Describe(a.Type)));
        Report(PineDiagnosticCodes.NoMatchingForm,
            $"None of the forms of {displayName} takes these arguments, {types}.",
            calleeNode.Span);
    }

    private void ReportArgumentFailure(string displayName, ArgFailure fail, BoundArgument arg)
    {
        if (fail.Failure == TypeFailure.BoolNa)
        {
            Report(PineDiagnosticCodes.BoolNotNa,
                "In version 6, a true or false value cannot be na, meaning no value.",
                arg.ValueSpan);
            return;
        }
        if (fail.Failure == TypeFailure.Qualifier)
        {
            var actualQualifier = fail.Actual.Qualifier ?? PineQualifier.Series;
            Report(PineDiagnosticCodes.ArgumentQualifier,
                $"The {fail.Param.Name} argument of {displayName} needs a value that is {PineTypeWords.QualifierExpected(fail.ExpectedQualifier)}, " +
                $"but this argument {PineTypeWords.QualifierActual(actualQualifier)}. Use an input or a fixed value instead.",
                arg.ValueSpan);
            return;
        }
        string message =
            $"The {fail.Param.Name} argument of {displayName} needs {PineTypeWords.Describe(fail.Expected)}, " +
            $"but this argument is {PineTypeWords.Describe(fail.Actual)}.";
        if (fail.Expected.Kind == PineTypeKind.String &&
            fail.Actual.Kind is PineTypeKind.Int or PineTypeKind.Float)
            message += " Convert it with str dot tostring.";
        Report(PineDiagnosticCodes.ArgumentType, message, arg.ValueSpan);
    }

    private static bool ContainsTypeVariable(PineValueType type)
    {
        if (type.Kind == PineTypeKind.TypeVariable) return true;
        foreach (var arg in type.Arguments)
            if (ContainsTypeVariable(arg)) return true;
        return false;
    }

    internal PineValueType ChooseBuiltinReturn(
        List<MatchOutcome> outcomes, List<BoundArgument> args, out MatchOutcome chosen)
    {
        if (outcomes.Count == 1)
        {
            chosen = outcomes[0];
            return outcomes[0].SubstitutedReturn;
        }

        var maxQualifier = PineQualifier.Const;
        foreach (var arg in args)
        {
            if (arg.Type.Kind is PineTypeKind.Error or PineTypeKind.Any) continue;
            maxQualifier = Strongest(maxQualifier, arg.Type.Qualifier ?? PineQualifier.Const);
        }

        var withQualifier = outcomes
            .Where(o => o.SubstitutedReturn.Qualifier is null || o.SubstitutedReturn.Qualifier >= maxQualifier)
            .ToList();
        if (withQualifier.Count == 0) withQualifier = outcomes;

        int minQualifier = withQualifier.Min(o => (int)(o.SubstitutedReturn.Qualifier ?? PineQualifier.Series));
        var weakest = withQualifier
            .Where(o => (int)(o.SubstitutedReturn.Qualifier ?? PineQualifier.Series) == minQualifier)
            .ToList();
        if (weakest.Count == 1)
        {
            chosen = weakest[0];
            return weakest[0].SubstitutedReturn;
        }

        var preferred = PreferredReturnKind(args);
        if (preferred is not null)
        {
            int bestScore = -1;
            MatchOutcome? best = null;
            foreach (var outcome in weakest)
            {
                int score = ScoreReturn(outcome.SubstitutedReturn, preferred.Value);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = outcome;
                }
            }
            if (best is not null)
            {
                chosen = best;
                return best.SubstitutedReturn;
            }
        }
        chosen = weakest[0];
        return weakest[0].SubstitutedReturn;
    }

    private static int ScoreReturn(PineValueType returnType, PineTypeKind preferred)
    {
        if (returnType.Kind == preferred) return 2;
        if (returnType.Kind == PineTypeKind.Union && returnType.Arguments.Any(a => a.Kind == preferred))
            return 1;
        return 0;
    }

    private static PineTypeKind? PreferredReturnKind(List<BoundArgument> args)
    {
        var kinds = new List<PineTypeKind>();
        foreach (var arg in args)
        {
            var type = arg.Type;
            if (type.Kind is PineTypeKind.Array or PineTypeKind.Matrix)
                type = type.ElementType;
            else if (type.Kind == PineTypeKind.Map)
                type = type.ValueType;
            if (type.Kind == PineTypeKind.Union)
            {
                if (type.Arguments.Any(a => a.Kind == PineTypeKind.Float)) kinds.Add(PineTypeKind.Float);
                else if (type.Arguments.Count > 0) kinds.Add(type.Arguments[0].Kind);
                continue;
            }
            if (type.Kind is PineTypeKind.Int or PineTypeKind.Float or PineTypeKind.Bool
                or PineTypeKind.String or PineTypeKind.Color)
                kinds.Add(type.Kind);
        }
        if (kinds.Count == 0) return null;
        if (kinds.Contains(PineTypeKind.Float)) return PineTypeKind.Float;
        var first = kinds[0];
        return kinds.All(k => k == first) ? first : null;
    }
}
