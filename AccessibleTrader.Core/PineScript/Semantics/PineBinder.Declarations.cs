using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Semantics;

public sealed partial class PineBinder
{
    internal (PineValueType Type, SourceSpan Span) BindStatements(
        IReadOnlyList<PineStatement> statements, bool topLevel, bool captureLastValue = false)
    {
        PineValueType lastType = PineValueType.VoidType;
        SourceSpan lastSpan = statements.Count > 0 ? statements[^1].Span : SourceSpan.EmptyAt(0, 1, 1);
        for (int i = 0; i < statements.Count; i++)
        {
            bool isLast = captureLastValue && i == statements.Count - 1;
            if (topLevel && _functionDepth == 0) _currentTopStatement = statements[i];
            var result = BindStatement(statements[i], topLevel, isLast);
            if (isLast)
            {
                lastType = result.Type;
                lastSpan = result.Span;
            }
        }
        return (lastType, lastSpan);
    }

    internal (PineValueType Type, SourceSpan Span) BindStatements(
        PineStatement body, bool topLevel, bool captureLastValue = false)
    {
        if (body is PineBlockStatement block)
            return BindStatements(block.Statements, topLevel, captureLastValue);
        return BindStatements(new[] { body }, topLevel, captureLastValue);
    }

    private (PineValueType Type, SourceSpan Span) BindStatement(
        PineStatement statement, bool topLevel, bool captureValue)
    {
        switch (statement)
        {
            case PineVariableDeclaration decl:
            {
                var declaredType = BindVariableDeclaration(decl);
                return (declaredType, decl.Span);
            }
            case PineTupleDeclaration tuple:
                BindTupleDeclaration(tuple);
                return (PineValueType.VoidType, tuple.Span);
            case PineReassignment reassign:
            {
                var type = BindReassignment(reassign);
                return (type, reassign.Span);
            }
            case PineCompoundAssignment compound:
            {
                var type = BindCompoundAssignment(compound);
                return (type, compound.Span);
            }
            case PineExpressionStatement exprStmt:
            {
                var type = BindExpression(exprStmt.Expression, valueContext: false);
                return (type, exprStmt.Expression.Span);
            }
            case PineBlockStatement block:
            {
                PushScope();
                try
                {
                    return BindStatements(block.Statements, topLevel: false, captureValue);
                }
                finally
                {
                    PopScope();
                }
            }
            case PineFunctionDeclaration func:
                BindFunctionDeclaration(func, topLevel);
                return (PineValueType.VoidType, func.Span);
            case PineTypeDeclaration typeDecl:
                BindTypeDeclaration(typeDecl, topLevel);
                return (PineValueType.VoidType, typeDecl.Span);
            case PineEnumDeclaration enumDecl:
                BindEnumDeclaration(enumDecl, topLevel);
                return (PineValueType.VoidType, enumDecl.Span);
            case PineImportStatement import:
                BindImport(import);
                return (PineValueType.VoidType, import.Span);
            case PineBreakStatement breakStmt:
                if (_loopDepth == 0)
                    Report(PineDiagnosticCodes.LoopOnly,
                        "The break statement can only be used inside a loop.", breakStmt.Span);
                return (PineValueType.VoidType, breakStmt.Span);
            case PineContinueStatement continueStmt:
                if (_loopDepth == 0)
                    Report(PineDiagnosticCodes.LoopOnly,
                        "The continue statement can only be used inside a loop.", continueStmt.Span);
                return (PineValueType.VoidType, continueStmt.Span);
            default:
                return (PineValueType.VoidType, statement.Span);
        }
    }

