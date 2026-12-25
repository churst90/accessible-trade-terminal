using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

internal static class PineSpecialBuiltins
{
    public static bool IsSpecial(string name) =>
        name is "na" or "nz" or "fixnan" or "input" or "max_bars_back"
            or "request.security" or "request.security_lower_tf" or "request.seed"
            or "array.from" or "array.new" or "matrix.new" or "map.new" or "str.format"
        || name is "log.info" or "log.warning" or "log.error";

    public static bool TryBind(
        PineBinder binder,
        PineCallExpression call,
        string displayName,
        PineBuiltinFunction function,
        List<PineBinder.BoundArgument> allArgs,
        PineBinder.BoundArgument? receiver,
        PineExpression calleeNode,
        out PineValueType result)
    {
        result = PineValueType.ErrorType;
        string name = function.Name;
        if (!IsSpecial(name)) return false;

        switch (name)
        {
            case "na": return BindNa(binder, function, call, allArgs, calleeNode, displayName, out result);
            case "nz": return BindNz(binder, function, call, allArgs, calleeNode, displayName, out result);
            case "fixnan": return BindFixnan(binder, function, call, allArgs, calleeNode, displayName, out result);
            case "input": return BindInput(binder, function, call, allArgs, calleeNode, displayName, out result);
            case "max_bars_back": return BindMaxBarsBack(binder, function, allArgs, calleeNode, displayName, out result);
            case "request.security":
            case "request.seed":
            case "request.security_lower_tf":
                return BindRequest(binder, name, function, call, allArgs, calleeNode, displayName, out result);
            case "array.from": return BindArrayFrom(binder, function, call, allArgs, calleeNode, displayName, out result);
            case "array.new":
            case "matrix.new":
            case "map.new":
                return BindCollectionNew(binder, name, function, call, allArgs, calleeNode, displayName, out result);
            case "str.format": return BindStrFormat(binder, function, call, allArgs, calleeNode, displayName, out result);
            case "log.info":
            case "log.warning":
            case "log.error":
                return BindLog(binder, function, call, allArgs, calleeNode, displayName, out result);
            default:
                return false;
        }
    }

    private static List<PineBinder.CallableParam> ParamsFromOverload(
        PineBinder binder,
        PineBuiltinOverload overload,
        Func<PineBuiltinParameter, PineValueType>? typeOverride = null)
    {
        var list = new List<PineBinder.CallableParam>();
        for (int i = 0; i < overload.Parameters.Count; i++)
        {
            var p = overload.Parameters[i];
            list.Add(new PineBinder.CallableParam
            {
                Name = p.Name,
                Type = typeOverride is not null ? typeOverride(p) : p.Type,
                Optional = p.Optional,
                Variadic = p.Variadic,
                Index = i,
            });
        }
        return list;
    }

    private static PineBuiltinOverload FirstOverload(PineBuiltinFunction function, int version) =>
        function.OverloadsFor(version).First();

    private static PineBinder.BoundArgument? ArgFor(PineBinder.MatchOutcome outcome, string paramName)
    {
        foreach (var pair in outcome.Pairs)
        {
            if (pair.Param.Name == paramName) return pair.Arg;
        }
        return null;
    }

    private static bool BindNa(
        PineBinder binder, PineBuiltinFunction function, PineCallExpression call,
        List<PineBinder.BoundArgument> args, PineExpression callee,
        string display, out PineValueType result)
    {
        result = PineValueType.ErrorType;
        var form = new PineBinder.CallableForm
        {
            Parameters = new[]
            {
                new PineBinder.CallableParam { Name = "x", Type = PineValueType.AnyType, Index = 0 },
            },
            DisplayName = display,
        };
        var outcomes = binder.MatchForms(new[] { form }, args, callee, display);
        if (outcomes is null) return true;
        binder.RecordCallBinding(call, PineCallBindingKind.Builtin, null, function, -1, null, form, outcomes[0]);
        var x = ArgFor(outcomes[0], "x");
        if (x is null) return true;
        if (binder.Version == 6 && x.Type.Kind == PineTypeKind.Bool)
        {
            binder.Report(PineDiagnosticCodes.BoolNotNa,
                "In version 6, a true or false value cannot be na, meaning no value.",
                x.ValueSpan);
            result = PineValueType.ErrorType;
            return true;
        }
        if (x.Type.Kind is PineTypeKind.Error or PineTypeKind.Any)
        {
            result = x.Type;
            return true;
        }
        result = PineValueType.Bool(x.Type.Qualifier ?? PineQualifier.Series);
        return true;
    }

