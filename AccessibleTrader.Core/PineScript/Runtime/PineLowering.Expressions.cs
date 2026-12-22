using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Runtime;

public sealed partial class PineLowering
{
    private PineEval LowerExpression(PineExpression expression, LowerScope scope)
    {
        switch (expression)
        {
            case PineLiteralExpression literal:
                return LowerLiteral(literal);
            case PineNameExpression name:
                return LowerName(name, scope);
            case PineMemberExpression member:
                return LowerMember(member, scope);
            case PineCallExpression call:
                return LowerCall(call, scope);
            case PineHistoryExpression history:
                return LowerHistory(history, scope);
            case PineUnaryExpression unary:
            {
                var operand = LowerExpression(unary.Operand, scope);
                var operandType = _bound.TypeOf(unary.Operand);
                if (unary.Operator == "not")
                    return frame => PineValue.BoolValue(!PineOps.Truthy(operand(frame)));
                if (unary.Operator == "-")
                    return frame => PineOps.Negate(operand(frame), operandType);
                return frame => operand(frame);
            }
            case PineBinaryExpression binary:
                return LowerBinary(binary, scope);
            case PineTernaryExpression ternary:
            {
                var condition = LowerExpression(ternary.Condition, scope);
                var whenTrue = LowerExpression(ternary.WhenTrue, scope);
                var whenFalse = LowerExpression(ternary.WhenFalse, scope);
                return frame => PineOps.Truthy(condition(frame)) ? whenTrue(frame) : whenFalse(frame);
            }
            case PineTupleExpression tuple:
            {
                var items = new PineEval[tuple.Items.Count];
                for (int i = 0; i < items.Length; i++) items[i] = LowerExpression(tuple.Items[i], scope);
                return frame =>
                {
                    var values = new PineValue[items.Length];
                    for (int i = 0; i < items.Length; i++) values[i] = items[i](frame);
                    return PineValue.ReferenceValue(values);
                };
            }
            case PineIfExpression ifExpr:
                return LowerIfExpression(ifExpr, scope);
            case PineSwitchExpression switchExpr:
                return LowerSwitchExpression(switchExpr, scope);
            case PineForToExpression forTo:
                return LowerForTo(forTo, scope);
            case PineForInExpression forIn:
                return LowerForIn(forIn, scope);
            case PineWhileExpression whileExpr:
                return LowerWhile(whileExpr, scope);
            default:
                return _ => PineValue.Na;
        }
    }

    private PineEval LowerLiteral(PineLiteralExpression literal)
    {
        switch (literal.Kind)
        {
            case PineLiteralKind.Int:
                double intValue = literal.Value switch
                {
                    long l => l,
                    int i => i,
                    double d => d,
                    _ => 0,
                };
                return _ => PineValue.NumberValue(intValue);
            case PineLiteralKind.Float:
                double floatValue = literal.Value is double d2 ? d2 : 0;
                return _ => PineValue.NumberValue(floatValue);
            case PineLiteralKind.String:
                string? text = literal.Value as string;
                return _ => PineValue.StringValue(text);
            case PineLiteralKind.Bool:
                bool flag = literal.Value is bool b && b;
                return _ => PineValue.BoolValue(flag);
            case PineLiteralKind.Colour:
                double colour = literal.Value is uint c ? c : 0;
                return _ => PineValue.NumberValue(colour);
            default:
                return _ => PineValue.Na;
        }
    }

    private PineEval LowerName(PineNameExpression name, LowerScope scope)
    {
        var symbol = _bound.SymbolOf(name);
        if (symbol is null) return _ => PineValue.Na;
        if (symbol.BuiltinValue is { } builtin)
            return LowerBuiltinValue(builtin.Name);
        if (symbol.Kind is PineSymbolKind.Variable or PineSymbolKind.Parameter or PineSymbolKind.LoopVariable)
        {
            if (!scope.TryResolve(symbol, out bool isGlobal, out int slot))
                return _ => PineValue.Na;
            return frame => isGlobal ? frame.Root.Slots[slot] : frame.Slots[slot];
        }
        return _ => PineValue.Na;
    }