    private PineValueType BindVariableDeclaration(PineVariableDeclaration decl)
    {
        PineValueType? declared = null;
        if (decl.Type is not null)
        {
            declared = ResolveTypeRef(decl.Type);
            if (declared.Kind == PineTypeKind.Error) declared = null;
        }

        var valueType = BindExpression(decl.Value);
        PineValueType variableType;

        if (declared is not null)
        {
            if (valueType.Kind == PineTypeKind.Tuple)
            {
                ReportTupleAsOneValue(decl.Value, valueType);
                variableType = PineValueType.ErrorType;
            }
            else if (valueType.Kind is not (PineTypeKind.Error or PineTypeKind.Any))
            {
                if (!TypeFits(valueType, declared, out var failure))
                {
                    if (failure == TypeFailure.BoolNa)
                    {
                        Report(PineDiagnosticCodes.BoolNotNa,
                            "In version 6, a true or false value cannot be na, meaning no value.",
                            decl.Value.Span);
                    }
                    else
                    {
                        Report(PineDiagnosticCodes.ValueType,
                            $"{decl.Name} holds {PineTypeWords.Describe(declared)}, so it cannot be given {PineTypeWords.Describe(valueType)}.",
                            decl.Value.Span);
                    }
                }
                variableType = DeclaredVariableType(declared, valueType, decl.Name, decl.Mode);
            }
            else
            {
                variableType = DeclaredVariableType(declared, valueType, decl.Name, decl.Mode);
            }
        }
        else
        {
            if (valueType.Kind == PineTypeKind.Na)
            {
                Report(PineDiagnosticCodes.NaNeedsType,
                    $"{decl.Name} is set to na, meaning no value, so it needs a type written before its name, for example float.",
                    decl.NameSpan);
                variableType = PineValueType.ErrorType;
            }
            else if (valueType.Kind == PineTypeKind.Tuple)
            {
                ReportTupleAsOneValue(decl.Value, valueType);
                variableType = PineValueType.ErrorType;
            }
            else if (valueType.Kind == PineTypeKind.Void)
            {
                variableType = PineValueType.ErrorType;
            }
            else
            {
                variableType = ApplyVariableQualifier(valueType, decl.Name, decl.Mode);
            }
        }

        var symbol = new PineSymbol
        {
            Name = decl.Name,
            Kind = PineSymbolKind.Variable,
            Type = variableType,
            DeclarationSpan = decl.NameSpan,
            DeclarationNode = decl,
            IsGlobal = CurrentScope == _global,
        };
        var declaredSymbol = Declare(CurrentScope, decl.Name, symbol, decl.NameSpan);
        SetSymbol(decl, declaredSymbol);
        return declaredSymbol.Type ?? variableType;
    }

    private PineValueType DeclaredVariableType(PineValueType declared, PineValueType valueType,
        string name, PineDeclarationMode mode)
    {
        var qualifier = declared.Qualifier ?? valueType.Qualifier;
        var type = PineValueType.With(declared, qualifier);
        return ApplyVariableQualifier(type, name, mode);
    }

    private PineValueType ApplyVariableQualifier(PineValueType type, string name, PineDeclarationMode mode)
    {
        bool everAssigned = _everAssigned.Contains(name);
        bool promote = everAssigned && (_version == 6 || mode != PineDeclarationMode.None);
        if (!promote) return type;
        if (type.Qualifier is null) return type;
        return PineValueType.With(type, PineQualifier.Series);
    }

    private void ReportTupleAsOneValue(PineExpression value, PineValueType tupleType)
    {
        string fname = ValueFunctionName(value);
        int n = tupleType.Arguments.Count;
        Report(PineDiagnosticCodes.TupleMismatch,
            $"{fname} gives {n} values, so it needs {n} names inside square brackets, separated by commas.",
            value.Span);
    }

    private static string ValueFunctionName(PineExpression value) =>
        value is PineCallExpression call ? DottedName(call.Callee) ?? "This value" : "This value";

    private void BindTupleDeclaration(PineTupleDeclaration tuple)
    {
        var valueType = BindExpression(tuple.Value);
        var types = new List<PineValueType>();
        int nameCount = tuple.Names.Count;

        if (valueType.Kind == PineTypeKind.Error)
        {
            for (int i = 0; i < nameCount; i++) types.Add(PineValueType.ErrorType);
        }
        else if (valueType.Kind == PineTypeKind.Any)
        {
            for (int i = 0; i < nameCount; i++) types.Add(PineValueType.AnyType);
        }
        else if (valueType.Kind == PineTypeKind.Tuple)
        {
            int valueCount = valueType.Arguments.Count;
            if (valueCount != nameCount)
            {
                Report(PineDiagnosticCodes.TupleMismatch,
                    $"{ValueFunctionName(tuple.Value)} gives {valueCount} values, but {nameCount} names are given.",
                    tuple.Value.Span);
                for (int i = 0; i < nameCount; i++) types.Add(PineValueType.ErrorType);
            }
            else
            {
                for (int i = 0; i < nameCount; i++) types.Add(valueType.Arguments[i]);
            }
        }
        else if (valueType.Kind == PineTypeKind.Void)
        {
            for (int i = 0; i < nameCount; i++) types.Add(PineValueType.ErrorType);
        }
        else if (valueType.Kind == PineTypeKind.Na)
        {
            Report(PineDiagnosticCodes.TupleMismatch,
                $"{ValueFunctionName(tuple.Value)} gives 1 value, but {nameCount} names are given.",
                tuple.Value.Span);
            for (int i = 0; i < nameCount; i++) types.Add(PineValueType.ErrorType);
        }
        else
        {
            Report(PineDiagnosticCodes.TupleMismatch,
                $"{ValueFunctionName(tuple.Value)} gives 1 value, but {nameCount} names are given.",
                tuple.Value.Span);
            for (int i = 0; i < nameCount; i++) types.Add(PineValueType.ErrorType);
        }

        PineSymbol? first = null;
        var tupleSymbols = new List<PineSymbol>();
        for (int i = 0; i < nameCount; i++)
        {
            var span = i < tuple.NameSpans.Count ? tuple.NameSpans[i] : tuple.Span;
            var symbol = new PineSymbol
            {
                Name = tuple.Names[i],
                Kind = PineSymbolKind.Variable,
                Type = ApplyVariableQualifier(types[i], tuple.Names[i], PineDeclarationMode.None),
                DeclarationSpan = span,
                DeclarationNode = tuple,
                IsGlobal = CurrentScope == _global,
            };
            // `_` is a placeholder and may be repeated in one tuple ([a, _, _] = f(), as
            // TradingView's ta library does): a repeat gets its own slot, not a name.
            bool repeatedPlaceholder = tuple.Names[i] == "_" &&
                CurrentScope.Symbols.TryGetValue("_", out var earlier) && ReferenceEquals(earlier.DeclarationNode, tuple);
            var declared = repeatedPlaceholder ? symbol : Declare(CurrentScope, tuple.Names[i], symbol, span);
            tupleSymbols.Add(declared);
            first ??= declared;
        }
        SetDeclarationSymbols(tuple, tupleSymbols);
        if (first is not null) SetSymbol(tuple, first);
    }