    private static bool BindNz(
        PineBinder binder, PineBuiltinFunction function, PineCallExpression call,
        List<PineBinder.BoundArgument> args, PineExpression callee,
        string display, out PineValueType result)
    {
        result = PineValueType.ErrorType;
        var form = new PineBinder.CallableForm
        {
            Parameters = new[]
            {
                new PineBinder.CallableParam { Name = "source", Type = PineValueType.AnyType, Index = 0 },
                new PineBinder.CallableParam
                {
                    Name = "replacement", Type = PineValueType.AnyType, Optional = true, Index = 1,
                },
            },
            DisplayName = display,
        };
        var outcomes = binder.MatchForms(new[] { form }, args, callee, display);
        if (outcomes is null) return true;
        binder.RecordCallBinding(call, PineCallBindingKind.Builtin, null, function, -1, null, form, outcomes[0]);
        var source = ArgFor(outcomes[0], "source");
        if (source is null) return true;
        if (binder.Version == 6 && source.Type.Kind == PineTypeKind.Bool)
        {
            binder.Report(PineDiagnosticCodes.BoolNotNa,
                "In version 6, a true or false value cannot be na, meaning no value.",
                source.ValueSpan);
        }
        if (source.Type.Kind is PineTypeKind.Error or PineTypeKind.Any)
        {
            result = source.Type;
            return true;
        }
        var replacement = ArgFor(outcomes[0], "replacement");
        if (source.Type.Kind == PineTypeKind.Na)
        {
            result = replacement is not null ? replacement.Type : PineValueType.NaType;
            return true;
        }
        if (replacement is not null && replacement.Type.Kind is not (PineTypeKind.Error or PineTypeKind.Any))
        {
            var expected = PineValueType.With(source.Type, null);
            if (!binder.TypeFits(replacement.Type, expected, out var failure))
            {
                if (failure == TypeFailure.BoolNa)
                {
                    binder.Report(PineDiagnosticCodes.BoolNotNa,
                        "In version 6, a true or false value cannot be na, meaning no value.",
                        replacement.ValueSpan);
                }
                else
                {
                    string message =
                        $"The replacement argument of nz needs {PineTypeWords.Describe(source.Type)}, " +
                        $"but this argument is {PineTypeWords.Describe(replacement.Type)}.";
                    if (source.Type.Kind == PineTypeKind.String &&
                        replacement.Type.Kind is PineTypeKind.Int or PineTypeKind.Float)
                        message += " Convert it with str dot tostring.";
                    binder.Report(PineDiagnosticCodes.ArgumentType, message, replacement.ValueSpan);
                }
                result = source.Type;
                return true;
            }
            var qualifier = source.Type.Qualifier is { } sq
                ? (replacement.Type.Qualifier is { } rq && rq > sq ? rq : sq)
                : replacement.Type.Qualifier;
            result = PineValueType.With(source.Type, qualifier);
            return true;
        }
        result = source.Type;
        return true;
    }

    private static bool BindFixnan(
        PineBinder binder, PineBuiltinFunction function, PineCallExpression call,
        List<PineBinder.BoundArgument> args, PineExpression callee,
        string display, out PineValueType result)
    {
        result = PineValueType.ErrorType;
        var form = new PineBinder.CallableForm
        {
            Parameters = new[]
            {
                new PineBinder.CallableParam { Name = "source", Type = PineValueType.AnyType, Index = 0 },
            },
            DisplayName = display,
        };
        var outcomes = binder.MatchForms(new[] { form }, args, callee, display);
        if (outcomes is null) return true;
        binder.RecordCallBinding(call, PineCallBindingKind.Builtin, null, function, -1, null, form, outcomes[0]);
        var source = ArgFor(outcomes[0], "source");
        if (source is null) return true;
        if (binder.Version == 6 && source.Type.Kind == PineTypeKind.Bool)
        {
            binder.Report(PineDiagnosticCodes.BoolNotNa,
                "In version 6, a true or false value cannot be na, meaning no value.",
                source.ValueSpan);
            result = PineValueType.ErrorType;
            return true;
        }
        result = source.Type;
        return true;
    }

    private static bool BindInput(
        PineBinder binder, PineBuiltinFunction function, PineCallExpression call,
        List<PineBinder.BoundArgument> args,
        PineExpression callee, string display, out PineValueType result)
    {
        result = PineValueType.ErrorType;
        var overload = FirstOverload(function, binder.Version);
        var form = new PineBinder.CallableForm
        {
            Parameters = ParamsFromOverload(binder, overload),
            DisplayName = display,
        };
        var outcomes = binder.MatchForms(new[] { form }, args, callee, display);
        if (outcomes is null) return true;
        binder.RecordCallBinding(call, PineCallBindingKind.Builtin, null, function, 0, null, form, outcomes[0]);
        var defval = ArgFor(outcomes[0], "defval");
        if (defval is null) return true;
        var type = defval.Type;
        if (type.Kind is PineTypeKind.Error or PineTypeKind.Any)
        {
            result = type;
            return true;
        }
        var qualifier = type.Qualifier == PineQualifier.Series ? PineQualifier.Series : PineQualifier.Input;
        result = PineValueType.With(type, qualifier);
        return true;
    }

