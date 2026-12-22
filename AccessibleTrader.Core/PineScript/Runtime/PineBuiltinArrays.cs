using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal sealed class PineArray
{
    public PineArray(int maxElements = PineLimits.MaxCollectionElements)
    {
        Items = new List<PineValue>();
        MaxElements = Math.Max(1, maxElements);
    }

    public PineArray(List<PineValue> items, int maxElements = PineLimits.MaxCollectionElements)
    {
        Items = items;
        MaxElements = Math.Max(1, maxElements);
    }

    public List<PineValue> Items { get; }
    public int MaxElements { get; }

    public bool IsVarip { get; set; }
}

public static partial class PineBuiltinRegistry
{
    private static void RegisterArrays()
    {
        Register("array.new", (ctx, args) => NewArray(ctx, args, null));
        Register("array.new_float", (ctx, args) => NewArray(ctx, args, PineTypeKind.Float));
        Register("array.new_int", (ctx, args) => NewArray(ctx, args, PineTypeKind.Int));
        Register("array.new_bool", (ctx, args) => NewArray(ctx, args, PineTypeKind.Bool));
        Register("array.new_string", (ctx, args) => NewArray(ctx, args, PineTypeKind.String));

        Register("array.from", (ctx, args) =>
        {
            var items = new List<PineValue>();
            foreach (var arg in args)
            {
                if (!arg.IsMissing) items.Add(arg);
            }
            return PineValue.ReferenceValue(new PineArray(items, ctx.Options.MaxCollectionElements));
        });

        Register("array.get", (ctx, args) => ArrayGet(Arg(args, 0), Arg(args, 1), ctx.Version));
        Register("array.set", (ctx, args) =>
            ArraySet(Arg(args, 0), Arg(args, 1), Arg(args, 2), ctx.Version, ctx.Run));
        Register("array.push", (ctx, args) => ArrayPush(Arg(args, 0), Arg(args, 1), ctx.Run));
        Register("array.pop", (ctx, args) => ArrayPop(Arg(args, 0), ctx.Run));
        Register("array.size", (ctx, args) => ArraySize(Arg(args, 0)));
        Register("array.clear", (ctx, args) => ArrayClear(Arg(args, 0), ctx.Run));
        Register("array.insert", (ctx, args) =>
            ArrayInsert(Arg(args, 0), Arg(args, 1), Arg(args, 2), ctx.Version, ctx.Run));
        Register("array.remove", (ctx, args) => ArrayRemove(Arg(args, 0), Arg(args, 1), ctx.Version, ctx.Run));
        Register("array.shift", (ctx, args) => ArrayShift(Arg(args, 0), ctx.Run));
        Register("array.unshift", (ctx, args) => ArrayUnshift(Arg(args, 0), Arg(args, 1), ctx.Run));
        Register("array.first", (ctx, args) => ArrayFirst(Arg(args, 0)));
        Register("array.last", (ctx, args) => ArrayLast(Arg(args, 0)));
        Register("array.median", (ctx, args) =>
        {
            var array = ArrayAt(Arg(args, 0));
            var values = new List<double>();
            foreach (var item in array.Items)
                if (!double.IsNaN(item.Number)) values.Add(item.Number);
            if (values.Count == 0) return PineValue.Na;
            values.Sort();
            int count = values.Count;
            double median = count % 2 == 1 ? values[count / 2]
                : (values[count / 2 - 1] + values[count / 2]) / 2.0;
            return PineValue.NumberValue(median);
        });
        Register("array.stdev", (ctx, args) =>
        {
            var array = ArrayAt(Arg(args, 0));
            bool biased = !Present(args, 1, out var flag) || PineOps.Truthy(flag);
            double sum = 0;
            int count = 0;
            foreach (var item in array.Items)
            {
                if (double.IsNaN(item.Number)) continue;
                sum += item.Number;
                count++;
            }
            if (count == 0) return PineValue.Na;
            double mean = sum / count;
            double squares = 0;
            foreach (var item in array.Items)
            {
                if (double.IsNaN(item.Number)) continue;
                double diff = item.Number - mean;
                squares += diff * diff;
            }
            double divisor = biased ? count : count - 1;
            if (divisor <= 0) return PineValue.Na;
            return PineValue.NumberValue(Math.Sqrt(squares / divisor));
        });
        Register("array.copy", (ctx, args) =>
        {
            var array = ArrayAt(Arg(args, 0));
            return PineValue.ReferenceValue(new PineArray(new List<PineValue>(array.Items), array.MaxElements));
        });
    }

