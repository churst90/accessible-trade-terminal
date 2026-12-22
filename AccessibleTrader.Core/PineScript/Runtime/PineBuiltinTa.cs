namespace AccessibleTrader.Core.PineScript.Runtime;

internal sealed class SeriesState : IPineRollbackState
{
    public List<double> Values { get; set; } = new();
    public double Prev = double.NaN;

    public object Snapshot() => new SeriesState
    {
        Values = new List<double>(Values),
        Prev = Prev,
    };

    public void Restore(object snapshot)
    {
        var other = (SeriesState)snapshot;
        Prev = other.Prev;
        Values.Clear();
        Values.AddRange(other.Values);
    }
}

internal sealed class CrossState : IPineRollbackState
{
    public bool HasPrev;
    public double PrevA = double.NaN;
    public double PrevB = double.NaN;

    public object Snapshot() => new CrossState
    {
        HasPrev = HasPrev,
        PrevA = PrevA,
        PrevB = PrevB,
    };

    public void Restore(object snapshot)
    {
        var other = (CrossState)snapshot;
        HasPrev = other.HasPrev;
        PrevA = other.PrevA;
        PrevB = other.PrevB;
    }
}

public static partial class PineBuiltinRegistry
{
    private static void TrimHistory(List<double> values)
    {
        if (values.Count <= PineLimits.MaxHistory) return;
        values.RemoveRange(0, values.Count - PineLimits.MaxHistory);
    }

    private static bool TryLength(PineValue[] args, int index, double fallback, out int length, bool allowZero = false)
    {
        double raw = fallback;
        if (Present(args, index, out var value)) raw = value.Number;
        if (double.IsNaN(raw) || double.IsInfinity(raw)) { length = 0; return false; }
        double truncated = Math.Truncate(raw);
        if (truncated < (allowZero ? 0 : 1) || truncated > PineLimits.MaxHistory)
        {
            length = 0;
            return false;
        }
        length = (int)truncated;
        return true;
    }

    private static double SmaOfLast(List<double> values, int length)
    {
        if (length <= 0 || values.Count < length) return double.NaN;
        double sum = 0;
        int start = values.Count - length;
        for (int i = start; i < values.Count; i++)
        {
            double value = values[i];
            if (double.IsNaN(value)) return double.NaN;
            sum += value;
        }
        return sum / length;
    }

    private static void RegisterTa()
    {
        Register("ta.sma", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.Values.Add(source);
            TrimHistory(state.Values);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            double sma = SmaOfLast(state.Values, length);
            return PineValue.NumberValue(sma);
        }, stateful: true, createState: () => new SeriesState());

        Register("ta.rma", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.Values.Add(source);
            TrimHistory(state.Values);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            if (double.IsNaN(state.Prev))
            {
                double sma = SmaOfLast(state.Values, length);
                if (double.IsNaN(sma)) return PineValue.Na;
                state.Prev = sma;
                return PineValue.NumberValue(sma);
            }
            double alpha = 1.0 / length;
            double next = alpha * source + (1.0 - alpha) * state.Prev;
            state.Prev = next;
            return PineValue.NumberValue(next);
        }, stateful: true, createState: () => new SeriesState());

        Register("ta.ema", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.Values.Add(source);
            TrimHistory(state.Values);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            if (double.IsNaN(state.Prev))
            {
                double sma = SmaOfLast(state.Values, length);
                if (double.IsNaN(sma)) return PineValue.Na;
                state.Prev = sma;
                return PineValue.NumberValue(sma);
            }
            double alpha = 2.0 / (length + 1.0);
            double next = alpha * source + (1.0 - alpha) * state.Prev;
            state.Prev = next;
            return PineValue.NumberValue(next);
        }, stateful: true, createState: () => new SeriesState());

        Register("ta.change", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.Values.Add(source);
            TrimHistory(state.Values);
            if (!TryLength(args, 1, 1, out int length, allowZero: true)) return PineValue.Na;
            if (length == 0)
                return double.IsNaN(source) ? PineValue.Na : PineValue.NumberValue(0);
            if (state.Values.Count <= length) return PineValue.Na;
            double previous = state.Values[state.Values.Count - 1 - length];
            if (double.IsNaN(previous) || double.IsNaN(source)) return PineValue.Na;
            return PineValue.NumberValue(source - previous);
        }, stateful: true, createState: () => new SeriesState());

        Register("ta.highest", (ctx, args) => HighestLowest(ctx, args, true),
            stateful: true, createState: () => new SeriesState());
        Register("ta.lowest", (ctx, args) => HighestLowest(ctx, args, false),
            stateful: true, createState: () => new SeriesState());

        Register("ta.crossover", (ctx, args) =>
        {
            var state = (CrossState)ctx.State!;
            double a = NumberOrNa(args, 0);
            double b = NumberOrNa(args, 1);
            var aValue = PineValue.NumberValue(a);
            var bValue = PineValue.NumberValue(b);
            var prevA = PineValue.NumberValue(state.PrevA);
            var prevB = PineValue.NumberValue(state.PrevB);
            bool crossed = state.HasPrev &&
                PineOps.GreaterThan(aValue, bValue, ArgType(ctx, 0), ArgType(ctx, 1)) &&
                PineOps.LessOrEqual(prevA, prevB, ArgType(ctx, 0), ArgType(ctx, 1));
            state.PrevA = a;
            state.PrevB = b;
            state.HasPrev = true;
            return PineValue.BoolValue(crossed);
        }, stateful: true, createState: () => new CrossState());

        Register("ta.crossunder", (ctx, args) =>
        {
            var state = (CrossState)ctx.State!;
            double a = NumberOrNa(args, 0);
            double b = NumberOrNa(args, 1);
            var aValue = PineValue.NumberValue(a);
            var bValue = PineValue.NumberValue(b);
            var prevA = PineValue.NumberValue(state.PrevA);
            var prevB = PineValue.NumberValue(state.PrevB);
            bool crossed = state.HasPrev &&
                PineOps.LessThan(aValue, bValue, ArgType(ctx, 0), ArgType(ctx, 1)) &&
                PineOps.GreaterOrEqual(prevA, prevB, ArgType(ctx, 0), ArgType(ctx, 1));
            state.PrevA = a;
            state.PrevB = b;
            state.HasPrev = true;
            return PineValue.BoolValue(crossed);
        }, stateful: true, createState: () => new CrossState());
    }

    private static PineValue HighestLowest(in PineCallContext ctx, PineValue[] args, bool highest)
    {
        var state = (SeriesState)ctx.State!;
        double source;
        int lengthIndex;
        if (Present(args, 1, out _))
        {
            source = NumberOrNa(args, 0);
            lengthIndex = 1;
        }
        else
        {
            source = ctx.Run.ReadBarSeries(highest ? "high" : "low", 0).Number;
            lengthIndex = 0;
        }
        state.Values.Add(source);
        TrimHistory(state.Values);
        if (!TryLength(args, lengthIndex, double.NaN, out int length)) return PineValue.Na;
        if (state.Values.Count < length) return PineValue.Na;
        bool any = false;
        double result = highest ? double.NegativeInfinity : double.PositiveInfinity;
        int start = state.Values.Count - length;
        for (int i = start; i < state.Values.Count; i++)
        {
            double value = state.Values[i];
            if (double.IsNaN(value)) continue;
            any = true;
            result = highest ? Math.Max(result, value) : Math.Min(result, value);
        }
        return any ? PineValue.NumberValue(result) : PineValue.Na;
    }
}
