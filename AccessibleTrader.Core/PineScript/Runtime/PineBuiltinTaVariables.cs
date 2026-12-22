using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    internal static bool IsSupportedTaVariable(string name) => name is
        "ta.accdist" or "ta.iii" or "ta.nvi" or "ta.obv" or "ta.pvi" or "ta.pvt" or
        "ta.tr" or "ta.vwap" or "ta.wad" or "ta.wvad";

    internal static PineEval BuildTaVariable(string name, LowerScope scope)
    {
        switch (name)
        {
            case "ta.tr":
                return frame =>
                {
                    double value = TrValue(frame.Run, handleNa: false);
                    return double.IsNaN(value) ? PineValue.Na : PineValue.NumberValue(value);
                };
            case "ta.iii":
                return frame =>
                {
                    double high = frame.Run.ReadBarSeries("high", 0).Number;
                    double low = frame.Run.ReadBarSeries("low", 0).Number;
                    double close = frame.Run.ReadBarSeries("close", 0).Number;
                    double volume = frame.Run.ReadBarSeries("volume", 0).Number;
                    double range = high - low;
                    if (double.IsNaN(high) || double.IsNaN(low) || double.IsNaN(close) ||
                        double.IsNaN(volume) || range == 0) return PineValue.Na;
                    return PineValue.NumberValue(((2 * close - high - low) / range) * volume);
                };
            case "ta.wvad":
                return frame =>
                {
                    double high = frame.Run.ReadBarSeries("high", 0).Number;
                    double low = frame.Run.ReadBarSeries("low", 0).Number;
                    double open = frame.Run.ReadBarSeries("open", 0).Number;
                    double close = frame.Run.ReadBarSeries("close", 0).Number;
                    double volume = frame.Run.ReadBarSeries("volume", 0).Number;
                    double range = high - low;
                    if (double.IsNaN(high) || double.IsNaN(low) || double.IsNaN(open) ||
                        double.IsNaN(close) || double.IsNaN(volume) || range == 0) return PineValue.Na;
                    return PineValue.NumberValue((close - open) / range * volume);
                };
            case "ta.obv":
                return StatefulEval<CumulativeState>(scope, () => new CumulativeState(), (state, run) =>
                {
                    double close = run.ReadBarSeries("close", 0).Number;
                    double previous = run.ReadBarSeries("close", 1).Number;
                    double turn = double.IsNaN(close) || double.IsNaN(previous) ? double.NaN : close - previous;
                    double sign = double.IsNaN(turn) ? double.NaN : turn > 0 ? 1 : turn < 0 ? -1 : 0;
                    double volume = run.ReadBarSeries("volume", 0).Number;
                    double value = sign * volume;
                    return CumulativeStep(state, value);
                });
            case "ta.pvt":
                return StatefulEval<CumulativeState>(scope, () => new CumulativeState(), (state, run) =>
                {
                    double close = run.ReadBarSeries("close", 0).Number;
                    double previous = run.ReadBarSeries("close", 1).Number;
                    double volume = run.ReadBarSeries("volume", 0).Number;
                    double value = double.IsNaN(close) || double.IsNaN(previous) || double.IsNaN(volume) ||
                                    previous == 0 ? double.NaN : (close - previous) / previous * volume;
                    return CumulativeStep(state, value);
                });
            case "ta.accdist":
                return StatefulEval<CumulativeState>(scope, () => new CumulativeState(), (state, run) =>
                {
                    double high = run.ReadBarSeries("high", 0).Number;
                    double low = run.ReadBarSeries("low", 0).Number;
                    double close = run.ReadBarSeries("close", 0).Number;
                    double volume = run.ReadBarSeries("volume", 0).Number;
                    double range = high - low;
                    double value = double.IsNaN(high) || double.IsNaN(low) || double.IsNaN(close) ||
                                    double.IsNaN(volume) ? double.NaN
                        : range == 0 ? 0 : ((close - low) - (high - close)) / range * volume;
                    return CumulativeStep(state, value);
                });
            case "ta.wad":
                return StatefulEval<CumulativeState>(scope, () => new CumulativeState(), (state, run) =>
                {
                    double high = run.ReadBarSeries("high", 0).Number;
                    double low = run.ReadBarSeries("low", 0).Number;
                    double close = run.ReadBarSeries("close", 0).Number;
                    double previousClose = run.ReadBarSeries("close", 1).Number;
                    double trueHigh = double.IsNaN(high) || double.IsNaN(previousClose)
                        ? double.NaN : Math.Max(high, previousClose);
                    double trueLow = double.IsNaN(low) || double.IsNaN(previousClose)
                        ? double.NaN : Math.Min(low, previousClose);
                    double momentum = double.IsNaN(close) || double.IsNaN(previousClose)
                        ? double.NaN : close - previousClose;
                    double gain;
                    if (momentum > 0) gain = close - trueLow;
                    else if (momentum < 0) gain = close - trueHigh;
                    else gain = 0;
                    return CumulativeStep(state, gain);
                });
            case "ta.nvi":
                return StatefulEval<ScalarState>(scope, () => new ScalarState(),
                    (state, run) => NviPviStep(state, run, positive: false));
            case "ta.pvi":
                return StatefulEval<ScalarState>(scope, () => new ScalarState(),
                    (state, run) => NviPviStep(state, run, positive: true));
            case "ta.vwap":
                return StatefulEval<VwapState>(scope, () => new VwapState(), (state, run) =>
                {
                    double hlc3 = run.ReadBarSeries("hlc3", 0).Number;
                    return TaVwapValue(state, run, hlc3, anchorFlag: null, tuple: false, mult: 1.0);
                });
            default:
                return _ => PineValue.Na;
        }
    }

    private static PineEval StatefulEval<T>(LowerScope scope, Func<T> create,
        Func<T, PineRunContext, PineValue> step) where T : class
    {
        int stateIndex = scope.Layout.AddState();
        return frame =>
        {
            var state = (T)(frame.States[stateIndex] ??= create());
            return step(state, frame.Run);
        };
    }

    private static PineValue CumulativeStep(CumulativeState state, double value)
    {
        state.SetCurrent(value);
        if (double.IsNaN(value))
            return state.HasValue ? PineValue.NumberValue(state.Sum) : PineValue.Na;
        return PineValue.NumberValue((state.HasValue ? state.Sum : 0) + value);
    }

    private static PineValue NviPviStep(ScalarState state, PineRunContext run, bool positive)
    {
        double previousValue = double.IsNaN(state.Value) || state.Value == 0 ? 1.0 : state.Value;
        double close = run.ReadBarSeries("close", 0).Number;
        double previousClose = run.ReadBarSeries("close", 1).Number;
        double volume = run.ReadBarSeries("volume", 0).Number;
        double previousVolume = run.ReadBarSeries("volume", 1).Number;
        double result;
        if (Nz(close) == 0 || Nz(previousClose) == 0)
        {
            result = previousValue;
        }
        else
        {
            bool move = positive ? volume > Nz(previousVolume) : volume < Nz(previousVolume);
            result = move
                ? previousValue + ((close - previousClose) / previousClose) * previousValue
                : previousValue;
        }
        state.SetCurrent(result);
        return PineValue.NumberValue(result);
    }
}