    private PineValueType BindReassignment(PineReassignment reassign)
    {
        var targetInfo = BindAssignmentTarget(reassign.Target);
        var valueType = BindExpression(reassign.Value);
        CheckAssignedValue(reassign.Value, valueType, targetInfo);
        return targetInfo.Type;
    }

    private PineValueType BindCompoundAssignment(PineCompoundAssignment compound)
    {
        var targetInfo = BindAssignmentTarget(compound.Target);
        var valueType = BindExpression(compound.Value);
        if (targetInfo.Type.Kind == PineTypeKind.Error) return targetInfo.Type;
        if (valueType.Kind is PineTypeKind.Error or PineTypeKind.Any) return targetInfo.Type;
        if (valueType.Kind == PineTypeKind.Void)
        {
            CheckAssignedValue(compound.Value, valueType, targetInfo);
            return targetInfo.Type;
        }
        string baseOp = compound.Operator.Length > 1
            ? compound.Operator[..1]
            : compound.Operator;
        var resultType = ApplyCompoundOperator(baseOp, compound.Operator,
            targetInfo.Type, valueType, compound.Span);
        if (resultType.Kind == PineTypeKind.Error) return targetInfo.Type;
        CheckAssignedValue(compound.Value, resultType, targetInfo);
        return targetInfo.Type;
    }

    private PineValueType ApplyCompoundOperator(string baseOp, string operatorText,
        PineValueType leftType, PineValueType rightType, SourceSpan span)
    {
        if (leftType.Kind is PineTypeKind.Error or PineTypeKind.Any) return leftType;
        if (rightType.Kind is PineTypeKind.Error or PineTypeKind.Any) return rightType;
        if (baseOp == "+" && leftType.Kind == PineTypeKind.String && rightType.Kind == PineTypeKind.String)
            return PineValueType.String(Strongest(leftType.Qualifier ?? PineQualifier.Const,
                rightType.Qualifier ?? PineQualifier.Const));
        bool leftOk = leftType.Kind is PineTypeKind.Int or PineTypeKind.Float or PineTypeKind.Na;
        bool rightOk = rightType.Kind is PineTypeKind.Int or PineTypeKind.Float or PineTypeKind.Na;
        if (!leftOk || !rightOk)
        {
            Report(PineDiagnosticCodes.OperatorTypes,
                $"The {PineTypeWords.OperatorWords(operatorText)} cannot be used between " +
                $"{PineTypeWords.Describe(leftType)} and {PineTypeWords.Describe(rightType)}.",
                span);
            return PineValueType.ErrorType;
        }
        if (leftType.Kind == PineTypeKind.Na && rightType.Kind == PineTypeKind.Na)
            return PineValueType.NaType;
        var qualifier = Strongest(leftType.Qualifier ?? PineQualifier.Const,
            rightType.Qualifier ?? PineQualifier.Const);
        if (leftType.Kind == PineTypeKind.Na) return PineValueType.With(rightType, qualifier);
        if (rightType.Kind == PineTypeKind.Na) return PineValueType.With(leftType, qualifier);
        bool leftFloat = leftType.Kind == PineTypeKind.Float;
        bool rightFloat = rightType.Kind == PineTypeKind.Float;
        // int / int stays int in both versions, whatever the qualifier: TradingView accepts
        // int x = 5 / 2 and int u = bar_index / 2 (checked 2026-12-21). v6 only changed the value.
        if (leftFloat || rightFloat) return PineValueType.Float(qualifier);
        return PineValueType.Int(qualifier);
    }

