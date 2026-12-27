using System.Diagnostics;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal enum PineBarSeriesKind
{
    Open,
    High,
    Low,
    Close,
    Volume,
    Time,
    Hl2,
    Hlc3,
    Ohlc4,
    Hlcc4,
}

internal sealed class PineRunContext
{
    private readonly List<Action> _undo = new();
    // The run's limits, on the thread's processor time (PineThreadClock), with the wall clock as a backstop
    // for a run that cannot get a core at all.
    private bool _timing;
    private TimeSpan _runStart;
    private TimeSpan _barStart;
    private long _wallStart;
    private TimeSpan _timeBudget;
    private TimeSpan _wallLimit;
    private string _timeMessage = string.Empty;

    public required int Version { get; init; }
    public required PineRuntimeOptions Options { get; init; }
    public required PinePlotRecorder Plots { get; init; }
    public required PineRunner Runner { get; init; }

    public int BarIndex { get; set; }
    // Counts the script's runs (a history bar, a tick, a close), so request.security catches up once per run.
    public long ExecutionId { get; private set; }
    // While RunHistory runs: its bars, and how many bars were committed before them. request.security reads
    // ahead in these to finish a higher-timeframe bar the way TradingView's history does.
    public IReadOnlyList<PineBar>? HistoryBars { get; set; }
    public int HistoryOffset { get; set; }
    // The chart runner's request.security feeds, made on the first call.
    public PineRequestState? Requests { get; set; }
    // On a runner that answers request.security: what each call worked out, per higher-timeframe bar.
    public PineRequestRecords? RequestRecords { get; init; }
    // The lower timeframes a request asked for whose bars the host did not have yet.
    public HashSet<string>? MissingTimeframes { get; set; }
    // The other symbols a request asked for whose bars the host did not have yet.
    public HashSet<string>? MissingSymbols { get; set; }
    // The other symbols a request read, in the order first read.
    public List<PineSymbolRead>? SymbolReads { get; set; }
    // In the trial run the Check makes (item 1 part 6): the other symbols the requests named, as written,
    // and the currencies they convert into, in the order first asked.
    public List<string>? RequestedSymbols { get; set; }
    public List<PineCurrencyNeed>? RequestedCurrencies { get; set; }

    public void BeginExecution()
    {
        ExecutionId++;
        RequestRecords?.BeginRun();
    }

    public int SourceLine { get; set; }
    public int SourceColumn { get; set; }
    public int StepsThisBar { get; set; }

    public void BeginTiming(TimeSpan budget, bool history)
    {
        if (!_timing)
        {
            _outer = t_current;
            t_current = this;
            _allocatedAtStart = GC.GetAllocatedBytesForCurrentThread();
        }
        _timing = true;
        _runStart = PineThreadClock.Now();
        _barStart = _runStart;
        _wallStart = Stopwatch.GetTimestamp();
        _timeBudget = budget;
        _wallLimit = WallLimit(budget, Options.WallLimitOverride);
        _timeMessage = PineTimeWords.Describe(budget, history);
    }

    /// <summary>
    /// How long a run may take on the wall clock: four times its processor-time limit, and a second more.
    /// Only a run starved of a core for that long reaches it; the processor-time limits stop every other.
    /// </summary>
    internal static TimeSpan WallLimit(TimeSpan budget, TimeSpan? overridden = null) =>
        overridden ?? budget * 4 + TimeSpan.FromSeconds(1);

    public void ResetBarSteps()
    {
        StepsThisBar = 0;
        if (_timing) _barStart = PineThreadClock.Now();
    }

    // Every 16 steps: memory (a cheap count of what the thread allocated, measured only now and then);
    // every 1,024: the clock.
    internal void CheckLimits(int steps)
    {
        CheckMemory();
        if ((steps & 1023) == 0) CheckTimeBudget();
    }

    internal void ThrowStepBudget(int limit)
    {
        throw new PineRuntimeException(PineErrorCodes.StepBudget,
            $"The script ran more than {limit.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} steps on one bar");
    }

    public void CheckTimeBudget()
    {
        if (!_timing) return;
        var now = PineThreadClock.Now();
        if (now - _runStart >= _timeBudget)
            throw new PineRuntimeException(PineErrorCodes.TimeBudget, _timeMessage);
        if (now - _barStart >= Options.BarTimeBudget)
            throw new PineRuntimeException(PineErrorCodes.BarTimeBudget,
                "One bar took more than " + PineTimeWords.Amount(Options.BarTimeBudget));
        var wall = Stopwatch.GetElapsedTime(_wallStart);
        if (wall >= _wallLimit)
            throw new PineRuntimeException(PineErrorCodes.ServerBusy,
                "The computer was too busy to finish the run in " + PineTimeWords.Amount(_wallLimit));
    }

    // The different request.* calls this script makes (TradingView's limit, PineRuntimeOptions.MaxUniqueRequests).
    // The chart's own runner counts them; a runner answering one request meets the same calls and does not.
    private HashSet<string>? _requests;

