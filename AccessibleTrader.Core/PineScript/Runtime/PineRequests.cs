using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

// request.security, phase 9 first part: the chart's own symbol at its own or a higher timeframe.
//
// A higher timeframe is answered by a second runner of the same script (one per timeframe), fed
// higher-timeframe bars built from the chart's own bars. That runner runs the whole script; where it
// meets a request.security call for its own timeframe it works the expression out and records the
// value for that call. The chart's runner reads the value back by the call's place in the script
// (its frame path and its number in the lowering, the same in both runners).
//
// History follows TradingView's lookahead rules: with lookahead off, a higher-timeframe bar's value
// shows on the last chart bar inside it, and the chart bars before that show the bar before; with
// lookahead on, every chart bar inside shows the finished bar. On live bars the value is the forming
// higher-timeframe bar's, either way.
internal sealed class PineRequestSite
{
    public required int Id { get; init; }
    public required int StateIndex { get; init; }
    public required PineEval Symbol { get; init; }
    public required PineEval Timeframe { get; init; }
    public required PineEval Expression { get; init; }
    public PineEval? Gaps { get; init; }
    public PineEval? Lookahead { get; init; }
    public PineEval? Currency { get; init; }
    public required PineValue Fallback { get; init; }
    public required int Line { get; init; }
    public required int Column { get; init; }

    public PineValue Evaluate(PineFrame frame)
    {
        var run = frame.Run;
        string key = frame.States[StateIndex] as string
            ?? (string)(frame.States[StateIndex] =
                frame.Path + "#" + Id.ToString(CultureInfo.InvariantCulture));
        string? symbol = Symbol(frame).AsString;
        string? timeframe = Timeframe(frame).AsString;
        bool gapsOn = Gaps is not null && Gaps(frame).AsString == "gaps_on";
        bool lookaheadOn = Lookahead is not null && Lookahead(frame).AsString == "lookahead_on";
        string? currency = Currency?.Invoke(frame).AsString;
        run.SourceLine = Line;
        run.SourceColumn = Column;

        var options = run.Options;
        var id = string.IsNullOrWhiteSpace(symbol) ? null : PineTickerId.Parse(symbol);
        var answer = PineRequestState.Classify(options, id, timeframe, currency, out var spec);
        bool answering = options.Request is not null;
        if (answer != PineRequestAnswer.Same && !answering && options.RequestsInline)
            answer = PineRequestAnswer.Same;
        // Heikin Ashi bars at the chart's own timeframe come from a feed too. A runner answering a
        // request is already on its bars.
        bool heikinAshi = id?.IsHeikinAshi == true;
        if (answer == PineRequestAnswer.Same && heikinAshi && !answering && !options.RequestsInline)
        {
            answer = PineRequestAnswer.Higher;
            timeframe = options.TimeframePeriod;
            spec = PineSessions.ParseTimeframe(timeframe);
        }
        if (answer == PineRequestAnswer.Same)
        {
            var value = Expression(frame);
            if (answering) run.RequestRecords?.Record(key, value, run.IsConfirmed, run.BarIndex);
            return value;
        }
        // A runner answering one request meets the script's other requests too; their values are
        // never read from it, so they are not worked out there.
        if (answering) return Fallback;
        switch (answer)
        {
            case PineRequestAnswer.Higher:
                var feed = (run.Requests ??= new PineRequestState(run)).FeedFor(timeframe!, spec, heikinAshi);
                feed.Advance();
                return feed.Value(key, lookaheadOn, gapsOn, Fallback);
            case PineRequestAnswer.Lower:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"request.security asked for the {timeframe} timeframe, below the chart's {options.TimeframePeriod}. " +
                    "Lower timeframes are not supported yet; use the chart's timeframe or a higher one.");
            case PineRequestAnswer.OtherSymbol:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"request.security asked for {id?.Symbol}, another symbol. Only the chart's own symbol is supported so far.");
            case PineRequestAnswer.OtherBars:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"request.security asked for {BarsName(id!.Type)} bars. Of the other chart types, only Heikin Ashi is supported so far.");
            case PineRequestAnswer.OtherSession:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"request.security asked for the {id!.Session} session. Only the chart's own session is supported so far.");
            case PineRequestAnswer.OtherAdjustment:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    "request.security asked for prices with another adjustment (" + AdjustmentWords(id!) +
                    "). Only the chart's own prices are supported so far.");
            case PineRequestAnswer.OtherCurrency:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"request.security asked for values in {currency}. Currency conversion is not supported yet.");
            default:
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    $"request.security cannot use \"{timeframe}\" as a timeframe. Use one like \"60\", \"240\", \"D\", \"W\" or \"M\".");
        }
    }

    private static string BarsName(string? type) => type switch
    {
        "renko" => "Renko",
        "kagi" => "Kagi",
        "linebreak" => "Line Break",
        "pointfigure" => "Point and Figure",
        _ => type ?? "other",
    };

    private static string AdjustmentWords(PineTickerId id)
    {
        var words = new List<string>();
        if (id.Adjustment is { } adjustment)
            words.Add(adjustment == "none" ? "no adjustment" : "adjusted for " + adjustment);
        if (id.Backadjustment is not null) words.Add("back-adjusted");
        if (id.SettlementAsClose is { } settle) words.Add(settle ? "settlement as close" : "no settlement as close");
        return string.Join(", ", words);
    }
}