    private PineEval LowerBuiltinValue(string name)
    {
        switch (name)
        {
            case "na":
                return _ => PineValue.Na;
            case "timeframe.multiplier":
                return frame => PineValue.NumberValue(frame.Run.Options.TimeframeMultiplier);
            case "timeframe.period":
                return frame => PineValue.StringValue(frame.Run.Options.TimeframePeriod);
            case "bar_index":
                return frame => PineValue.NumberValue(frame.Run.BarIndex);
            case "open":
            case "high":
            case "low":
            case "close":
            case "volume":
            case "time":
            case "hl2":
            case "hlc3":
            case "ohlc4":
            case "hlcc4":
            {
                string seriesName = name;
                return frame => frame.Run.ReadBarSeries(seriesName, 0);
            }
            default:
                if (name.StartsWith("barstate.", StringComparison.Ordinal))
                {
                    string stateName = name;
                    return frame => frame.Run.ReadBarState(stateName);
                }
                return _ => PineValue.Na;
        }
    }

    private int ResolveFieldIndex(PineMemberExpression member)
    {
        var symbol = _bound.SymbolOf(member);
        string? typeName = symbol?.Kind == PineSymbolKind.Field ? symbol.UserTypeName : null;
        if (typeName is null)
        {
            var targetType = _bound.TypeOf(member.Target);
            typeName = targetType?.Name;
        }
        if (typeName is not null && _types.TryGetValue(typeName, out var plan))
            return plan.FieldIndex(member.Name);
        return -1;
    }

    private PineEval LowerMember(PineMemberExpression member, LowerScope scope)
    {
        var symbol = _bound.SymbolOf(member);
        if (symbol?.BuiltinValue is { } builtin)
            return LowerBuiltinValue(builtin.Name);
        if (symbol?.Kind == PineSymbolKind.EnumMember && symbol.EnumName is { } enumName &&
            _enumValues.TryGetValue(enumName + "." + symbol.Name, out var enumValue))
        {
            var captured = enumValue;
            return _ => PineValue.ReferenceValue(captured);
        }
        var targetEval = LowerExpression(member.Target, scope);
        int field = ResolveFieldIndex(member);
        string fieldName = member.Name;
        if (field < 0)
            return _ => throw new PineRuntimeException(PineErrorCodes.NaObjectField,
                $"There is no field called {fieldName}");
        return frame =>
        {
            var target = targetEval(frame);
            if (target.Reference is not PineObject obj)
                throw new PineRuntimeException(PineErrorCodes.NaObjectField,
                    $"Reading the field {fieldName} on an object that is na");
            return obj.Fields[field];
        };
    }

    private PineValue ApplyBinary(string op, PineValue left, PineValue right,
        PineValueType? leftType, PineValueType? rightType)
    {
        switch (op)
        {
            case "+":
                return PineOps.Add(left, right, leftType, rightType);
            case "-":
                return PineOps.Subtract(left, right, leftType, rightType);
            case "*":
                return PineOps.Multiply(left, right, leftType, rightType);
            case "/":
                return PineOps.Divide(left, right, leftType, rightType, _version);
            case "%":
                return PineOps.Modulo(left, right, leftType, rightType);
            case "==":
                return PineValue.BoolValue(PineOps.Equal(left, right, leftType, rightType));
            case "!=":
                return PineValue.BoolValue(PineOps.NotEqual(left, right, leftType, rightType));
            case "<":
                return PineValue.BoolValue(PineOps.LessThan(left, right, leftType, rightType));
            case ">":
                return PineValue.BoolValue(PineOps.GreaterThan(left, right, leftType, rightType));
            case "<=":
                return PineValue.BoolValue(PineOps.LessOrEqual(left, right, leftType, rightType));
            case ">=":
                return PineValue.BoolValue(PineOps.GreaterOrEqual(left, right, leftType, rightType));
            default:
                return PineValue.Na;
        }
    }