    private static bool BindMaxBarsBack(
        PineBinder binder, PineBuiltinFunction function, List<PineBinder.BoundArgument> args,
        PineExpression callee, string display, out PineValueType result)
    {
        result = PineValueType.VoidType;
        var overload = FirstOverload(function, binder.Version);
        var form = new PineBinder.CallableForm
        {
            Parameters = ParamsFromOverload(binder, overload,
                p => p.Name == "var" ? PineValueType.AnyType : p.Type),
            DisplayName = display,
        };
        binder.MatchForms(new[] { form }, args, callee, display);
        return true;
    }

    private static bool BindRequest(
        PineBinder binder, string name, PineBuiltinFunction function, PineCallExpression call,
        List<PineBinder.BoundArgument> args, PineExpression callee, string display,
        out PineValueType result)
    {
        result = PineValueType.ErrorType;
        var overload = FirstOverload(function, binder.Version);
        var form = new PineBinder.CallableForm
        {
            Parameters = ParamsFromOverload(binder, overload),
            DisplayName = display,
        };
        var outcomes = binder.MatchForms(new[] { form }, args, callee, display);
        if (outcomes is null) return true;
        binder.RecordCallBinding(call, PineCallBindingKind.Builtin, null, function, 0, null, form, outcomes[0]);
        var expression = ArgFor(outcomes[0], "expression");
        if (expression is null) return true;
        var type = expression.Type;
        if (type.Kind is PineTypeKind.Error or PineTypeKind.Any)
        {
            result = type;
            return true;
        }
        PineValueType seriesType;
        if (type.Kind == PineTypeKind.Tuple)
        {
            var items = type.Arguments.Select(t => PineValueType.With(t, PineQualifier.Series)).ToList();
            seriesType = PineValueType.Tuple(items, PineQualifier.Series);
        }
        else
        {
            seriesType = PineValueType.With(type, PineQualifier.Series);
        }
        if (name != "request.security_lower_tf")
            result = seriesType;
        else if (seriesType.Kind == PineTypeKind.Tuple)
            // A tuple of values gives a tuple of arrays, one array per value.
            result = PineValueType.Tuple(
                seriesType.Arguments.Select(t => PineValueType.Array(t)).ToList(), PineQualifier.Series);
        else
            result = PineValueType.Array(seriesType);
        return true;
    }

    private static bool BindArrayFrom(
        PineBinder binder, PineBuiltinFunction function, PineCallExpression call,
        List<PineBinder.BoundArgument> args, PineExpression callee,
        string display, out PineValueType result)
    {
        result = PineValueType.ErrorType;
        var form = new PineBinder.CallableForm
        {
            Parameters = new[]
            {
                new PineBinder.CallableParam { Name = "arg0", Type = PineValueType.AnyType, Index = 0 },
                new PineBinder.CallableParam
                {
                    Name = "arg1", Type = PineValueType.AnyType, Optional = true, Variadic = true, Index = 1,
                },
            },
            DisplayName = display,
        };
        var outcomes = binder.MatchForms(new[] { form }, args, callee, display);
        if (outcomes is null) return true;
        binder.RecordCallBinding(call, PineCallBindingKind.Builtin, null, function, 0, null, form, outcomes[0]);
        PineValueType? common = null;
        foreach (var (arg, _, _, _) in outcomes[0].Pairs)
        {
            if (common is null)
            {
                common = arg.Type;
                continue;
            }
            var joined = PineBinder.JoinTypes(common, arg.Type);
            if (joined is null)
            {
                binder.Report(PineDiagnosticCodes.ArgumentType,
                    $"The arg1 argument of array.from needs {PineTypeWords.Describe(common)}, " +
                    $"but this argument is {PineTypeWords.Describe(arg.Type)}.",
                    arg.ValueSpan);
                result = PineValueType.Array(common);
                return true;
            }
            common = joined;
        }
        result = PineValueType.Array(common ?? PineValueType.ErrorType);
        return true;
    }