internal enum PineRequestAnswer
{
    Same,
    Higher,
    Lower,
    OtherSymbol,
    OtherCurrency,
    BadTimeframe,
    OtherBars,
    OtherSession,
    OtherAdjustment,
}

// The chart runner's feeds, one per higher timeframe asked for.
internal sealed class PineRequestState
{
    private readonly PineRunContext _chart;
    private readonly Dictionary<(int, string, bool), PineRequestFeed> _feeds = new();

    public PineRequestState(PineRunContext chart) => _chart = chart;

    public PineRequestFeed FeedFor(string timeframe, PineTimeframeSpec spec, bool heikinAshi = false)
    {
        var key = (spec.Multiplier, spec.Unit, heikinAshi);
        if (!_feeds.TryGetValue(key, out var feed))
        {
            feed = new PineRequestFeed(_chart, timeframe.Trim(), spec, heikinAshi);
            _feeds[key] = feed;
        }
        return feed;
    }

    public static PineRequestAnswer Classify(PineRuntimeOptions options, PineTickerId? id, string? timeframe,
        string? currency, out PineTimeframeSpec spec)
    {
        spec = default;
        if (!SameSymbol(options, id?.Symbol)) return PineRequestAnswer.OtherSymbol;
        if (id is not null && id.Type is not null && !id.IsHeikinAshi) return PineRequestAnswer.OtherBars;
        // Sessions and adjustments change nothing on a market that trades around the clock with no
        // splits or dividends (crypto). Elsewhere the terminal has only the chart's own bars.
        bool aroundTheClock = PineSessions.DefaultSessionString(options) == "0000-0000:1234567";
        if (id?.Session is not null && !aroundTheClock) return PineRequestAnswer.OtherSession;
        if (id is not null && !aroundTheClock &&
            (id.Adjustment is not null and not "splits" || id.Backadjustment is not null || id.SettlementAsClose is not null))
            return PineRequestAnswer.OtherAdjustment;
        if (!string.IsNullOrWhiteSpace(currency) &&
            !string.Equals(currency, options.SymbolInfo?.Currency, StringComparison.OrdinalIgnoreCase))
            return PineRequestAnswer.OtherCurrency;
        if (string.IsNullOrWhiteSpace(timeframe)) return PineRequestAnswer.Same;
        if (!LooksLikeTimeframe(timeframe)) return PineRequestAnswer.BadTimeframe;
        spec = PineSessions.ParseTimeframe(timeframe);
        if (spec.IsTicks || spec.Seconds <= 0) return PineRequestAnswer.BadTimeframe;
        long chart = PineSessions.ParseTimeframe(options.TimeframePeriod).Seconds;
        if (spec.Seconds == chart) return PineRequestAnswer.Same;
        return spec.Seconds > chart ? PineRequestAnswer.Higher : PineRequestAnswer.Lower;
    }

    private static bool LooksLikeTimeframe(string text)
    {
        text = text.Trim();
        int i = 0;
        while (i < text.Length && char.IsAsciiDigit(text[i])) i++;
        if (i == text.Length) return i > 0;
        return i == text.Length - 1 && "SDWMsdwm".Contains(text[i]);
    }