    private PineEval LowerBinary(PineBinaryExpression binary, LowerScope scope)
    {
        var leftEval = LowerExpression(binary.Left, scope);
        var rightEval = LowerExpression(binary.Right, scope);
        string op = binary.Operator;
        var leftType = _bound.TypeOf(binary.Left);
        var rightType = _bound.TypeOf(binary.Right);
        if (op is "and" or "or")
        {
            if (_version == 6)
            {
                if (op == "and")
                {
                    return frame =>
                    {
                        var left = leftEval(frame);
                        if (!PineOps.Truthy(left)) return PineValue.BoolValue(false);
                        return PineValue.BoolValue(PineOps.Truthy(rightEval(frame)));
                    };
                }
                return frame =>
                {
                    var left = leftEval(frame);
                    if (PineOps.Truthy(left)) return PineValue.BoolValue(true);
                    return PineValue.BoolValue(PineOps.Truthy(rightEval(frame)));
                };
            }
            return frame =>
            {
                var left = leftEval(frame);
                var right = rightEval(frame);
                bool result = op == "and"
                    ? PineOps.Truthy(left) && PineOps.Truthy(right)
                    : PineOps.Truthy(left) || PineOps.Truthy(right);
                return PineValue.BoolValue(result);
            };
        }
        return frame =>
        {
            var left = leftEval(frame);
            var right = rightEval(frame);
            return ApplyBinary(op, left, right, leftType, rightType);
        };
    }

    private static bool TryLiteralOffset(PineExpression expression, out int offset)
    {
        offset = 0;
        if (expression is not PineLiteralExpression literal) return false;
        if (literal.Kind == PineLiteralKind.Int && literal.Value is long l && l >= 0 && l <= int.MaxValue)
        {
            offset = (int)l;
            return true;
        }
        if (literal.Kind == PineLiteralKind.Float && literal.Value is double d &&
            d >= 0 && d == Math.Truncate(d) && d <= int.MaxValue)
        {
            offset = (int)d;
            return true;
        }
        return false;
    }

    private int ReadOffset(PineEval indexEval, PineFrame frame)
    {
        var value = indexEval(frame);
        if (double.IsNaN(value.Number)) return -1;
        double truncated = Math.Truncate(value.Number);
        if (truncated < 0 || truncated > int.MaxValue) return -1;
        return (int)truncated;
    }

    private PineEval LowerHistory(PineHistoryExpression history, LowerScope scope)
    {
        bool literal = TryLiteralOffset(history.Index, out int literalOffset);
        PineEval? indexEval = literal ? null : LowerExpression(history.Index, scope);

        if (history.Target is PineNameExpression nameExpr)
        {
            var symbol = _bound.SymbolOf(nameExpr);
            if (symbol?.BuiltinValue is { } builtin && PineRunContext.IsBarSeriesName(builtin.Name))
            {
                string seriesName = builtin.Name;
                return frame =>
                {
                    int offset = literal ? literalOffset : ReadOffset(indexEval!, frame);
                    if (offset < 0) return PineValue.Na;
                    return frame.Run.ReadBarSeries(seriesName, offset);
                };
            }
            if (symbol is not null &&
                symbol.Kind is PineSymbolKind.Variable or PineSymbolKind.Parameter or PineSymbolKind.LoopVariable &&
                scope.TryResolve(symbol, out bool isGlobal, out int slot))
            {
                var layout = isGlobal ? scope.Global.Layout : scope.Layout;
                layout.MarkSeries(slot, literal ? literalOffset : null);
                var slotType = layout.SlotTypes[slot];
                var defaultValue = PineOps.Default(slotType, _version);
                return frame =>
                {
                    int offset = literal ? literalOffset : ReadOffset(indexEval!, frame);
                    if (offset == 0) return isGlobal ? frame.Root.Slots[slot] : frame.Slots[slot];
                    if (offset < 0) return defaultValue;
                    var buffer = isGlobal ? frame.Root.Series[slot] : frame.Series[slot];
                    return buffer is null ? defaultValue : buffer.Get(offset, defaultValue);
                };
            }
        }

        var targetType = _bound.TypeOf(history.Target);
        int hidden = scope.Layout.AddSlot(targetType, false, null);
        scope.Layout.MarkSeries(hidden, literal ? literalOffset : null);
        var targetEval = LowerExpression(history.Target, scope);
        var hiddenDefault = PineOps.Default(targetType, _version);
        return frame =>
        {
            var value = targetEval(frame);
            frame.Slots[hidden] = value;
            int offset = literal ? literalOffset : ReadOffset(indexEval!, frame);
            if (offset == 0) return value;
            if (offset < 0) return hiddenDefault;
            var buffer = frame.Series[hidden];
            return buffer is null ? hiddenDefault : buffer.Get(offset, hiddenDefault);
        };
    }

