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
    private Stopwatch? _clock;
    private TimeSpan _timeBudget;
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

    public void BeginTiming(Stopwatch clock, TimeSpan budget, bool history)
    {
        _clock = clock;
        _timeBudget = budget;
        _timeMessage = PineTimeWords.Describe(budget, history);
    }

    public void ResetBarSteps()
    {
        StepsThisBar = 0;
    }

    public void Step()
    {
        StepsThisBar++;
        if (StepsThisBar > Options.MaxStepsPerBar) ThrowStepBudget(Options.MaxStepsPerBar);
        if ((StepsThisBar & 1023) == 0) CheckTimeBudget();
    }

    internal void ThrowStepBudget(int limit)
    {
        throw new PineRuntimeException(PineErrorCodes.StepBudget,
            $"The script ran more than {limit.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} steps on one bar");
    }

    public void CheckTimeBudget()
    {
        if (_clock is null) return;
        if (_clock.Elapsed >= _timeBudget)
            throw new PineRuntimeException(PineErrorCodes.TimeBudget, _timeMessage);
    }

    public void ResetTiming()
    {
        _clock = null;
    }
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