    // The chart's own symbol under any of its names. With no symbol known, syminfo.tickerid is na,
    // and a na or empty symbol is taken to mean the chart's. The exchange prefix and the
    // separators in a pair ("BTC/USDT") are not compared, as the terminal's symbols carry none.
    private static bool SameSymbol(PineRuntimeOptions options, string? symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol)) return true;
        var info = options.SymbolInfo;
        if (info is null) return false;
        string wanted = Bare(symbol);
        foreach (string? name in new[] { info.TickerId, info.MainTickerId, info.Ticker })
        {
            if (!string.IsNullOrWhiteSpace(name) &&
                string.Equals(Bare(name), wanted, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string Bare(string symbol)
    {
        int colon = symbol.LastIndexOf(':');
        string tail = colon >= 0 ? symbol[(colon + 1)..] : symbol;
        return new string(tail.Where(c => c is not ('/' or '-' or '_' or ' ')).ToArray());
    }
}

// What a runner answering request.security worked out at each call, by the call's key: one value per
// finished higher-timeframe bar, and the value on the forming bar from its latest run.
internal sealed class PineRequestRecords
{
    private readonly Dictionary<string, List<PineValue>> _closed = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PineValue> _forming = new(StringComparer.Ordinal);

    public void BeginRun() => _forming.Clear();

    public void Record(string key, PineValue value, bool confirmed, int barIndex)
    {
        if (!confirmed)
        {
            _forming[key] = value;
            return;
        }
        if (!_closed.TryGetValue(key, out var list))
        {
            list = new List<PineValue>();
            _closed[key] = list;
        }
        while (list.Count < barIndex) list.Add(PineValue.Missing);
        if (list.Count == barIndex) list.Add(value);
        else list[barIndex] = value;
    }

    public PineValue Closed(string key, int index, PineValue fallback)
    {
        if (index < 0 || !_closed.TryGetValue(key, out var list) || index >= list.Count) return fallback;
        var value = list[index];
        return value.IsMissing ? fallback : value;
    }

    public PineValue Forming(string key, PineValue fallback) =>
        _forming.TryGetValue(key, out var value) ? value : fallback;
}

// One higher timeframe: its runner, and the higher-timeframe bar being built from the chart's bars.
// For Heikin Ashi (at that timeframe or the chart's own) each built bar is turned into its Heikin Ashi
// bar before the runner sees it, as TradingView builds them from that timeframe's own bars.
internal sealed class PineRequestFeed
{
    private sealed class OpenBar
    {
        public required long Key { get; init; }
        public required PineBar Bar { get; set; }
        public required int FirstChartIndex { get; init; }
        public required int LastChartIndex { get; set; }
    }

    private readonly PineRunContext _chart;
    private readonly PineRunner _runner;
    private readonly string _timeframe;
    private readonly PineTimeframeSpec _spec;
    private readonly long _chartPeriodMs;
    private readonly string _session;
    private readonly string _zone;
    private readonly List<int> _firstChartIndex = new();
    private readonly List<int> _lastChartIndex = new();
    private long _advancedFor = -1;
    private int _fed;
    private OpenBar? _open;
    private int _formedAtFed = -1;
    private readonly bool _heikinAshi;
    // The last finished Heikin Ashi bar's open and close, which the next one's open is made from.
    private double _haOpen = double.NaN;
    private double _haClose = double.NaN;

    public PineRequestFeed(PineRunContext chart, string timeframe, PineTimeframeSpec spec, bool heikinAshi = false)
    {
        _chart = chart;
        _heikinAshi = heikinAshi;
        _timeframe = timeframe;
        _spec = spec;
        var options = chart.Options;
        _chartPeriodMs = PineSessions.InSeconds(options.TimeframePeriod) * 1000L;
        _session = PineSessions.DefaultSessionString(options);
        _zone = PineTimeZones.EffectiveTimeZone(options);
        var requestOptions = options with
        {
            TimeframePeriod = timeframe,
            TimeframeMultiplier = spec.Multiplier,
            Request = new PineRequestTarget(timeframe),
            RequestsInline = false,
        };
        _runner = PineRunner.Create(chart.Runner.Bound, requestOptions);
        if (_runner.Context is { } context) context.StrategyContext = chart.StrategyContext;
    }

    internal PineRunner Runner => _runner;

    // Brings the higher-timeframe runner up to the chart's current run, once per run.
    public void Advance()
    {
        if (_advancedFor == _chart.ExecutionId) return;
        _advancedFor = _chart.ExecutionId;
        var current = _chart.CurrentBar;
        long currentKey = BucketKey(current.Time);
        if (_chart.HistoryBars is { } history)
        {
            // History: take in every bar of the current higher-timeframe bar, reading ahead.
            int known = _chart.HistoryOffset + history.Count;
            while (_fed < known)
            {
                var bar = HistoryBarAt(history, _fed);
                long key = BucketKey(bar.Time);
                if (_fed > _chart.BarIndex && key != currentKey) break;
                Take(bar, key, _fed, history: true);
                _fed++;
            }
            if (_open is not null)
            {
                if (_fed < known) Close(history: true);
                else if (_formedAtFed != _fed)
                {
                    Form(_open.Bar);
                    _formedAtFed = _fed;
                }
            }
            return;
        }

        // Live: take in the chart's closed bars, then run the forming higher-timeframe bar.
        var closed = _chart.Runner.CommittedBars;
        while (_fed < closed.Count)
        {
            var bar = closed[_fed];
            Take(bar, BucketKey(bar.Time), _fed, history: false);
            _fed++;
        }
        if (_open is not null && _open.Key != currentKey) Close(history: false);
        var forming = _open is null ? Start(current, currentKey) : Merge(_open.Bar, current);
        Form(forming);
        _formedAtFed = -1;
    }

    public PineValue Value(string key, bool lookaheadOn, bool gapsOn, PineValue fallback)
    {
        var records = _runner.Context?.RequestRecords;
        if (records is null) return fallback;
        int closedCount = _runner.CommittedBars.Count;
        int chartIndex = _chart.BarIndex;
        if (_chart.HistoryBars is not null)
        {
            if (_open is null)
            {
                int h = closedCount - 1;
                if (h < 0) return fallback;
                if (lookaheadOn)
                    return gapsOn && chartIndex != _firstChartIndex[h] ? fallback : records.Closed(key, h, fallback);
                if (chartIndex == _lastChartIndex[h]) return records.Closed(key, h, fallback);
                return gapsOn ? fallback : records.Closed(key, h - 1, fallback);
            }
            if (lookaheadOn)
                return gapsOn && chartIndex != _open.FirstChartIndex ? fallback : records.Forming(key, fallback);
            return gapsOn ? fallback : records.Closed(key, closedCount - 1, fallback);
        }
        // Live: the forming higher-timeframe bar. With gaps on, only the chart bar that closes it has a value.
        if (gapsOn && !(_chart.IsConfirmed && FinishesBucket(_chart.CurrentBar, BucketKey(_chart.CurrentBar.Time))))
            return fallback;
        return records.Forming(key, fallback);
    }

    private PineBar HistoryBarAt(IReadOnlyList<PineBar> history, int index) =>
        index < _chart.HistoryOffset ? _chart.Runner.CommittedBars[index] : history[index - _chart.HistoryOffset];

    private void Take(PineBar bar, long key, int chartIndex, bool history)
    {
        if (_open is not null && _open.Key != key) Close(history);
        if (_open is null)
        {
            _open = new OpenBar
            {
                Key = key,
                Bar = Start(bar, key),
                FirstChartIndex = chartIndex,
                LastChartIndex = chartIndex,
            };
        }
        else
        {
            _open.Bar = Merge(_open.Bar, bar);
            _open.LastChartIndex = chartIndex;
        }
        if (FinishesBucket(bar, key)) Close(history);
    }

    private void Close(bool history)
    {
        var open = _open!;
        _open = null;
        _formedAtFed = -1;
        var bar = open.Bar;
        if (_heikinAshi)
        {
            bar = HeikinAshi(bar);
            (_haOpen, _haClose) = (bar.Open, bar.Close);
        }
        if (history && !_runner.HasFormingBar) _runner.RunRequestedHistoryBar(bar);
        else _runner.CloseBar(bar);
        ThrowIfFailed();
        _firstChartIndex.Add(open.FirstChartIndex);
        _lastChartIndex.Add(open.LastChartIndex);
    }

    private void Form(PineBar bar)
    {
        _runner.UpdateForming(_heikinAshi ? HeikinAshi(bar) : bar);
        ThrowIfFailed();
    }

    private void ThrowIfFailed()
    {
        if (_runner.Error is not { } error) return;
        throw new PineRuntimeException(error.Code,
            $"{error.Message} (while working out request.security at the {_timeframe} timeframe)");
    }

    // TradingView's Heikin Ashi: close is the bar's average price, open the midpoint of the previous
    // Heikin Ashi bar's open and close ((open + close) / 2 on the first bar), high and low take them in.
    private PineBar HeikinAshi(PineBar bar)
    {
        double close = (bar.Open + bar.High + bar.Low + bar.Close) / 4;
        double open = double.IsNaN(_haOpen) || double.IsNaN(_haClose)
            ? (bar.Open + bar.Close) / 2
            : (_haOpen + _haClose) / 2;
        return bar with
        {
            Open = open,
            High = Max(bar.High, Math.Max(open, close)),
            Low = Min(bar.Low, Math.Min(open, close)),
            Close = close,
        };
    }

    private PineBar Start(PineBar bar, long key) => bar with { Time = BucketTime(bar.Time, key) };

    private static PineBar Merge(PineBar open, PineBar bar) => open with
    {
        High = Max(open.High, bar.High),
        Low = Min(open.Low, bar.Low),
        Close = bar.Close,
        Volume = double.IsNaN(open.Volume) ? bar.Volume : double.IsNaN(bar.Volume) ? open.Volume : open.Volume + bar.Volume,
    };

    private static double Max(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Max(a, b);
    private static double Min(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : Math.Min(a, b);

    // Which higher-timeframe bar a chart bar opening at this time belongs to. Intraday bars are counted
    // from the session's start each day; days, weeks and months from the trading day's date.
    internal long BucketKey(long time)
    {
        if (_spec.IsIntraday)
        {
            long dayStart = DayStart(time);
            long ms = _spec.Seconds * 1000L;
            return dayStart + Math.Max(0, time - dayStart) / ms * ms;
        }
        long day = TradingDay(time);
        int n = Math.Max(1, _spec.Multiplier);
        if (_spec.IsDaily) return FloorBy(day, n);
        if (_spec.IsWeekly)
        {
            // 1970-01-05 was a Monday: weeks are counted from it.
            long monday = day - (((day - 4) % 7) + 7) % 7;
            return 4 + FloorBy((monday - 4) / 7, n) * 7;
        }
        var date = DateTime.UnixEpoch.AddDays(day);
        return FloorBy(date.Year * 12L + date.Month - 1, n);
    }

    // The higher-timeframe bar's own time: the start of its slot for intraday, else the session start
    // of the first trading day it holds. A daily or longer chart bar already opens at that session start,
    // so its own time is used: a stock's month then opens at 09:30, as TradingView stamps it.
    private long BucketTime(long time, long key) =>
        _spec.IsIntraday ? key : _chartPeriodMs >= 86_400_000 ? time : DayStart(time);

    private bool FinishesBucket(PineBar bar, long key)
    {
        if (_chartPeriodMs <= 0) return false;
        long end = BucketEnd(bar.Time, key);
        return end != long.MaxValue && bar.Time + _chartPeriodMs >= end;
    }

    // When the higher-timeframe bar ends, so the chart bar reaching it is known to be its last. Unknown
    // (the bar then closes when the next one starts) for several days at a time.
    private long BucketEnd(long time, long key)
    {
        if (_spec.IsIntraday)
            return Math.Min(key + _spec.Seconds * 1000L, PineSessions.SessionEndMs(time, _session, _zone));
        if (_spec.IsDaily)
            return _spec.Multiplier <= 1 ? PineSessions.SessionEndMs(time, _session, _zone) : long.MaxValue;
        var zone = PineTimeZones.FindZone(_zone);
        DateTime next;
        if (_spec.IsWeekly)
            next = DateTime.UnixEpoch.AddDays(key + 7L * Math.Max(1, _spec.Multiplier));
        else
        {
            long month = key + Math.Max(1, _spec.Multiplier);
            next = new DateTime((int)(month / 12), (int)(month % 12) + 1, 1);
        }
        return PineTimeZones.LocalToUtcMs(DateTime.SpecifyKind(next, DateTimeKind.Unspecified), zone);
    }

    private long DayStart(long time)
    {
        var (start, _) = PineSessions.SessionBounds(time, _session, _zone);
        var zone = PineTimeZones.FindZone(_zone);
        if (start == DateTime.MinValue) start = PineTimeZones.ToLocal(time, _zone).Date;
        return PineTimeZones.LocalToUtcMs(start, zone);
    }

    private long TradingDay(long time) =>
        (long)Math.Floor(PineSessions.TradingDayMs(time, _session, _zone) / 86_400_000.0);

    private static long FloorBy(long value, long n) => value >= 0 ? value / n * n : -((-value + n - 1) / n) * n;
}
