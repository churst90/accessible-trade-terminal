using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Core.PineScript.Runtime;

public sealed partial class PineLowering
{
    private PineEval? LowerFastPath(string name, PineCallBinding binding,
        LowerScope scope, PineValueType? resultType, int plotId, int stateIndex)
    {
        if (name is "ta.sma" or "ta.ema" or "ta.rma" or "ta.change" or "ta.highest" or "ta.lowest")
            return LowerTaFastPath(name, binding, scope, stateIndex);
        if (name is "input" or "input.int" or "input.float" or "input.bool" or "input.string"
            or "input.source" or "input.enum" or "input.color" or "input.price"
            or "input.session" or "input.symbol" or "input.text_area" or "input.time"
            or "input.timeframe")
        {
            if (_options.InputOverrides is null && binding.Arguments.Count > 0 &&
                binding.Arguments[0] is { } defaultExpr)
                return LowerExpression(defaultExpr, scope);
            return null;
        }
        if (name is "ta.crossover" or "ta.crossunder")
        {
            if (binding.Arguments.Count < 2 || binding.Arguments[0] is null || binding.Arguments[1] is null)
                return null;
            var aExpr = binding.Arguments[0]!;
            var bExpr = binding.Arguments[1]!;
            var aEval = LowerExpression(aExpr, scope);
            var bEval = LowerExpression(bExpr, scope);
            var typeA = _bound.TypeOf(aExpr);
            var typeB = _bound.TypeOf(bExpr);
            bool over = name == "ta.crossover";
            return frame =>
            {
                var state = (CrossState)(frame.States[stateIndex] ??= new CrossState());
                var aValue = aEval(frame);
                var bValue = bEval(frame);
                if (aValue.IsMissing) aValue = PineValue.Na;
                if (bValue.IsMissing) bValue = PineValue.Na;
                return PineTaFast.Cross(state, aValue, bValue, typeA, typeB, over);
            };
        }
        if (name == "fixnan" && stateIndex >= 0 && binding.Arguments.Count >= 1 &&
            binding.Arguments[0] is { } fixExpr)
        {
            var sourceEval = LowerExpression(fixExpr, scope);
            var sourceType = _bound.TypeOf(fixExpr);
            var fallback = PineOps.Default(resultType, _version);
            return frame =>
            {
                var state = (FixnanState)(frame.States[stateIndex] ??= new FixnanState());
                var source = sourceEval(frame);
                if (!source.IsMissing)
                {
                    if (!PineOps.IsNa(source, sourceType))
                    {
                        state.SetCurrent(source);
                        return source;
                    }
                }
                return state.HasValue ? state.Last : fallback;
            };
        }
        if (name is "math.max" or "math.min")
        {
            // Both are variadic: the binder leaves the variadic parameter's slot empty and puts the extra
            // arguments in VariadicArguments, after the fixed ones in source order.
            var argExprs = binding.Arguments.Where(a => a is not null).Select(a => a!)
                .Concat(binding.VariadicArguments).ToList();
            if (argExprs.Count == 0) return null;
            var argEvals = new PineEval[argExprs.Count];
            for (int i = 0; i < argEvals.Length; i++)
                argEvals[i] = LowerExpression(argExprs[i], scope);
            bool max = name == "math.max";
            return frame =>
            {
                bool any = false;
                double result = max ? double.NegativeInfinity : double.PositiveInfinity;
                for (int i = 0; i < argEvals.Length; i++)
                {
                    var value = argEvals[i](frame);
                    if (value.IsMissing) continue;
                    any = true;
                    if (double.IsNaN(value.Number)) return PineValue.Na;
                    result = max ? Math.Max(result, value.Number) : Math.Min(result, value.Number);
                }
                return any ? PineValue.NumberValue(result) : PineValue.Na;
            };
        }
        if (name == "plot" && binding.Arguments.Count > 0)
        {
            var seriesExpr = binding.Arguments[0];
            if (seriesExpr is null) return null;
            var seriesEval = LowerExpression(seriesExpr, scope);
            string? fixedTitle = null;
            PineEval? titleEval = null;
            int count = binding.Arguments.Count;
            var extraEvals = new PineEval?[count];
            for (int i = 1; i < count; i++)
            {
                var argExpr = binding.Arguments[i];
                if (argExpr is null) continue;
                if (i == 1 && argExpr is AccessibleTrader.Core.PineScript.Syntax.PineLiteralExpression
                    { Kind: AccessibleTrader.Core.PineScript.Syntax.PineLiteralKind.String, Value: string literal })
                {
                    fixedTitle = literal;
                    continue;
                }
                var eval = LowerExpression(argExpr, scope);
                if (i == 1) titleEval = eval;
                else extraEvals[i] = eval;
            }
            return frame =>
            {
                var series = seriesEval(frame);
                double value = series.IsMissing ? double.NaN : series.Number;
                string? title = titleEval is null ? fixedTitle : titleEval(frame).AsString;
                for (int i = 2; i < count; i++) extraEvals[i]?.Invoke(frame);
                frame.Run.Plots.Record(plotId, title, frame.Run.BarIndex, value, PinePlotKind.Line);
                return PineValue.Na;
            };
        }
        if (name is "array.get" or "array.set" or "array.push" or "array.pop" or "array.size"
            or "array.clear" or "array.insert" or "array.remove" or "array.shift" or "array.unshift"
            or "array.first" or "array.last")
            return LowerArrayFastPath(name, binding, scope);
        if (name == "nz" && binding.Arguments.Count is 1 or 2)
        {
            var sourceExpr = binding.Arguments[0];
            if (sourceExpr is null) return null;
            var sourceEval = LowerExpression(sourceExpr, scope);
            var sourceType = _bound.TypeOf(sourceExpr);
            PineEval? replacement = null;
            if (binding.Arguments.Count == 2 && binding.Arguments[1] is { } replExpr)
                replacement = LowerExpression(replExpr, scope);
            var kind = PineOps.KindOf(sourceType);
            var defaultKind = PineOps.KindOf(resultType);
            return frame =>
            {
                var value = sourceEval(frame);
                bool isNa = kind is PineTypeKind.String or PineTypeKind.Array or PineTypeKind.Matrix
                    or PineTypeKind.Map or PineTypeKind.User or PineTypeKind.Reference or PineTypeKind.Tuple
                    or PineTypeKind.Enum or PineTypeKind.AnyEnum or PineTypeKind.Unique
                    ? PineOps.IsNa(value, kind)
                    : double.IsNaN(value.Number);
                if (!isNa) return value;
                if (replacement is not null) return replacement(frame);
                return defaultKind switch
                {
                    PineTypeKind.Int or PineTypeKind.Float or PineTypeKind.Color => PineValue.NumberValue(0),
                    PineTypeKind.Bool => PineValue.BoolValue(false),
                    PineTypeKind.String => PineValue.StringValue(string.Empty),
                    _ => PineValue.Na,
                };
            };
        }
        return null;
    }

