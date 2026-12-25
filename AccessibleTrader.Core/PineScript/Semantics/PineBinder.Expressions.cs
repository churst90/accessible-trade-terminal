using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public sealed partial class PineBinder
{
    internal PineValueType BindExpression(PineExpression expression, bool valueContext = true)
    {
        var type = BindExpressionCore(expression, valueContext);
        SetType(expression, type);
        if (valueContext && type.Kind == PineTypeKind.Void)
            ReportNoValue(expression);
        return type;
    }

    private PineValueType BindExpressionCore(PineExpression expression, bool valueContext) => expression switch
    {
        PineLiteralExpression literal => literal.Kind switch
        {
            PineLiteralKind.Int => PineValueType.Int(PineQualifier.Const),
            PineLiteralKind.Float => PineValueType.Float(PineQualifier.Const),
            PineLiteralKind.String => PineValueType.String(PineQualifier.Const),
            PineLiteralKind.Bool => PineValueType.Bool(PineQualifier.Const),
            PineLiteralKind.Colour => PineValueType.Color(PineQualifier.Const),
            _ => PineValueType.ErrorType,
        },
        PineNameExpression name => BindName(name),
        PineMemberExpression member => BindMember(member),
        PineCallExpression call => BindCall(call, valueContext),
        PineHistoryExpression history => BindHistory(history),
        PineUnaryExpression unary => BindUnary(unary),
        PineBinaryExpression binary => BindBinary(binary),
        PineTernaryExpression ternary => BindTernary(ternary),
        PineTupleExpression tuple => BindTuple(tuple),
        PineIfExpression ifExpr => BindIf(ifExpr, valueContext),
        PineSwitchExpression switchExpr => BindSwitch(switchExpr, valueContext),
        PineForToExpression forTo => BindForTo(forTo),
        PineForInExpression forIn => BindForIn(forIn),
        PineWhileExpression whileExpr => BindWhile(whileExpr),
        _ => PineValueType.ErrorType,
    };

    private void ReportNoValue(PineExpression expression)
    {
        string? name = expression is PineCallExpression call ? DottedName(call.Callee) : null;
        name ??= "This expression";
        Report(PineDiagnosticCodes.NoValue,
            $"{name} gives no value, so it cannot be used here.",
            expression.Span);
    }

    internal PineValueType BindName(PineNameExpression name)
    {
        if (name.Name == "na")
        {
            if (_builtins.FindValue("na") is { } naBuiltin)
                SetSymbol(name, BuiltinValueSymbol(naBuiltin));
            return PineValueType.NaType;
        }

        var symbol = LookupSymbol(name.Name);
        if (symbol is not null)
        {
            SetSymbol(name, symbol);
            switch (symbol.Kind)
            {
                case PineSymbolKind.Variable:
                case PineSymbolKind.Parameter:
                case PineSymbolKind.LoopVariable:
                    if (symbol.IsGlobal && symbol.Kind == PineSymbolKind.Variable) NoteGlobalUse(symbol, name.Span);
                    return symbol.Type ?? PineValueType.ErrorType;
                case PineSymbolKind.Function:
                    Report(PineDiagnosticCodes.WrongKind,
                        $"{name.Name} is a function. Call it with round brackets after the name.",
                        name.Span);
                    return PineValueType.ErrorType;
                case PineSymbolKind.Type:
                case PineSymbolKind.Enum:
                    Report(PineDiagnosticCodes.WrongKind,
                        $"{name.Name} is a type, not a value.",
                        name.Span);
                    return PineValueType.ErrorType;
                case PineSymbolKind.Import:
                    Report(PineDiagnosticCodes.WrongKind,
                        $"{name.Name} is the name of an imported library, not a value. Use one of its exports with a dot, for example {name.Name}.name().",
                        name.Span);
                    return PineValueType.ErrorType;
                case PineSymbolKind.EnumMember:
                case PineSymbolKind.Field:
                    return symbol.Type ?? PineValueType.ErrorType;
            }
        }

        if (_builtins.FindValue(name.Name) is { } builtin)
        {
            if (!builtin.Versions.Contains(_version))
            {
                ReportVersionOnly(name.Name, builtin.Versions, name.Span);
                return PineValueType.ErrorType;
            }
            SetSymbol(name, BuiltinValueSymbol(builtin));
            return builtin.Type;
        }

        if (LookupFunctionSymbol(name.Name) is { } userFunction)
        {
            SetSymbol(name, userFunction);
            Report(PineDiagnosticCodes.WrongKind,
                $"{name.Name} is a function. Call it with round brackets after the name.",
                name.Span);
            return PineValueType.ErrorType;
        }

        if (_builtins.FindFunction(name.Name) is { } function)
        {
            if (!function.Versions.Contains(_version))
            {
                ReportVersionOnly(name.Name, function.Versions, name.Span);
                return PineValueType.ErrorType;
            }
            Report(PineDiagnosticCodes.WrongKind,
                $"{name.Name} is a function. Call it with round brackets after the name.",
                name.Span);
            return PineValueType.ErrorType;
        }

        if (IsKnownTypeName(name.Name))
        {
            Report(PineDiagnosticCodes.WrongKind,
                $"{name.Name} is a type, not a value.",
                name.Span);
            return PineValueType.ErrorType;
        }

        var below = FindDeclarationBelow(name.Name, name.Span.Start, wantFunction: false);
        if (below is not null)
        {
            Report(PineDiagnosticCodes.UnknownName,
                $"{name.Name} is used before it is declared on line {below.Value.Line}.",
                name.Span);
        }
        else
        {
            var candidates = _builtins.Variables.Keys.Concat(_builtins.Constants.Keys);
            Report(PineDiagnosticCodes.UnknownName,
                $"There is no variable called {name.Name}." + PineHints.For(name.Name, candidates),
                name.Span);
        }
        return PineValueType.ErrorType;
    }

    internal PineValueType BindMember(PineMemberExpression member)
    {
        string? full = DottedName(member);
        if (full is not null)
        {
            var rootSymbol = LookupSymbol(full.Split('.')[0]);
            if (rootSymbol is not null)
            {
                if (rootSymbol.Kind == PineSymbolKind.Enum)
                    return BindEnumMember(member, full, rootSymbol);
                if (rootSymbol.Kind == PineSymbolKind.Type)
                {
                    Report(PineDiagnosticCodes.WrongKind,
                        $"{full} is a type, not a value.",
                        member.Span);
                    return PineValueType.ErrorType;
                }
                if (rootSymbol.Kind == PineSymbolKind.Import)
                {
                    SetSymbol(member, rootSymbol);
                    return BindLibraryMember(member, full, rootSymbol);
                }
                if (rootSymbol.Kind is PineSymbolKind.Variable or PineSymbolKind.Parameter
                    or PineSymbolKind.LoopVariable or PineSymbolKind.Field or PineSymbolKind.EnumMember)
                {
                    if (_builtins.FindValue(full) is { } fullBuiltinValue)
                    {
                        if (!fullBuiltinValue.Versions.Contains(_version))
                        {
                            ReportVersionOnly(full, fullBuiltinValue.Versions, member.Span);
                            return PineValueType.ErrorType;
                        }
                        SetSymbol(member, BuiltinValueSymbol(fullBuiltinValue));
                        return fullBuiltinValue.Type;
                    }
                    var targetType = BindExpression(member.Target);
                    return MemberOnValue(member, targetType, member.Name);
                }
                if (rootSymbol.Kind == PineSymbolKind.Function)
                {
                    Report(PineDiagnosticCodes.WrongKind,
                        $"{full} is a function. Call it with round brackets after the name.",
                        member.Span);
                    return PineValueType.ErrorType;
                }
            }

            if (_builtins.FindValue(full) is { } builtinValue)
            {
                if (!builtinValue.Versions.Contains(_version))
                {
                    ReportVersionOnly(full, builtinValue.Versions, member.Span);
                    return PineValueType.ErrorType;
                }
                SetSymbol(member, BuiltinValueSymbol(builtinValue));
                return builtinValue.Type;
            }

            if (_builtins.FindValue(full.Split('.')[0]) is not null)
            {
                var targetType = BindExpression(member.Target);
                return MemberOnValue(member, targetType, member.Name);
            }
            if (_builtins.FindFunction(full) is { } builtinFunction)
            {
                if (!builtinFunction.Versions.Contains(_version))
                {
                    ReportVersionOnly(full, builtinFunction.Versions, member.Span);
                    return PineValueType.ErrorType;
                }
                Report(PineDiagnosticCodes.WrongKind,
                    $"{full} is a function. Call it with round brackets after the name.",
                    member.Span);
                return PineValueType.ErrorType;
            }
            if (IsKnownTypeName(full))
            {
                Report(PineDiagnosticCodes.WrongKind,
                    $"{full} is a type, not a value.",
                    member.Span);
                return PineValueType.ErrorType;
            }

            var below = FindDeclarationBelow(full, member.Span.Start, wantFunction: false);
            if (below is not null)
            {
                Report(PineDiagnosticCodes.UnknownName,
                    $"{full} is used before it is declared on line {below.Value.Line}.",
                    member.Span);
            }
            else
            {
                var candidates = _builtins.Variables.Keys.Concat(_builtins.Constants.Keys);
                Report(PineDiagnosticCodes.UnknownName,
                    $"There is no variable called {full}." + PineHints.For(full, candidates),
                    member.Span);
            }
            return PineValueType.ErrorType;
        }

        var target = BindExpression(member.Target);
        return MemberOnValue(member, target, member.Name);
    }

    private PineValueType BindEnumMember(PineMemberExpression member, string full, PineSymbol enumSymbol)
    {
        string memberName = member.Name;
        SetSymbol(member.Target, enumSymbol);
        var info = enumSymbol.Members.FirstOrDefault(m => m.Name == memberName);
        if (info is null)
        {
            var candidates = enumSymbol.Members.Select(m => m.Name);
            Report(PineDiagnosticCodes.UnknownMember,
                $"The enum {enumSymbol.Name} has no member called {memberName}." +
                PineHints.For(memberName, candidates),
                member.Span);
            return PineValueType.ErrorType;
        }
        var symbol = info.Symbol ?? new PineSymbol
        {
            Name = memberName,
            Kind = PineSymbolKind.EnumMember,
            Type = PineValueType.Enum(enumSymbol.EnumName ?? enumSymbol.Name, PineQualifier.Const),
            DeclarationSpan = info.NameSpan,
            DeclarationNode = member,
            EnumName = enumSymbol.EnumName ?? enumSymbol.Name,
        };
        info.Symbol = symbol;
        SetSymbol(member, symbol);
        return symbol.Type!;
    }

    internal PineValueType MemberOnValue(PineMemberExpression member, PineValueType targetType, string memberName)
    {
        if (targetType.Kind == PineTypeKind.Error) return PineValueType.ErrorType;
        if (targetType.Kind == PineTypeKind.Any) return PineValueType.AnyType;
        if (targetType.Kind == PineTypeKind.Na) return PineValueType.ErrorType;

        if (targetType.Kind == PineTypeKind.User)
        {
            var typeSymbol = FindUserType(targetType.Name);
            var field = typeSymbol?.Fields.FirstOrDefault(f => f.Name == memberName);
            if (field is not null)
            {
                var symbol = field.Symbol ?? new PineSymbol
                {
                    Name = field.Name,
                    Kind = PineSymbolKind.Field,
                    Type = field.Type,
                    DeclarationSpan = field.NameSpan,
                    DeclarationNode = member,
                    UserTypeName = targetType.Name,
                };
                field.Symbol = symbol;
                SetSymbol(member, symbol);
                return field.Type;
            }
            var candidates = FieldCandidates(typeSymbol, targetType);
            Report(PineDiagnosticCodes.UnknownMember,
                $"A {targetType.Name} has no field or method called {memberName}." +
                PineHints.For(memberName, candidates),
                member.Span);
            return PineValueType.ErrorType;
        }

        if (targetType.Kind == PineTypeKind.Reference && targetType.Name == "chart.point")
        {
            PineValueType? fieldType = memberName switch
            {
                "time" => PineValueType.Int(PineQualifier.Series),
                "index" => PineValueType.Int(PineQualifier.Series),
                "price" => PineValueType.Float(PineQualifier.Series),
                _ => null,
            };
            if (fieldType is not null) return fieldType;
        }

        var methodCandidates = CandidateMethodNames(targetType);
        string typeName = PineTypeWords.Name(targetType);
        Report(PineDiagnosticCodes.UnknownMember,
            $"{Article(typeName)} {typeName} has no field or method called {memberName}." +
            PineHints.For(memberName, methodCandidates),
            member.Span);
        return PineValueType.ErrorType;
    }

    private static string Article(string word) =>
        word.Length > 0 && "aeiou".Contains(char.ToLowerInvariant(word[0])) ? "An" : "A";

    private IEnumerable<string> FieldCandidates(PineSymbol? typeSymbol, PineValueType type)
    {
        var names = new List<string>();
        if (typeSymbol is not null) names.AddRange(typeSymbol.Fields.Select(f => f.Name));
        names.AddRange(CandidateMethodNames(type));
        return names;
    }

    internal IEnumerable<string> CandidateMethodNames(PineValueType type)
    {
        string? ns = MethodNamespace(type);
        if (ns is null) return Array.Empty<string>();
        return _builtins.Functions.Values
            .Where(f => f.Name.StartsWith(ns + ".", StringComparison.Ordinal) && f.Method)
            .Select(f => f.Name[(ns.Length + 1)..]);
    }

    internal static string? MethodNamespace(PineValueType type) => type.Kind switch
    {
        PineTypeKind.Array => "array",
        PineTypeKind.Matrix => "matrix",
        PineTypeKind.Map => "map",
        PineTypeKind.String => "str",
        PineTypeKind.Reference => type.Name switch
        {
            "line" => "line",
            "label" => "label",
            "box" => "box",
            "table" => "table",
            "linefill" => "linefill",
            "polyline" => "polyline",
            "chart.point" => "chart.point",
            _ => null,
        },
        _ => null,
    };

    private PineValueType BindHistory(PineHistoryExpression history)
    {
        var targetType = BindExpression(history.Target);
        BindExpression(history.Index);
        if (targetType.Kind is PineTypeKind.Error or PineTypeKind.Any) return targetType;

        if (_version == 6)
        {
            if (IsFixedValue(history.Target))
            {
                Report(PineDiagnosticCodes.HistoryOnConstant,
                    "The history operator (square brackets) needs a value that changes from bar to bar, not a fixed value.",
                    history.Span);
            }
            else if (IsUserFieldAccess(history.Target))
            {
                Report(PineDiagnosticCodes.HistoryOnField,
                    "In version 6, the history operator (square brackets) cannot go directly on a field. Put the object and its square brackets inside round brackets, then the field name.",
                    history.Span);
            }
        }

        if (targetType.Kind == PineTypeKind.Map)
        {
            Report(PineDiagnosticCodes.HistoryOnCollection,
                "The history operator (square brackets) cannot be used on a map.",
                history.Span);
        }
        else if (targetType.Kind == PineTypeKind.Matrix)
        {
            Report(PineDiagnosticCodes.HistoryOnCollection,
                "The history operator (square brackets) cannot be used on a matrix.",
                history.Span);
        }

        if (targetType.Kind == PineTypeKind.Na) return targetType;
        return PineValueType.With(targetType, PineQualifier.Series);
    }

    private bool IsFixedValue(PineExpression expression)
    {
        if (expression is PineLiteralExpression) return true;
        if (expression is PineNameExpression n && n.Name == "na") return true;
        string? dotted = DottedName(expression);
        if (dotted is null) return false;
        var constant = _builtins.FindConstant(dotted);
        return constant is not null && constant.Type.Qualifier == PineQualifier.Const;
    }

    private bool IsUserFieldAccess(PineExpression expression)
    {
        if (expression is not PineMemberExpression member) return false;
        if (_symbols.TryGetValue(member, out var symbol) && symbol.Kind == PineSymbolKind.Field)
            return true;
        var targetType = GetType(member.Target);
        return targetType.Kind == PineTypeKind.User;
    }

    private PineValueType BindUnary(PineUnaryExpression unary)
    {
        var operandType = BindExpression(unary.Operand);
        if (unary.Operator == "not")
        {
            if (_version == 6)
            {
                if (operandType.Kind is not (PineTypeKind.Error or PineTypeKind.Any or PineTypeKind.Bool))
                    ReportNeedsBool(unary.Operand, operandType);
                return PineValueType.Bool(operandType.Qualifier ?? PineQualifier.Series);
            }
            if (operandType.Kind is PineTypeKind.Bool or PineTypeKind.Int or PineTypeKind.Float
                or PineTypeKind.Na or PineTypeKind.Error or PineTypeKind.Any)
                return PineValueType.Bool(operandType.Qualifier ?? PineQualifier.Series);
            ReportOperatorUnary(unary, operandType);
            return PineValueType.ErrorType;
        }

        if (operandType.Kind is PineTypeKind.Int or PineTypeKind.Float)
            return PineValueType.With(operandType, operandType.Qualifier ?? PineQualifier.Const);
        if (operandType.Kind == PineTypeKind.Na) return PineValueType.NaType;
        if (operandType.Kind is PineTypeKind.Error or PineTypeKind.Any) return operandType;
        ReportOperatorUnary(unary, operandType);
        return PineValueType.ErrorType;
    }

    private void ReportOperatorUnary(PineUnaryExpression unary, PineValueType operandType)
    {
        Report(PineDiagnosticCodes.OperatorTypes,
            $"The {PineTypeWords.OperatorWords(unary.Operator)} cannot be used on {PineTypeWords.Describe(operandType)}.",
            unary.Span);
    }

    private PineValueType BindBinary(PineBinaryExpression binary)
    {
        var leftType = BindExpression(binary.Left);
        var rightType = BindExpression(binary.Right);
        string op = binary.Operator;

        if (op is "and" or "or")
        {
            if (_version == 6)
            {
                if (leftType.Kind is not (PineTypeKind.Bool or PineTypeKind.Error or PineTypeKind.Any))
                    ReportNeedsBool(binary.Left, leftType);
                if (rightType.Kind is not (PineTypeKind.Bool or PineTypeKind.Error or PineTypeKind.Any))
                    ReportNeedsBool(binary.Right, rightType);
                return PineValueType.Bool(Strongest(leftType.Qualifier ?? PineQualifier.Const,
                    rightType.Qualifier ?? PineQualifier.Const));
            }
            if (IsBoolLike(leftType) && IsBoolLike(rightType))
                return PineValueType.Bool(Strongest(leftType.Qualifier ?? PineQualifier.Const,
                    rightType.Qualifier ?? PineQualifier.Const));
            ReportOperatorBinary(binary, leftType, rightType);
            return PineValueType.ErrorType;
        }

        if (leftType.Kind is PineTypeKind.Error or PineTypeKind.Any) return leftType;
        if (rightType.Kind is PineTypeKind.Error or PineTypeKind.Any) return rightType;

        if (op is "==" or "!=" or "<" or ">" or "<=" or ">=")
        {
            if (!Comparable(leftType, rightType))
            {
                ReportOperatorBinary(binary, leftType, rightType);
                return PineValueType.ErrorType;
            }
            return PineValueType.Bool(Strongest(leftType.Qualifier ?? PineQualifier.Const,
                rightType.Qualifier ?? PineQualifier.Const));
        }

        if (op == "+" && leftType.Kind == PineTypeKind.String && rightType.Kind == PineTypeKind.String)
            return PineValueType.String(Strongest(leftType.Qualifier ?? PineQualifier.Const,
                rightType.Qualifier ?? PineQualifier.Const));

        if (op is "+" or "-" && IsDisplayType(leftType) && IsDisplayType(rightType))
            return PineValueType.Unique("plot_display",
                Strongest(leftType.Qualifier ?? PineQualifier.Const, rightType.Qualifier ?? PineQualifier.Const));

        if (!IsArithmeticOperand(leftType) || !IsArithmeticOperand(rightType))
        {
            ReportOperatorBinary(binary, leftType, rightType);
            return PineValueType.ErrorType;
        }

        if (leftType.Kind == PineTypeKind.Na && rightType.Kind == PineTypeKind.Na)
            return PineValueType.NaType;
        var qualifier = Strongest(leftType.Qualifier ?? PineQualifier.Const,
            rightType.Qualifier ?? PineQualifier.Const);
        if (leftType.Kind == PineTypeKind.Na)
            return PineValueType.With(rightType, qualifier);
        if (rightType.Kind == PineTypeKind.Na)
            return PineValueType.With(leftType, qualifier);

        bool leftFloat = leftType.Kind == PineTypeKind.Float;
        bool rightFloat = rightType.Kind == PineTypeKind.Float;
        // int / int stays int in both versions, whatever the qualifier: TradingView accepts
        // int x = 5 / 2 and int u = bar_index / 2 (checked 2026-12-21). v6 only changed the value.
        if (leftFloat || rightFloat) return PineValueType.Float(qualifier);
        return PineValueType.Int(qualifier);
    }

    private static bool IsDisplayType(PineValueType type) =>
        type.Kind == PineTypeKind.Unique && type.Name is "plot_display" or "plot_simple_display";

    private static bool IsBoolLike(PineValueType type) =>
        type.Kind is PineTypeKind.Bool or PineTypeKind.Int or PineTypeKind.Float or PineTypeKind.Na;

    private static bool IsArithmeticOperand(PineValueType type) =>
        type.Kind is PineTypeKind.Int or PineTypeKind.Float or PineTypeKind.Na;

    private static bool Comparable(PineValueType a, PineValueType b)
    {
        if (a.Kind == PineTypeKind.Na || b.Kind == PineTypeKind.Na) return true;
        if (a.IsNumeric && b.IsNumeric) return true;
        if (a.Kind == PineTypeKind.AnyEnum && b.Kind is PineTypeKind.Enum or PineTypeKind.AnyEnum) return true;
        if (b.Kind == PineTypeKind.AnyEnum && a.Kind is PineTypeKind.Enum or PineTypeKind.AnyEnum) return true;
        if (a.Kind != b.Kind) return false;
        return a.Kind switch
        {
            PineTypeKind.String or PineTypeKind.Bool or PineTypeKind.Color => true,
            PineTypeKind.Reference or PineTypeKind.User or PineTypeKind.Enum or PineTypeKind.Unique =>
                a.Name == b.Name,
            PineTypeKind.Array or PineTypeKind.Matrix or PineTypeKind.Map =>
                a.Name == b.Name && a.Arguments.Count == b.Arguments.Count,
            PineTypeKind.AnyEnum => true,
            _ => a.Kind is not (PineTypeKind.Tuple or PineTypeKind.Void),
        };
    }

    private void ReportOperatorBinary(PineBinaryExpression binary, PineValueType left, PineValueType right)
    {
        Report(PineDiagnosticCodes.OperatorTypes,
            $"The {PineTypeWords.OperatorWords(binary.Operator)} cannot be used between " +
            $"{PineTypeWords.Describe(left)} and {PineTypeWords.Describe(right)}.",
            binary.Span);
    }

    private PineValueType BindTernary(PineTernaryExpression ternary)
    {
        var condType = BindExpression(ternary.Condition);
        CheckCondition(ternary.Condition, condType);
        var trueType = BindExpression(ternary.WhenTrue);
        var falseType = BindExpression(ternary.WhenFalse);
        var result = JoinBranches(
            new[] { (trueType, ternary.WhenTrue.Span), (falseType, ternary.WhenFalse.Span) }, reportErrors: true);
        if (result.Kind is PineTypeKind.Error or PineTypeKind.Void) return result;
        if (condType.Qualifier is { } condQualifier)
        {
            var qualifier = result.Qualifier is { } resultQualifier
                ? Strongest(resultQualifier, condQualifier)
                : condQualifier;
            if (qualifier != result.Qualifier) result = PineValueType.With(result, qualifier);
        }
        return result;
    }

    internal void CheckCondition(PineExpression condition, PineValueType type)
    {
        if (_version != 6) return;
        if (type.Kind is PineTypeKind.Bool or PineTypeKind.Error or PineTypeKind.Any) return;
        ReportNeedsBool(condition, type);
    }

    private void ReportNeedsBool(PineExpression operand, PineValueType type)
    {
        Report(PineDiagnosticCodes.NeedsBool,
            $"This needs true or false, but it is {PineTypeWords.Describe(type)}. In version 6, numbers are not true or false by themselves; compare it, for example with not equal to (!=) zero.",
            operand.Span);
    }

    internal PineValueType JoinBranches(
        IReadOnlyList<(PineValueType Type, SourceSpan Span)> branches, bool reportErrors)
    {
        if (branches.Count == 0) return PineValueType.VoidType;
        var firstType = branches[0].Type;
        var accumulator = firstType;
        foreach (var (type, span) in branches.Skip(1))
        {
            var joined = JoinTypes(accumulator, type);
            if (joined is null)
            {
                if (reportErrors)
                {
                    Report(PineDiagnosticCodes.BranchTypes,
                        $"One branch gives {PineTypeWords.Describe(firstType)}, and another gives {PineTypeWords.Describe(type)}.",
                        span);
                    return PineValueType.ErrorType;
                }
                return PineValueType.VoidType;
            }
            accumulator = joined;
        }
        return accumulator;
    }

    internal static PineValueType? JoinTypes(PineValueType a, PineValueType b)
    {
        if (a.Kind == PineTypeKind.Error || b.Kind == PineTypeKind.Error) return PineValueType.ErrorType;
        if (a.Kind == PineTypeKind.Any || b.Kind == PineTypeKind.Any) return PineValueType.AnyType;
        if (a.Kind == PineTypeKind.Na && b.Kind == PineTypeKind.Na) return PineValueType.NaType;
        if (a.Kind == PineTypeKind.Na) return PineValueType.With(b, Strongest(b.Qualifier ?? PineQualifier.Const, a.Qualifier ?? PineQualifier.Const));
        if (b.Kind == PineTypeKind.Na) return PineValueType.With(a, Strongest(a.Qualifier ?? PineQualifier.Const, b.Qualifier ?? PineQualifier.Const));
        if (a.Kind == PineTypeKind.Void || b.Kind == PineTypeKind.Void)
            return a.Kind == b.Kind ? PineValueType.VoidType : null;

        var qualifier = Strongest(a.Qualifier ?? PineQualifier.Const, b.Qualifier ?? PineQualifier.Const);
        if (a.IsNumeric && b.IsNumeric)
        {
            var kind = a.Kind == PineTypeKind.Float || b.Kind == PineTypeKind.Float
                ? PineTypeKind.Float
                : PineTypeKind.Int;
            return PineValueType.Primitive(kind, qualifier);
        }
        // `show ? display.all : display.data_window`: a simple display fits where any display does.
        if (IsDisplayType(a) && IsDisplayType(b) && a.Name != b.Name)
            return PineValueType.With(a.Name == "plot_display" ? a : b, qualifier);
        if (a.Kind != b.Kind || a.Name != b.Name) return null;
        if (a.Kind is PineTypeKind.Array or PineTypeKind.Matrix)
        {
            var element = JoinTypes(a.ElementType, b.ElementType);
            return element is null ? null : PineValueType.With(a, qualifier);
        }
        if (a.Kind == PineTypeKind.Map)
        {
            var key = JoinTypes(a.KeyType, b.KeyType);
            var value = JoinTypes(a.ValueType, b.ValueType);
            if (key is null || value is null) return null;
            return PineValueType.Map(key, value, qualifier);
        }
        if (a.Kind == PineTypeKind.Tuple)
        {
            if (a.Arguments.Count != b.Arguments.Count) return null;
            var items = new List<PineValueType>();
            for (int i = 0; i < a.Arguments.Count; i++)
            {
                var item = JoinTypes(a.Arguments[i], b.Arguments[i]);
                if (item is null) return null;
                items.Add(item);
            }
            return PineValueType.Tuple(items);
        }
        return PineValueType.With(a, qualifier);
    }

    private PineValueType BindTuple(PineTupleExpression tuple)
    {
        var items = new List<PineValueType>();
        var qualifier = PineQualifier.Const;
        foreach (var item in tuple.Items)
        {
            var type = BindExpression(item);
            items.Add(type);
            qualifier = Strongest(qualifier, type.Qualifier ?? PineQualifier.Const);
        }
        return PineValueType.Tuple(items, qualifier);
    }

    private PineValueType BindIf(PineIfExpression ifExpr, bool valueContext)
    {
        var condType = BindExpression(ifExpr.Condition);
        CheckCondition(ifExpr.Condition, condType);
        var branches = new List<(PineValueType, SourceSpan)>();
        branches.Add(BindBranch(ifExpr.Then));
        foreach (var elif in ifExpr.ElseIfs)
        {
            var elifCond = BindExpression(elif.Condition);
            CheckCondition(elif.Condition, elifCond);
            branches.Add(BindBranch(elif.Body));
        }
        if (ifExpr.Else is not null)
        {
            branches.Add(BindBranch(ifExpr.Else));
        }
        else
        {
            branches.Add((PineValueType.NaType, ifExpr.Span));
        }
        return JoinBranches(branches, reportErrors: valueContext);
    }

    private (PineValueType Type, SourceSpan Span) BindBranch(PineStatement body)
    {
        PushScope();
        _blockDepth++;
        try
        {
            var result = BindStatements(body, topLevel: false, captureLastValue: true);
            return result;
        }
        finally
        {
            _blockDepth--;
            PopScope();
        }
    }

    private PineValueType BindSwitch(PineSwitchExpression switchExpr, bool valueContext)
    {
        if (switchExpr.Subject is not null) BindExpression(switchExpr.Subject);
        var branches = new List<(PineValueType, SourceSpan)>();
        foreach (var c in switchExpr.Cases)
        {
            if (c.Pattern is not null) BindExpression(c.Pattern);
            branches.Add(BindBranch(c.Body));
        }
        if (switchExpr.Default is not null)
            branches.Add(BindBranch(switchExpr.Default.Body));
        else
            branches.Add((PineValueType.NaType, switchExpr.Span));
        return JoinBranches(branches, reportErrors: valueContext);
    }

    private PineValueType BindForTo(PineForToExpression forTo)
    {
        BindExpression(forTo.From);
        BindExpression(forTo.To);
        if (forTo.By is not null) BindExpression(forTo.By);
        PushScope();
        _blockDepth++;
        _loopDepth++;
        try
        {
            var symbol = new PineSymbol
            {
                Name = forTo.Iterator,
                Kind = PineSymbolKind.LoopVariable,
                Type = PineValueType.Int(PineQualifier.Series),
                DeclarationSpan = forTo.Span,
                DeclarationNode = forTo,
            };
            Declare(CurrentScope, forTo.Iterator, symbol, forTo.Span);
            SetDeclarationSymbols(forTo, new[] { symbol });
            var result = BindStatements(forTo.Body, topLevel: false, captureLastValue: true);
            return result.Type;
        }
        finally
        {
            _loopDepth--;
            _blockDepth--;
            PopScope();
        }
    }

    private PineValueType BindForIn(PineForInExpression forIn)
    {
        var collectionType = BindExpression(forIn.Collection);
        var variableTypes = ForInVariableTypes(collectionType, forIn.Variables.Count);
        PushScope();
        _blockDepth++;
        _loopDepth++;
        try
        {
            var forInSymbols = new List<PineSymbol>();
            for (int i = 0; i < forIn.Variables.Count; i++)
            {
                var symbol = new PineSymbol
                {
                    Name = forIn.Variables[i],
                    Kind = PineSymbolKind.LoopVariable,
                    Type = i < variableTypes.Count ? variableTypes[i] : PineValueType.ErrorType,
                    DeclarationSpan = forIn.Span,
                    DeclarationNode = forIn,
                };
                forInSymbols.Add(Declare(CurrentScope, forIn.Variables[i], symbol, forIn.Span));
            }
            SetDeclarationSymbols(forIn, forInSymbols);
            var result = BindStatements(forIn.Body, topLevel: false, captureLastValue: true);
            return result.Type;
        }
        finally
        {
            _loopDepth--;
            _blockDepth--;
            PopScope();
        }
    }

    private static IReadOnlyList<PineValueType> ForInVariableTypes(PineValueType collection, int count)
    {
        var result = new List<PineValueType>();
        if (collection.Kind == PineTypeKind.Error) return result;
        if (collection.Kind == PineTypeKind.Any)
        {
            for (int i = 0; i < count; i++) result.Add(PineValueType.AnyType);
            return result;
        }
        if (collection.Kind == PineTypeKind.Array)
        {
            var element = PineValueType.With(collection.ElementType, PineQualifier.Series);
            if (count >= 2)
            {
                result.Add(PineValueType.Int(PineQualifier.Series));
                result.Add(element);
            }
            else
            {
                result.Add(element);
            }
            return result;
        }
        if (collection.Kind == PineTypeKind.Map)
        {
            if (count >= 2)
            {
                result.Add(PineValueType.With(collection.KeyType, PineQualifier.Series));
                result.Add(PineValueType.With(collection.ValueType, PineQualifier.Series));
            }
            else
            {
                result.Add(PineValueType.With(collection.KeyType, PineQualifier.Series));
            }
            return result;
        }
        return result;
    }

    private PineValueType BindWhile(PineWhileExpression whileExpr)
    {
        var condType = BindExpression(whileExpr.Condition);
        CheckCondition(whileExpr.Condition, condType);
        PushScope();
        _blockDepth++;
        _loopDepth++;
        try
        {
            var result = BindStatements(whileExpr.Body, topLevel: false, captureLastValue: true);
            return result.Type;
        }
        finally
        {
            _loopDepth--;
            _blockDepth--;
            PopScope();
        }
    }
}
