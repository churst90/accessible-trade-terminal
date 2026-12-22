using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryTaCore()
    {
        Register("ta.tr", (ctx, args) =>
        {
            bool handleNa = Present(args, 0, out var flag) && PineOps.Truthy(flag);
            double value = TrValue(ctx.Run, handleNa);
            return double.IsNaN(value) ? PineValue.Na : PineValue.NumberValue(value);
        });
        Register("ta.atr", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double rawLength = NumberOrNa(args, 0);
            double tr = TrValue(ctx.Run, handleNa: true);
            return TaSmoothed(state, tr, rawLength, wilder: true);
        }, stateful: true, createState: () => new SeriesState { SkipNa = true });
        Register("ta.stdev", (ctx, args) =>
        {
            var state = (NonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            bool biased = !Present(args, 2, out var flag) || PineOps.Truthy(flag);
            return TryMeanStdev(state, source, length, biased, out _, out double stdev)
                ? PineValue.NumberValue(stdev) : PineValue.Na;
        }, stateful: true, createState: () => new NonNaState());
        Register("ta.variance", (ctx, args) =>
        {
            var state = (NonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            bool biased = !Present(args, 2, out var flag) || PineOps.Truthy(flag);
            return TryMeanStdev(state, source, length, biased, out _, out double stdev)
                ? PineValue.NumberValue(stdev * stdev) : PineValue.Na;
        }, stateful: true, createState: () => new NonNaState());
        Register("ta.dev", (ctx, args) => TaDeviation((SeriesState)ctx.State!, args),
            stateful: true, createState: () => new SeriesState());
        Register("ta.cci", (ctx, args) =>
        {
            var state = (CciState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.Values.SetCurrent(source, double.NaN);
            if (!TryLength(args, 1, double.NaN, out int length))
            {
                state.SetResult(false, double.NaN);
                return PineValue.Na;
            }
            var window = new double[length];
            if (!FillAllWindow(state.Values, source, length, window))
            {
                state.SetResult(false, double.NaN);
                return PineValue.Na;
            }
            for (int i = 0; i < length; i++)
                if (double.IsNaN(window[i]))
                {
                    state.SetResult(false, double.NaN);
                    return PineValue.Na;
                }
            double mean = Mean(window);
            double md = 0;
            for (int i = 0; i < length; i++) md += Math.Abs(window[i] - mean);
            md /= length;
            if (md == 0)
            {
                state.SetResult(false, double.NaN);
                return PineValue.NumberValue(state.Prev);
            }
            double cci = (source - mean) / (0.015 * md);
            state.SetResult(true, cci);
            return PineValue.NumberValue(cci);
        }, stateful: true, createState: () => new CciState());
        Register("ta.rsi", (ctx, args) =>
        {
            var state = (RsiState)ctx.State!;
            double source = NumberOrNa(args, 0);
            double rawLength = NumberOrNa(args, 1);
            state.SetCurrent(source);
            double prev = state.PrevSource;
            double diff = double.IsNaN(source) || double.IsNaN(prev) ? double.NaN : source - prev;
            double up = double.IsNaN(diff) ? double.NaN : Math.Max(diff, 0);
            double down = double.IsNaN(diff) ? double.NaN : Math.Max(-diff, 0);
            double upRma = TaSmoothed(state.Up, up, rawLength, wilder: true).Number;
            double downRma = TaSmoothed(state.Down, down, rawLength, wilder: true).Number;
            if (double.IsNaN(upRma) || double.IsNaN(downRma)) return PineValue.Na;
            if (downRma == 0) return upRma > 0 ? PineValue.NumberValue(100) : PineValue.Na;
            double rs = upRma / downRma;
            return PineValue.NumberValue(100 - 100 / (1 + rs));
        }, stateful: true, createState: () => new RsiState());
        Register("ta.macd", (ctx, args) =>
        {
            var state = (MacdState)ctx.State!;
            double source = NumberOrNa(args, 0);
            double fast = NumberOrNa(args, 1);
            double slow = NumberOrNa(args, 2);
            double signalLength = NumberOrNa(args, 3);
            double fastValue = TaSmoothed(state.Fast, source, fast, wilder: false).Number;
            double slowValue = TaSmoothed(state.Slow, source, slow, wilder: false).Number;
            double macd = double.IsNaN(fastValue) || double.IsNaN(slowValue) ? double.NaN : fastValue - slowValue;
            double signal = TaSmoothed(state.Signal, macd, signalLength, wilder: false).Number;
            double hist = double.IsNaN(macd) || double.IsNaN(signal) ? double.NaN : macd - signal;
            return PineTuple(macd, signal, hist);
        }, stateful: true, createState: () => new MacdState());
        Register("ta.cross", (ctx, args) => TaCross(ctx, args),
            stateful: true, createState: () => new CrossState());
        Register("ta.barssince", (ctx, args) =>
        {
            var state = (BarsSinceState)ctx.State!;
            bool condition = Present(args, 0, out var value) && PineOps.Truthy(value);
            state.SetCurrent(condition);
            if (condition) return PineValue.NumberValue(0);
            if (!state.HasTrue) return PineValue.Na;
            return PineValue.NumberValue(state.BarsSince + 1);
        }, stateful: true, createState: () => new BarsSinceState());
        Register("ta.highestbars", (ctx, args) => TaHighestLowestBars(ctx, args, highest: true),
            stateful: true, createState: () => new BarIndexedNonNaState());
        Register("ta.lowestbars", (ctx, args) => TaHighestLowestBars(ctx, args, highest: false),
            stateful: true, createState: () => new BarIndexedNonNaState());
        Register("ta.linreg", (ctx, args) => TaLinreg((SeriesState)ctx.State!, args),
            stateful: true, createState: () => new SeriesState());
        Register("ta.median", (ctx, args) =>
        {
            var state = (NonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            var window = new double[length];
            if (!FillNonNaWindow(state, source, length, window)) return PineValue.Na;
            Array.Sort(window);
            double median = length % 2 == 1 ? window[length / 2]
                : (window[length / 2 - 1] + window[length / 2]) / 2.0;
            return PineValue.NumberValue(median);
        }, stateful: true, createState: () => new NonNaState());

        Register("ta.wma", (ctx, args) => TaWma((SeriesState)ctx.State!, args),
            stateful: true, createState: () => new SeriesState());
        Register("ta.vwma", (ctx, args) =>
        {
            var state = (PairNonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            double volume = ctx.Run.ReadBarSeries("volume", 0).Number;
            state.SetCurrent(source, volume);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            var products = new double[length];
            var volumes = new double[length];
            if (!FillPairWindow(state, source, volume, length, products, volumes)) return PineValue.Na;
            double sumProduct = 0, sumVolume = 0;
            for (int i = 0; i < length; i++)
            {
                sumProduct += products[i] * volumes[i];
                sumVolume += volumes[i];
            }
            if (sumVolume == 0) return PineValue.Na;
            return PineValue.NumberValue(sumProduct / sumVolume);
        }, stateful: true, createState: () => new PairNonNaState());
        Register("ta.swma", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source, double.NaN);
            var window = new double[4];
            if (!FillAllWindow(state, source, 4, window)) return PineValue.Na;
            for (int i = 0; i < 4; i++)
                if (double.IsNaN(window[i])) return PineValue.Na;
            double value = window[0] * 1 / 6 + window[1] * 2 / 6 + window[2] * 2 / 6 + window[3] * 1 / 6;
            return PineValue.NumberValue(value);
        }, stateful: true, createState: () => new SeriesState());
        Register("ta.hma", (ctx, args) =>
        {
            var state = (HmaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.Source.SetCurrent(source, double.NaN);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            int half = Math.Max(1, length / 2);
            int root = Math.Max(1, (int)Math.Floor(Math.Sqrt(length)));
            double wHalf = WmaCalc(state.Source, source, half);
            double wFull = WmaCalc(state.Source, source, length);
            double diff = double.IsNaN(wHalf) || double.IsNaN(wFull) ? double.NaN : 2 * wHalf - wFull;
            state.Outer.SetCurrent(diff, double.NaN);
            double result = WmaCalc(state.Outer, diff, root);
            return double.IsNaN(result) ? PineValue.Na : PineValue.NumberValue(result);
        }, stateful: true, createState: () => new HmaState());
        Register("ta.alma", (ctx, args) => TaAlma((SeriesState)ctx.State!, args),
            stateful: true, createState: () => new SeriesState());
        Register("ta.bb", (ctx, args) =>
        {
            var state = (NonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineTuple(double.NaN, double.NaN, double.NaN);
            double mult = NumberOrNa(args, 2);
            if (!TryMeanStdev(state, source, length, true, out double mean, out double stdev))
                return PineTuple(double.NaN, double.NaN, double.NaN);
            double dev = mult * stdev;
            return PineTuple(mean, mean + dev, mean - dev);
        }, stateful: true, createState: () => new NonNaState());
        Register("ta.bbw", (ctx, args) =>
        {
            var state = (NonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            double mult = NumberOrNa(args, 2);
            if (!TryMeanStdev(state, source, length, true, out double basis, out double stdev)) return PineValue.Na;
            if (basis == 0 || double.IsNaN(mult)) return PineValue.Na;
            double dev = mult * stdev;
            return PineValue.NumberValue((((basis + dev) - (basis - dev)) / basis) * 100);
        }, stateful: true, createState: () => new NonNaState());
        Register("ta.kc", (ctx, args) => TaKc(ctx, args, widthOnly: false),
            stateful: true, createState: () => new KcState());
        Register("ta.kcw", (ctx, args) => TaKc(ctx, args, widthOnly: true),
            stateful: true, createState: () => new KcState());
    }

    internal static double TrValue(PineRunContext run, bool handleNa)
    {
        double high = run.ReadBarSeries("high", 0).Number;
        double low = run.ReadBarSeries("low", 0).Number;
        double closePrev = run.ReadBarSeries("close", 1).Number;
        double range = high - low;
        if (double.IsNaN(closePrev)) return handleNa ? range : double.NaN;
        return Math.Max(range, Math.Max(Math.Abs(high - closePrev), Math.Abs(low - closePrev)));
    }

    internal static bool FillNonNaWindow(NonNaState state, double current, int length, double[] window)
    {
        if (length <= 0) return false;
        bool currentValid = !double.IsNaN(current);
        int needed = currentValid ? length - 1 : length;
        if (state.Values.Count < needed) return false;
        int vi = state.Values.Count - 1;
        int pos = length - 1;
        if (currentValid)
        {
            window[length - 1] = current;
            pos = length - 2;
        }
        for (; pos >= 0; pos--, vi--) window[pos] = state.Values[vi];
        return true;
    }

    internal static bool FillAllWindow(SeriesState state, double current, int length, double[] window)
    {
        if (length <= 0) return false;
        if (state.Values.Count < length - 1) return false;
        window[length - 1] = current;
        int vi = state.Values.Count - 1;
        for (int pos = length - 2; pos >= 0; pos--, vi--) window[pos] = state.Values[vi];
        return true;
    }

    internal static bool FillPairWindow(PairNonNaState state, double first, double second, int length,
        double[] firstWindow, double[] secondWindow)
    {
        if (length <= 0) return false;
        bool currentValid = !double.IsNaN(first) && !double.IsNaN(second);
        int needed = currentValid ? length - 1 : length;
        if (state.First.Count < needed) return false;
        int vi = state.First.Count - 1;
        int pos = length - 1;
        if (currentValid)
        {
            firstWindow[length - 1] = first;
            secondWindow[length - 1] = second;
            pos = length - 2;
        }
        for (; pos >= 0; pos--, vi--)
        {
            firstWindow[pos] = state.First[vi];
            secondWindow[pos] = state.Second[vi];
        }
        return true;
    }

    private static double Mean(double[] window)
    {
        double sum = 0;
        for (int i = 0; i < window.Length; i++) sum += window[i];
        return sum / window.Length;
    }

    private static bool TryMeanStdev(NonNaState state, double current, int length, bool biased,
        out double mean, out double stdev)
    {
        var window = new double[length];
        mean = double.NaN;
        stdev = double.NaN;
        if (!FillNonNaWindow(state, current, length, window)) return false;
        mean = Mean(window);
        double squares = 0;
        for (int i = 0; i < length; i++)
        {
            double diff = window[i] - mean;
            squares += diff * diff;
        }
        double divisor = biased ? length : length - 1;
        if (divisor <= 0) return false;
        stdev = Math.Sqrt(squares / divisor);
        return true;
    }

    private static PineValue TaDeviation(SeriesState state, PineValue[] args)
    {
        double source = NumberOrNa(args, 0);
        state.SetCurrent(source, double.NaN);
        if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
        var window = new double[length];
        if (!FillAllWindow(state, source, length, window)) return PineValue.Na;
        for (int i = 0; i < length; i++)
            if (double.IsNaN(window[i])) return PineValue.Na;
        double mean = Mean(window);
        double sum = 0;
        for (int i = 0; i < length; i++) sum += Math.Abs(window[i] - mean);
        return PineValue.NumberValue(sum / length);
    }

    private static PineValue TaCross(in PineCallContext ctx, PineValue[] args)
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
        bool crossed = state.HasPrev && (
            (PineOps.GreaterThan(aValue, bValue, typeA, typeB) &&
             PineOps.LessOrEqual(prevA, prevB, typeA, typeB)) ||
            (PineOps.LessThan(aValue, bValue, typeA, typeB) &&
             PineOps.GreaterOrEqual(prevA, prevB, typeA, typeB)));
        state.SetCurrent(a, b);
        return PineValue.BoolValue(crossed);
    }

    private static PineValue TaHighestLowestBars(in PineCallContext ctx, PineValue[] args, bool highest)
    {
        var state = (BarIndexedNonNaState)ctx.State!;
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
        int bar = ctx.Run.BarIndex;
        state.SetCurrent(source, bar);
        if (!TryLength(args, lengthIndex, double.NaN, out int length)) return PineValue.Na;
        bool currentValid = !double.IsNaN(source);
        int n = state.Values.Count;
        // From bar length - 1 on, over the last length non-na values or as many as there are so far.
        if (bar < length - 1) return PineValue.Na;
        bool any = false;
        double best = double.NaN;
        int bestBar = 0;
        for (int k = 0; k < length; k++)
        {
            double value;
            int valueBar;
            if (currentValid && k == 0)
            {
                value = source;
                valueBar = bar;
            }
            else
            {
                int index = currentValid ? n - k : n - 1 - k;
                if (index < 0) break;
                value = state.Values[index];
                valueBar = state.Bars[index];
            }
            if (!any || (highest ? value > best : value < best))
            {
                any = true;
                best = value;
                bestBar = valueBar;
            }
        }
        return any ? PineValue.NumberValue(-(bar - bestBar)) : PineValue.Na;
    }

    private static PineValue TaLinreg(SeriesState state, PineValue[] args)
    {
        double source = NumberOrNa(args, 0);
        state.SetCurrent(source, double.NaN);
        if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
        int offset = Present(args, 2, out var offsetValue) && !double.IsNaN(offsetValue.Number)
            ? (int)Math.Truncate(offsetValue.Number) : 0;
        var window = new double[length];
        if (!FillAllWindow(state, source, length, window)) return PineValue.Na;
        for (int i = 0; i < length; i++)
            if (double.IsNaN(window[i])) return PineValue.Na;
        double n = length;
        double sumX = n * (n - 1) / 2;
        double sumX2 = (n - 1) * n * (2 * n - 1) / 6;
        double sumY = 0, sumXY = 0;
        for (int i = 0; i < length; i++)
        {
            sumY += window[i];
            sumXY += i * window[i];
        }
        double denominator = n * sumX2 - sumX * sumX;
        double slope = denominator == 0 ? 0 : (n * sumXY - sumX * sumY) / denominator;
        double intercept = (sumY - slope * sumX) / n;
        double x = length - 1 - offset;
        return PineValue.NumberValue(intercept + slope * x);
    }

    private static double WmaCalc(SeriesState state, double current, int length)
    {
        if (length <= 0) return double.NaN;
        int n = state.Values.Count;
        if (n + 1 < length) return double.NaN;
        if (double.IsNaN(current)) return double.NaN;
        var window = new double[length];
        int start = n - (length - 1);
        for (int i = 0; i < length - 1; i++) window[i] = state.Values[start + i];
        window[length - 1] = current;
        double lastValid = double.NaN;
        for (int j = start - 1; j >= 0 && double.IsNaN(lastValid); j--)
        {
            double value = state.Values[j];
            if (!double.IsNaN(value)) lastValid = value;
        }
        for (int i = 0; i < length; i++)
        {
            if (double.IsNaN(window[i]))
            {
                if (double.IsNaN(lastValid)) return double.NaN;
                window[i] = lastValid;
            }
            else
            {
                lastValid = window[i];
            }
        }
        double sum = 0;
        for (int i = 0; i < length; i++) sum += window[i] * (i + 1);
        return sum / (length * (length + 1) / 2.0);
    }

    private static PineValue TaWma(SeriesState state, PineValue[] args)
    {
        double source = NumberOrNa(args, 0);
        state.SetCurrent(source, double.NaN);
        if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
        double value = WmaCalc(state, source, length);
        return double.IsNaN(value) ? PineValue.Na : PineValue.NumberValue(value);
    }

    private static PineValue TaAlma(SeriesState state, PineValue[] args)
    {
        double source = NumberOrNa(args, 0);
        state.SetCurrent(source, double.NaN);
        if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
        double offset = NumberOrNa(args, 2);
        double sigma = NumberOrNa(args, 3);
        bool useFloor = Present(args, 4, out var floorFlag) && PineOps.Truthy(floorFlag);
        if (double.IsNaN(offset) || double.IsNaN(sigma) || sigma <= 0) return PineValue.Na;
        var window = new double[length];
        if (!FillAllWindow(state, source, length, window)) return PineValue.Na;
        for (int i = 0; i < length; i++)
            if (double.IsNaN(window[i])) return PineValue.Na;
        double m = offset * (length - 1);
        if (useFloor) m = Math.Floor(m);
        double s = length / sigma;
        double norm = 0, sum = 0;
        for (int i = 0; i < length; i++)
        {
            double weight = Math.Exp(-1 * Math.Pow(i - m, 2) / (2 * Math.Pow(s, 2)));
            norm += weight;
            sum += window[i] * weight;
        }
        return norm == 0 ? PineValue.Na : PineValue.NumberValue(sum / norm);
    }

    private static PineValue TaKc(in PineCallContext ctx, PineValue[] args, bool widthOnly)
    {
        var state = (KcState)ctx.State!;
        double source = NumberOrNa(args, 0);
        double rawLength = NumberOrNa(args, 1);
        double mult = NumberOrNa(args, 2);
        bool useTrueRange = !Present(args, 3, out var flag) || PineOps.Truthy(flag);
        double basis = TaSmoothed(state.Basis, source, rawLength, wilder: false).Number;
        double span;
        if (useTrueRange)
            span = TrValue(ctx.Run, handleNa: false);
        else
            span = ctx.Run.ReadBarSeries("high", 0).Number - ctx.Run.ReadBarSeries("low", 0).Number;
        double rangeEma = TaSmoothed(state.Range, span, rawLength, wilder: false).Number;
        if (widthOnly)
        {
            if (double.IsNaN(basis) || double.IsNaN(rangeEma) || double.IsNaN(mult) || basis == 0)
                return PineValue.Na;
            return PineValue.NumberValue(
                ((basis + rangeEma * mult) - (basis - rangeEma * mult)) / basis);
        }
        double upper = double.IsNaN(basis) || double.IsNaN(rangeEma) || double.IsNaN(mult)
            ? double.NaN : basis + rangeEma * mult;
        double lower = double.IsNaN(basis) || double.IsNaN(rangeEma) || double.IsNaN(mult)
            ? double.NaN : basis - rangeEma * mult;
        return PineTuple(basis, upper, lower);
    }

    internal static PineValue PineTuple(params double[] values)
    {
        var items = new PineValue[values.Length];
        for (int i = 0; i < values.Length; i++)
            items[i] = double.IsNaN(values[i]) ? PineValue.Na : PineValue.NumberValue(values[i]);
        return PineValue.ReferenceValue(items);
    }
}