    private bool TryResolveSimpleName(PineExpression? expression, LowerScope scope,
        out bool isGlobal, out int slot)
    {
        isGlobal = false;
        slot = -1;
        if (expression is not AccessibleTrader.Core.PineScript.Syntax.PineNameExpression name) return false;
        var symbol = _bound.SymbolOf(name);
        if (symbol is null || symbol.Kind is not (PineSymbolKind.Variable or PineSymbolKind.Parameter
            or PineSymbolKind.LoopVariable)) return false;
        return scope.TryResolve(symbol, out isGlobal, out slot);
    }

    private PineEval? LowerTaFastPath(string name, PineCallBinding binding, LowerScope scope, int stateIndex)
    {
        switch (name)
        {
            case "ta.sma":
            case "ta.ema":
            case "ta.rma":
            {
                if (binding.Arguments.Count < 2) return null;
                var sourceExpr = binding.Arguments[0];
                if (sourceExpr is null) return null;
                var sourceEval = LowerExpression(sourceExpr, scope);
                var lengthExpr = binding.Arguments[1];
                PineEval? lengthEval = lengthExpr is null ? null : LowerExpression(lengthExpr, scope);
                bool wilder = name == "ta.rma";
                bool isSma = name == "ta.sma";
                return frame =>
                {
                    if (isSma)
                    {
                        var nonNa = (NonNaState)(frame.States[stateIndex] ??= new NonNaState());
                        double sourceSma = sourceEval(frame).Number;
                        double lengthSma = lengthEval is null ? double.NaN : lengthEval(frame).Number;
                        return PineBuiltinRegistry.TaSma(nonNa, sourceSma, lengthSma);
                    }
                    var state = (SeriesState)(frame.States[stateIndex] ??= new SeriesState { SkipNa = true });
                    double source = sourceEval(frame).Number;
                    double length = lengthEval is null ? double.NaN : lengthEval(frame).Number;
                    return PineBuiltinRegistry.TaSmoothed(state, source, length, wilder);
                };
            }
            case "ta.change":
            {
                if (binding.Arguments.Count < 1 || binding.Arguments[0] is null) return null;
                var sourceEval = LowerExpression(binding.Arguments[0]!, scope);
                PineEval? lengthEval = binding.Arguments.Count > 1 && binding.Arguments[1] is { } lenExpr
                    ? LowerExpression(lenExpr, scope)
                    : null;
                return frame =>
                {
                    var state = (SeriesState)(frame.States[stateIndex] ??= new SeriesState());
                    double source = sourceEval(frame).Number;
                    double length = lengthEval is null ? 1 : lengthEval(frame).Number;
                    return PineBuiltinRegistry.TaChangeValue(state, source, length);
                };
            }
            case "ta.highest":
            case "ta.lowest":
            {
                bool highest = name == "ta.highest";
                if (binding.Arguments.Count == 1)
                {
                    if (binding.Arguments[0] is null) return null;
                    var lengthEval = LowerExpression(binding.Arguments[0]!, scope);
                    return frame =>
                    {
                        var state = (NonNaState)(frame.States[stateIndex] ??= new NonNaState());
                        double source = frame.Run.ReadBarSeries(highest ? "high" : "low", 0).Number;
                        double length = lengthEval(frame).Number;
                        return PineBuiltinRegistry.TaHighestLowest(state, source, length, highest, frame.Run.BarIndex);
                    };
                }
                if (binding.Arguments.Count < 2 || binding.Arguments[0] is null || binding.Arguments[1] is null)
                    return null;
                var sourceEval = LowerExpression(binding.Arguments[0]!, scope);
                var lengthEval2 = LowerExpression(binding.Arguments[1]!, scope);
                return frame =>
                {
                    var state = (NonNaState)(frame.States[stateIndex] ??= new NonNaState());
                    double source = sourceEval(frame).Number;
                    double length = lengthEval2(frame).Number;
                    return PineBuiltinRegistry.TaHighestLowest(state, source, length, highest, frame.Run.BarIndex);
                };
            }
            default:
                return null;
        }
    }

