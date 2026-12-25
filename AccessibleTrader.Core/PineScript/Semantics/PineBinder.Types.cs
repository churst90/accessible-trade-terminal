using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

internal enum TypeFailure
{
    None,
    Type,
    Qualifier,
    BoolNa,
}

public sealed partial class PineBinder
{
    internal PineValueType ResolveTypeRef(PineTypeRef typeRef)
    {
        PineQualifier? qualifier = typeRef.Qualifier switch
        {
            "const" => PineQualifier.Const,
            "input" => PineQualifier.Input,
            "simple" => PineQualifier.Simple,
            "series" => PineQualifier.Series,
            _ => null,
        };

        PineValueType result = ResolveTypeName(typeRef, qualifier);
        if (result.Kind == PineTypeKind.Error) return result;
        if (typeRef.ArraySuffix) result = PineValueType.Array(result);
        return result;
    }

    private PineValueType ResolveTypeName(PineTypeRef typeRef, PineQualifier? qualifier)
    {
        string name = typeRef.Name;
        if (name is "array" or "matrix" or "map")
        {
            int expected = name == "map" ? 2 : 1;
            if (typeRef.TypeArguments.Count != expected)
            {
                Report(PineDiagnosticCodes.UnknownType,
                    $"There is no type called {name}.",
                    typeRef.Span);
                return PineValueType.ErrorType;
            }
            var args = new List<PineValueType>();
            foreach (var arg in typeRef.TypeArguments)
            {
                var resolved = ResolveTypeRef(arg);
                if (resolved.Kind == PineTypeKind.Error) return PineValueType.ErrorType;
                args.Add(resolved);
            }
            return name switch
            {
                "array" => PineValueType.Array(args[0], qualifier),
                "matrix" => PineValueType.Matrix(args[0], qualifier),
                _ => PineValueType.Map(args[0], args[1], qualifier),
            };
        }

        if (typeRef.TypeArguments.Count > 0)
        {
            Report(PineDiagnosticCodes.UnknownType,
                $"There is no type called {name}.",
                typeRef.Span);
            return PineValueType.ErrorType;
        }

        switch (name)
        {
            case "int": return PineValueType.With(PineValueType.IntType, qualifier);
            case "float": return PineValueType.With(PineValueType.FloatType, qualifier);
            case "bool": return PineValueType.With(PineValueType.BoolType, qualifier);
            case "color": return PineValueType.With(PineValueType.ColorType, qualifier);
            case "string": return PineValueType.With(PineValueType.StringType, qualifier);
            case "na": return PineValueType.With(PineValueType.NaType, qualifier);
            case "void": return PineValueType.With(PineValueType.VoidType, qualifier);
            case "any": return PineValueType.With(PineValueType.AnyType, qualifier);
            case "enum": return PineValueType.With(PineValueType.AnyEnumType, qualifier);
        }

        if (ResolveLibraryTypeName(typeRef, qualifier) is { } libraryType) return libraryType;

        var userSymbol = LookupSymbol(name);
        if (userSymbol is not null)
        {
            if (userSymbol.Kind == PineSymbolKind.Type)
                return PineValueType.User(userSymbol.UserTypeName ?? name, qualifier);
            if (userSymbol.Kind == PineSymbolKind.Enum)
                return PineValueType.Enum(userSymbol.EnumName ?? name, qualifier);
            Report(PineDiagnosticCodes.UnknownType,
                $"There is no type called {name}.",
                typeRef.Span);
            return PineValueType.ErrorType;
        }

        if (_builtins.FindType(name) is { } builtinType)
        {
            if (!builtinType.Versions.Contains(_version))
            {
                ReportVersionOnly(name, builtinType.Versions, typeRef.Span);
                return PineValueType.ErrorType;
            }
            return PineValueType.IsReferenceName(name)
                ? PineValueType.Reference(name, qualifier)
                : PineValueType.Unique(name, qualifier);
        }

        if (_builtins.TypeNames.Contains(name))
        {
            return PineValueType.IsReferenceName(name)
                ? PineValueType.Reference(name, qualifier)
                : PineValueType.Unique(name, qualifier);
        }

        Report(PineDiagnosticCodes.UnknownType,
            $"There is no type called {name}.",
            typeRef.Span);
        return PineValueType.ErrorType;
    }

    internal bool IsKnownTypeName(string name) =>
        name is "int" or "float" or "bool" or "color" or "string" or "na" or "void" or "any"
            or "enum" or "array" or "matrix" or "map"
        || _builtins.TypeNames.Contains(name) || _builtins.Types.ContainsKey(name);

