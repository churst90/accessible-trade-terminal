using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

/// <summary>
/// A stateful built-in keeps one value per bar, as a Pine series does: every call on a bar overwrites the
/// bar's pending value, and the frame's commit at the end of the bar moves it into the history. A call made
/// three times in a loop therefore sees the previous BARS, never its own earlier calls on this bar, and a call
/// skipped on a bar adds nothing for that bar (TradingView, probe v6f).
/// </summary>
internal interface IPineBarState
{
    void CommitBar();
}

internal sealed class SeriesState : IPineRollbackState, IPineBarState
{
    // Committed source values, one per bar the call ran on, oldest first.
    public List<double> Values { get; set; } = new();
    // The committed previous result (ta.rma, ta.ema).
    public double Prev = double.NaN;
    // ta.rma and ta.ema ignore na source values; ta.sma and the rest keep them.
    public bool SkipNa;
    private bool _pending;
    private double _pendingValue;
    private double _pendingPrev;

    /// <summary>The number of values including the current one.</summary>
    public int Count => Values.Count + 1;

    /// <summary>The value <paramref name="back"/> calls ago; 0 is the current one.</summary>
    public double At(int back, double current) => back == 0 ? current : Values[Values.Count - back];

    public void SetCurrent(double value, double result)
    {
        _pending = true;
        _pendingValue = value;
        _pendingPrev = result;
    }

    public void CommitBar()
    {
        if (!_pending) return;
        _pending = false;
        if (SkipNa && double.IsNaN(_pendingValue)) return;
        Values.Add(_pendingValue);
        // Trim in batches so a long run does not shift the list on every bar.
        if (Values.Count > 2 * PineLimits.MaxHistory)
            Values.RemoveRange(0, Values.Count - PineLimits.MaxHistory);
        Prev = _pendingPrev;
    }

    public object Snapshot() => new SeriesState
    {
        Values = new List<double>(Values),
        Prev = Prev,
        SkipNa = SkipNa,
        _pending = _pending,
        _pendingValue = _pendingValue,
        _pendingPrev = _pendingPrev,
    };

    public void Restore(object snapshot)
    {
        var other = (SeriesState)snapshot;
        Prev = other.Prev;
        SkipNa = other.SkipNa;
        _pending = other._pending;
        _pendingValue = other._pendingValue;
        _pendingPrev = other._pendingPrev;
        Values.Clear();
        Values.AddRange(other.Values);
    }
}

internal static class PineTaFast
{
    public static PineValue Cross(CrossState state, PineValue aValue, PineValue bValue,
        PineValueType? typeA, PineValueType? typeB, bool over)
    {
        var prevA = PineValue.NumberValue(state.PrevA);
        var prevB = PineValue.NumberValue(state.PrevB);
        bool crossed = state.HasPrev && (over
            ? PineOps.GreaterThan(aValue, bValue, typeA, typeB) && PineOps.LessOrEqual(prevA, prevB, typeA, typeB)
            : PineOps.LessThan(aValue, bValue, typeA, typeB) && PineOps.GreaterOrEqual(prevA, prevB, typeA, typeB));
        state.SetCurrent(aValue.Number, bValue.Number);
        return PineValue.BoolValue(crossed);
    }
}

internal sealed class CrossState : IPineRollbackState, IPineBarState
{
    public bool HasPrev;
    public double PrevA = double.NaN;
    public double PrevB = double.NaN;
    private bool _pending;
    private double _pendingA;
    private double _pendingB;

    public void SetCurrent(double a, double b)
    {
        _pending = true;
        _pendingA = a;
        _pendingB = b;
    }

    public void CommitBar()
    {
        if (!_pending) return;
        PrevA = _pendingA;
        PrevB = _pendingB;
        HasPrev = true;
        _pending = false;
    }

    public object Snapshot() => new CrossState
    {
        HasPrev = HasPrev,
        PrevA = PrevA,
        PrevB = PrevB,
        _pending = _pending,
        _pendingA = _pendingA,
        _pendingB = _pendingB,
    };

    public void Restore(object snapshot)
    {
        var other = (CrossState)snapshot;
        HasPrev = other.HasPrev;
        PrevA = other.PrevA;
        PrevB = other.PrevB;
        _pending = other._pending;
        _pendingA = other._pendingA;
        _pendingB = other._pendingB;
    }
}

