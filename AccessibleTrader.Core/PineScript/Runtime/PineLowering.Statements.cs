using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Runtime;

public sealed partial class PineLowering
{
    private PineExec LowerStatements(IReadOnlyList<PineStatement> statements, LowerScope scope)
    {
        if (statements.Count == 0) return _ => PineValue.Na;
        var compiled = new PineExec[statements.Count];
        var spans = new SourceSpan[statements.Count];
        bool checkCompletion = false;
        for (int i = 0; i < statements.Count; i++)
        {
            compiled[i] = LowerStatementCore(statements[i], scope);
            spans[i] = statements[i].Span;
            if (ContainsCompletion(statements[i])) checkCompletion = true;
        }
        if (compiled.Length == 1 && !checkCompletion)
        {
            var only = compiled[0];
            var span = spans[0];
            return frame =>
            {
                frame.Run.SourceLine = span.Line;
                frame.Run.SourceColumn = span.Column;
                return only(frame);
            };
        }
        if (checkCompletion)
        {
            return frame =>
            {
                var value = PineValue.Na;
                for (int i = 0; i < compiled.Length; i++)
                {
                    frame.Run.SourceLine = spans[i].Line;
                    frame.Run.SourceColumn = spans[i].Column;
                    value = compiled[i](frame);
                    if (frame.Run.PendingCompletion != PineCompletion.None) break;
                }
                return value;
            };
        }
        return frame =>
        {
            var value = PineValue.Na;
            for (int i = 0; i < compiled.Length; i++)
            {
                frame.Run.SourceLine = spans[i].Line;
                frame.Run.SourceColumn = spans[i].Column;
                value = compiled[i](frame);
            }
            return value;
        };
    }

    private static bool ContainsCompletion(PineStatement statement) => statement switch
    {
        PineBreakStatement or PineContinueStatement => true,
        PineBlockStatement block => block.Statements.Any(ContainsCompletion),
        PineVariableDeclaration decl => ContainsCompletion(decl.Value),
        PineTupleDeclaration tuple => ContainsCompletion(tuple.Value),
        PineReassignment reassign => ContainsCompletion(reassign.Target) || ContainsCompletion(reassign.Value),
        PineCompoundAssignment compound => ContainsCompletion(compound.Target) || ContainsCompletion(compound.Value),
        PineExpressionStatement expr => ContainsCompletion(expr.Expression),
        PineFunctionDeclaration func => ContainsCompletion(func.Body),
        _ => false,
    };

    private static bool ContainsCompletion(PineExpression expression) => expression switch
    {
        PineIfExpression ifExpr => ContainsCompletion(ifExpr.Then) ||
            ifExpr.ElseIfs.Any(e => ContainsCompletion(e.Body)) ||
            (ifExpr.Else is not null && ContainsCompletion(ifExpr.Else)) ||
            ContainsCompletion(ifExpr.Condition),
        PineSwitchExpression switchExpr => switchExpr.Cases.Any(c =>
                ContainsCompletion(c.Body) || (c.Pattern is not null && ContainsCompletion(c.Pattern))) ||
            (switchExpr.Default is not null && ContainsCompletion(switchExpr.Default.Body)) ||
            (switchExpr.Subject is not null && ContainsCompletion(switchExpr.Subject)),
        PineForToExpression forTo => ContainsCompletion(forTo.Body) ||
            ContainsCompletion(forTo.From) || ContainsCompletion(forTo.To) ||
            (forTo.By is not null && ContainsCompletion(forTo.By)),
        PineForInExpression forIn => ContainsCompletion(forIn.Body) || ContainsCompletion(forIn.Collection),
        PineWhileExpression whileExpr => ContainsCompletion(whileExpr.Body) || ContainsCompletion(whileExpr.Condition),
        PineTernaryExpression ternary => ContainsCompletion(ternary.Condition) ||
            ContainsCompletion(ternary.WhenTrue) || ContainsCompletion(ternary.WhenFalse),
        PineBinaryExpression binary => ContainsCompletion(binary.Left) || ContainsCompletion(binary.Right),
        PineUnaryExpression unary => ContainsCompletion(unary.Operand),
        PineCallExpression call => call.Arguments.Any(a => ContainsCompletion(a.Value)),
        PineHistoryExpression history => ContainsCompletion(history.Target) || ContainsCompletion(history.Index),
        PineTupleExpression tuple => tuple.Items.Any(ContainsCompletion),
        _ => false,
    };

    private PineExec LowerStatement(PineStatement statement, LowerScope scope)
    {
        if (statement is PineBlockStatement) return LowerStatementCore(statement, scope);
        var inner = LowerStatementCore(statement, scope);
        var span = statement.Span;
        return frame =>
        {
            frame.Run.SourceLine = span.Line;
            frame.Run.SourceColumn = span.Column;
            return inner(frame);
        };
    }

