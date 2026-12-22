using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private enum BinaryMode { Exact, Leftmost, Rightmost }

    private static PineValue ArraySort(in PineCallContext ctx, PineValue[] args)
    {
        var array = ArrayAt(Arg(args, 0));
        bool descending = IsDescending(args, 1);
        var elementType = ArgType(ctx, 0)?.ElementType;
        var order = SortedIndices(array, elementType, descending);
        var sorted = new List<PineValue>(array.Items.Count);
        foreach (int index in order) sorted.Add(array.Items[index]);
        if (ctx.Run.JournalActive && !array.IsVarip)
        {
            var saved = new List<PineValue>(array.Items);
            ctx.Run.RecordUndo(array, () =>
            {
                array.Items.Clear();
                array.Items.AddRange(saved);
            });
        }
        array.Items.Clear();
        array.Items.AddRange(sorted);
        return PineValue.Na;
    }

    private static PineValue ArraySortIndices(in PineCallContext ctx, PineValue[] args)
    {
        var array = ArrayAt(Arg(args, 0));
        bool descending = IsDescending(args, 1);
        var elementType = ArgType(ctx, 0)?.ElementType;
        var indices = SortedIndices(array, elementType, descending: false);
        if (descending) indices.Reverse();
        var items = new List<PineValue>(indices.Count);
        foreach (int index in indices) items.Add(PineValue.NumberValue(index));
        return PineValue.ReferenceValue(new PineArray(items, ctx.Options.MaxCollectionElements));
    }

    private static bool IsDescending(PineValue[] args, int index)
    {
        if (!Present(args, index, out var value) || value.IsMissing) return false;
        return !double.IsNaN(value.Number) && value.Number != 0;
    }

    private static List<int> SortedIndices(PineArray array, PineValueType? elementType, bool descending)
    {
        var indices = new List<int>(array.Items.Count);
        for (int i = 0; i < array.Items.Count; i++) indices.Add(i);
        var comparer = Comparer<int>.Create((i, j) =>
            CompareForSort(array.Items[i], array.Items[j], elementType, descending));
        return indices.OrderBy(i => i, comparer).ToList();
    }

    private static int CompareForSort(PineValue a, PineValue b, PineValueType? type, bool descending)
    {
        bool naA = IsArrayNa(a, type), naB = IsArrayNa(b, type);
        if (naA && naB) return 0;
        if (naA) return 1;
        if (naB) return -1;
        int compare = CompareNonNa(a, b, type);
        return descending ? -compare : compare;
    }

    private static bool IsArrayNa(PineValue value, PineValueType? type)
    {
        if (value.IsMissing) return true;
        var kind = PineOps.KindOf(type);
        if (kind == PineTypeKind.String) return value.AsString is null;
        return double.IsNaN(value.Number);
    }

    private static int CompareNonNa(PineValue a, PineValue b, PineValueType? type)
    {
        if (PineOps.KindOf(type) == PineTypeKind.String)
            return string.CompareOrdinal(a.AsString, b.AsString);
        return a.Number.CompareTo(b.Number);
    }

    private static PineValue BinarySearch(in PineCallContext ctx, PineValue[] args, BinaryMode mode)
    {
        var array = ArrayAt(Arg(args, 0));
        var target = Arg(args, 1);
        var elementType = ArgType(ctx, 0)?.ElementType;
        if (array.Items.Count == 0) return PineValue.NumberValue(-1);
        int count = array.Items.Count;
        int low = 0, high = count - 1;
        if (mode == BinaryMode.Exact)
        {
            while (low <= high)
            {
                int mid = low + (high - low) / 2;
                int cmp = CompareSearch(array.Items[mid], target, elementType);
                if (cmp == 0) return PineValue.NumberValue(mid);
                if (cmp < 0) low = mid + 1;
                else high = mid - 1;
            }
            return PineValue.NumberValue(-1);
        }
        if (mode == BinaryMode.Leftmost)
        {
            int lo = 0, hi = count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                int cmp = CompareSearch(array.Items[mid], target, elementType);
                if (cmp < 0) lo = mid + 1;
                else hi = mid;
            }
            if (lo < count && CompareSearch(array.Items[lo], target, elementType) == 0)
                return PineValue.NumberValue(lo);
            return PineValue.NumberValue(Math.Max(0, lo - 1));
        }
        else
        {
            int lo = 0, hi = count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                int cmp = CompareSearch(array.Items[mid], target, elementType);
                if (cmp <= 0) lo = mid + 1;
                else hi = mid;
            }
            if (lo > 0 && CompareSearch(array.Items[lo - 1], target, elementType) == 0)
                return PineValue.NumberValue(lo - 1);
            return PineValue.NumberValue(lo);
        }
    }

    private static int CompareSearch(PineValue item, PineValue target, PineValueType? type)
    {
        bool itemNa = IsArrayNa(item, type), targetNa = IsArrayNa(target, type);
        if (itemNa && targetNa) return 0;
        if (itemNa) return 1;
        if (targetNa) return -1;
        return CompareNonNa(item, target, type);
    }

    private static PineValue IndexOf(in PineCallContext ctx, PineValue[] args, bool last)
    {
        var array = ArrayAt(Arg(args, 0));
        var target = Arg(args, 1);
        var elementType = ArgType(ctx, 0)?.ElementType;
        if (IsArrayNa(target, elementType)) return PineValue.NumberValue(-1);
        if (last)
        {
            for (int i = array.Items.Count - 1; i >= 0; i--)
                if (!IsArrayNa(array.Items[i], elementType) && CompareNonNa(array.Items[i], target, elementType) == 0)
                    return PineValue.NumberValue(i);
        }
        else
        {
            for (int i = 0; i < array.Items.Count; i++)
                if (!IsArrayNa(array.Items[i], elementType) && CompareNonNa(array.Items[i], target, elementType) == 0)
                    return PineValue.NumberValue(i);
        }
        return PineValue.NumberValue(-1);
    }

    private static bool ValuesEqual(PineValue a, PineValue b)
    {
        if (a.IsMissing || b.IsMissing) return false;
        if (a.Reference is string sa || b.Reference is string sb)
            return a.Reference is string left && b.Reference is string right &&
                   string.Equals(left, right, StringComparison.Ordinal);
        if (double.IsNaN(a.Number) || double.IsNaN(b.Number)) return false;
        return a.Number == b.Number;
    }
}
