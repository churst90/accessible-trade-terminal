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

        Register("array.get", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            int index = IndexOf(array, args, 1, ctx.Version);
            return array.Items[index];
        });

        Register("array.set", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            int index = IndexOf(array, args, 1, ctx.Version);
            var previous = array.Items[index];
            var run = ctx.Run;
            if (run.JournalActive && !array.IsVarip)
                run.RecordUndo(array, () => array.Items[index] = previous);
            array.Items[index] = args[2];
            return PineValue.Na;
        });

        Register("array.push", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            EnsureCapacity(array, 1);
            int newIndex = array.Items.Count;
            var run = ctx.Run;
            if (run.JournalActive && !array.IsVarip)
                run.RecordUndo(array, () => array.Items.RemoveAt(newIndex));
            array.Items.Add(args[1]);
            return PineValue.Na;
        });

        Register("array.pop", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            if (array.Items.Count == 0) return PineValue.Na;
            int last = array.Items.Count - 1;
            var value = array.Items[last];
            var run = ctx.Run;
            if (run.JournalActive && !array.IsVarip)
                run.RecordUndo(array, () => array.Items.Add(value));
            array.Items.RemoveAt(last);
            return value;
        });

        Register("array.size", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            return PineValue.NumberValue(array.Items.Count);
        });

        Register("array.clear", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            var run = ctx.Run;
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
        });

        Register("array.insert", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            int index = InsertIndex(array, args, 1, ctx.Version);
            EnsureCapacity(array, 1);
            var run = ctx.Run;
            if (run.JournalActive && !array.IsVarip)
                run.RecordUndo(array, () => array.Items.RemoveAt(index));
            array.Items.Insert(index, args[2]);
            return PineValue.Na;
        });

        Register("array.remove", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            int index = IndexOf(array, args, 1, ctx.Version);
            var value = array.Items[index];
            var run = ctx.Run;
            if (run.JournalActive && !array.IsVarip)
                run.RecordUndo(array, () => array.Items.Insert(index, value));
            array.Items.RemoveAt(index);
            return value;
        });

        Register("array.shift", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            if (array.Items.Count == 0) return PineValue.Na;
            var value = array.Items[0];
            var run = ctx.Run;
            if (run.JournalActive && !array.IsVarip)
                run.RecordUndo(array, () => array.Items.Insert(0, value));
            array.Items.RemoveAt(0);
            return value;
        });

        Register("array.unshift", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            EnsureCapacity(array, 1);
            var run = ctx.Run;
            if (run.JournalActive && !array.IsVarip)
                run.RecordUndo(array, () => array.Items.RemoveAt(0));
            array.Items.Insert(0, args[1]);
            return PineValue.Na;
        });

        Register("array.first", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            return array.Items.Count == 0 ? PineValue.Na : array.Items[0];
        });

        Register("array.last", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            return array.Items.Count == 0 ? PineValue.Na : array.Items[^1];
        });

        Register("array.copy", (ctx, args) =>
        {
            var array = ArrayAt(args, 0);
            return PineValue.ReferenceValue(new PineArray(new List<PineValue>(array.Items), array.MaxElements));
        });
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

    private static PineArray ArrayAt(PineValue[] args, int index)
    {
        if (index >= args.Length || args[index].IsMissing || args[index].Reference is not PineArray array)
            throw new PineRuntimeException(PineErrorCodes.NaCollection,
                "The array is na or this value is not an array");
        return array;
    }

    private static int IndexOf(PineArray array, PineValue[] args, int indexArg, int version)
    {
        double raw = indexArg < args.Length && !args[indexArg].IsMissing ? args[indexArg].Number : double.NaN;
        if (double.IsNaN(raw))
            throw new PineRuntimeException(PineErrorCodes.ArrayIndexNa, "The array index is na");
        int rawIndex = (int)Math.Truncate(raw);
        int index = rawIndex;
        if (version == 6 && index < 0) index += array.Items.Count;
        if (index < 0 || index >= array.Items.Count)
            throw new PineRuntimeException(PineErrorCodes.ArrayIndexOutOfRange,
                $"Index {rawIndex.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for an array of {array.Items.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
        return index;
    }

    private static int InsertIndex(PineArray array, PineValue[] args, int indexArg, int version)
    {
        double raw = indexArg < args.Length && !args[indexArg].IsMissing ? args[indexArg].Number : double.NaN;
        if (double.IsNaN(raw))
            throw new PineRuntimeException(PineErrorCodes.ArrayIndexNa, "The array index is na");
        int rawIndex = (int)Math.Truncate(raw);
        int index = rawIndex;
        if (version == 6 && index < 0) index += array.Items.Count;
        if (index < 0 || index > array.Items.Count)
            throw new PineRuntimeException(PineErrorCodes.ArrayIndexOutOfRange,
                $"Index {rawIndex.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for an array of {array.Items.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
        return index;
    }
}