public static partial class PineBuiltinRegistry
{
    private static bool TryLength(PineValue[] args, int index, double fallback, out int length, bool allowZero = false)
    {
        double raw = fallback;
        if (Present(args, index, out var value)) raw = value.Number;
        return TryLengthRaw(raw, allowZero, out length);
    }

    internal static bool TryLengthRaw(double raw, bool allowZero, out int length)
    {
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

    internal static PineValue TaSma(SeriesState state, double source, double rawLength)
    {
        state.SetCurrent(source, double.NaN);
        if (!TryLengthRaw(rawLength, false, out int length)) return PineValue.Na;
        return PineValue.NumberValue(SmaOfLast(state, source, length));
    }

    // ta.rma and ta.ema ignore na values in the source: an na bar advances neither the seeding count
    // nor the recursion, and reports the previous result (na before it is seeded).
    internal static PineValue TaSmoothed(SeriesState state, double source, double rawLength, bool wilder)
    {
        state.SkipNa = true;
        if (double.IsNaN(source))
        {
            state.SetCurrent(source, state.Prev);
            return PineValue.NumberValue(state.Prev);
        }
        if (!TryLengthRaw(rawLength, false, out int length))
        {
            state.SetCurrent(source, double.NaN);
            return PineValue.Na;
        }
        double result;
        if (double.IsNaN(state.Prev))
            result = SmaOfLastSkippingCurrent(state, source, length);
        else
        {
            double alpha = wilder ? 1.0 / length : 2.0 / (length + 1.0);
            result = alpha * source + (1.0 - alpha) * state.Prev;
        }
        state.SetCurrent(source, result);
        return PineValue.NumberValue(result);
    }

    private static double SmaOfLastSkippingCurrent(SeriesState state, double current, int length)
    {
        if (length <= 0) return double.NaN;
        var values = state.Values;
        if (values.Count < length - 1) return double.NaN;
        double sum = current;
        int index = values.Count - 1;
        for (int back = 1; back < length; back++, index--)
            sum += values[index];
        return sum / length;
    }

    internal static PineValue TaChangeValue(SeriesState state, double source, double rawLength)
    {
        state.SetCurrent(source, double.NaN);
        if (!TryLengthRaw(rawLength, true, out int length)) return PineValue.Na;
        if (length == 0)
            return double.IsNaN(source) ? PineValue.Na : PineValue.NumberValue(0);
        if (state.Count <= length) return PineValue.Na;
        double previous = state.At(length, source);
        if (double.IsNaN(previous) || double.IsNaN(source)) return PineValue.Na;
        return PineValue.NumberValue(source - previous);
    }

    internal static PineValue TaHighestLowest(SeriesState state, double source, double rawLength, bool highest)
    {
        state.SetCurrent(source, double.NaN);
        if (!TryLengthRaw(rawLength, false, out int length)) return PineValue.Na;
        var values = state.Values;
        int n = values.Count;
        if (n + 1 < length) return PineValue.Na;
        bool any = false;
        double result = highest ? double.NegativeInfinity : double.PositiveInfinity;
        int start = n - (length - 1);
        for (int back = 0; back < length; back++)
        {
            double value = back == 0 ? source : values[start + back - 1];
            if (double.IsNaN(value)) continue;
            any = true;
            result = highest ? Math.Max(result, value) : Math.Min(result, value);
        }
        return any ? PineValue.NumberValue(result) : PineValue.Na;
    }

    /// <summary>The mean of the last <paramref name="length"/> values, the current one included.</summary>
    private static double SmaOfLast(SeriesState state, double current, int length)
    {
        if (length <= 0) return double.NaN;
        var values = state.Values;
        int n = values.Count;
        if (n + 1 < length) return double.NaN;
        if (double.IsNaN(current)) return double.NaN;
        double sum = current;
        int index = n - 1;
        for (int back = 1; back < length; back++, index--)
        {
            double value = values[index];
            if (double.IsNaN(value)) return double.NaN;
            sum += value;
        }
        return sum / length;
    }

    private static PineValue Sma(SeriesState state, double source, PineValue[] args)
    {
        state.SetCurrent(source, double.NaN);
        if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
        return PineValue.NumberValue(SmaOfLast(state, source, length));
    }

    // ta.rma and ta.ema: while the previous result is na, the SMA of the call's values; then
    // alpha * source + (1 - alpha) * previous.
    private static PineValue Smoothed(SeriesState state, double source, PineValue[] args, bool wilder)
    {
        state.SkipNa = true;
        if (double.IsNaN(source))
        {
            state.SetCurrent(source, state.Prev);
            return PineValue.NumberValue(state.Prev);
        }
        if (!TryLength(args, 1, double.NaN, out int length))
        {
            state.SetCurrent(source, double.NaN);
            return PineValue.Na;
        }
        double result;
        if (double.IsNaN(state.Prev))
            result = SmaOfLastSkippingCurrent(state, source, length);
        else
        {
            double alpha = wilder ? 1.0 / length : 2.0 / (length + 1.0);
            result = alpha * source + (1.0 - alpha) * state.Prev;
        }
        state.SetCurrent(source, result);
        return PineValue.NumberValue(result);
    }

    private static void RegisterTa()
    {
        Register("ta.sma", (ctx, args) => Sma((SeriesState)ctx.State!, NumberOrNa(args, 0), args),
            stateful: true, createState: () => new SeriesState());

        Register("ta.rma", (ctx, args) => Smoothed((SeriesState)ctx.State!, NumberOrNa(args, 0), args, wilder: true),
            stateful: true, createState: () => new SeriesState { SkipNa = true });

        Register("ta.ema", (ctx, args) => Smoothed((SeriesState)ctx.State!, NumberOrNa(args, 0), args, wilder: false),
            stateful: true, createState: () => new SeriesState { SkipNa = true });

        Register("ta.change", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source, double.NaN);
            if (!TryLength(args, 1, 1, out int length, allowZero: true)) return PineValue.Na;
            if (length == 0)
                return double.IsNaN(source) ? PineValue.Na : PineValue.NumberValue(0);
            if (state.Count <= length) return PineValue.Na;
            double previous = state.At(length, source);
            if (double.IsNaN(previous) || double.IsNaN(source)) return PineValue.Na;
            return PineValue.NumberValue(source - previous);
        }, stateful: true, createState: () => new SeriesState());

