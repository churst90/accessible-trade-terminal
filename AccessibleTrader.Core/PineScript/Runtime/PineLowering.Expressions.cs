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
                uint colour = literal.Value is uint c ? c : 0;
                return _ => PineValue.ColourValue(colour);
            default:
                return _ => PineValue.Na;
        }
    }

    private PineEval LowerName(PineNameExpression name, LowerScope scope)
    {
        var symbol = _bound.SymbolOf(name);
        if (symbol is null) return _ => PineValue.Na;
        if (symbol.BuiltinValue is { } builtin)
            return LowerBuiltinValue(builtin.Name, scope);
        if (symbol.Kind is PineSymbolKind.Variable or PineSymbolKind.Parameter or PineSymbolKind.LoopVariable)
        {
            if (!scope.TryResolve(symbol, out bool isGlobal, out int slot))
                return _ => PineValue.Na;
            return frame => isGlobal ? frame.Root.Slots[slot] : frame.Slots[slot];
        }
        return _ => PineValue.Na;
    }

    private PineEval LowerTaVariableValue(string name, LowerScope scope) =>
        PineBuiltinRegistry.BuildTaVariable(name, scope);

    private PineEval LowerBuiltinValue(string name, LowerScope scope)
    {
        if (PineBuiltinRegistry.IsSupportedConstant(name))
        {
            var constant = PineBuiltinRegistry.ConstantValue(name);
            return _ => constant;
        }
        if (PineBuiltinRegistry.IsSupportedTaVariable(name))
            return LowerTaVariableValue(name, scope);
        if (PineLibraryValues.IsLibraryValueName(name))
            return frame => PineLibraryValues.Read(frame.Run, name);
        if (PineStrategyRuntime.IsSupportedValueName(name))
            return frame => PineStrategyRuntime.ReadVariable(frame.Run, name);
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
                PineRunContext.TryBarSeriesName(name, out var kind);
                return frame => frame.Run.ReadBarSeries(kind, 0);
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
            return LowerBuiltinValue(builtin.Name, scope);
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

    private static bool IsDisplayType(PineValueType? type) =>
        type is { Kind: PineTypeKind.Unique, Name: "plot_display" or "plot_simple_display" };

    private static bool IsNumericType(PineValueType? type) =>
        type is not null && type.Kind is PineTypeKind.Int or PineTypeKind.Float;

    private static Func<PineValue, PineValue, PineValue>? NumericApply(string op,
        PineValueType? leftType, PineValueType? rightType, bool truncateDiv)
    {
        if (!IsNumericType(leftType) || !IsNumericType(rightType)) return null;
        switch (op)
        {
            case "+":
                return (a, b) => double.IsNaN(a.Number) || double.IsNaN(b.Number)
                    ? PineValue.Na : PineValue.NumberValue(a.Number + b.Number);
            case "-":
                return (a, b) => double.IsNaN(a.Number) || double.IsNaN(b.Number)
                    ? PineValue.Na : PineValue.NumberValue(a.Number - b.Number);
            case "*":
                return (a, b) => double.IsNaN(a.Number) || double.IsNaN(b.Number)
                    ? PineValue.Na : PineValue.NumberValue(a.Number * b.Number);
            case "/":
                return truncateDiv
                    ? (a, b) => double.IsNaN(a.Number) || double.IsNaN(b.Number) || b.Number == 0
                        ? PineValue.Na : PineValue.NumberValue(Math.Truncate(a.Number / b.Number))
                    : (a, b) => double.IsNaN(a.Number) || double.IsNaN(b.Number) || b.Number == 0
                        ? PineValue.Na : PineValue.NumberValue(a.Number / b.Number);
            case "%":
                return (a, b) => double.IsNaN(a.Number) || double.IsNaN(b.Number) || b.Number == 0
                    ? PineValue.Na : PineValue.NumberValue(a.Number % b.Number);
            default:
                return null;
        }
    }

    private static bool TryNumericLiteral(PineExpression expression, out double value)
    {
        if (expression is PineLiteralExpression literal)
        {
            if (literal.Kind == PineLiteralKind.Int)
            {
                value = literal.Value switch { long l => l, int i => i, double d => d, _ => 0 };
                return true;
            }
            if (literal.Kind == PineLiteralKind.Float)
            {
                value = literal.Value is double d ? d : 0;
                return true;
            }
        }
        value = 0;
        return false;
    }

    private static PineEval? NumericRightConstEval(PineEval leftEval, string op, double right,
        bool truncateDiv)
    {
        switch (op)
        {
            case "+":
                return frame => { var left = leftEval(frame); return double.IsNaN(left.Number) ? PineValue.Na : PineValue.NumberValue(left.Number + right); };
            case "-":
                return frame => { var left = leftEval(frame); return double.IsNaN(left.Number) ? PineValue.Na : PineValue.NumberValue(left.Number - right); };
            case "*":
                return frame => { var left = leftEval(frame); return double.IsNaN(left.Number) ? PineValue.Na : PineValue.NumberValue(left.Number * right); };
            case "/":
                if (right == 0) return _ => PineValue.Na;
                return truncateDiv
                    ? frame => { var left = leftEval(frame); return double.IsNaN(left.Number) ? PineValue.Na : PineValue.NumberValue(Math.Truncate(left.Number / right)); }
                    : frame => { var left = leftEval(frame); return double.IsNaN(left.Number) ? PineValue.Na : PineValue.NumberValue(left.Number / right); };
            case "%":
                if (right == 0) return _ => PineValue.Na;
                return frame => { var left = leftEval(frame); return double.IsNaN(left.Number) ? PineValue.Na : PineValue.NumberValue(left.Number % right); };
            default:
                return null;
        }
    }

    private static PineEval? NumericBinaryEval(PineEval leftEval, PineEval rightEval, string op,
        PineValueType? leftType, PineValueType? rightType, bool truncateDiv)
    {
        if (!IsNumericType(leftType) || !IsNumericType(rightType)) return null;
        switch (op)
        {
            case "+":
                return frame =>
                {
                    var left = leftEval(frame);
                    var right = rightEval(frame);
                    if (double.IsNaN(left.Number) || double.IsNaN(right.Number)) return PineValue.Na;
                    return PineValue.NumberValue(left.Number + right.Number);
                };
            case "-":
                return frame =>
                {
                    var left = leftEval(frame);
                    var right = rightEval(frame);
                    if (double.IsNaN(left.Number) || double.IsNaN(right.Number)) return PineValue.Na;
                    return PineValue.NumberValue(left.Number - right.Number);
                };
            case "*":
                return frame =>
                {
                    var left = leftEval(frame);
                    var right = rightEval(frame);
                    if (double.IsNaN(left.Number) || double.IsNaN(right.Number)) return PineValue.Na;
                    return PineValue.NumberValue(left.Number * right.Number);
                };
            case "/":
                return truncateDiv
                    ? frame =>
                    {
                        var left = leftEval(frame);
                        var right = rightEval(frame);
                        if (double.IsNaN(left.Number) || double.IsNaN(right.Number) || right.Number == 0)
                            return PineValue.Na;
                        return PineValue.NumberValue(Math.Truncate(left.Number / right.Number));
                    }
                    : frame =>
                    {
                        var left = leftEval(frame);
                        var right = rightEval(frame);
                        if (double.IsNaN(left.Number) || double.IsNaN(right.Number) || right.Number == 0)
                            return PineValue.Na;
                        return PineValue.NumberValue(left.Number / right.Number);
                    };
            case "%":
                return frame =>
                {
                    var left = leftEval(frame);
                    var right = rightEval(frame);
                    if (double.IsNaN(left.Number) || double.IsNaN(right.Number) || right.Number == 0)
                        return PineValue.Na;
                    return PineValue.NumberValue(left.Number % right.Number);
                };
            default:
                return null;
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
        // display.* flags are numbers under a unique type, which the general path would read as na.
        if (op is "+" or "-" && IsDisplayType(leftType) && IsDisplayType(rightType))
        {
            double sign = op == "+" ? 1 : -1;
            return frame => PineValue.NumberValue(leftEval(frame).Number + sign * rightEval(frame).Number);
        }
        bool truncateDiv = _version == 5 && PineOps.IsConstInt(leftType) && PineOps.IsConstInt(rightType);
        if (IsNumericType(leftType) && IsNumericType(rightType) &&
            TryNumericLiteral(binary.Right, out double rightConstant) &&
            NumericRightConstEval(leftEval, op, rightConstant, truncateDiv) is { } rightConst)
            return rightConst;
        if (NumericBinaryEval(leftEval, rightEval, op, leftType, rightType, truncateDiv) is { } numeric)
            return numeric;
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
                PineRunContext.TryBarSeriesName(builtin.Name, out var seriesKind);
                return frame =>
                {
                    int offset = literal ? literalOffset : ReadOffset(indexEval!, frame);
                    if (offset < 0) return PineValue.Na;
                    return frame.Run.ReadBarSeries(seriesKind, offset);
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
        int stepLimit = _options.MaxStepsPerBar;
        return frame =>
        {
            var run = frame.Run;
            int steps = ++run.StepsThisBar;
            if (steps > stepLimit) run.ThrowStepBudget(stepLimit);
            else if ((steps & 1023) == 0) run.CheckTimeBudget();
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
        if (name is "request.security" or "request.security_lower_tf") return LowerRequestSecurity(call, binding, scope);
        var impl = PineBuiltinRegistry.Find(name);
        if (impl is null) return _ => PineValue.Na;
        var resultType = _bound.TypeOf(call);
        int plotIdFast = _plotIds.TryGetValue(call, out int idFast) ? idFast : -1;
        int levelId = _levelIds.TryGetValue(call, out int idLevel) ? idLevel
            : _fillIds.TryGetValue(call, out int idFill) ? idFill : -1;
        var inputSite = _inputSites.TryGetValue(call, out var site) ? site : null;
        if (inputSite is { EnumName: { } enumName })
            inputSite.EnumMembers = _enumValues.Values.Where(v => v.EnumName == enumName).ToList();
        int stateIndex = impl.Stateful ? scope.Layout.AddState() : -1;
        // On a runner answering request.security the script's orders do nothing; the arguments are
        // still lowered so the frames are laid out as on the chart's runner.
        bool inert = _options.Request is not null && PineStrategyRuntime.IsCommand(name);
        if (!inert && !_options.DisableFastPaths &&
            LowerFastPath(name, binding, scope, resultType, plotIdFast, stateIndex) is { } fast)
            return fast;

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
        int plotId = plotIdFast;
        int totalArgs = fixedCount + variadicEvals.Length;
        var args = new PineValue[totalArgs];
        int callLine = call.Span.Line;
        int callColumn = call.Span.Column;
        if (inert) return _ => PineValue.Na;

        return frame =>
        {
            frame.Run.SourceLine = callLine;
            frame.Run.SourceColumn = callColumn;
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
            var ctx = new PineCallContext(frame.Run, state, overload, resultType, argTypes, plotId, levelId,
                inputSite);
            return PineBuiltinRegistry.Invoke(impl, ctx, args);
        };
    }

    private PineEval LowerRequestSecurity(PineCallExpression call, PineCallBinding binding, LowerScope scope)
    {
        var parameters = binding.Builtin!.OverloadsFor(_version)
            .ElementAtOrDefault(Math.Max(0, binding.OverloadIndex))?.Parameters;
        PineExpression? Arg(string name)
        {
            if (parameters is null) return null;
            for (int i = 0; i < parameters.Count && i < binding.Arguments.Count; i++)
                if (parameters[i].Name == name) return binding.Arguments[i];
            return null;
        }
        PineEval? Lower(string name) => Arg(name) is { } expr ? LowerExpression(expr, scope) : null;

        var symbol = Lower("symbol") ?? (_ => PineValue.Na);
        var timeframe = Lower("timeframe") ?? (_ => PineValue.Na);
        var expression = Lower("expression") ?? (_ => PineValue.Na);
        bool lowerTf = binding.Builtin.Name == "request.security_lower_tf";
        // request.security_lower_tf gives arrays of the expression's values; the fallback is one value's.
        var resultType = lowerTf ? (Arg("expression") is { } expr ? _bound.TypeOf(expr) : null) : _bound.TypeOf(call);
        PineValue fallback;
        if (resultType is { Kind: PineTypeKind.Tuple })
        {
            var items = resultType.Arguments.Select(t => PineOps.Default(t, _version)).ToArray();
            fallback = PineValue.ReferenceValue(items);
        }
        else
        {
            fallback = PineOps.Default(resultType, _version);
        }
        var site = new PineRequestSite
        {
            Id = _nextRequestSite++,
            StateIndex = scope.Layout.AddState(),
            Symbol = symbol,
            Timeframe = timeframe,
            Expression = expression,
            Gaps = Lower("gaps"),
            Lookahead = Lower("lookahead"),
            Currency = Lower("currency"),
            IgnoreInvalidTimeframe = Lower("ignore_invalid_timeframe"),
            LowerTf = lowerTf,
            Fallback = fallback,
            Line = call.Span.Line,
            Column = call.Span.Column,
        };
        if (scope == _globalScope) _globalRequestSites.Add(site);
        return site.Evaluate;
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
        bool toIsLiteral = forTo.To is PineLiteralExpression;
        PineEval? byEval = forTo.By is null ? null : LowerExpression(forTo.By, scope);
        PineExec body;
        SourceSpan bodySpan;
        if (forTo.Body is PineBlockStatement singleBlock && singleBlock.Statements.Count == 1)
        {
            body = LowerStatementCore(singleBlock.Statements[0], scope);
            bodySpan = singleBlock.Statements[0].Span;
        }
        else
        {
            body = LowerStatement(forTo.Body, scope);
            bodySpan = forTo.Body.Span;
        }
        var fallback = PineOps.Default(_bound.TypeOf(forTo), _version);
        int version = _version;
        var span = forTo.Span;
        bool checkCompletion = ContainsCompletion(forTo.Body);
        int stepLimit = _options.MaxStepsPerBar;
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
                    bound = version == 6 && !toIsLiteral ? toEval(frame).Number : initialTo;
                    if (double.IsNaN(bound)) break;
                }
                bool proceed = downward ? current >= bound : current <= bound;
                if (!proceed) break;
                var run = frame.Run;
                run.SourceLine = span.Line;
                run.SourceColumn = span.Column;
                int steps = ++run.StepsThisBar;
                if (steps > stepLimit) run.ThrowStepBudget(stepLimit);
                else if ((steps & 1023) == 0) run.CheckTimeBudget();
                frame.Slots[iteratorSlot] = PineValue.NumberValue(current);
                run.SourceLine = bodySpan.Line;
                run.SourceColumn = bodySpan.Column;
                var bodyValue = body(frame);
                if (checkCompletion)
                {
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
        PineExec body;
        SourceSpan bodySpan;
        if (forIn.Body is PineBlockStatement singleBlock && singleBlock.Statements.Count == 1)
        {
            body = LowerStatementCore(singleBlock.Statements[0], scope);
            bodySpan = singleBlock.Statements[0].Span;
        }
        else
        {
            body = LowerStatement(forIn.Body, scope);
            bodySpan = forIn.Body.Span;
        }
        var fallback = PineOps.Default(_bound.TypeOf(forIn), _version);
        var span = forIn.Span;
        bool checkCompletion = ContainsCompletion(forIn.Body);
        int stepLimit = _options.MaxStepsPerBar;
        return frame =>
        {
            var collection = collectionEval(frame);
            if (collection.Reference is not PineArray array)
                throw new PineRuntimeException(PineErrorCodes.NaCollection,
                    "The array a for loop walks over is na");
            var snapshot = array.Items.ToArray();
            PineValue loopValue = fallback;
            for (int index = 0; index < snapshot.Length; index++)
            {
                var run = frame.Run;
                run.SourceLine = span.Line;
                run.SourceColumn = span.Column;
                int steps = ++run.StepsThisBar;
                if (steps > stepLimit) run.ThrowStepBudget(stepLimit);
                else if ((steps & 1023) == 0) run.CheckTimeBudget();
                run.SourceLine = bodySpan.Line;
                run.SourceColumn = bodySpan.Column;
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
                if (checkCompletion)
                {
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
        PineExec body;
        SourceSpan bodySpan;
        if (whileExpr.Body is PineBlockStatement singleBlock && singleBlock.Statements.Count == 1)
        {
            body = LowerStatementCore(singleBlock.Statements[0], scope);
            bodySpan = singleBlock.Statements[0].Span;
        }
        else
        {
            body = LowerStatement(whileExpr.Body, scope);
            bodySpan = whileExpr.Body.Span;
        }
        var fallback = PineOps.Default(_bound.TypeOf(whileExpr), _version);
        var span = whileExpr.Span;
        bool checkCompletion = ContainsCompletion(whileExpr.Body);
        int stepLimit = _options.MaxStepsPerBar;
        return frame =>
        {
            PineValue loopValue = fallback;
            while (PineOps.Truthy(condition(frame)))
            {
                var run = frame.Run;
                run.SourceLine = span.Line;
                run.SourceColumn = span.Column;
                int steps = ++run.StepsThisBar;
                if (steps > stepLimit) run.ThrowStepBudget(stepLimit);
                else if ((steps & 1023) == 0) run.CheckTimeBudget();
                run.SourceLine = bodySpan.Line;
                run.SourceColumn = bodySpan.Column;
                var bodyValue = body(frame);
                if (checkCompletion)
                {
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
                else
                {
                    loopValue = bodyValue;
                }
            }
            return loopValue;
        };
    }
}