    private static bool BindCollectionNew(
        PineBinder binder, string name, PineBuiltinFunction function,
        PineCallExpression call, List<PineBinder.BoundArgument> args, PineExpression callee,
        string display, out PineValueType result)
    {
        result = PineValueType.ErrorType;
        var resolved = new List<PineValueType>();
        foreach (var typeRef in call.TypeArguments)
        {
            var t = binder.ResolveTypeRef(typeRef);
            if (t.Kind == PineTypeKind.Error)
            {
                result = PineValueType.ErrorType;
                return true;
            }
            resolved.Add(t);
        }
        PineValueType element = resolved.Count > 0 ? resolved[0] : PineValueType.AnyType;
        PineValueType key = resolved.Count > 0 ? resolved[0] : PineValueType.AnyType;
        PineValueType value = resolved.Count > 1 ? resolved[1] : PineValueType.AnyType;
        var bindings = new Dictionary<string, PineValueType>(StringComparer.Ordinal)
        {
            ["T"] = element,
            ["K"] = key,
            ["V"] = value,
        };
        var overload = FirstOverload(function, binder.Version);
        var parameters = new List<PineBinder.CallableParam>();
        for (int i = 0; i < overload.Parameters.Count; i++)
        {
            var p = overload.Parameters[i];
            parameters.Add(new PineBinder.CallableParam
            {
                Name = p.Name,
                Type = binder.Substitute(p.Type, bindings),
                Optional = p.Optional,
                Variadic = p.Variadic,
                Index = i,
            });
        }
        var form = new PineBinder.CallableForm
        {
            Parameters = parameters,
            DisplayName = display,
        };
        var outcomes = binder.MatchForms(new[] { form }, args, callee, display);
        if (outcomes is null) return true;
        binder.RecordCallBinding(call, PineCallBindingKind.Builtin, null, function, 0, null, form, outcomes[0]);
        result = name switch
        {
            "array.new" => PineValueType.Array(element),
            "matrix.new" => PineValueType.Matrix(element),
            _ => PineValueType.Map(key, value),
        };
        return true;
    }

    private static bool BindStrFormat(
        PineBinder binder, PineBuiltinFunction function, PineCallExpression call,
        List<PineBinder.BoundArgument> args, PineExpression callee,
        string display, out PineValueType result)
    {
        result = PineValueType.ErrorType;
        var form = new PineBinder.CallableForm
        {
            Parameters = new[]
            {
                new PineBinder.CallableParam { Name = "formatString", Type = PineValueType.AnyType, Index = 0 },
                new PineBinder.CallableParam
                {
                    Name = "arg0", Type = PineValueType.AnyType, Optional = true, Index = 1,
                },
                new PineBinder.CallableParam
                {
                    Name = "arg1", Type = PineValueType.AnyType, Optional = true, Variadic = true, Index = 2,
                },
            },
            DisplayName = display,
        };
        var outcomes = binder.MatchForms(new[] { form }, args, callee, display);
        if (outcomes is null) return true;
        var qualifier = PineQualifier.Simple;
        foreach (var (arg, _, _, _) in outcomes[0].Pairs)
        {
            if (arg.Type.Kind is PineTypeKind.Error or PineTypeKind.Any) continue;
            var q = arg.Type.Qualifier ?? PineQualifier.Const;
            if (q > qualifier) qualifier = q;
        }
        result = PineValueType.String(qualifier);
        binder.RecordCallBinding(call, PineCallBindingKind.Builtin, null, function, -1, null, form, outcomes[0]);
        return true;
    }

    // log.*(message) or log.*(formatString, arg0, arg1, ...). Built from the overload table, the
    // format form's arg1 was required, so a script with one format argument never bound; and with
    // no call binding recorded the runtime could not order the arguments.
    private static bool BindLog(
        PineBinder binder, PineBuiltinFunction function, PineCallExpression call,
        List<PineBinder.BoundArgument> args, PineExpression callee, string display, out PineValueType result)
    {
        result = PineValueType.VoidType;
        var message = new PineBinder.CallableForm
        {
            Parameters = new[]
            {
                new PineBinder.CallableParam { Name = "message", Type = PineValueType.AnyType, Index = 0 },
            },
            DisplayName = display,
        };
        var format = new PineBinder.CallableForm
        {
            Parameters = new[]
            {
                new PineBinder.CallableParam { Name = "formatString", Type = PineValueType.AnyType, Index = 0 },
                new PineBinder.CallableParam { Name = "arg0", Type = PineValueType.AnyType, Index = 1 },
                new PineBinder.CallableParam
                {
                    Name = "arg1", Type = PineValueType.AnyType, Optional = true, Variadic = true, Index = 2,
                },
            },
            DisplayName = display,
        };
        var outcomes = binder.MatchForms(new[] { message, format }, args, callee, display);
        if (outcomes is null || outcomes.Count == 0) return true;
        binder.RecordCallBinding(call, PineCallBindingKind.Builtin, null, function, -1, null, outcomes[0].Form, outcomes[0]);
        return true;
    }
}