        Register("ta.highest", (ctx, args) => HighestLowest(ctx, args, true),
            stateful: true, createState: () => new SeriesState());
        Register("ta.lowest", (ctx, args) => HighestLowest(ctx, args, false),
            stateful: true, createState: () => new SeriesState());

        Register("ta.crossover", (ctx, args) => Cross(ctx, args, over: true),
            stateful: true, createState: () => new CrossState());
        Register("ta.crossunder", (ctx, args) => Cross(ctx, args, over: false),
            stateful: true, createState: () => new CrossState());
    }

    // ta.crossover: a > b now and a[1] <= b[1]; ta.crossunder the mirror.
    private static PineValue Cross(in PineCallContext ctx, PineValue[] args, bool over)
    {
        var state = (CrossState)ctx.State!;
        double a = NumberOrNa(args, 0);
        double b = NumberOrNa(args, 1);
        var aValue = PineValue.NumberValue(a);
        var bValue = PineValue.NumberValue(b);
        var prevA = PineValue.NumberValue(state.PrevA);
        var prevB = PineValue.NumberValue(state.PrevB);
        var typeA = ArgType(ctx, 0);
        var typeB = ArgType(ctx, 1);
        bool crossed = state.HasPrev && (over
            ? PineOps.GreaterThan(aValue, bValue, typeA, typeB) && PineOps.LessOrEqual(prevA, prevB, typeA, typeB)
            : PineOps.LessThan(aValue, bValue, typeA, typeB) && PineOps.GreaterOrEqual(prevA, prevB, typeA, typeB));
        state.SetCurrent(a, b);
        return PineValue.BoolValue(crossed);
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
        state.SetCurrent(source, double.NaN);
        if (!TryLength(args, lengthIndex, double.NaN, out int length)) return PineValue.Na;
        var values = state.Values;
        int n = values.Count;
        if (n + 1 < length) return PineValue.Na;
        bool any = false;
        double result = highest ? double.NegativeInfinity : double.PositiveInfinity;
        int start = n - (length - 1);
        for (int back = 0; back < length; back++)
        {
            double value = back == 0 ? source : values[start + back - 1];
            if (double.IsNaN(value)) continue;
            any = true;
            result = highest ? Math.Max(result, value) : Math.Min(result, value);
        }
        return any ? PineValue.NumberValue(result) : PineValue.Na;
    }
}