    private PineEval LowerCall(PineCallExpression call, LowerScope scope)
    {
        var binding = _bound.CallOf(call);
        if (binding is null) return _ => PineValue.Na;
        switch (binding.Kind)
        {
            case PineCallBindingKind.UserFunction:
            case PineCallBindingKind.UserMethod:
                return LowerUserCall(binding, scope);
            case PineCallBindingKind.Builtin:
            case PineCallBindingKind.BuiltinMethod:
                return LowerBuiltinCall(call, binding, scope);
            case PineCallBindingKind.TypeNew:
                return LowerTypeNew(call, binding, scope);
            case PineCallBindingKind.TypeCopy:
                return LowerTypeCopy(binding, scope);
            default:
                return _ => PineValue.Na;
        }
    }

    private PineEval LowerUserCall(PineCallBinding binding, LowerScope scope)
    {
        var info = binding.Function;
        if (info is null || !_plans.TryGetValue(info, out var plan))
            return _ => PineValue.Na;
        int count = binding.Arguments.Count;
        var argumentEvals = new PineEval[count];
        for (int i = 0; i < count; i++)
        {
            var expr = binding.Arguments[i];
            if (expr is not null)
            {
                argumentEvals[i] = LowerExpression(expr, scope);
            }
            else if (i < plan.ParameterDefaults.Length && plan.ParameterDefaults[i] is { } defaultEval)
            {
                var captured = defaultEval;
                argumentEvals[i] = frame => captured(frame.Root);
            }
            else
            {
                var parameter = i < info.Parameters.Count ? info.Parameters[i] : null;
                var defaultValue = PineOps.Default(parameter?.DeclaredType ?? PineValueType.AnyType, _version);
                argumentEvals[i] = _ => defaultValue;
            }
        }
        int childSite = scope.Layout.AddChildLayout(plan.Layout);
        return frame =>
        {
            frame.Run.Step();
            var child = frame.GetChild(childSite, plan.Layout);
            for (int i = 0; i < argumentEvals.Length; i++)
                child.Slots[plan.ParameterSlots[i]] = argumentEvals[i](frame);
            return plan.Body is null ? PineValue.Na : plan.Body(child);
        };
    }