    private PineExec LowerStatementCore(PineStatement statement, LowerScope scope)
    {
        switch (statement)
        {
            case PineVariableDeclaration decl:
                return LowerVariableDeclaration(decl, scope);
            case PineTupleDeclaration tuple:
                return LowerTupleDeclaration(tuple, scope);
            case PineReassignment reassign:
                return LowerReassignment(reassign, scope);
            case PineCompoundAssignment compound:
                return LowerCompoundAssignment(compound, scope);
            case PineExpressionStatement exprStmt:
            {
                var eval = LowerExpression(exprStmt.Expression, scope);
                return frame => eval(frame);
            }
            case PineBlockStatement block:
                return LowerStatements(block.Statements, scope);
            case PineBreakStatement:
                return frame =>
                {
                    frame.Run.PendingCompletion = PineCompletion.Break;
                    return PineValue.Na;
                };
            case PineContinueStatement:
                return frame =>
                {
                    frame.Run.PendingCompletion = PineCompletion.Continue;
                    return PineValue.Na;
                };
            default:
                return _ => PineValue.Na;
        }
    }

    private static void SetField(PineFrame frame, PineObject obj, int field, PineValue value)
    {
        if (obj.IsVarip || obj.VaripFields[field])
        {
            PineRunContext.MarkVaripValue(value);
            obj.Fields[field] = value;
            return;
        }
        var previous = obj.Fields[field];
        var run = frame.Run;
        if (run.JournalActive)
            run.RecordUndo(obj, () => obj.Fields[field] = previous);
        obj.Fields[field] = value;
    }

    private int DeclarationSlot(LowerScope scope, PineSymbol? symbol, PineValueType? type,
        bool varip, string? name)
    {
        if (symbol is not null && scope.Slots.TryGetValue(symbol, out int slot)) return slot;
        return scope.Allocate(symbol, type, varip, name);
    }

    private PineExec LowerVariableDeclaration(PineVariableDeclaration decl, LowerScope scope)
    {
        var symbols = _bound.DeclarationSymbolsOf(decl);
        PineSymbol? symbol = symbols.Count > 0 ? symbols[0] : _bound.SymbolOf(decl);
        var type = symbol?.Type ?? _bound.TypeOf(decl.Value);
        int slot = DeclarationSlot(scope, symbol, type, decl.Mode == PineDeclarationMode.Varip, decl.Name);
        var valueEval = LowerExpression(decl.Value, scope);
        bool isVar = decl.Mode != PineDeclarationMode.None;
        bool varipSlot = scope.Layout.Varip[slot];
        return frame =>
        {
            if (isVar)
            {
                if (!frame.VarInitialized[slot])
                {
                    var value = valueEval(frame);
                    if (varipSlot) PineRunContext.MarkVaripValue(value);
                    frame.Slots[slot] = value;
                    frame.VarInitialized[slot] = true;
                    return value;
                }
                return frame.Slots[slot];
            }
            var result = valueEval(frame);
            if (varipSlot) PineRunContext.MarkVaripValue(result);
            frame.Slots[slot] = result;
            return result;
        };
    }

    private PineExec LowerTupleDeclaration(PineTupleDeclaration tuple, LowerScope scope)
    {
        var symbols = _bound.DeclarationSymbolsOf(tuple);
        var slots = new int[symbols.Count];
        for (int i = 0; i < symbols.Count; i++)
            slots[i] = DeclarationSlot(scope, symbols[i], symbols[i].Type, false, symbols[i].Name);
        var valueEval = LowerExpression(tuple.Value, scope);
        return frame =>
        {
            var value = valueEval(frame);
            var items = value.Reference as PineValue[];
            for (int i = 0; i < slots.Length; i++)
            {
                var item = items is not null && i < items.Length ? items[i] : PineValue.Na;
                frame.Slots[slots[i]] = item;
            }
            return PineValue.Na;
        };
    }

    private PineExec LowerReassignment(PineReassignment reassign, LowerScope scope)
    {
        var valueEval = LowerExpression(reassign.Value, scope);
        if (reassign.Target is PineNameExpression nameExpr)
        {
            var symbol = _bound.SymbolOf(nameExpr)!;
            if (!scope.TryResolve(symbol, out bool isGlobal, out int slot))
                return _ => PineValue.Na;
            var slotLayout = isGlobal ? scope.Global.Layout : scope.Layout;
            bool varipSlot = slotLayout.Varip[slot];
            return frame =>
            {
                var value = valueEval(frame);
                if (varipSlot) PineRunContext.MarkVaripValue(value);
                if (isGlobal) frame.Root.Slots[slot] = value;
                else frame.Slots[slot] = value;
                return value;
            };
        }
        if (reassign.Target is PineMemberExpression member)
        {
            var objectEval = LowerExpression(member.Target, scope);
            int field = ResolveFieldIndex(member);
            string fieldName = member.Name;
            return frame =>
            {
                var target = objectEval(frame);
                if (target.Reference is not PineObject obj)
                    throw new PineRuntimeException(PineErrorCodes.NaObjectField,
                        $"Changing the field {fieldName} on an object that is na");
                var value = valueEval(frame);
                SetField(frame, obj, field, value);
                return value;
            };
        }
        return _ => PineValue.Na;
    }