    internal bool TypeFits(PineValueType actual, PineValueType expected, out TypeFailure failure)
    {
        failure = TypeFailure.None;
        if (actual.Kind is PineTypeKind.Error or PineTypeKind.Any) return true;
        if (expected.Kind is PineTypeKind.Error or PineTypeKind.Any) return true;
        if (actual.Kind == PineTypeKind.TypeVariable) return true;
        if (expected.Kind == PineTypeKind.TypeVariable) return true;

        if (actual.Kind == PineTypeKind.Union)
        {
            foreach (var alternative in actual.Arguments)
            {
                if (!TypeFits(alternative, expected, out var altFailure))
                {
                    failure = altFailure;
                    return false;
                }
            }
            return true;
        }

        if (expected.Kind == PineTypeKind.Union)
        {
            TypeFailure worst = TypeFailure.Type;
            bool sawQualifier = false;
            foreach (var alternative in expected.Arguments)
            {
                if (TypeFits(actual, alternative, out var altFailure)) return true;
                if (altFailure == TypeFailure.Qualifier) sawQualifier = true;
                if (altFailure == TypeFailure.BoolNa) worst = TypeFailure.BoolNa;
            }
            failure = sawQualifier ? TypeFailure.Qualifier : worst;
            return false;
        }

        if (actual.Kind == PineTypeKind.Na)
        {
            if (expected.Kind == PineTypeKind.Bool && _version == 6)
            {
                failure = TypeFailure.BoolNa;
                return false;
            }
            if (expected.Kind == PineTypeKind.Unique && _version == 6)
            {
                failure = TypeFailure.Type;
                return false;
            }
            if (expected.Kind == PineTypeKind.Void)
            {
                failure = TypeFailure.Type;
                return false;
            }
            return true;
        }

        if (expected.Kind == PineTypeKind.Options)
        {
            var inner = expected.ElementType;
            if (actual.Kind != PineTypeKind.Tuple)
            {
                failure = TypeFailure.Type;
                return false;
            }
            foreach (var item in actual.Arguments)
            {
                if (!TypeFits(item, inner, out failure)) return false;
                if (item.Qualifier is { } iq && iq > PineQualifier.Const)
                {
                    failure = TypeFailure.Qualifier;
                    return false;
                }
            }
            return CheckQualifier(actual, expected, out failure);
        }

        if (!BaseTypeFits(actual, expected, out failure)) return false;
        return CheckQualifier(actual, expected, out failure);
    }

    private bool CheckQualifier(PineValueType actual, PineValueType expected, out TypeFailure failure)
    {
        failure = TypeFailure.None;
        if (expected.Qualifier is not { } expectedQualifier) return true;
        // TradingView does not check qualifiers on reference values: a series array, matrix, map, label or
        // chart.point passes a simple parameter (checked 2026-12-21). Values (int, float, bool, color, string)
        // are checked.
        if (expected.Kind is PineTypeKind.Reference or PineTypeKind.Array or PineTypeKind.Matrix
            or PineTypeKind.Map or PineTypeKind.User) return true;
        var actualQualifier = actual.Qualifier ?? PineQualifier.Series;
        if (actualQualifier > expectedQualifier)
        {
            failure = TypeFailure.Qualifier;
            return false;
        }
        return true;
    }

