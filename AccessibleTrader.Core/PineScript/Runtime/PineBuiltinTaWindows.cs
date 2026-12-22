using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryTaWindows()
    {
        Register("ta.range", (ctx, args) =>
        {
            var state = (NonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            var window = new double[length];
            if (!FillNonNaWindow(state, source, length, window)) return PineValue.Na;
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            for (int i = 0; i < length; i++)
            {
                low = Math.Min(low, window[i]);
                high = Math.Max(high, window[i]);
            }
            return PineValue.NumberValue(high - low);
        }, stateful: true, createState: () => new NonNaState());
        Register("ta.max", (ctx, args) => TaRunningExtreme((RunningExtremeState)ctx.State!, args, true),
            stateful: true, createState: () => new RunningExtremeState());
        Register("ta.min", (ctx, args) => TaRunningExtreme((RunningExtremeState)ctx.State!, args, false),
            stateful: true, createState: () => new RunningExtremeState());
        Register("ta.mode", (ctx, args) =>
        {
            var state = (NonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            var window = new double[length];
            if (!FillNonNaWindow(state, source, length, window)) return PineValue.Na;
            var counts = new Dictionary<double, int>();
            foreach (double value in window)
            {
                counts.TryGetValue(value, out int count);
                counts[value] = count + 1;
            }
            double best = double.NaN;
            int bestCount = -1;
            foreach (var pair in counts)
            {
                if (pair.Value > bestCount || (pair.Value == bestCount && pair.Key < best))
                {
                    best = pair.Key;
                    bestCount = pair.Value;
                }
            }
            return PineValue.NumberValue(best);
        }, stateful: true, createState: () => new NonNaState());
        Register("ta.percentrank", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source, double.NaN);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            var window = new double[length];
            if (!FillAllWindow(state, source, length, window)) return PineValue.Na;
            for (int i = 0; i < length; i++)
                if (double.IsNaN(window[i])) return PineValue.Na;
            int lessOrEqual = 0;
            for (int i = 0; i < length; i++)
                if (window[i] <= source) lessOrEqual++;
            return PineValue.NumberValue(100.0 * lessOrEqual / length);
        }, stateful: true, createState: () => new SeriesState());
        Register("ta.percentile_linear_interpolation", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source, double.NaN);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            double percentage = NumberOrNa(args, 2);
            if (double.IsNaN(percentage)) return PineValue.Na;
            var window = new double[length];
            if (!FillAllWindow(state, source, length, window)) return PineValue.Na;
            for (int i = 0; i < length; i++)
                if (double.IsNaN(window[i])) return PineValue.Na;
            Array.Sort(window);
            double clamped = Math.Clamp(percentage, 0, 100);
            double index = clamped / 100.0 * (length - 1);
            int lower = (int)Math.Floor(index);
            int upper = Math.Min(lower + 1, length - 1);
            double fraction = index - lower;
            return PineValue.NumberValue(window[lower] + (window[upper] - window[lower]) * fraction);
        }, stateful: true, createState: () => new SeriesState());
        Register("ta.percentile_nearest_rank", (ctx, args) =>
        {
            var state = (NonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            double percentage = NumberOrNa(args, 2);
            if (double.IsNaN(percentage)) return PineValue.Na;
            var window = new double[length];
            if (!FillNonNaWindow(state, source, length, window)) return PineValue.Na;
            Array.Sort(window);
            double clamped = Math.Clamp(percentage, 0, 100);
            int rank = (int)Math.Ceiling(clamped / 100.0 * length);
            rank = Math.Clamp(rank, 1, length);
            return PineValue.NumberValue(window[rank - 1]);
        }, stateful: true, createState: () => new NonNaState());
        Register("ta.correlation", (ctx, args) =>
        {
            var state = (PairNonNaState)ctx.State!;
            double first = NumberOrNa(args, 0);
            double second = NumberOrNa(args, 1);
            state.SetCurrent(first, second);
            if (!TryLength(args, 2, double.NaN, out int length)) return PineValue.Na;
            var xs = new double[length];
            var ys = new double[length];
            if (!FillPairWindow(state, first, second, length, xs, ys)) return PineValue.Na;
            double meanX = Mean(xs), meanY = Mean(ys);
            double cov = 0, varX = 0, varY = 0;
            for (int i = 0; i < length; i++)
            {
                double dx = xs[i] - meanX, dy = ys[i] - meanY;
                cov += dx * dy;
                varX += dx * dx;
                varY += dy * dy;
            }
            if (varX <= 0 || varY <= 0) return PineValue.Na;
            return PineValue.NumberValue(cov / Math.Sqrt(varX * varY));
        }, stateful: true, createState: () => new PairNonNaState());
        Register("ta.rising", (ctx, args) => TaRisingFalling((SeriesState)ctx.State!, args, rising: true),
            stateful: true, createState: () => new SeriesState());
        Register("ta.falling", (ctx, args) => TaRisingFalling((SeriesState)ctx.State!, args, rising: false),
            stateful: true, createState: () => new SeriesState());
        Register("ta.valuewhen", (ctx, args) => TaValueWhen((ValueWhenState)ctx.State!, args),
            stateful: true, createState: () => new ValueWhenState());
        Register("ta.cum", (ctx, args) =>
        {
            var state = (CumulativeState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (double.IsNaN(source)) return state.HasValue ? PineValue.NumberValue(state.Sum) : PineValue.Na;
            return PineValue.NumberValue((state.HasValue ? state.Sum : 0) + source);
        }, stateful: true, createState: () => new CumulativeState());
        Register("ta.pivothigh", (ctx, args) => TaPivot(ctx, args, high: true),
            stateful: true, createState: () => new SeriesState());
        Register("ta.pivotlow", (ctx, args) => TaPivot(ctx, args, high: false),
            stateful: true, createState: () => new SeriesState());
    }

    private static PineValue TaRunningExtreme(RunningExtremeState state, PineValue[] args, bool max)
    {
        double source = NumberOrNa(args, 0);
        double best = state.Best;
        if (!double.IsNaN(source))
        {
            best = double.IsNaN(best) ? source : (max ? Math.Max(best, source) : Math.Min(best, source));
        }
        state.SetCurrent(best);
        return double.IsNaN(best) ? PineValue.Na : PineValue.NumberValue(best);
    }

    private static PineValue TaRisingFalling(SeriesState state, PineValue[] args, bool rising)
    {
        double source = NumberOrNa(args, 0);
        state.SetCurrent(source, double.NaN);
        if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.BoolValue(false);
        if (state.Values.Count < length || double.IsNaN(source)) return PineValue.BoolValue(false);
        int index = state.Values.Count - 1;
        bool any = false;
        double extreme = double.NaN;
        for (int i = 0; i < length; i++, index--)
        {
            double value = state.Values[index];
            if (double.IsNaN(value)) continue;
            any = true;
            if (double.IsNaN(extreme))
                extreme = value;
            else
                extreme = rising ? Math.Max(extreme, value) : Math.Min(extreme, value);
        }
        if (!any) return PineValue.BoolValue(false);
        return PineValue.BoolValue(rising ? source > extreme : source < extreme);
    }

    private static PineValue TaValueWhen(ValueWhenState state, PineValue[] args)
    {
        bool condition = Present(args, 0, out var conditionValue) && PineOps.Truthy(conditionValue);
        PineValue source = Present(args, 1, out var sourceValue) ? sourceValue : PineValue.Na;
        if (source.IsMissing) source = PineValue.Na;
        double rawOccurrence = NumberOrNa(args, 2);
        int occurrence = double.IsNaN(rawOccurrence) ? -1 : (int)Math.Truncate(rawOccurrence);
        if (occurrence < 0)
        {
            state.SetCurrent(condition, source);
            return PineValue.Na;
        }
        state.SetCurrent(condition, source);
        int index;
        if (condition)
        {
            if (occurrence == 0) return source;
            index = state.Events.Count - occurrence;
        }
        else
        {
            index = state.Events.Count - 1 - occurrence;
        }
        if (index < 0 || index >= state.Events.Count) return PineValue.Na;
        return state.Events[index];
    }

    private static PineValue TaPivot(in PineCallContext ctx, PineValue[] args, bool high)
    {
        var state = (SeriesState)ctx.State!;
        double source;
        double rawLeft;
        double rawRight;
        if (Present(args, 2, out _))
        {
            source = NumberOrNa(args, 0);
            rawLeft = NumberOrNa(args, 1);
            rawRight = NumberOrNa(args, 2);
        }
        else
        {
            source = ctx.Run.ReadBarSeries(high ? "high" : "low", 0).Number;
            rawLeft = NumberOrNa(args, 0);
            rawRight = NumberOrNa(args, 1);
        }
        state.SetCurrent(source, double.NaN);
        if (double.IsNaN(rawLeft) || double.IsNaN(rawRight) || rawLeft < 0 || rawRight < 0)
            return PineValue.Na;
        int left = (int)Math.Truncate(rawLeft);
        int right = (int)Math.Truncate(rawRight);
        int n = state.Values.Count;
        if (n < left + right) return PineValue.Na;
        double candidate = right == 0 ? source : state.Values[n - right];
        if (double.IsNaN(candidate)) return PineValue.Na;
        for (int offset = 0; offset <= left + right; offset++)
        {
            if (offset == right) continue;
            double value = offset == 0 ? source : state.Values[n - offset];
            if (double.IsNaN(value)) continue;
            if (high ? value > candidate : value < candidate) return PineValue.Na;
        }
        return PineValue.NumberValue(candidate);
    }
}
