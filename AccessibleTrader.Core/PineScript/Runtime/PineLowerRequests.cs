namespace AccessibleTrader.Core.PineScript.Runtime;

// request.security_lower_tf, and request.security at a timeframe below the chart's (phase 9 part 3).
// The host hands over that timeframe's bars: the chart symbol's (PineRuntimeOptions.LowerBars) or
// another symbol's (PineRuntimeOptions.SymbolBars).
// A second runner of the script, fed those bars, works out each call's expression on every one of
// them, and each chart bar reads back the values of the lower-timeframe bars inside it: all of them,
// oldest first, for request.security_lower_tf; for request.security the last one, or the first with
// lookahead on, on history bars. The lower-timeframe bars usually reach back less far than the chart's:
// chart bars before them get na and empty arrays, as on TradingView past its intrabar limit.
internal sealed class PineLowerFeed
{
    private readonly PineRunContext _chart;
    private readonly PineRunner _runner;
    internal PineRunner Runner => _runner;
    private readonly string _timeframe;
    private readonly PineTimeBuckets _chartBars;
    private readonly PineHeikinAshi? _heikinAshi;
    // The chart bar each lower-timeframe bar the runner has finished is inside, by the runner's bar index.
    private readonly List<long> _keys = new();
    private long _advancedFor = -1;
    private long _lastTime = long.MinValue;
    // The runner has run the last lower-timeframe bar as a forming bar, inside chart bar _formingKey.
    private bool _forming;
    private long _formingKey;
    private long _currentKey;
    private bool _missing;
    private readonly Func<IReadOnlyList<PineBar>?> _bars;
    private readonly Action _onMissing;

    // bars: the lower-timeframe bars, or null while the host fetches them (onMissing is then called).
    // info: syminfo on another symbol's bars; null for the chart's own.
    public PineLowerFeed(PineRunContext chart, string timeframe, PineTimeframeSpec spec, bool heikinAshi,
        Func<IReadOnlyList<PineBar>?> bars, PineSymbolInfo? info, Action onMissing)
    {
        _chart = chart;
        _timeframe = timeframe;
        _bars = bars;
        _onMissing = onMissing;
        _chartBars = new PineTimeBuckets(chart.Options, PineSessions.ParseTimeframe(chart.Options.TimeframePeriod));
        _heikinAshi = heikinAshi ? new PineHeikinAshi() : null;
        _runner = PineRequestFeed.AnsweringRunner(chart, timeframe, spec, info);
    }

    // Brings the runner up to the end of the chart's current bar, once per chart run. Bars before the
    // chart's first bar warm the runner up; their values are never read.
    public void Advance()
    {
        if (_advancedFor == _chart.ExecutionId) return;
        _advancedFor = _chart.ExecutionId;
        _currentKey = _chartBars.Key(_chart.CurrentBar.Time);
        var bars = _bars();
        if (bars is null)
        {
            _missing = true;
            _onMissing();
            return;
        }
        _missing = false;
        for (int i = FirstAfter(bars, _lastTime); i < bars.Count; i++)
        {
            var bar = bars[i];
            long key = _chartBars.Key(bar.Time);
            if (key > _currentKey) break;
            // The newest bar is still forming while the chart bar it is inside is.
            if (i == bars.Count - 1 && key == _currentKey && !_chart.IsConfirmed)
            {
                _runner.UpdateForming(_heikinAshi?.Form(bar) ?? bar);
                ThrowIfFailed();
                _forming = true;
                _formingKey = key;
                break;
            }
            var finished = _heikinAshi?.Close(bar) ?? bar;
            if (_runner.HasFormingBar) _runner.CloseBar(finished);
            else _runner.RunRequestedHistoryBar(finished);
            ThrowIfFailed();
            _forming = false;
            _keys.Add(key);
            _lastTime = bar.Time;
        }
    }

    // The call's values on the lower-timeframe bars inside the current chart bar, oldest first; a bar
    // where the call did not run gives the fallback.
    public List<PineValue> Values(string key, PineValue fallback)
    {
        var values = new List<PineValue>();
        var records = _runner.Context?.RequestRecords;
        if (_missing || records is null) return values;
        int first = _keys.Count;
        while (first > 0 && _keys[first - 1] == _currentKey) first--;
        for (int i = first; i < _keys.Count; i++) values.Add(records.Closed(key, i, fallback));
        if (_forming && _formingKey == _currentKey) values.Add(records.Forming(key, fallback));
        return values;
    }

    private static int FirstAfter(IReadOnlyList<PineBar> bars, long time)
    {
        int lo = 0, hi = bars.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (bars[mid].Time <= time) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private void ThrowIfFailed()
    {
        if (_runner.Error is not { } error) return;
        throw new PineRuntimeException(error.Code,
            $"{error.Message} (while working out a request at the {_timeframe} timeframe)");
    }
}