    private PineExec LowerCompoundAssignment(PineCompoundAssignment compound, LowerScope scope)
    {
        string op = compound.Operator.EndsWith("=", StringComparison.Ordinal)
            ? compound.Operator[..^1]
            : compound.Operator;
        bool rightSimple = TryResolveSimpleName(compound.Value, scope,
            out bool rightGlobal, out int rightSlot);
        var valueEval = rightSimple ? null : LowerExpression(compound.Value, scope);
        var leftType = _bound.TypeOf(compound.Target);
        var rightType = _bound.TypeOf(compound.Value);
        bool truncateDiv = _version == 5 && PineOps.IsConstInt(leftType) && PineOps.IsConstInt(rightType);
        bool numeric = IsNumericType(leftType) && IsNumericType(rightType);
        int numericOp = numeric ? NumericOpCode(op) : 0;
        if (numericOp == 4 && truncateDiv) numericOp = 5;

        PineValue ReadRight(PineFrame frame) => rightSimple
            ? (rightGlobal ? frame.Root.Slots[rightSlot] : frame.Slots[rightSlot])
            : valueEval!(frame);

        PineValue Compute(PineValue left, PineValue right)
        {
            if (numeric)
            {
                switch (numericOp)
                {
                    case 1: return double.IsNaN(left.Number) || double.IsNaN(right.Number) ? PineValue.Na : PineValue.NumberValue(left.Number + right.Number);
                    case 2: return double.IsNaN(left.Number) || double.IsNaN(right.Number) ? PineValue.Na : PineValue.NumberValue(left.Number - right.Number);
                    case 3: return double.IsNaN(left.Number) || double.IsNaN(right.Number) ? PineValue.Na : PineValue.NumberValue(left.Number * right.Number);
                    case 4: return double.IsNaN(left.Number) || double.IsNaN(right.Number) || right.Number == 0 ? PineValue.Na : PineValue.NumberValue(left.Number / right.Number);
                    case 5: return double.IsNaN(left.Number) || double.IsNaN(right.Number) || right.Number == 0 ? PineValue.Na : PineValue.NumberValue(Math.Truncate(left.Number / right.Number));
                    case 6: return double.IsNaN(left.Number) || double.IsNaN(right.Number) || right.Number == 0 ? PineValue.Na : PineValue.NumberValue(left.Number % right.Number);
                }
            }
            return ApplyBinary(op, left, right, leftType, rightType);
        }

        if (compound.Target is PineNameExpression nameExpr)
        {
            var symbol = _bound.SymbolOf(nameExpr)!;
            if (!scope.TryResolve(symbol, out bool isGlobal, out int slot))
                return _ => PineValue.Na;
            var slotLayout = isGlobal ? scope.Global.Layout : scope.Layout;
            bool varipSlot = slotLayout.Varip[slot];
            return frame =>
            {
                var left = isGlobal ? frame.Root.Slots[slot] : frame.Slots[slot];
                var right = ReadRight(frame);
                var result = Compute(left, right);
                if (varipSlot) PineRunContext.MarkVaripValue(result);
                if (isGlobal) frame.Root.Slots[slot] = result;
                else frame.Slots[slot] = result;
                return result;
            };
        }
        if (compound.Target is PineMemberExpression member)
        {
            var objectEval = LowerExpression(member.Target, scope);
            int field = ResolveFieldIndex(member);
            string fieldName = member.Name;
            return frame =>
            {
                var target = objectEval(frame);
                if (target.Reference is not PineObject obj)
                    throw new PineRuntimeException(PineErrorCodes.NaObjectField,
                        $"Changing the field {fieldName} on an object that is na");
                var left = obj.Fields[field];
                var right = ReadRight(frame);
                var result = Compute(left, right);
                SetField(frame, obj, field, result);
                return result;
            };
        }
        return _ => PineValue.Na;
    }

    private static int NumericOpCode(string op) => op switch
    {
        "+" => 1,
        "-" => 2,
        "*" => 3,
        "/" => 4,
        "%" => 6,
        _ => 0,
    };
}