    private sealed record AssignmentTarget(PineValueType Type, string Name, bool Builtin);

    private AssignmentTarget BindAssignmentTarget(PineExpression target)
    {
        if (target is PineNameExpression nameExpr)
        {
            var symbol = LookupSymbol(nameExpr.Name);
            if (symbol is not null)
            {
                if (symbol.Kind is PineSymbolKind.Variable or PineSymbolKind.Parameter
                    or PineSymbolKind.LoopVariable)
                {
                    SetSymbol(nameExpr, symbol);
                    var type = symbol.Type ?? PineValueType.ErrorType;
                    SetType(nameExpr, type);
                    if (symbol.IsGlobal && _functionDepth == 0) _reassignedGlobals.Add(symbol);
                    if (symbol.IsGlobal && _functionDepth > 0)
                    {
                        Report(PineDiagnosticCodes.GlobalChangedInFunction,
                            $"A function cannot change the global variable {nameExpr.Name}. Return the new value instead.",
                            nameExpr.Span);
                    }
                    return new AssignmentTarget(type, nameExpr.Name, false);
                }
                Report(PineDiagnosticCodes.NotDeclared,
                    $"{nameExpr.Name} must be declared with the equals sign before the colon-equals sign (:=) can change it.",
                    nameExpr.Span);
                SetType(nameExpr, PineValueType.ErrorType);
                return new AssignmentTarget(PineValueType.ErrorType, nameExpr.Name, false);
            }

            if (_builtins.FindValue(nameExpr.Name) is { } builtin)
            {
                if (!builtin.Versions.Contains(_version))
                {
                    ReportVersionOnly(nameExpr.Name, builtin.Versions, nameExpr.Span);
                    SetType(nameExpr, PineValueType.ErrorType);
                    return new AssignmentTarget(PineValueType.ErrorType, nameExpr.Name, true);
                }
                Report(PineDiagnosticCodes.ReadOnly,
                    $"{nameExpr.Name} is built in and cannot be changed.",
                    nameExpr.Span);
                SetSymbol(nameExpr, BuiltinValueSymbol(builtin));
                SetType(nameExpr, builtin.Type);
                return new AssignmentTarget(builtin.Type, nameExpr.Name, true);
            }
            if (_builtins.FindFunction(nameExpr.Name) is { } func)
            {
                if (!func.Versions.Contains(_version))
                    ReportVersionOnly(nameExpr.Name, func.Versions, nameExpr.Span);
                else
                    Report(PineDiagnosticCodes.ReadOnly,
                        $"{nameExpr.Name} is built in and cannot be changed.",
                        nameExpr.Span);
                SetType(nameExpr, PineValueType.ErrorType);
                return new AssignmentTarget(PineValueType.ErrorType, nameExpr.Name, true);
            }
            Report(PineDiagnosticCodes.NotDeclared,
                $"{nameExpr.Name} must be declared with the equals sign before the colon-equals sign (:=) can change it.",
                nameExpr.Span);
            SetType(nameExpr, PineValueType.ErrorType);
            return new AssignmentTarget(PineValueType.ErrorType, nameExpr.Name, false);
        }

        var targetType = BindExpression(target, valueContext: false);
        string targetName = target is PineMemberExpression member ? member.Name : "This value";
        return new AssignmentTarget(targetType, targetName, false);
    }

    private void CheckAssignedValue(PineExpression valueExpr, PineValueType valueType, AssignmentTarget target)
    {
        if (target.Type.Kind == PineTypeKind.Error || target.Builtin) return;
        if (valueType.Kind is PineTypeKind.Error or PineTypeKind.Any) return;
        if (valueType.Kind == PineTypeKind.Tuple)
        {
            ReportTupleAsOneValue(valueExpr, valueType);
            return;
        }
        if (valueType.Kind == PineTypeKind.Void)
        {
            ReportNoValue(valueExpr);
            return;
        }
        var expected = PineValueType.With(target.Type, null);
        if (!TypeFits(valueType, expected, out var failure))
        {
            if (failure == TypeFailure.BoolNa)
            {
                Report(PineDiagnosticCodes.BoolNotNa,
                    "In version 6, a true or false value cannot be na, meaning no value.",
                    valueExpr.Span);
            }
            else
            {
                Report(PineDiagnosticCodes.ValueType,
                    $"{target.Name} holds {PineTypeWords.Describe(target.Type)}, so it cannot be given {PineTypeWords.Describe(valueType)}.",
                    valueExpr.Span);
            }
        }
    }
}
