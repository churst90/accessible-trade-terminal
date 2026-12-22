using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryTaOsc()
    {
        Register("ta.mom", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source, double.NaN);
            if (!TryLength(args, 1, double.NaN, out int length) || state.Count <= length) return PineValue.Na;
            double previous = state.At(length, source);
            if (double.IsNaN(source) || double.IsNaN(previous)) return PineValue.Na;
            return PineValue.NumberValue(source - previous);
        }, stateful: true, createState: () => new SeriesState());
        Register("ta.roc", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source, double.NaN);
            if (!TryLength(args, 1, double.NaN, out int length) || state.Count <= length) return PineValue.Na;
            double previous = state.At(length, source);
            if (double.IsNaN(source) || double.IsNaN(previous) || previous == 0) return PineValue.Na;
            return PineValue.NumberValue(100 * (source - previous) / previous);
        }, stateful: true, createState: () => new SeriesState());
        Register("ta.cmo", (ctx, args) => TaCmoOrMfi(ctx, args, mfi: false),
            stateful: true, createState: () => new CmoState());
        Register("ta.mfi", (ctx, args) => TaCmoOrMfi(ctx, args, mfi: true),
            stateful: true, createState: () => new CmoState());
        Register("ta.stoch", (ctx, args) =>
        {
            var state = (PairNonNaState)ctx.State!;
            double source = NumberOrNa(args, 0);
            double high = NumberOrNa(args, 1);
            double low = NumberOrNa(args, 2);
            state.SetCurrent(high, low);
            if (!TryLength(args, 3, double.NaN, out int length)) return PineValue.Na;
            var highs = new double[length];
            var lows = new double[length];
            if (!FillPairWindow(state, high, low, length, highs, lows)) return PineValue.Na;
            if (double.IsNaN(source)) return PineValue.Na;
            double highest = double.NegativeInfinity;
            double lowest = double.PositiveInfinity;
            for (int i = 0; i < length; i++)
            {
                if (!double.IsNaN(highs[i])) highest = Math.Max(highest, highs[i]);
                if (!double.IsNaN(lows[i])) lowest = Math.Min(lowest, lows[i]);
            }
            double span = highest - lowest;
            if (double.IsInfinity(highest) || double.IsInfinity(lowest) || span == 0) return PineValue.Na;
            return PineValue.NumberValue(100 * (source - lowest) / span);
        }, stateful: true, createState: () => new PairNonNaState());
        Register("ta.wpr", (ctx, args) =>
        {
            var state = (PairNonNaState)ctx.State!;
            double high = ctx.Run.ReadBarSeries("high", 0).Number;
            double low = ctx.Run.ReadBarSeries("low", 0).Number;
            double close = ctx.Run.ReadBarSeries("close", 0).Number;
            state.SetCurrent(high, low);
            if (!TryLength(args, 0, double.NaN, out int length)) return PineValue.Na;
            var highs = new double[length];
            var lows = new double[length];
            if (!FillPairWindow(state, high, low, length, highs, lows)) return PineValue.Na;
            if (double.IsNaN(close)) return PineValue.Na;
            double highest = double.NegativeInfinity;
            double lowest = double.PositiveInfinity;
            for (int i = 0; i < length; i++)
            {
                if (!double.IsNaN(highs[i])) highest = Math.Max(highest, highs[i]);
                if (!double.IsNaN(lows[i])) lowest = Math.Min(lowest, lows[i]);
            }
            double span = highest - lowest;
            if (double.IsInfinity(highest) || double.IsInfinity(lowest) || span == 0) return PineValue.Na;
            return PineValue.NumberValue(-100 * (highest - close) / span);
        }, stateful: true, createState: () => new PairNonNaState());
        Register("ta.tsi", (ctx, args) =>
        {
            var state = (TsiState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetSource(source);
            if (!TryLength(args, 1, double.NaN, out int shortLength) ||
                !TryLength(args, 2, double.NaN, out int longLength)) return PineValue.Na;
            double prev = state.PrevSource;
            double momentum = double.IsNaN(source) || double.IsNaN(prev) ? double.NaN : source - prev;
            double absMomentum = double.IsNaN(momentum) ? double.NaN : Math.Abs(momentum);
            double longM = TaSmoothed(state.LongMomentum, momentum, longLength, wilder: false).Number;
            double longA = TaSmoothed(state.LongAbs, absMomentum, longLength, wilder: false).Number;
            double shortM = TaSmoothed(state.ShortMomentum, longM, shortLength, wilder: false).Number;
            double shortA = TaSmoothed(state.ShortAbs, longA, shortLength, wilder: false).Number;
            if (double.IsNaN(shortM) || double.IsNaN(shortA) || shortA == 0) return PineValue.Na;
            return PineValue.NumberValue(shortM / shortA);
        }, stateful: true, createState: () => new TsiState());
        Register("ta.cog", (ctx, args) =>
        {
            var state = (SeriesState)ctx.State!;
            double source = NumberOrNa(args, 0);
            state.SetCurrent(source, double.NaN);
            if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
            var window = new double[length];
            if (!FillAllWindow(state, source, length, window)) return PineValue.Na;
            for (int i = 0; i < length; i++)
                if (double.IsNaN(window[i])) return PineValue.Na;
            double weightSum = 0, weighted = 0;
            for (int i = 0; i < length; i++)
            {
                double value = window[length - 1 - i];
                weightSum += value;
                weighted += value * (i + 1);
            }
            if (weightSum == 0) return PineValue.Na;
            return PineValue.NumberValue(-weighted / weightSum);
        }, stateful: true, createState: () => new SeriesState());
        Register("ta.rci", (ctx, args) => TaRci((NonNaState)ctx.State!, args),
            stateful: true, createState: () => new NonNaState());
        Register("ta.dmi", (ctx, args) => TaDmi((DmiState)ctx.State!, ctx, args),
            stateful: true, createState: () => new DmiState());
    }

    private static PineValue TaCmoOrMfi(in PineCallContext ctx, PineValue[] args, bool mfi)
    {
        var state = (CmoState)ctx.State!;
        double source = NumberOrNa(args, 0);
        state.SetSource(source);
        int lengthIndex = mfi ? 1 : 1;
        if (!TryLength(args, lengthIndex, double.NaN, out int length))
        {
            state.Up.SetCurrent(double.NaN);
            state.Down.SetCurrent(double.NaN);
            return PineValue.Na;
        }
        double volume = mfi ? ctx.Run.ReadBarSeries("volume", 0).Number : 1.0;
        double prev = state.PrevSource;
        double change = double.IsNaN(source) || double.IsNaN(prev) ? double.NaN : source - prev;
        double upValue;
        double downValue;
        bool notGreater = !double.IsNaN(change) && change <= PineOps.ComparisonTolerance;
        bool notLess = !double.IsNaN(change) && -change <= PineOps.ComparisonTolerance;
        if (mfi)
        {
            upValue = volume * (notGreater ? 0.0 : source);
            downValue = volume * (notLess ? 0.0 : source);
        }
        else
        {
            upValue = notLess ? change : 0.0;
            downValue = notLess ? 0.0 : -change;
        }
        state.Up.SetCurrent(upValue);
        state.Down.SetCurrent(downValue);
        double upSum = SumOfLast(state.Up, upValue, length);
        double downSum = SumOfLast(state.Down, downValue, length);
        if (double.IsNaN(upSum) || double.IsNaN(downSum)) return PineValue.Na;
        if (mfi)
        {
            if (downSum == 0) return PineValue.NumberValue(100);
            return PineValue.NumberValue(100.0 - (100.0 / (1.0 + upSum / downSum)));
        }
        double total = upSum + downSum;
        if (total == 0) return PineValue.Na;
        return PineValue.NumberValue(100 * (upSum - downSum) / total);
    }

    private static PineValue TaRci(NonNaState state, PineValue[] args)
    {
        double source = NumberOrNa(args, 0);
        state.SetCurrent(source);
        if (!TryLength(args, 1, double.NaN, out int length)) return PineValue.Na;
        if (length < 2) return PineValue.Na;
        int available = state.Values.Count + (double.IsNaN(source) ? 0 : 1);
        if (available <= length) return PineValue.Na;
        var window = new double[length];
        if (!FillNonNaWindow(state, source, length, window)) return PineValue.Na;
        int[] order = Enumerable.Range(0, length).OrderBy(i => window[i]).ToArray();
        double[] ranks = new double[length];
        int at = 0;
        while (at < length)
        {
            int end = at;
            while (end + 1 < length && window[order[end + 1]] == window[order[at]]) end++;
            double averageRank = (at + end) / 2.0 + 1.0;
            for (int k = at; k <= end; k++) ranks[order[k]] = averageRank;
            at = end + 1;
        }
        double sumSquares = 0;
        for (int i = 0; i < length; i++)
        {
            double d = ranks[i] - (i + 1);
            sumSquares += d * d;
        }
        double n = length;
        double rho = 1 - 6 * sumSquares / (n * (n * n - 1));
        return PineValue.NumberValue(rho * 100);
    }

    private static PineValue TaDmi(DmiState state, in PineCallContext ctx, PineValue[] args)
    {
        double high = ctx.Run.ReadBarSeries("high", 0).Number;
        double low = ctx.Run.ReadBarSeries("low", 0).Number;
        state.SetCurrent(high, low);
        if (!TryLength(args, 0, double.NaN, out int diLength) ||
            !TryLength(args, 1, double.NaN, out int adxSmoothing))
            return PineTuple(double.NaN, double.NaN, double.NaN);
        double upMove = double.IsNaN(high) || double.IsNaN(state.PrevHigh) ? double.NaN : high - state.PrevHigh;
        double downMove = double.IsNaN(low) || double.IsNaN(state.PrevLow) ? double.NaN : state.PrevLow - low;
        bool hasMove = !double.IsNaN(upMove) && !double.IsNaN(downMove);
        double plusDm = !hasMove ? double.NaN
            : upMove > downMove + PineOps.ComparisonTolerance && upMove > PineOps.ComparisonTolerance ? upMove : 0;
        double minusDm = !hasMove ? double.NaN
            : downMove > upMove + PineOps.ComparisonTolerance && downMove > PineOps.ComparisonTolerance ? downMove : 0;
        double tr = TrValue(ctx.Run, handleNa: false);
        double trRma = TaSmoothed(state.Tr, tr, diLength, wilder: true).Number;
        double plusRma = TaSmoothed(state.Plus, plusDm, diLength, wilder: true).Number;
        double minusRma = TaSmoothed(state.Minus, minusDm, diLength, wilder: true).Number;
        double plusDi = double.IsNaN(plusRma) || double.IsNaN(trRma) || trRma == 0
            ? double.NaN : 100 * plusRma / trRma;
        double minusDi = double.IsNaN(minusRma) || double.IsNaN(trRma) || trRma == 0
            ? double.NaN : 100 * minusRma / trRma;
        double sum = plusDi + minusDi;
        double dx = double.IsNaN(plusDi) || double.IsNaN(minusDi)
            ? double.NaN : 100 * Math.Abs(plusDi - minusDi) / (sum == 0 ? 1 : sum);
        double adx = TaSmoothed(state.Dx, dx, adxSmoothing, wilder: true).Number;
        return PineTuple(plusDi, minusDi, adx);
    }
}
