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
            var values = state.Values;
            if (values.Count < length) return PineValue.Na;
            int lessOrEqual = 0;
            int start = values.Count - length;
            if (!double.IsNaN(source))
            {
                for (int i = 0; i < length; i++)
                {
                    double value = values[start + i];
                    if (!double.IsNaN(value) && value <= source + PineOps.ComparisonTolerance)
                        lessOrEqual++;
                }
            }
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
            // TradingView's position is length * percentage / 100 - 0.5, held inside the window.
            double clamped = Math.Clamp(percentage, 0, 100);
            double index = Math.Clamp(length * clamped / 100.0 - 0.5, 0, length - 1);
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
            var state = (CorrelationState)ctx.State!;
            double first = NumberOrNa(args, 0);
            double second = NumberOrNa(args, 1);
            double product = double.IsNaN(first) || double.IsNaN(second) ? double.NaN : first * second;
            state.X.SetCurrent(first);
            state.Y.SetCurrent(second);
            state.XX.SetCurrent(double.IsNaN(first) ? double.NaN : first * first);
            state.YY.SetCurrent(double.IsNaN(second) ? double.NaN : second * second);
            state.XY.SetCurrent(product);
            if (!TryLength(args, 2, double.NaN, out int length)) return PineValue.Na;
            double sx = SumOfLast(state.X, first, length);
            double sy = SumOfLast(state.Y, second, length);
            double sxx = SumOfLast(state.XX, double.IsNaN(first) ? double.NaN : first * first, length);
            double syy = SumOfLast(state.YY, double.IsNaN(second) ? double.NaN : second * second, length);
            double sxy = SumOfLast(state.XY, product, length);
            if (double.IsNaN(sx) || double.IsNaN(sy) || double.IsNaN(sxx) ||
                double.IsNaN(syy) || double.IsNaN(sxy)) return PineValue.Na;
            double n = length;
            double numerator = n * sxy - sx * sy;
            double varianceProduct = (n * sxx - sx * sx) * (n * syy - sy * sy);
            if (varianceProduct <= 0) return PineValue.Na;
            return PineValue.NumberValue(numerator / Math.Sqrt(varianceProduct));
        }, stateful: true, createState: () => new CorrelationState());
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
            if (double.IsNaN(source)) return PineValue.Na;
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

    // TradingView counts consecutive rises (or falls) against the previous bar; a bar where either value
    // is na leaves the count as it was. The result is true once the count reaches length.
    private static PineValue TaRisingFalling(SeriesState state, PineValue[] args, bool rising)
    {
        double source = NumberOrNa(args, 0);
        var values = state.Values;
        double previous = values.Count > 0 ? values[^1] : double.NaN;
        double count = double.IsNaN(state.Prev) ? 0 : state.Prev;
        if (!double.IsNaN(source) && !double.IsNaN(previous))
        {
            bool moved = rising
                ? source > previous + PineOps.ComparisonTolerance
                : source < previous - PineOps.ComparisonTolerance;
            count = moved ? count + 1 : 0;
        }
        state.SetCurrent(source, count);
        if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.BoolValue(false);
        return PineValue.BoolValue(count >= length);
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
        var values = state.Values;
        int n = values.Count;
        int windowLength = left + right + 1;
        // TradingView answers from bar left + right on, comparing with the last left + right + 1 non-na values.
        if (windowLength <= 0 || ctx.Run.BarIndex < left + right || n < right) return PineValue.Na;
        double candidate;
        int candidateIndex;
        if (right == 0)
        {
            candidate = source;
            candidateIndex = n;
        }
        else
        {
            candidateIndex = n - right;
            candidate = values[candidateIndex];
        }
        if (double.IsNaN(candidate)) return PineValue.Na;
        double tolerance = PineOps.ComparisonTolerance;
        double extreme = double.NaN;
        int got = 0;
        if (!double.IsNaN(source))
        {
            extreme = source;
            got = 1;
        }
        for (int i = n - 1; i >= 0 && got < windowLength; i--)
        {
            double value = values[i];
            if (double.IsNaN(value)) continue;
            if (got == 0) extreme = value;
            else extreme = high ? Math.Max(extreme, value) : Math.Min(extreme, value);
            got++;
        }
        if (got == 0 || Math.Abs(candidate - extreme) > tolerance) return PineValue.Na;
        for (int i = Math.Max(0, candidateIndex - left); i < candidateIndex && i < n; i++)
        {
            double value = values[i];
            if (double.IsNaN(value)) continue;
            if (high ? value > candidate + tolerance : value < candidate - tolerance)
                return PineValue.Na;
        }
        for (int i = candidateIndex + 1; i < n; i++)
        {
            double value = values[i];
            if (double.IsNaN(value)) continue;
            if (high ? value >= candidate - tolerance : value <= candidate + tolerance)
                return PineValue.Na;
        }
        if (right > 0 && !double.IsNaN(source))
        {
            if (high ? source >= candidate - tolerance : source <= candidate + tolerance)
                return PineValue.Na;
        }
        return PineValue.NumberValue(candidate);
    }

}