    private PineEval LowerBuiltinCall(PineCallExpression call, PineCallBinding binding, LowerScope scope)
    {
        string? name = binding.Builtin?.Name;
        if (name is null) return _ => PineValue.Na;
        var impl = PineBuiltinRegistry.Find(name);
        if (impl is null) return _ => PineValue.Na;

        int paramCount = binding.Arguments.Count;
        bool hasVariadic = binding.VariadicArguments.Count > 0;
        int fixedCount = hasVariadic ? Math.Max(0, paramCount - 1) : paramCount;
        var fixedEvals = new PineEval?[fixedCount];
        var argTypes = new PineValueType?[fixedCount + binding.VariadicArguments.Count];
        for (int i = 0; i < fixedCount; i++)
        {
            var expr = binding.Arguments[i];
            if (expr is null) continue;
            fixedEvals[i] = LowerExpression(expr, scope);
            argTypes[i] = _bound.TypeOf(expr);
        }
        var variadicEvals = new PineEval[binding.VariadicArguments.Count];
        for (int i = 0; i < variadicEvals.Length; i++)
        {
            var expr = binding.VariadicArguments[i];
            variadicEvals[i] = LowerExpression(expr, scope);
            argTypes[fixedCount + i] = _bound.TypeOf(expr);
        }

        int stateIndex = impl.Stateful ? scope.Layout.AddState() : -1;
        PineBuiltinOverload? overload = null;
        if (binding.Builtin is not null && binding.OverloadIndex >= 0)
        {
            int index = 0;
            foreach (var candidate in binding.Builtin.OverloadsFor(_version))
            {
                if (index == binding.OverloadIndex)
                {
                    overload = candidate;
                    break;
                }
                index++;
            }
        }
        var resultType = _bound.TypeOf(call);
        int plotId = name == "plot" && _plotIds.TryGetValue(call, out int id) ? id : -1;
        int totalArgs = fixedCount + variadicEvals.Length;

        return frame =>
        {
            frame.Run.SourceLine = call.Span.Line;
            frame.Run.SourceColumn = call.Span.Column;
            var args = new PineValue[totalArgs];
            for (int i = 0; i < fixedCount; i++)
                args[i] = fixedEvals[i] is { } eval ? eval(frame) : PineValue.Missing;
            for (int i = 0; i < variadicEvals.Length; i++)
                args[fixedCount + i] = variadicEvals[i](frame);
            object? state = null;
            if (impl.Stateful)
            {
                state = frame.States[stateIndex];
                if (state is null)
                {
                    state = impl.CreateState!();
                    frame.States[stateIndex] = state;
                }
            }
            var ctx = new PineCallContext(frame.Run, state, overload, resultType, argTypes, plotId);
            return PineBuiltinRegistry.Invoke(impl, ctx, args);
        };
    }

    private PineEval LowerTypeNew(PineCallExpression call, PineCallBinding binding, LowerScope scope)
    {
        var typeName = _bound.TypeOf(call)?.Name;
        if (typeName is null || !_types.TryGetValue(typeName, out var plan))
            return _ => PineValue.Na;
        int fieldCount = plan.FieldNames.Count;
        var fieldEvals = new PineEval?[fieldCount];
        for (int i = 0; i < fieldCount && i < binding.Arguments.Count; i++)
        {
            var expr = binding.Arguments[i];
            if (expr is not null) fieldEvals[i] = LowerExpression(expr, scope);
        }
        return frame =>
        {
            var fields = new PineValue[fieldCount];
            for (int i = 0; i < fieldCount; i++)
            {
                if (fieldEvals[i] is { } eval)
                    fields[i] = eval(frame);
                else if (plan.FieldDefaults[i] is { } defaultEval)
                    fields[i] = defaultEval(frame.Root);
                else
                    fields[i] = PineOps.Default(plan.FieldTypes[i], _version);
            }
            for (int i = 0; i < fieldCount; i++)
                if (plan.FieldVarip[i]) PineRunContext.MarkVaripValue(fields[i]);
            return PineValue.ReferenceValue(new PineObject(fields, (bool[])plan.FieldVarip.ToArray().Clone()));
        };
    }

    private PineEval LowerTypeCopy(PineCallBinding binding, LowerScope scope)
    {
        var expr = binding.Arguments.Count > 0 ? binding.Arguments[0] : null;
        if (expr is null) return _ => PineValue.Na;
        var eval = LowerExpression(expr, scope);
        return frame =>
        {
            var value = eval(frame);
            if (value.Reference is not PineObject obj)
                throw new PineRuntimeException(PineErrorCodes.NaObjectField,
                    "Copying an object that is na");
            return PineValue.ReferenceValue(new PineObject((PineValue[])obj.Fields.Clone(),
                (bool[])obj.VaripFields.Clone()));
        };
    }