    internal static PineValue ArrayGet(PineValue arrayValue, PineValue indexValue, int version)
    {
        var array = ArrayAt(arrayValue);
        int index = ResolveIndex(array, indexValue, version, allowEnd: false);
        return array.Items[index];
    }

    internal static PineValue ArraySet(PineValue arrayValue, PineValue indexValue, PineValue item,
        int version, PineRunContext run)
    {
        var array = ArrayAt(arrayValue);
        int index = ResolveIndex(array, indexValue, version, allowEnd: false);
        var previous = array.Items[index];
        if (run.JournalActive && !array.IsVarip)
            run.RecordUndo(array, () => array.Items[index] = previous);
        array.Items[index] = item;
        return PineValue.Na;
    }

    internal static PineValue ArrayPush(PineValue arrayValue, PineValue item, PineRunContext run)
    {
        var array = ArrayAt(arrayValue);
        EnsureCapacity(array, 1);
        int newIndex = array.Items.Count;
        if (run.JournalActive && !array.IsVarip)
            run.RecordUndo(array, () => array.Items.RemoveAt(newIndex));
        array.Items.Add(item);
        return PineValue.Na;
    }

    internal static PineValue ArrayPop(PineValue arrayValue, PineRunContext run)
    {
        var array = ArrayAt(arrayValue);
        if (array.Items.Count == 0) return PineValue.Na;
        int last = array.Items.Count - 1;
        var value = array.Items[last];
        if (run.JournalActive && !array.IsVarip)
            run.RecordUndo(array, () => array.Items.Add(value));
        array.Items.RemoveAt(last);
        return value;
    }

    internal static PineValue ArraySize(PineValue arrayValue) =>
        PineValue.NumberValue(ArrayAt(arrayValue).Items.Count);

    internal static PineValue ArrayClear(PineValue arrayValue, PineRunContext run)
    {
        var array = ArrayAt(arrayValue);
        if (run.JournalActive && !array.IsVarip && array.Items.Count > 0)
        {
            var saved = new List<PineValue>(array.Items);
            run.RecordUndo(array, () =>
            {
                array.Items.Clear();
                array.Items.AddRange(saved);
            });
        }
        array.Items.Clear();
        return PineValue.Na;
    }

    internal static PineValue ArrayInsert(PineValue arrayValue, PineValue indexValue, PineValue item,
        int version, PineRunContext run)
    {
        var array = ArrayAt(arrayValue);
        int index = ResolveIndex(array, indexValue, version, allowEnd: true);
        EnsureCapacity(array, 1);
        if (run.JournalActive && !array.IsVarip)
            run.RecordUndo(array, () => array.Items.RemoveAt(index));
        array.Items.Insert(index, item);
        return PineValue.Na;
    }

    internal static PineValue ArrayRemove(PineValue arrayValue, PineValue indexValue, int version, PineRunContext run)
    {
        var array = ArrayAt(arrayValue);
        int index = ResolveIndex(array, indexValue, version, allowEnd: false);
        var value = array.Items[index];
        if (run.JournalActive && !array.IsVarip)
            run.RecordUndo(array, () => array.Items.Insert(index, value));
        array.Items.RemoveAt(index);
        return value;
    }

