namespace AccessibleTrader.Core.PineScript.Runtime;

// request.security for another symbol at the chart's timeframe or a higher one (item 1, 2026-12-26).
// The host fetches that symbol's bars at the requested timeframe from a venue that lists it
// (PineRuntimeOptions.SymbolBars). A runner of the script on those bars works the expression out on
// every one of them, from the first, so the expression is warm when the chart begins, as on TradingView.
//
// The bars are matched to the chart's by time, not built from the chart's bars: the two symbols need not
// trade at the same hours (a stock on a crypto chart has no weekend bars). A requested bar is finished on
// the chart bar whose close reaches the requested bar's end. History follows the same lookahead rules as
// the chart's own symbol: with lookahead off a chart bar shows the newest requested bar finished by its
// close; with lookahead on, the requested bar it is inside, finished or not. With gaps on, a value shows
// only on the chart bar where it first appears. On live bars the newest requested bar is still forming
// and is worked out again on every update.
internal sealed class PineSymbolFeed
{
    private readonly PineRunContext _chart;
    private readonly PineRunner _runner;
    internal PineRunner Runner => _runner;
    private readonly string _symbol;
    private readonly string _timeframe;
    private readonly PineTimeframeSpec _spec;
    private readonly long _chartPeriodMs;
    private readonly PineHeikinAshi? _heikinAshi;
    private long _advancedFor = -1;
    private readonly Func<IReadOnlyList<PineBar>?> _source;
    private IReadOnlyList<PineBar>? _bars;
    // How many requested bars the runner has finished.
    private int _fed;
    // The requested bar the current chart bar is inside, when it is not finished yet (-1 when none).
    private int _covering = -1;
    private long _formedFor = -1;
    // The chart bar last advanced for, and what was finished and covering at the bar before it, for gaps.
    private int _barIndex = -1;
    private int _finishedBefore = -1, _coveringBefore = -1;
    private int _finishedNow = -1, _coveringNow = -1;

    public PineSymbolFeed(PineRunContext chart, string symbol, string timeframe, PineTimeframeSpec spec,
        bool heikinAshi, PineSymbolInfo info, Func<IReadOnlyList<PineBar>?> bars)
    {
        _chart = chart;
        _source = bars;
        _symbol = symbol;
        _timeframe = timeframe;
        _spec = spec;
        _chartPeriodMs = PineSessions.ParseTimeframe(chart.Options.TimeframePeriod).Seconds * 1000L;
        _heikinAshi = heikinAshi ? new PineHeikinAshi() : null;
        _runner = PineRequestFeed.AnsweringRunner(chart, timeframe, spec, info);
    }

    // The bars the host has for a symbol at a timeframe, or null while it is still looking or fetching.
    internal static IReadOnlyList<PineBar>? Bars(PineRunContext chart, string symbol, string timeframe) =>
        chart.Options.SymbolBars?.Invoke(symbol, timeframe) is { Status: PineSymbolStatus.Found } answer
            ? answer.Bars ?? Array.Empty<PineBar>()
            : null;

    // Runs every requested bar finished by the end of the chart's current bar, once per chart run.
    public void Advance()
    {
        if (_advancedFor == _chart.ExecutionId) return;
        _advancedFor = _chart.ExecutionId;
        if (_chart.BarIndex != _barIndex)
        {
            _barIndex = _chart.BarIndex;
            (_finishedBefore, _coveringBefore) = (_finishedNow, _coveringNow);
        }
        // The request asked the host first and gave na while the bars were pending, so they are here.
        _bars = _source();
        if (_bars is null) return;
        long time = _chart.CurrentBar.Time;
        // A requested bar is finished by the chart bar's end once the chart bar is (in history, or the run
        // that closes it); while the chart bar forms, one ending with it is still forming too.
        long finishedBy = _chart.HistoryBars is null && !_chart.IsConfirmed ? time : time + _chartPeriodMs;
        while (_fed < _bars.Count && End(_fed) <= finishedBy)
        {
            var bar = _heikinAshi?.Close(_bars[_fed]) ?? _bars[_fed];
            if (_runner.HasFormingBar) _runner.CloseBar(bar);
            else _runner.RunRequestedHistoryBar(bar);
            ThrowIfFailed();
            _fed++;
        }
        _covering = _fed < _bars.Count && _bars[_fed].Time <= time ? _fed : -1;
        _finishedNow = _fed - 1;
        _coveringNow = _covering >= 0 ? _covering : _finishedNow;
    }

    public PineValue Value(string key, bool lookaheadOn, bool gapsOn, PineValue fallback)
    {
        var records = _runner.Context?.RequestRecords;
        if (_bars is null || records is null) return fallback;
        bool history = _chart.HistoryBars is not null;
        if (history && !lookaheadOn || !history && _covering < 0)
        {
            if (gapsOn && _finishedNow == _finishedBefore) return fallback;
            return records.Closed(key, _finishedNow, fallback);
        }
        if (gapsOn && _coveringNow == _coveringBefore) return fallback;
        if (_covering < 0) return records.Closed(key, _finishedNow, fallback);
        Form();
        return records.Forming(key, fallback);
    }

    // The unfinished requested bar the chart bar is inside, worked out once per chart run.
    private void Form()
    {
        if (_formedFor == _chart.ExecutionId) return;
        _formedFor = _chart.ExecutionId;
        var bar = _bars![_covering];
        _runner.UpdateForming(_heikinAshi?.Form(bar) ?? bar);
        ThrowIfFailed();
    }

    // When requested bar i ends: its timeframe's length after it opens, or sooner if the next bar opens
    // sooner. A month is a calendar month.
    private long End(int i)
    {
        long open = _bars![i].Time;
        long end;
        if (_spec.IsIntraday) end = open + _spec.Seconds * 1000L;
        else
        {
            int n = Math.Max(1, _spec.Multiplier);
            var start = DateTime.UnixEpoch.AddMilliseconds(open);
            var next = _spec.IsDaily ? start.AddDays(n) : _spec.IsWeekly ? start.AddDays(7 * n) : start.AddMonths(n);
            end = (long)(next - DateTime.UnixEpoch).TotalMilliseconds;
        }
        return i + 1 < _bars.Count ? Math.Min(end, _bars[i + 1].Time) : end;
    }

    private void ThrowIfFailed()
    {
        if (_runner.Error is not { } error) return;
        throw new PineRuntimeException(error.Code,
            $"{error.Message} (while working out request.security for {_symbol} at the {_timeframe} timeframe)");
    }
}
