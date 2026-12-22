using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Runtime;

public sealed partial class PineLowering
{
    private PineExec LowerStatements(IReadOnlyList<PineStatement> statements, LowerScope scope)
    {
        if (statements.Count == 0) return _ => PineValue.Na;
        var compiled = new PineExec[statements.Count];
        for (int i = 0; i < statements.Count; i++)
            compiled[i] = LowerStatement(statements[i], scope);
        return frame =>
        {
            var value = PineValue.Na;
            for (int i = 0; i < compiled.Length; i++)
            {
                value = compiled[i](frame);
                if (frame.Run.PendingCompletion != PineCompletion.None) break;
            }
            return value;
        };
    }

    private PineExec LowerStatement(PineStatement statement, LowerScope scope)
    {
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

    private static void WriteSlot(PineFrame frame, bool isGlobal, int slot, PineValue value)
    {
        var layout = isGlobal ? frame.Root.Layout : frame.Layout;
        if (slot >= 0 && slot < layout.Varip.Count && layout.Varip[slot])
            PineRunContext.MarkVaripValue(value);
        if (isGlobal) frame.Root.Slots[slot] = value;
        else frame.Slots[slot] = value;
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
        return frame =>
        {
            if (isVar)
            {
                if (!frame.VarInitialized[slot])
                {
                    var value = valueEval(frame);
                    WriteSlot(frame, false, slot, value);
                    frame.VarInitialized[slot] = true;
                    return value;
                }
                return frame.Slots[slot];
            }
            var result = valueEval(frame);
            WriteSlot(frame, false, slot, result);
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
            return frame =>
            {
                var value = valueEval(frame);
                WriteSlot(frame, isGlobal, slot, value);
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
        var valueEval = LowerExpression(compound.Value, scope);
        var leftType = _bound.TypeOf(compound.Target);
        var rightType = _bound.TypeOf(compound.Value);
        if (compound.Target is PineNameExpression nameExpr)
        {
            var symbol = _bound.SymbolOf(nameExpr)!;
            if (!scope.TryResolve(symbol, out bool isGlobal, out int slot))
                return _ => PineValue.Na;
            return frame =>
            {
                var left = isGlobal ? frame.Root.Slots[slot] : frame.Slots[slot];
                var right = valueEval(frame);
                var result = ApplyBinary(op, left, right, leftType, rightType);
                WriteSlot(frame, isGlobal, slot, result);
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
                var right = valueEval(frame);
                var result = ApplyBinary(op, left, right, leftType, rightType);
                SetField(frame, obj, field, result);
                return result;
            };
        }
        return _ => PineValue.Na;
    }
}