    internal static PineValue ArrayShift(PineValue arrayValue, PineRunContext run)
    {
        var array = ArrayAt(arrayValue);
        if (array.Items.Count == 0) return PineValue.Na;
        var value = array.Items[0];
        if (run.JournalActive && !array.IsVarip)
            run.RecordUndo(array, () => array.Items.Insert(0, value));
        array.Items.RemoveAt(0);
        return value;
    }

    internal static PineValue ArrayUnshift(PineValue arrayValue, PineValue item, PineRunContext run)
    {
        var array = ArrayAt(arrayValue);
        EnsureCapacity(array, 1);
        if (run.JournalActive && !array.IsVarip)
            run.RecordUndo(array, () => array.Items.RemoveAt(0));
        array.Items.Insert(0, item);
        return PineValue.Na;
    }

    internal static PineValue ArrayFirst(PineValue arrayValue)
    {
        var array = ArrayAt(arrayValue);
        return array.Items.Count == 0 ? PineValue.Na : array.Items[0];
    }

    internal static PineValue ArrayLast(PineValue arrayValue)
    {
        var array = ArrayAt(arrayValue);
        return array.Items.Count == 0 ? PineValue.Na : array.Items[^1];
    }

    private static PineValue NewArray(in PineCallContext ctx, PineValue[] args, PineTypeKind? fixedKind)
    {
        var elementType = ctx.ResultType?.ElementType ?? PineValueType.AnyType;
        if (fixedKind is { } kind)
            elementType = kind switch
            {
                PineTypeKind.Float => PineValueType.FloatType,
                PineTypeKind.Int => PineValueType.IntType,
                PineTypeKind.Bool => PineValueType.BoolType,
                PineTypeKind.String => PineValueType.StringType,
                _ => elementType,
            };
        int size = IntParam(args, 0, 0);
        if (size < 0) size = 0;
        if (size > ctx.Options.MaxCollectionElements)
            throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                $"The array would hold more than {ctx.Options.MaxCollectionElements.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
        PineValue initial;
        if (Present(args, 1, out var supplied))
        {
            initial = supplied;
        }
        else if (elementType.Kind == PineTypeKind.Bool)
        {
            initial = PineValue.BoolValue(false);
        }
        else
        {
            initial = PineOps.Default(elementType, ctx.Version);
            if (elementType.Kind is PineTypeKind.Int or PineTypeKind.Float && double.IsNaN(initial.Number))
                initial = PineValue.Na;
        }
        var items = new List<PineValue>(size);
        for (int i = 0; i < size; i++) items.Add(initial);
        return PineValue.ReferenceValue(new PineArray(items, ctx.Options.MaxCollectionElements));
    }

    private static void EnsureCapacity(PineArray array, int added)
    {
        if ((long)array.Items.Count + added > array.MaxElements)
            throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                $"The array would hold more than {array.MaxElements.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
    }

    private static PineArray ArrayAt(PineValue value)
    {
        if (value.Reference is not PineArray array)
            throw new PineRuntimeException(PineErrorCodes.NaCollection,
                "The array is na or this value is not an array");
        return array;
    }

    private static int ResolveIndex(PineArray array, PineValue indexValue, int version, bool allowEnd)
    {
        double raw = indexValue.IsMissing ? double.NaN : indexValue.Number;
        if (double.IsNaN(raw))
            throw new PineRuntimeException(PineErrorCodes.ArrayIndexNa, "The array index is na");
        int rawIndex = (int)Math.Truncate(raw);
        int index = rawIndex;
        if (version == 6 && index < 0) index += array.Items.Count;
        int limit = allowEnd ? array.Items.Count + 1 : array.Items.Count;
        if (index < 0 || index >= limit)
            throw new PineRuntimeException(PineErrorCodes.ArrayIndexOutOfRange,
                $"Index {rawIndex.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for an array of {array.Items.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
        return index;
    }
}