    private PineEval LowerIfExpression(PineIfExpression ifExpr, LowerScope scope)
    {
        var condition = LowerExpression(ifExpr.Condition, scope);
        var thenExec = LowerStatement(ifExpr.Then, scope);
        var elifConditions = new PineEval[ifExpr.ElseIfs.Count];
        var elifBodies = new PineExec[ifExpr.ElseIfs.Count];
        for (int i = 0; i < ifExpr.ElseIfs.Count; i++)
        {
            elifConditions[i] = LowerExpression(ifExpr.ElseIfs[i].Condition, scope);
            elifBodies[i] = LowerStatement(ifExpr.ElseIfs[i].Body, scope);
        }
        var elseExec = ifExpr.Else is null ? null : LowerStatement(ifExpr.Else, scope);
        var fallback = PineOps.Default(_bound.TypeOf(ifExpr), _version);
        return frame =>
        {
            if (PineOps.Truthy(condition(frame))) return thenExec(frame);
            for (int i = 0; i < elifConditions.Length; i++)
            {
                if (PineOps.Truthy(elifConditions[i](frame))) return elifBodies[i](frame);
            }
            return elseExec is null ? fallback : elseExec(frame);
        };
    }

    private PineEval LowerSwitchExpression(PineSwitchExpression switchExpr, LowerScope scope)
    {
        var subjectEval = switchExpr.Subject is null ? null : LowerExpression(switchExpr.Subject, scope);
        var subjectType = switchExpr.Subject is null ? null : _bound.TypeOf(switchExpr.Subject);
        var patterns = new PineEval[switchExpr.Cases.Count];
        var patternTypes = new PineValueType?[switchExpr.Cases.Count];
        var bodies = new PineExec[switchExpr.Cases.Count];
        for (int i = 0; i < switchExpr.Cases.Count; i++)
        {
            var c = switchExpr.Cases[i];
            if (c.Pattern is not null)
            {
                patterns[i] = LowerExpression(c.Pattern, scope);
                patternTypes[i] = _bound.TypeOf(c.Pattern);
            }
            else
            {
                patterns[i] = _ => PineValue.BoolValue(true);
            }
            bodies[i] = LowerStatement(c.Body, scope);
        }
        var defaultExec = switchExpr.Default is null ? null : LowerStatement(switchExpr.Default.Body, scope);
        var fallback = PineOps.Default(_bound.TypeOf(switchExpr), _version);
        if (subjectEval is not null)
        {
            return frame =>
            {
                var subject = subjectEval(frame);
                for (int i = 0; i < patterns.Length; i++)
                {
                    var pattern = patterns[i](frame);
                    if (PineOps.Equal(subject, pattern, subjectType, patternTypes[i]))
                        return bodies[i](frame);
                }
                return defaultExec is null ? fallback : defaultExec(frame);
            };
        }
        return frame =>
        {
            for (int i = 0; i < patterns.Length; i++)
            {
                if (PineOps.Truthy(patterns[i](frame))) return bodies[i](frame);
            }
            return defaultExec is null ? fallback : defaultExec(frame);
        };
    }

    private PineEval LowerForTo(PineForToExpression forTo, LowerScope scope)
    {
        var symbols = _bound.DeclarationSymbolsOf(forTo);
        PineSymbol? symbol = symbols.Count > 0 ? symbols[0] : null;
        var type = symbol?.Type ?? PineValueType.Int(PineQualifier.Series);
        int iteratorSlot = DeclarationSlot(scope, symbol, type, false, forTo.Iterator);
        var fromEval = LowerExpression(forTo.From, scope);
        var toEval = LowerExpression(forTo.To, scope);
        PineEval? byEval = forTo.By is null ? null : LowerExpression(forTo.By, scope);
        var body = LowerStatement(forTo.Body, scope);
        var fallback = PineOps.Default(_bound.TypeOf(forTo), _version);
        int version = _version;
        var span = forTo.Span;
        return frame =>
        {
            double from = fromEval(frame).Number;
            double initialTo = toEval(frame).Number;
            double stepRaw = byEval is null ? 1 : byEval(frame).Number;
            if (double.IsNaN(from) || double.IsNaN(initialTo) || double.IsNaN(stepRaw)) return fallback;
            double step = Math.Abs(stepRaw);
            if (step == 0 || double.IsInfinity(step)) return fallback;
            bool downward = initialTo < from;
            double current = from;
            PineValue loopValue = fallback;
            double bound = initialTo;
            bool firstIteration = true;
            while (true)
            {
                if (!firstIteration)
                {
                    bound = version == 6 ? toEval(frame).Number : initialTo;
                    if (double.IsNaN(bound)) break;
                }
                bool proceed = downward ? current >= bound : current <= bound;
                if (!proceed) break;
                frame.Run.SourceLine = span.Line;
                frame.Run.SourceColumn = span.Column;
                frame.Run.Step();
                frame.Slots[iteratorSlot] = PineValue.NumberValue(current);
                var bodyValue = body(frame);
                var completion = frame.Run.PendingCompletion;
                if (completion == PineCompletion.Break)
                {
                    frame.Run.PendingCompletion = PineCompletion.None;
                    break;
                }
                if (completion == PineCompletion.Continue)
                {
                    frame.Run.PendingCompletion = PineCompletion.None;
                }
                else
                {
                    loopValue = bodyValue;
                }
                current += downward ? -step : step;
                firstIteration = false;
            }
            return loopValue;
        };
    }