    public void CountRequest(string name, string key)
    {
        if (Options.Request is not null) return;
        var seen = _requests ??= new HashSet<string>(StringComparer.Ordinal);
        if (!seen.Add(key) || seen.Count <= Options.MaxUniqueRequests) return;
        seen.Remove(key);
        throw new PineRuntimeException(PineErrorCodes.TooManyRequests,
            $"{name} would be request number {seen.Count + 1}, over TradingView's limit of {Options.MaxUniqueRequests} different requests");
    }

    public void ResetTiming()
    {
        if (!_timing) return;
        _timing = false;
        _allocatedBefore += GC.GetAllocatedBytesForCurrentThread() - _allocatedAtStart;
        if (ReferenceEquals(t_current, this)) t_current = _outer;
        _outer = null;
    }

    // The run on this thread, for long loops inside one call (matrix algebra): the interpreter's steps
    // check the limits every so often, and one call can take far longer than that between them.
    [ThreadStatic] private static PineRunContext? t_current;
    private PineRunContext? _outer;

    internal static void CheckWork()
    {
        var run = t_current;
        if (run is null) return;
        run.CheckTimeBudget();
        run.CheckMemory();
    }

    // Memory. Measuring what the script keeps (PineMemory) walks all of it, so it is measured only once the
    // thread has allocated half as much again as the last measure found (and at least MinMeasureEvery),
    // counted across runs, as a live script grows a bar at a time; and always at the end of the history.
    private const long MinMeasureEvery = 32L << 20;
    private long _allocatedAtStart;
    private long _allocatedBefore;
    private long _measureEvery = MinMeasureEvery;

    public void CheckMemory()
    {
        if (!_timing || Options.Request is not null) return;
        long allocated = _allocatedBefore + GC.GetAllocatedBytesForCurrentThread() - _allocatedAtStart;
        if (allocated < Math.Min(_measureEvery, Options.MaxMemoryBytes / 4)) return;
        MeasureMemory();
    }

    // A runner answering a request is measured with the chart's runner, which holds it.
    public void MeasureMemory()
    {
        if (Options.Request is not null) return;
        long kept = PineMemory.Measure(Runner, Options.MaxMemoryBytes);
        _allocatedBefore = 0;
        _allocatedAtStart = GC.GetAllocatedBytesForCurrentThread();
        _measureEvery = Math.Max(MinMeasureEvery, kept / 2);
        if (kept > Options.MaxMemoryBytes)
            throw new PineRuntimeException(PineErrorCodes.MemoryLimit,
                "The script keeps more than " + PineMemory.Words(Options.MaxMemoryBytes) +
                " of data from bar to bar");
    }

    internal int UndoCount => _undo.Count;
    public PineBar CurrentBar { get; set; }
    public int LastBarIndex { get; set; } = -1;
    public long LastBarTime { get; set; }
    public bool IsHistory { get; set; }
    public bool IsNew { get; set; }
    public bool IsConfirmed { get; set; }
    public bool IsLast { get; set; }
    public bool IsLastConfirmedHistory { get; set; }
    public PineCompletion PendingCompletion { get; set; }

    public bool JournalActive { get; private set; }

    public void BeginJournal()
    {
        JournalActive = true;
        _undo.Clear();
    }

    public void EndJournal()
    {
        _undo.Clear();
        JournalActive = false;
    }

    public void UndoJournal()
    {
        for (int i = _undo.Count - 1; i >= 0; i--) _undo[i]();
        _undo.Clear();
    }

    public void RecordUndo(object target, Action undo)
    {
        if (!JournalActive || IsVaripObject(target)) return;
        _undo.Add(undo);
    }

    public static bool IsVaripObject(object? obj) => obj switch
    {
        PineArray array => array.IsVarip,
        PineMap map => map.IsVarip,
        PineMatrix matrix => matrix.IsVarip,
        PineObject userObject => userObject.IsVarip,
        _ => false,
    };

    public static void MarkVaripValue(PineValue value)
    {
        switch (value.Reference)
        {
            case PineArray array: array.IsVarip = true; break;
            case PineMap map: map.IsVarip = true; break;
            case PineMatrix matrix: matrix.IsVarip = true; break;
            case PineObject userObject: userObject.IsVarip = true; break;
        }
    }

    private PineDrawingStore? _drawings;
    public PineDrawingStore Drawings => _drawings ??= new PineDrawingStore(this);

    public string? IndicatorTitle { get; set; }
    public string? IndicatorShortTitle { get; set; }
    public string? IndicatorFormat { get; set; }
    public int? IndicatorPrecision { get; set; }
    public bool Overlay { get; set; }
    public int? MaxBarsBack { get; set; }

    public IStrategyContext? StrategyContext { get; set; }
    private readonly List<string> _strategyOrderIds = new();
    private readonly HashSet<string> _strategyOrderIdSet = new(StringComparer.Ordinal);
    public IReadOnlyList<string> StrategyOrderIds => _strategyOrderIds;
    public double StrategyMaxDrawdown { get; private set; }
    public double StrategyMaxRunup { get; private set; }
    private double _strategyPeakEquity;
    private double _strategyTroughEquity;
    private bool _strategyEquityTracked;

