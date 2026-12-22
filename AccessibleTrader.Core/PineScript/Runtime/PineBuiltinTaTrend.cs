using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryTaTrend()
    {
        Register("ta.sar", (ctx, args) => TaSar((SarState)ctx.State!, ctx, args),
            stateful: true, createState: () => new SarState());
        Register("ta.supertrend", (ctx, args) => TaSupertrend((SupertrendState)ctx.State!, ctx, args),
            stateful: true, createState: () => new SupertrendState());
        Register("ta.vwap", (ctx, args) => TaVwapFunction((VwapState)ctx.State!, ctx, args),
            stateful: true, createState: () => new VwapState());
        Register("ta.pivot_point_levels", (ctx, args) => TaPivotPointLevels((PivotState)ctx.State!, ctx, args),
            stateful: true, createState: () => new PivotState());
    }

    private static double NaNMin(double a, double b) =>
        double.IsNaN(a) || double.IsNaN(b) ? double.NaN : Math.Min(a, b);

    private static double NaNMax(double a, double b) =>
        double.IsNaN(a) || double.IsNaN(b) ? double.NaN : Math.Max(a, b);

    private static double Nz(double value) => double.IsNaN(value) ? 0 : value;

    private static PineValue TaSar(SarState state, in PineCallContext ctx, PineValue[] args)
    {
        double start = NumberOrNa(args, 0);
        double increment = NumberOrNa(args, 1);
        double maximum = NumberOrNa(args, 2);
        var run = ctx.Run;
        double high = run.ReadBarSeries("high", 0).Number;
        double low = run.ReadBarSeries("low", 0).Number;
        double close = run.ReadBarSeries("close", 0).Number;
        double close1 = run.ReadBarSeries("close", 1).Number;
        double high1 = run.ReadBarSeries("high", 1).Number;
        double low1 = run.ReadBarSeries("low", 1).Number;
        double high2 = run.ReadBarSeries("high", 2).Number;
        double low2 = run.ReadBarSeries("low", 2).Number;
        double result = state.Result;
        double maxMin = state.MaxMin;
        double acceleration = state.Acceleration;
        bool isBelow = state.IsBelow;
        bool isFirstTrendBar = false;
        int barIndex = run.BarIndex;
        if (barIndex == 1)
        {
            if (close > close1)
            {
                isBelow = true;
                maxMin = high;
                result = low1;
            }
            else
            {
                isBelow = false;
                maxMin = low;
                result = high1;
            }
            isFirstTrendBar = true;
            acceleration = start;
        }
        result = result + acceleration * (maxMin - result);
        if (isBelow)
        {
            if (result > low)
            {
                isFirstTrendBar = true;
                isBelow = false;
                result = NaNMax(high, maxMin);
                maxMin = low;
                acceleration = start;
            }
        }
        else
        {
            if (result < high)
            {
                isFirstTrendBar = true;
                isBelow = true;
                result = NaNMin(low, maxMin);
                maxMin = high;
                acceleration = start;
            }
        }
        if (!isFirstTrendBar)
        {
            if (isBelow)
            {
                if (high > maxMin)
                {
                    maxMin = high;
                    acceleration = Math.Min(acceleration + increment, maximum);
                }
            }
            else
            {
                if (low < maxMin)
                {
                    maxMin = low;
                    acceleration = Math.Min(acceleration + increment, maximum);
                }
            }
        }
        if (isBelow)
        {
            result = NaNMin(result, low1);
            if (barIndex > 1) result = NaNMin(result, low2);
        }
        else
        {
            result = NaNMax(result, high1);
            if (barIndex > 1) result = NaNMax(result, high2);
        }
        state.SetCurrent(result, maxMin, acceleration, isBelow);
        return double.IsNaN(result) ? PineValue.Na : PineValue.NumberValue(result);
    }

    private static PineValue TaSupertrend(SupertrendState state, in PineCallContext ctx, PineValue[] args)
    {
        double factor = NumberOrNa(args, 0);
        double atrPeriod = NumberOrNa(args, 1);
        var run = ctx.Run;
        double high = run.ReadBarSeries("high", 0).Number;
        double low = run.ReadBarSeries("low", 0).Number;
        double close = run.ReadBarSeries("close", 0).Number;
        double close1 = run.ReadBarSeries("close", 1).Number;
        double src = (high + low) / 2;
        double prevAtr = state.Atr.Prev;
        double atr = TaSmoothed(state.Atr, TrValue(run, handleNa: true), atrPeriod, wilder: true).Number;
        double rawUpper = src + factor * atr;
        double rawLower = src - factor * atr;
        double prevLower = Nz(state.Lower);
        double prevUpper = Nz(state.Upper);
        double lower = rawLower > prevLower || close1 < prevLower ? rawLower : prevLower;
        double upper = rawUpper < prevUpper || close1 > prevUpper ? rawUpper : prevUpper;
        double prevSuper = state.SuperTrend;
        double direction;
        if (double.IsNaN(prevAtr))
            direction = 1;
        else if (!double.IsNaN(prevSuper) && !double.IsNaN(prevUpper) &&
                 Math.Abs(prevSuper - prevUpper) <= PineOps.ComparisonTolerance)
            direction = close > upper ? -1 : 1;
        else
            direction = close < lower ? 1 : -1;
        double superTrend = direction == -1 ? lower : upper;
        state.SetCurrent(lower, upper, superTrend, direction);
        return PineTuple(superTrend, direction);
    }

    private static PineValue TaVwapFunction(VwapState state, in PineCallContext ctx, PineValue[] args)
    {
        double source = NumberOrNa(args, 0);
        bool hasAnchor = Present(args, 1, out var anchorValue);
        bool? anchor = hasAnchor ? PineOps.Truthy(anchorValue) : null;
        bool tuple = Present(args, 2, out var multValue);
        double mult = tuple ? (double.IsNaN(multValue.Number) ? double.NaN : multValue.Number) : 1.0;
        return TaVwapValue(state, ctx.Run, source, anchor, tuple, mult);
    }

    internal static PineValue TaVwapValue(VwapState state, PineRunContext run, double source,
        bool? anchorFlag, bool tuple, double mult)
    {
        int dayKey = DayKey(run);
        double sumPV, sumV, sumPV2;
        bool started;
        bool anchor;
        if (anchorFlag is { } explicitAnchor)
        {
            anchor = explicitAnchor;
        }
        else
        {
            anchor = !state.Started || dayKey != state.DayKey;
        }
        if (anchor)
        {
            sumPV = 0; sumV = 0; sumPV2 = 0; started = true;
        }
        else
        {
            sumPV = state.SumPV; sumV = state.SumV; sumPV2 = state.SumPV2;
            started = state.Started;
        }
        double volume = run.ReadBarSeries("volume", 0).Number;
        if (started && !double.IsNaN(source) && !double.IsNaN(volume))
        {
            sumPV += source * volume;
            sumV += volume;
            sumPV2 += source * source * volume;
        }
        state.SetCurrent(sumPV, sumV, sumPV2, started, dayKey);
        double vwap = started && sumV != 0 ? sumPV / sumV : double.NaN;
        if (!tuple) return double.IsNaN(vwap) ? PineValue.Na : PineValue.NumberValue(vwap);
        double deviation = double.NaN;
        if (!double.IsNaN(vwap) && !double.IsNaN(mult) && sumV != 0)
        {
            double variance = sumPV2 / sumV - vwap * vwap;
            deviation = Math.Sqrt(Math.Max(0, variance));
        }
        double upper = double.IsNaN(deviation) || double.IsNaN(mult) ? double.NaN : vwap + deviation * mult;
        double lower = double.IsNaN(deviation) || double.IsNaN(mult) ? double.NaN : vwap - deviation * mult;
        return PineTuple(vwap, upper, lower);
    }

    private static int DayKey(PineRunContext run)
    {
        long time = run.CurrentBar.Time;
        long milliseconds = Math.Abs(time) < 100_000_000_000L ? time * 1000 : time;
        DateTimeOffset instant;
        try { instant = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds); }
        catch { return 0; }
        string id = run.Options.TimeZone ?? "Etc/UTC";
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch { zone = TimeZoneInfo.Utc; }
        var local = TimeZoneInfo.ConvertTime(instant, zone);
        return local.Year * 10000 + local.Month * 100 + local.Day;
    }

    private static PineValue TaPivotPointLevels(PivotState state, in PineCallContext ctx, PineValue[] args)
    {
        string type = Present(args, 0, out var typeValue) ? typeValue.AsString ?? string.Empty : string.Empty;
        bool anchor = Present(args, 1, out var anchorValue) && PineOps.Truthy(anchorValue);
        bool developing = Present(args, 2, out var devValue) && PineOps.Truthy(devValue);
        if (developing && type == "Woodie")
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                "ta.pivot_point_levels cannot develop Woodie pivot levels");
        var run = ctx.Run;
        double high = run.ReadBarSeries("high", 0).Number;
        double low = run.ReadBarSeries("low", 0).Number;
        double close = run.ReadBarSeries("close", 0).Number;
        double open = run.ReadBarSeries("open", 0).Number;
        var next = state.Copy();
        double[] levels;
        if (anchor)
        {
            if (next.CurStarted)
            {
                next.HasPrev = true;
                next.PrevHigh = next.CurHigh;
                next.PrevLow = next.CurLow;
                next.PrevClose = next.CurClose;
                next.PrevOpen = next.CurOpen;
            }
            else
            {
                next.HasPrev = false;
            }
            next.CurStarted = true;
            next.CurHigh = high;
            next.CurLow = low;
            next.CurClose = close;
            next.CurOpen = open;
            levels = developing
                ? ComputePivots(type, high, low, close, open, open)
                : next.HasPrev
                    ? ComputePivots(type, next.PrevHigh, next.PrevLow, next.PrevClose, next.PrevOpen, open)
                    : Enumerable.Repeat(double.NaN, 11).ToArray();
        }
        else
        {
            if (next.CurStarted)
            {
                if (!double.IsNaN(high)) next.CurHigh = Math.Max(next.CurHigh, high);
                if (!double.IsNaN(low)) next.CurLow = Math.Min(next.CurLow, low);
                if (!double.IsNaN(close)) next.CurClose = close;
            }
            else
            {
                next.CurStarted = true;
                next.CurHigh = high;
                next.CurLow = low;
                next.CurClose = close;
                next.CurOpen = open;
            }
            levels = developing
                ? ComputePivots(type, next.CurHigh, next.CurLow, next.CurClose, next.CurOpen, next.CurOpen)
                : (double[])next.LastLevels.Clone();
        }
        next.LastLevels = (double[])levels.Clone();
        state.SetCurrent(next);
        var items = new List<PineValue>(11);
        foreach (double level in levels)
            items.Add(double.IsNaN(level) ? PineValue.Na : PineValue.NumberValue(level));
        return PineValue.ReferenceValue(new PineArray(items, ctx.Options.MaxCollectionElements));
    }

    private static double[] ComputePivots(string type, double high, double low, double close,
        double previousOpen, double currentOpen)
    {
        var levels = Enumerable.Repeat(double.NaN, 11).ToArray();
        double range = high - low;
        switch (type)
        {
            case "Traditional":
                levels[0] = (high + low + close) / 3;
                levels[1] = 2 * levels[0] - low;
                levels[2] = 2 * levels[0] - high;
                levels[3] = levels[0] + range;
                levels[4] = levels[0] - range;
                levels[5] = high + 2 * (levels[0] - low);
                levels[6] = low - 2 * (high - levels[0]);
                levels[7] = high + 3 * (levels[0] - low);
                levels[8] = low - 3 * (high - levels[0]);
                levels[9] = high + 4 * (levels[0] - low);
                levels[10] = low - 4 * (high - levels[0]);
                break;
            case "Fibonacci":
                levels[0] = (high + low + close) / 3;
                levels[1] = levels[0] + 0.382 * range;
                levels[2] = levels[0] - 0.382 * range;
                levels[3] = levels[0] + 0.618 * range;
                levels[4] = levels[0] - 0.618 * range;
                levels[5] = levels[0] + 1.0 * range;
                levels[6] = levels[0] - 1.0 * range;
                levels[7] = levels[0] + 1.618 * range;
                levels[8] = levels[0] - 1.618 * range;
                levels[9] = levels[0] + 2.618 * range;
                levels[10] = levels[0] - 2.618 * range;
                break;
            case "Woodie":
                levels[0] = (high + low + 2 * currentOpen) / 4;
                levels[1] = 2 * levels[0] - low;
                levels[2] = 2 * levels[0] - high;
                levels[3] = levels[0] + range;
                levels[4] = levels[0] - range;
                levels[5] = high + 2 * (levels[0] - low);
                levels[6] = low - 2 * (high - levels[0]);
                levels[7] = high + 3 * (levels[0] - low);
                levels[8] = low - 3 * (high - levels[0]);
                break;
            case "Classic":
                levels[0] = (high + low + close) / 3;
                levels[1] = 2 * levels[0] - low;
                levels[2] = 2 * levels[0] - high;
                levels[3] = levels[0] + range;
                levels[4] = levels[0] - range;
                levels[5] = levels[3] + range;
                levels[6] = levels[4] - range;
                levels[7] = levels[5] + range;
                levels[8] = levels[6] - range;
                levels[9] = levels[7] + range;
                levels[10] = levels[8] - range;
                break;
            case "Camarilla":
                levels[0] = (high + low + close) / 3;
                levels[1] = close + range * 1.1 / 12;
                levels[2] = close - range * 1.1 / 12;
                levels[3] = close + range * 1.1 / 6;
                levels[4] = close - range * 1.1 / 6;
                levels[5] = close + range * 1.1 / 4;
                levels[6] = close - range * 1.1 / 4;
                levels[7] = close + range * 1.1 / 2;
                levels[8] = close - range * 1.1 / 2;
                if (low != 0)
                {
                    levels[9] = high / low * close;
                    levels[10] = 2 * close - levels[9];
                }
                break;
            case "DM":
            {
                double x;
                if (close < previousOpen) x = high + 2 * low + close;
                else if (close > previousOpen) x = 2 * high + low + close;
                else x = high + low + 2 * close;
                levels[0] = x / 4;
                levels[1] = x / 2 - low;
                levels[2] = x / 2 - high;
                break;
            }
        }
        return levels;
    }
}
