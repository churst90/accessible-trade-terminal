using System.Globalization;
using System.Text;
using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryArrays()
    {
        Register("array.new_color", (ctx, args) => NewArray(ctx, args, null));
        Register("array.abs", (ctx, args) =>
        {
            var source = ArrayAt(Arg(args, 0));
            var items = new List<PineValue>(source.Items.Count);
            foreach (var item in source.Items)
                items.Add(double.IsNaN(item.Number) || item.IsMissing
                    ? PineValue.Na : PineValue.NumberValue(Math.Abs(item.Number)));
            return PineValue.ReferenceValue(new PineArray(items, ctx.Options.MaxCollectionElements));
        });
        Register("array.avg", (ctx, args) =>
        {
            var values = NumericValues(Arg(args, 0));
            return values.Count == 0 ? PineValue.Na : PineValue.NumberValue(values.Average());
        });
        Register("array.sum", (ctx, args) =>
        {
            var values = NumericValues(Arg(args, 0));
            return values.Count == 0 ? PineValue.Na : PineValue.NumberValue(values.Sum());
        });
        Register("array.min", (ctx, args) => MinMax(Arg(args, 0), args, min: true));
        Register("array.max", (ctx, args) => MinMax(Arg(args, 0), args, min: false));
        Register("array.range", (ctx, args) =>
        {
            var values = NumericValues(Arg(args, 0));
            if (values.Count == 0) return PineValue.Na;
            return PineValue.NumberValue(values.Max() - values.Min());
        });
        Register("array.mode", (ctx, args) => ArrayMode(Arg(args, 0)));
        Register("array.variance", (ctx, args) =>
        {
            var values = NumericValues(Arg(args, 0));
            bool biased = !Present(args, 1, out var flag) || PineOps.Truthy(flag);
            return Variance(values, biased);
        });
        Register("array.covariance", (ctx, args) => Covariance(args));
        Register("array.percentile_linear_interpolation", (ctx, args) =>
            PercentileLinear(Arg(args, 0), Arg(args, 1)));
        Register("array.percentile_nearest_rank", (ctx, args) =>
            PercentileNearest(Arg(args, 0), Arg(args, 1)));
        Register("array.percentrank", (ctx, args) => PercentRank(args));
        Register("array.standardize", (ctx, args) => Standardize(Arg(args, 0), ctx));
        Register("array.slice", (ctx, args) =>
        {
            var source = ArrayAt(Arg(args, 0));
            int from = IntParam(args, 1, 0);
            int to = IntParam(args, 2, source.Items.Count);
            from = Math.Clamp(from, 0, source.Items.Count);
            to = Math.Clamp(to, from, source.Items.Count);
            var items = source.Items.GetRange(from, to - from);
            return PineValue.ReferenceValue(new PineArray(items, source.MaxElements));
        });
        Register("array.concat", (ctx, args) =>
        {
            var first = ArrayAt(Arg(args, 0));
            var second = ArrayAt(Arg(args, 1));
            EnsureCapacity(first, second.Items.Count);
            var added = new List<PineValue>(second.Items);
            if (ctx.Run.JournalActive && !first.IsVarip)
                ctx.Run.RecordUndo(first, () => first.Items.RemoveRange(first.Items.Count - added.Count, added.Count));
            first.Items.AddRange(added);
            return PineValue.ReferenceValue(first);
        });
        Register("array.fill", (ctx, args) =>
        {
            var array = ArrayAt(Arg(args, 0));
            var value = Arg(args, 1);
            int from = IntParam(args, 2, 0);
            int to = Present(args, 3, out var toValue) && !double.IsNaN(toValue.Number)
                ? (int)Math.Truncate(toValue.Number) : array.Items.Count;
            from = Math.Clamp(from, 0, array.Items.Count);
            to = Math.Clamp(to, from, array.Items.Count);
            var previous = array.Items.GetRange(from, to - from);
            if (ctx.Run.JournalActive && !array.IsVarip)
                ctx.Run.RecordUndo(array, () =>
                {
                    for (int i = 0; i < previous.Count; i++) array.Items[from + i] = previous[i];
                });
            for (int i = from; i < to; i++) array.Items[i] = value;
            return PineValue.Na;
        });
        Register("array.reverse", (ctx, args) =>
        {
            var array = ArrayAt(Arg(args, 0));
            if (array.Items.Count < 2) return PineValue.Na;
            var saved = new List<PineValue>(array.Items);
            if (ctx.Run.JournalActive && !array.IsVarip)
                ctx.Run.RecordUndo(array, () =>
                {
                    array.Items.Clear();
                    array.Items.AddRange(saved);
                });
            array.Items.Reverse();
            return PineValue.Na;
        });
        Register("array.sort", (ctx, args) => ArraySort(ctx, args));
        Register("array.sort_indices", (ctx, args) => ArraySortIndices(ctx, args));
        Register("array.binary_search", (ctx, args) => BinarySearch(ctx, args, BinaryMode.Exact));
        Register("array.binary_search_leftmost", (ctx, args) => BinarySearch(ctx, args, BinaryMode.Leftmost));
        Register("array.binary_search_rightmost", (ctx, args) => BinarySearch(ctx, args, BinaryMode.Rightmost));
        Register("array.indexof", (ctx, args) => IndexOf(ctx, args, last: false));
        Register("array.lastindexof", (ctx, args) => IndexOf(ctx, args, last: true));
        Register("array.includes", (ctx, args) =>
        {
            var array = ArrayAt(Arg(args, 0));
            var target = Arg(args, 1);
            for (int i = 0; i < array.Items.Count; i++)
                if (ValuesEqual(array.Items[i], target)) return PineValue.BoolValue(true);
            return PineValue.BoolValue(false);
        });
        Register("array.every", (ctx, args) =>
        {
            var array = ArrayAt(Arg(args, 0));
            foreach (var item in array.Items)
                if (item.IsMissing || double.IsNaN(item.Number) || item.Number == 0)
                    return PineValue.BoolValue(false);
            return PineValue.BoolValue(true);
        });
        Register("array.some", (ctx, args) =>
        {
            var array = ArrayAt(Arg(args, 0));
            foreach (var item in array.Items)
                if (!item.IsMissing && !double.IsNaN(item.Number) && item.Number != 0)
                    return PineValue.BoolValue(true);
            return PineValue.BoolValue(false);
        });
        Register("array.join", (ctx, args) =>
        {
            var array = ArrayAt(Arg(args, 0));
            string separator = Present(args, 1, out var sep) ? (sep.AsString ?? string.Empty) : string.Empty;
            var kind = PineOps.KindOf(ArgType(ctx, 0)?.ElementType);
            var sb = new StringBuilder();
            for (int i = 0; i < array.Items.Count; i++)
            {
                if (i > 0) sb.Append(separator);
                var item = array.Items[i];
                if (kind == PineTypeKind.String) sb.Append(item.AsString ?? "NaN");
                else if (double.IsNaN(item.Number)) sb.Append("NaN");
                else sb.Append(PineNumberFormat.Default(item.Number, kind == PineTypeKind.Int));
                PineText.Check(sb.Length);
            }
            return PineValue.StringValue(sb.ToString());
        });
    }

    private static List<double> NumericValues(PineValue value)
    {
        var array = ArrayAt(value);
        var values = new List<double>(array.Items.Count);
        foreach (var item in array.Items)
            if (!item.IsMissing && !double.IsNaN(item.Number)) values.Add(item.Number);
        return values;
    }

    private static PineValue MinMax(PineValue arrayValue, PineValue[] args, bool min)
    {
        var values = NumericValues(arrayValue);
        if (values.Count == 0) return PineValue.Na;
        values.Sort();
        int nth = IntParam(args, 1, 0);
        if (nth < 0 || nth >= values.Count) return PineValue.Na;
        return PineValue.NumberValue(min ? values[nth] : values[values.Count - 1 - nth]);
    }

    private static PineValue ArrayMode(PineValue arrayValue)
    {
        var values = NumericValues(arrayValue);
        if (values.Count == 0) return PineValue.Na;
        var counts = new Dictionary<double, int>();
        foreach (double value in values)
            counts[value] = counts.TryGetValue(value, out int count) ? count + 1 : 1;
        int best = counts.Values.Max();
        double result = counts.Where(p => p.Value == best).Select(p => p.Key).Min();
        return PineValue.NumberValue(result);
    }

    private static PineValue Variance(List<double> values, bool biased)
    {
        if (values.Count == 0) return PineValue.Na;
        double mean = values.Average();
        double sum = values.Sum(v => (v - mean) * (v - mean));
        double divisor = biased ? values.Count : values.Count - 1;
        if (divisor <= 0) return PineValue.Na;
        return PineValue.NumberValue(sum / divisor);
    }

    private static PineValue Covariance(PineValue[] args)
    {
        var a = ArrayAt(Arg(args, 0));
        var b = ArrayAt(Arg(args, 1));
        bool biased = !Present(args, 2, out var flag) || PineOps.Truthy(flag);
        int n = Math.Min(a.Items.Count, b.Items.Count);
        var xs = new List<double>();
        var ys = new List<double>();
        for (int i = 0; i < n; i++)
        {
            var x = a.Items[i];
            var y = b.Items[i];
            if (x.IsMissing || y.IsMissing || double.IsNaN(x.Number) || double.IsNaN(y.Number)) continue;
            xs.Add(x.Number); ys.Add(y.Number);
        }
        if (xs.Count == 0) return PineValue.Na;
        double meanX = xs.Average(), meanY = ys.Average();
        double sum = 0;
        for (int i = 0; i < xs.Count; i++) sum += (xs[i] - meanX) * (ys[i] - meanY);
        double divisor = biased ? xs.Count : xs.Count - 1;
        if (divisor <= 0) return PineValue.Na;
        return PineValue.NumberValue(sum / divisor);
    }

    private static PineValue PercentileLinear(PineValue arrayValue, PineValue percentageValue)
    {
        var array = ArrayAt(arrayValue);
        if (array.Items.Count == 0) return PineValue.Na;
        var values = new List<double>(array.Items.Count);
        foreach (var item in array.Items)
        {
            if (item.IsMissing || double.IsNaN(item.Number)) return PineValue.Na;
            values.Add(item.Number);
        }
        double p = percentageValue.IsMissing ? double.NaN : percentageValue.Number;
        if (double.IsNaN(p)) return PineValue.Na;
        values.Sort();
        double position = p / 100.0 * values.Count - 0.5;
        if (position < 0) position = 0;
        if (position > values.Count - 1) position = values.Count - 1;
        int low = (int)Math.Floor(position);
        int high = (int)Math.Ceiling(position);
        if (low == high) return PineValue.NumberValue(values[low]);
        double fraction = position - low;
        return PineValue.NumberValue(values[low] + (values[high] - values[low]) * fraction);
    }

    private static PineValue PercentileNearest(PineValue arrayValue, PineValue percentageValue)
    {
        // TradingView (captured 2026-12-22, 147,105 values): the nearest rank ceil(p / 100 * size)
        // counts every item, na included, with na sorted last, so a high percentage can give na.
        int size = ArrayAt(arrayValue).Items.Count;
        var values = NumericValues(arrayValue);
        if (values.Count == 0) return PineValue.Na;
        double p = percentageValue.IsMissing ? double.NaN : percentageValue.Number;
        if (double.IsNaN(p)) return PineValue.Na;
        values.Sort();
        int index = (int)Math.Ceiling(p / 100.0 * size) - 1;
        index = Math.Clamp(index, 0, size - 1);
        return index < values.Count ? PineValue.NumberValue(values[index]) : PineValue.Na;
    }

    private static PineValue PercentRank(PineValue[] args)
    {
        var array = ArrayAt(Arg(args, 0));
        if (array.Items.Count == 0) return PineValue.Na;
        var indexValue = Arg(args, 1);
        if (indexValue.IsMissing || double.IsNaN(indexValue.Number)) return PineValue.Na;
        int index = ResolveIndex(array, indexValue, 6, allowEnd: false);
        var reference = array.Items[index];
        if (reference.IsMissing || double.IsNaN(reference.Number)) return PineValue.Na;
        int count = 0;
        foreach (var item in array.Items)
        {
            if (item.IsMissing || double.IsNaN(item.Number)) continue;
            if (item.Number < reference.Number) count++;
        }
        int divisor = array.Items.Count - 1;
        if (divisor <= 0) return PineValue.Na;
        return PineValue.NumberValue(100.0 * count / divisor);
    }

    private static PineValue Standardize(PineValue arrayValue, in PineCallContext ctx)
    {
        var array = ArrayAt(arrayValue);
        var values = NumericValues(arrayValue);
        var result = new List<PineValue>(array.Items.Count);
        if (values.Count == 0)
        {
            for (int i = 0; i < array.Items.Count; i++) result.Add(PineValue.Na);
            return PineValue.ReferenceValue(new PineArray(result, ctx.Options.MaxCollectionElements));
        }
        double mean = values.Average();
        double variance = values.Sum(v => (v - mean) * (v - mean)) / values.Count;
        double stdev = Math.Sqrt(variance);
        foreach (var item in array.Items)
        {
            if (item.IsMissing || double.IsNaN(item.Number)) result.Add(PineValue.Na);
            else result.Add(PineValue.NumberValue(stdev == 0 ? double.NaN : (item.Number - mean) / stdev));
        }
        return PineValue.ReferenceValue(new PineArray(result, ctx.Options.MaxCollectionElements));
    }
}