    private bool BaseTypeFits(PineValueType actual, PineValueType expected, out TypeFailure failure)
    {
        failure = TypeFailure.None;
        if (actual.Kind == PineTypeKind.Void || expected.Kind == PineTypeKind.Void)
        {
            if (actual.Kind == expected.Kind) return true;
            failure = TypeFailure.Type;
            return false;
        }

        switch (expected.Kind)
        {
            case PineTypeKind.Int:
                if (actual.Kind == PineTypeKind.Int) return true;
                failure = TypeFailure.Type;
                return false;
            case PineTypeKind.Float:
                if (actual.Kind is PineTypeKind.Int or PineTypeKind.Float) return true;
                failure = TypeFailure.Type;
                return false;
            case PineTypeKind.Bool:
                if (actual.Kind == PineTypeKind.Bool) return true;
                if (_version == 5 && actual.Kind is PineTypeKind.Int or PineTypeKind.Float) return true;
                failure = TypeFailure.Type;
                return false;
            case PineTypeKind.Color:
                if (actual.Kind == PineTypeKind.Color) return true;
                failure = TypeFailure.Type;
                return false;
            case PineTypeKind.String:
                if (actual.Kind == PineTypeKind.String) return true;
                failure = TypeFailure.Type;
                return false;
            case PineTypeKind.Na:
                if (actual.Kind == PineTypeKind.Na) return true;
                failure = TypeFailure.Type;
                return false;
            case PineTypeKind.AnyEnum:
                if (actual.Kind is PineTypeKind.Enum or PineTypeKind.AnyEnum) return true;
                failure = TypeFailure.Type;
                return false;
            case PineTypeKind.Enum:
            case PineTypeKind.User:
            case PineTypeKind.Reference:
            case PineTypeKind.Unique:
                if (actual.Kind == expected.Kind && actual.Name == expected.Name) return true;
                if (expected.Kind == PineTypeKind.Unique && expected.Name == "plot_display" &&
                    actual.Kind == PineTypeKind.Unique && actual.Name == "plot_simple_display")
                    return true;
                failure = TypeFailure.Type;
                return false;
            case PineTypeKind.Array:
            case PineTypeKind.Matrix:
                if (actual.Kind != expected.Kind || actual.Arguments.Count != 1)
                {
                    failure = TypeFailure.Type;
                    return false;
                }
                if (!TypeFits(actual.ElementType, expected.ElementType, out failure)) return false;
                return true;
            case PineTypeKind.Map:
                if (actual.Kind != PineTypeKind.Map || actual.Arguments.Count != 2)
                {
                    failure = TypeFailure.Type;
                    return false;
                }
                if (!TypeFits(actual.KeyType, expected.KeyType, out failure)) return false;
                if (!TypeFits(actual.ValueType, expected.ValueType, out failure)) return false;
                return true;
            case PineTypeKind.Tuple:
                if (actual.Kind != PineTypeKind.Tuple ||
                    actual.Arguments.Count != expected.Arguments.Count)
                {
                    failure = TypeFailure.Type;
                    return false;
                }
                for (int i = 0; i < actual.Arguments.Count; i++)
                {
                    if (!TypeFits(actual.Arguments[i], expected.Arguments[i], out failure)) return false;
                }
                return true;
            case PineTypeKind.TypeVariable:
                return true;
            default:
                failure = TypeFailure.Type;
                return false;
        }
    }

    internal PineValueType Substitute(PineValueType type, IReadOnlyDictionary<string, PineValueType> bindings)
    {
        if (type.Kind == PineTypeKind.TypeVariable && bindings.TryGetValue(type.Name, out var bound))
        {
            if (type.Qualifier is { } q) return PineValueType.With(bound, q);
            return bound;
        }
        if (type.Arguments.Count == 0) return type;
        var args = new List<PineValueType>();
        foreach (var arg in type.Arguments) args.Add(Substitute(arg, bindings));
        return type.Kind switch
        {
            PineTypeKind.Array => PineValueType.Array(args[0], type.Qualifier),
            PineTypeKind.Matrix => PineValueType.Matrix(args[0], type.Qualifier),
            PineTypeKind.Map => PineValueType.Map(args[0], args[1], type.Qualifier),
            PineTypeKind.Tuple => PineValueType.Tuple(args, type.Qualifier),
            PineTypeKind.Union => PineValueType.Union(args),
            PineTypeKind.Options => PineValueType.Options(args[0]),
            _ => type,
        };
    }

    internal bool Unify(PineValueType expected, PineValueType actual,
        Dictionary<string, PineValueType> bindings)
    {
        if (expected.Kind == PineTypeKind.TypeVariable)
        {
            var value = actual.Kind == PineTypeKind.Na ? actual : PineValueType.With(actual, null);
            if (bindings.TryGetValue(expected.Name, out var existing))
            {
                var joined = JoinTypes(existing, value);
                if (joined is not null) bindings[expected.Name] = PineValueType.With(joined, null);
                return true;
            }
            bindings[expected.Name] = value;
            return true;
        }
        if (expected.Kind == PineTypeKind.Union)
        {
            foreach (var alt in expected.Arguments)
            {
                if (Unify(alt, actual, bindings)) return true;
            }
            return false;
        }
        if (expected.Kind is PineTypeKind.Array or PineTypeKind.Matrix)
        {
            if (actual.Kind != expected.Kind) return false;
            return Unify(expected.ElementType, actual.ElementType, bindings);
        }
        if (expected.Kind == PineTypeKind.Map)
        {
            if (actual.Kind != PineTypeKind.Map) return false;
            return Unify(expected.KeyType, actual.KeyType, bindings) &&
                   Unify(expected.ValueType, actual.ValueType, bindings);
        }
        if (expected.Kind == PineTypeKind.Tuple)
        {
            if (actual.Kind != PineTypeKind.Tuple || actual.Arguments.Count != expected.Arguments.Count)
                return false;
            for (int i = 0; i < expected.Arguments.Count; i++)
            {
                if (!Unify(expected.Arguments[i], actual.Arguments[i], bindings)) return false;
            }
            return true;
        }
        return true;
    }
}