    private PineEval LowerForIn(PineForInExpression forIn, LowerScope scope)
    {
        var symbols = _bound.DeclarationSymbolsOf(forIn);
        var slots = new int[symbols.Count];
        for (int i = 0; i < symbols.Count; i++)
            slots[i] = DeclarationSlot(scope, symbols[i], symbols[i].Type, false, symbols[i].Name);
        var collectionEval = LowerExpression(forIn.Collection, scope);
        var body = LowerStatement(forIn.Body, scope);
        var fallback = PineOps.Default(_bound.TypeOf(forIn), _version);
        var span = forIn.Span;
        return frame =>
        {
            var collection = collectionEval(frame);
            if (collection.Reference is not PineArray array)
                throw new PineRuntimeException(PineErrorCodes.NaCollection,
                    "The value after in is na or is not an array");
            var snapshot = array.Items.ToArray();
            PineValue loopValue = fallback;
            for (int index = 0; index < snapshot.Length; index++)
            {
                frame.Run.SourceLine = span.Line;
                frame.Run.SourceColumn = span.Column;
                frame.Run.Step();
                if (slots.Length >= 2)
                {
                    frame.Slots[slots[0]] = PineValue.NumberValue(index);
                    frame.Slots[slots[1]] = snapshot[index];
                }
                else if (slots.Length == 1)
                {
                    frame.Slots[slots[0]] = snapshot[index];
                }
                var bodyValue = body(frame);
                var completion = frame.Run.PendingCompletion;
                if (completion == PineCompletion.Break)
                {
                    frame.Run.PendingCompletion = PineCompletion.None;
                    break;
                }
                if (completion == PineCompletion.Continue)
                {
                    frame.Run.PendingCompletion = PineCompletion.None;
                }
                else
                {
                    loopValue = bodyValue;
                }
            }
            return loopValue;
        };
    }

    private PineEval LowerWhile(PineWhileExpression whileExpr, LowerScope scope)
    {
        var condition = LowerExpression(whileExpr.Condition, scope);
        var body = LowerStatement(whileExpr.Body, scope);
        var fallback = PineOps.Default(_bound.TypeOf(whileExpr), _version);
        var span = whileExpr.Span;
        return frame =>
        {
            PineValue loopValue = fallback;
            while (PineOps.Truthy(condition(frame)))
            {
                frame.Run.SourceLine = span.Line;
                frame.Run.SourceColumn = span.Column;
                frame.Run.Step();
                var bodyValue = body(frame);
                var completion = frame.Run.PendingCompletion;
                if (completion == PineCompletion.Break)
                {
                    frame.Run.PendingCompletion = PineCompletion.None;
                    break;
                }
                if (completion == PineCompletion.Continue)
                {
                    frame.Run.PendingCompletion = PineCompletion.None;
                }
                else
                {
                    loopValue = bodyValue;
                }
            }
            return loopValue;
        };
    }
}