    private PineEval? LowerArrayFastPath(string name, PineCallBinding binding, LowerScope scope)
    {
        int count = binding.Arguments.Count;
        switch (name)
        {
            case "array.get" when count == 2:
            case "array.set" when count == 3:
            case "array.push" when count == 2:
            case "array.pop" when count == 1:
            case "array.size" when count == 1:
            case "array.clear" when count == 1:
            case "array.insert" when count == 3:
            case "array.remove" when count == 2:
            case "array.shift" when count == 1:
            case "array.unshift" when count == 2:
            case "array.first" when count == 1:
            case "array.last" when count == 1:
                break;
            default:
                return null;
        }
        var evals = new PineEval[count];
        for (int i = 0; i < count; i++)
        {
            var expr = binding.Arguments[i];
            if (expr is null) return null;
            evals[i] = LowerExpression(expr, scope);
        }
        int version = _version;
        switch (name)
        {
            case "array.get":
            {
                bool arrSimple = TryResolveSimpleName(binding.Arguments[0], scope, out bool arrGlobal, out int arrSlot);
                bool idxSimple = TryResolveSimpleName(binding.Arguments[1], scope, out bool idxGlobal, out int idxSlot);
                PineEval? arrEval = arrSimple ? null : LowerExpression(binding.Arguments[0]!, scope);
                PineEval? idxEval = idxSimple ? null : LowerExpression(binding.Arguments[1]!, scope);
                return frame =>
                {
                    var arrayValue = arrSimple
                        ? (arrGlobal ? frame.Root.Slots[arrSlot] : frame.Slots[arrSlot])
                        : arrEval!(frame);
                    if (arrayValue.Reference is not PineArray array)
                        throw new PineRuntimeException(PineErrorCodes.NaCollection,
                            "The array is na or this value is not an array");
                    var indexValue = idxSimple
                        ? (idxGlobal ? frame.Root.Slots[idxSlot] : frame.Slots[idxSlot])
                        : idxEval!(frame);
                    double raw = indexValue.IsMissing ? double.NaN : indexValue.Number;
                    if (double.IsNaN(raw))
                        throw new PineRuntimeException(PineErrorCodes.ArrayIndexNa, "The array index is na");
                    int rawIndex = (int)Math.Truncate(raw);
                    int index = rawIndex;
                    if (version == 6 && index < 0) index += array.Items.Count;
                    if (index < 0 || index >= array.Items.Count)
                        throw new PineRuntimeException(PineErrorCodes.ArrayIndexOutOfRange,
                            $"Index {rawIndex.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for an array of {array.Items.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
                    return array.Items[index];
                };
            }
            case "array.size":
            {
                bool arrSimple = TryResolveSimpleName(binding.Arguments[0], scope, out bool arrGlobal, out int arrSlot);
                PineEval? arrEval = arrSimple ? null : LowerExpression(binding.Arguments[0]!, scope);
                return frame =>
                {
                    var arrayValue = arrSimple
                        ? (arrGlobal ? frame.Root.Slots[arrSlot] : frame.Slots[arrSlot])
                        : arrEval!(frame);
                    if (arrayValue.Reference is not PineArray array)
                        throw new PineRuntimeException(PineErrorCodes.NaCollection,
                            "The array is na or this value is not an array");
                    return PineValue.NumberValue(array.Items.Count);
                };
            }
            case "array.push":
            {
                var arrEval = evals[0];
                var itemEval = evals[1];
                return frame =>
                {
                    var arrayValue = arrEval(frame);
                    if (arrayValue.Reference is not PineArray array)
                        throw new PineRuntimeException(PineErrorCodes.NaCollection,
                            "The array is na or this value is not an array");
                    if (array.Items.Count + 1 > array.MaxElements)
                        throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                            $"The array would hold more than {array.MaxElements.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
                    int newIndex = array.Items.Count;
                    var run = frame.Run;
                    if (run.JournalActive && !array.IsVarip)
                        run.RecordUndo(array, () => array.Items.RemoveAt(newIndex));
                    array.Items.Add(itemEval(frame));
                    return PineValue.Na;
                };
            }
            case "array.shift":
            {
                var arrEval = evals[0];
                return frame =>
                {
                    var arrayValue = arrEval(frame);
                    if (arrayValue.Reference is not PineArray array)
                        throw new PineRuntimeException(PineErrorCodes.NaCollection,
                            "The array is na or this value is not an array");
                    if (array.Items.Count == 0) return PineValue.Na;
                    var value = array.Items[0];
                    var run = frame.Run;
                    if (run.JournalActive && !array.IsVarip)
                        run.RecordUndo(array, () => array.Items.Insert(0, value));
                    array.Items.RemoveAt(0);
                    return value;
                };
            }
            case "array.set":
            {
                var arrEval = evals[0];
                var idxEval = evals[1];
                var itemEval = evals[2];
                return frame =>
                {
                    var arrayValue = arrEval(frame);
                    if (arrayValue.Reference is not PineArray array)
                        throw new PineRuntimeException(PineErrorCodes.NaCollection,
                            "The array is na or this value is not an array");
                    var indexValue = idxEval(frame);
                    double raw = indexValue.IsMissing ? double.NaN : indexValue.Number;
                    if (double.IsNaN(raw))
                        throw new PineRuntimeException(PineErrorCodes.ArrayIndexNa, "The array index is na");
                    int rawIndex = (int)Math.Truncate(raw);
                    int index = rawIndex;
                    if (version == 6 && index < 0) index += array.Items.Count;
                    if (index < 0 || index >= array.Items.Count)
                        throw new PineRuntimeException(PineErrorCodes.ArrayIndexOutOfRange,
                            $"Index {rawIndex.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for an array of {array.Items.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
                    var previous = array.Items[index];
                    var item = itemEval(frame);
                    var run = frame.Run;
                    if (run.JournalActive && !array.IsVarip)
                        run.RecordUndo(array, () => array.Items[index] = previous);
                    array.Items[index] = item;
                    return PineValue.Na;
                };
            }
        }
        return name switch
        {
            "array.pop" => frame => PineBuiltinRegistry.ArrayPop(evals[0](frame), frame.Run),
            "array.clear" => frame => PineBuiltinRegistry.ArrayClear(evals[0](frame), frame.Run),
            "array.insert" => frame => PineBuiltinRegistry.ArrayInsert(
                evals[0](frame), evals[1](frame), evals[2](frame), version, frame.Run),
            "array.remove" => frame => PineBuiltinRegistry.ArrayRemove(
                evals[0](frame), evals[1](frame), version, frame.Run),
            "array.unshift" => frame => PineBuiltinRegistry.ArrayUnshift(evals[0](frame), evals[1](frame), frame.Run),
            "array.first" => frame => PineBuiltinRegistry.ArrayFirst(evals[0](frame)),
            "array.last" => frame => PineBuiltinRegistry.ArrayLast(evals[0](frame)),
            _ => null,
        };
    }
}