    public void RememberStrategyOrderId(string? id)
    {
        if (string.IsNullOrEmpty(id)) return;
        if (_strategyOrderIdSet.Add(id)) _strategyOrderIds.Add(id);
    }

    public void TrackStrategyEquity()
    {
        if (StrategyContext is null) return;
        double equity = StrategyContext.Equity + StrategyContext.OpenProfit;
        if (double.IsNaN(equity)) return;
        if (!_strategyEquityTracked)
        {
            _strategyPeakEquity = equity;
            _strategyTroughEquity = equity;
            _strategyEquityTracked = true;
            return;
        }
        if (_strategyPeakEquity - equity > StrategyMaxDrawdown)
            StrategyMaxDrawdown = _strategyPeakEquity - equity;
        if (equity - _strategyTroughEquity > StrategyMaxRunup)
            StrategyMaxRunup = equity - _strategyTroughEquity;
        if (equity > _strategyPeakEquity) _strategyPeakEquity = equity;
        if (equity < _strategyTroughEquity) _strategyTroughEquity = equity;
    }

    public PineValue ReadBarSeries(PineBarSeriesKind kind, int offset)
    {
        if (offset < 0) return PineValue.Na;
        if (offset == 0) return FromBar(kind, CurrentBar);
        int index = BarIndex - offset;
        var committed = Runner.CommittedBars;
        if (index < 0 || index >= committed.Count) return PineValue.Na;
        if (offset > Options.MaxHistory)
            throw new PineRuntimeException(PineErrorCodes.HistoryTooDeep,
                $"History of {offset.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} bars back is more than the limit of {Options.MaxHistory.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}");
        return FromBar(kind, committed[index]);
    }

    public PineValue ReadBarSeries(string name, int offset) =>
        TryBarSeriesName(name, out var kind) ? ReadBarSeries(kind, offset) : PineValue.Na;

    internal static bool TryBarSeriesName(string name, out PineBarSeriesKind kind)
    {
        switch (name)
        {
            case "open": kind = PineBarSeriesKind.Open; return true;
            case "high": kind = PineBarSeriesKind.High; return true;
            case "low": kind = PineBarSeriesKind.Low; return true;
            case "close": kind = PineBarSeriesKind.Close; return true;
            case "volume": kind = PineBarSeriesKind.Volume; return true;
            case "time": kind = PineBarSeriesKind.Time; return true;
            case "hl2": kind = PineBarSeriesKind.Hl2; return true;
            case "hlc3": kind = PineBarSeriesKind.Hlc3; return true;
            case "ohlc4": kind = PineBarSeriesKind.Ohlc4; return true;
            case "hlcc4": kind = PineBarSeriesKind.Hlcc4; return true;
            default: kind = PineBarSeriesKind.Close; return false;
        }
    }

    private static PineValue FromBar(PineBarSeriesKind kind, PineBar bar) => kind switch
    {
        PineBarSeriesKind.Open => PineValue.NumberValue(bar.Open),
        PineBarSeriesKind.High => PineValue.NumberValue(bar.High),
        PineBarSeriesKind.Low => PineValue.NumberValue(bar.Low),
        PineBarSeriesKind.Close => PineValue.NumberValue(bar.Close),
        PineBarSeriesKind.Volume => PineValue.NumberValue(bar.Volume),
        PineBarSeriesKind.Time => PineValue.NumberValue(bar.Time),
        PineBarSeriesKind.Hl2 => PineValue.NumberValue((bar.High + bar.Low) / 2),
        PineBarSeriesKind.Hlc3 => PineValue.NumberValue((bar.High + bar.Low + bar.Close) / 3),
        PineBarSeriesKind.Ohlc4 => PineValue.NumberValue((bar.Open + bar.High + bar.Low + bar.Close) / 4),
        PineBarSeriesKind.Hlcc4 => PineValue.NumberValue((bar.High + bar.Low + bar.Close + bar.Close) / 4),
        _ => PineValue.Na,
    };

    public PineValue ReadBarState(string name) => name switch
    {
        "barstate.isfirst" => PineValue.BoolValue(BarIndex == 0),
        "barstate.islast" => PineValue.BoolValue(IsLast),
        "barstate.ishistory" => PineValue.BoolValue(IsHistory),
        "barstate.isrealtime" => PineValue.BoolValue(!IsHistory),
        "barstate.isnew" => PineValue.BoolValue(IsNew),
        "barstate.isconfirmed" => PineValue.BoolValue(IsConfirmed),
        "barstate.islastconfirmedhistory" => PineValue.BoolValue(IsLastConfirmedHistory),
        _ => PineValue.Na,
    };

    public static bool IsBarSeriesName(string name) => name is
        "open" or "high" or "low" or "close" or "volume" or "time"
        or "hl2" or "hlc3" or "ohlc4" or "hlcc4";
}
