using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.PineScript.Runtime;

public sealed class PineRunner
{
    private readonly PineBoundScript _bound;
    private readonly IReadOnlyList<PineUnsupported> _unsupported;
    private readonly PineProgram? _program;
    private readonly PinePlotRecorder _plots = new();
    private readonly PineRunContext? _context;
    private readonly PineFrame? _globalFrame;
    private readonly List<PineBar> _committedBars = new();
    private readonly List<PineLevel> _levels = new();
    private readonly HashSet<int> _levelSites = new();
    private readonly List<string> _missingSymbolInfo = new();
    private readonly HashSet<string> _missingSymbolInfoSet = new(StringComparer.Ordinal);
    private FrameSnapshot? _snapshot;
    private bool _formingStarted;
    private int _formingBarIndex = -1;
    private bool _failed;

    internal List<PineBar> CommittedBars => _committedBars;
    internal PineBoundScript Bound => _bound;
    internal PineRunContext? Context => _context;
    internal PineFrame? GlobalFrame => _globalFrame;
    // True while a forming bar's run is waiting to be rolled back or closed.
    internal bool HasFormingBar => _snapshot is not null;

    private PineRunner(PineBoundScript bound, PineRuntimeOptions options)
    {
        _bound = bound;
        var lowering = PineLowering.Lower(bound, options);
        _unsupported = lowering.Unsupported;
        _program = lowering.Program;
        if (_program is null) return;
        _context = new PineRunContext
        {
            Version = bound.Version,
            Options = options,
            Plots = _plots,
            Runner = this,
            RequestRecords = options.Request is null ? null : new PineRequestRecords(),
        };
        _globalFrame = new PineFrame(_program.GlobalLayout, _context);
    }

    public static PineRunner Create(PineBoundScript bound, PineRuntimeOptions options)
    {
        ArgumentNullException.ThrowIfNull(bound);
        return new PineRunner(bound, options ?? new PineRuntimeOptions());
    }

    public IReadOnlyList<PineUnsupported> Unsupported => _unsupported;
    public IReadOnlyList<PinePlotSeries> Plots => _plots.Series;
    public IReadOnlyList<PineLevel> Levels => _levels;
    public IReadOnlyList<PineFill> Fills => _plots.Fills;
    public IReadOnlyList<PineLogMessage> Logs => _plots.Logs;
    /// <summary>1 on a bar whose latest run called alert(), 0 on one that did not.</summary>
    public IReadOnlyList<double> AlertCallBars => _plots.AlertCallBars;
    /// <summary>The alert() calls made since the last take, oldest first.</summary>
    public IReadOnlyList<PineAlertCall> TakeAlertCalls() => _plots.TakeAlertCalls();
    public PineIndicatorInfo Indicator => _context is null ? new PineIndicatorInfo() : new PineIndicatorInfo
    {
        Title = _context.IndicatorTitle,
        ShortTitle = _context.IndicatorShortTitle,
        Overlay = _context.Overlay,
        Format = _context.IndicatorFormat,
        Precision = _context.IndicatorPrecision,
    };
    public IReadOnlyList<string> MissingSymbolInfo => _missingSymbolInfo;
    /// <summary>
    /// The lower timeframes the script's requests asked for whose bars <see cref="PineRuntimeOptions.LowerBars"/>
    /// did not have yet ("1", "5"). Those requests gave na and empty arrays; run the script again once the
    /// host has the bars.
    /// </summary>
    public IReadOnlyCollection<string> MissingTimeframes =>
        (IReadOnlyCollection<string>?)_context?.MissingTimeframes ?? Array.Empty<string>();
    /// <summary>
    /// The other symbols the script's requests asked for whose bars <see cref="PineRuntimeOptions.SymbolBars"/>
    /// did not have yet, as the script wrote them. Those requests gave na; run the script again once the
    /// host has the bars.
    /// </summary>
    public IReadOnlyCollection<string> MissingSymbols =>
        (IReadOnlyCollection<string>?)_context?.MissingSymbols ?? Array.Empty<string>();
    /// <summary>
    /// The other symbols the script's requests read, with the venue the host found each on, in the
    /// order first read.
    /// </summary>
    public IReadOnlyList<PineSymbolRead> SymbolReads =>
        (IReadOnlyList<PineSymbolRead>?)_context?.SymbolReads ?? Array.Empty<PineSymbolRead>();
    /// <summary>
    /// In a trial run (<see cref="PineRuntimeOptions.RequestsInline"/>): the other symbols the script's
    /// requests named, as written, in the order first asked.
    /// </summary>
    public IReadOnlyList<string> RequestedSymbols =>
        (IReadOnlyList<string>?)_context?.RequestedSymbols ?? Array.Empty<string>();
    /// <summary>In a trial run: the currencies the script's requests convert into.</summary>
    public IReadOnlyList<PineCurrencyNeed> RequestedCurrencies =>
        (IReadOnlyList<PineCurrencyNeed>?)_context?.RequestedCurrencies ?? Array.Empty<PineCurrencyNeed>();
    /// <summary>The script's live lines, labels, boxes, linefills, polylines and tables, oldest first.</summary>
    public IReadOnlyList<PineDrawing> Drawings => _context is null ? Array.Empty<PineDrawing>() : _context.Drawings.All();
    public PineRuntimeError? Error { get; private set; }

    internal void AttachStrategyContext(IStrategyContext context)
    {
        if (_context is not null) _context.StrategyContext = context;
    }

    internal void RecordMissingSymbolInfo(string name)
    {
        if (_missingSymbolInfoSet.Add(name)) _missingSymbolInfo.Add(name);
    }

    private readonly Dictionary<int, PineValue> _levelHandles = new();

    internal PineValue LevelHandle(int levelId)
    {
        if (levelId < 0) return PineValue.Na;
        if (!_levelHandles.TryGetValue(levelId, out var handle))
        {
            handle = PineValue.ReferenceValue(new PineOutputHandle(PineOutputHandleKind.Level, levelId));
            _levelHandles[levelId] = handle;
        }
        return handle;
    }

    private readonly SortedDictionary<int, PineInputInfo> _inputs = new();

    // Every input the script declared, by id, as recorded the first time each call ran.
    public IReadOnlyList<PineInputInfo> Inputs => _inputs.Values.ToList();

    internal void RecordInput(PineInputInfo input) => _inputs.TryAdd(input.Id, input);

    internal bool HasLevel(int levelId) => levelId >= 0 && _levelSites.Contains(levelId);

    internal void RecordLevel(int levelId, PineLevel level)
    {
        if (levelId >= 0 && !_levelSites.Add(levelId)) return;
        _levels.Add(level);
    }

    public void RunHistory(IReadOnlyList<PineBar> bars)
    {
        if (_program is null || _context is null || _globalFrame is null || _failed) return;
        ArgumentNullException.ThrowIfNull(bars);
        _context.BeginTiming(_context.Options.HistoryTimeBudget, history: true);
        _context.LastBarIndex = bars.Count > 0 ? bars.Count - 1 : -1;
        _context.LastBarTime = bars.Count > 0 ? bars[^1].Time : 0;
        _context.HistoryBars = bars;
        _context.HistoryOffset = _committedBars.Count;
        bool ran = false;
        try
        {
            for (int i = 0; i < bars.Count; i++)
            {
                if (_failed) break;
                if (!RunHistoryBar(bars[i], i == bars.Count - 1)) return;
            }
            ran = !_failed;
        }
        finally
        {
            _context.HistoryBars = null;
            // The thread lets go of the run however it ends (PineRunContext.CheckWork).
            if (!ran) _context.ResetTiming();
        }
        try
        {
            _context.MeasureMemory();
        }
        catch (PineRuntimeException ex)
        {
            Fail(ex);
            return;
        }
        _context.ResetTiming();
    }

    // One higher-timeframe bar, finished, on a runner that answers request.security: a history bar of its own.
    internal void RunRequestedHistoryBar(PineBar bar)
    {
        if (_program is null || _context is null || _globalFrame is null || _failed) return;
        _context.BeginTiming(_context.Options.HistoryTimeBudget, history: true);
        _context.LastBarIndex = _committedBars.Count;
        _context.LastBarTime = bar.Time;
        try
        {
            RunHistoryBar(bar, last: false);
        }
        finally
        {
            _context.ResetTiming();
        }
    }

    private bool RunHistoryBar(PineBar bar, bool last)
    {
        try
        {
            _context!.BarIndex = _committedBars.Count;
            _context.SourceLine = 1;
            _context.SourceColumn = 1;
            CheckCancellation();
            _context.BeginExecution();
            _context.ResetBarSteps();
            _context.CheckTimeBudget();
            _context.CurrentBar = bar;
            _context.IsHistory = true;
            _context.IsNew = true;
            _context.IsConfirmed = true;
            _context.IsLast = last;
            _context.IsLastConfirmedHistory = last;
            _context.PendingCompletion = PineCompletion.None;
            _context.TrackStrategyEquity();
            _program!.GlobalBody(_globalFrame!);
            _context.PendingCompletion = PineCompletion.None;
            _context.CheckTimeBudget();
        }
        catch (PineRuntimeException ex)
        {
            Fail(ex);
            return false;
        }
        Commit(bar);
        return true;
    }

    public void UpdateForming(PineBar bar)
    {
        if (_program is null || _context is null || _globalFrame is null || _failed) return;
        _context.BarIndex = _committedBars.Count;
        _context.SourceLine = 1;
        _context.SourceColumn = 1;
        if (Cancelled())
        {
            Fail(new PineRuntimeException(PineErrorCodes.Cancelled, "The script was cancelled"));
            return;
        }
        EnsureSnapshot();
        _context.BeginTiming(_context.Options.UpdateTimeBudget, history: false);
        try
        {
            _context.BeginExecution();
            _context.ResetBarSteps();
            _context.CheckTimeBudget();
            _globalFrame.Restore(_snapshot!);
            int barIndex = _committedBars.Count;
            _plots.DropLogsFrom(barIndex);
            _plots.DropAlertCallsFrom(barIndex);
            bool newBar = !_formingStarted || _formingBarIndex != barIndex;
            _context.BarIndex = barIndex;
            _context.CurrentBar = bar;
            _context.IsHistory = false;
            _context.IsNew = newBar;
            _context.IsConfirmed = false;
            _context.IsLast = true;
            _context.IsLastConfirmedHistory = false;
            _context.LastBarIndex = barIndex;
            _context.LastBarTime = bar.Time;
            _context.PendingCompletion = PineCompletion.None;
            _context.TrackStrategyEquity();
            _program.GlobalBody(_globalFrame);
            _context.PendingCompletion = PineCompletion.None;
            _context.CheckTimeBudget();
        }
        catch (PineRuntimeException ex)
        {
            Fail(ex);
            return;
        }
        finally
        {
            _context.ResetTiming();
        }
        _formingStarted = true;
        _formingBarIndex = _context.BarIndex;
    }

    public void CloseBar(PineBar bar)
    {
        if (_program is null || _context is null || _globalFrame is null || _failed) return;
        _context.BarIndex = _committedBars.Count;
        _context.SourceLine = 1;
        _context.SourceColumn = 1;
        if (Cancelled())
        {
            Fail(new PineRuntimeException(PineErrorCodes.Cancelled, "The script was cancelled"));
            return;
        }
        EnsureSnapshot();
        _context.BeginTiming(_context.Options.UpdateTimeBudget, history: false);
        try
        {
            _context.BeginExecution();
            _context.ResetBarSteps();
            _context.CheckTimeBudget();
            _globalFrame.Restore(_snapshot!);
            int barIndex = _committedBars.Count;
            _plots.DropLogsFrom(barIndex);
            _plots.DropAlertCallsFrom(barIndex);
            bool newBar = !_formingStarted || _formingBarIndex != barIndex;
            _context.BarIndex = barIndex;
            _context.CurrentBar = bar;
            _context.IsHistory = false;
            _context.IsNew = newBar;
            _context.IsConfirmed = true;
            _context.IsLast = true;
            _context.IsLastConfirmedHistory = false;
            _context.LastBarIndex = barIndex;
            _context.LastBarTime = bar.Time;
            _context.PendingCompletion = PineCompletion.None;
            _context.TrackStrategyEquity();
            _program.GlobalBody(_globalFrame);
            _context.PendingCompletion = PineCompletion.None;
            _context.CheckTimeBudget();
        }
        catch (PineRuntimeException ex)
        {
            Fail(ex);
            return;
        }
        finally
        {
            _context.ResetTiming();
        }
        Commit(bar);
        _context.EndJournal();
        _snapshot = null;
        _formingStarted = false;
        _formingBarIndex = -1;
    }

    private bool Cancelled() => _context!.Options.CancellationToken.IsCancellationRequested;

    private void CheckCancellation()
    {
        if (Cancelled())
            throw new PineRuntimeException(PineErrorCodes.Cancelled, "The script was cancelled");
    }

    private void Fail(PineRuntimeException ex)
    {
        ex.Locate(_context!.BarIndex, _context.SourceLine, _context.SourceColumn);
        Error = new PineRuntimeError(ex.Code, ex.Message, ex.BarIndex, ex.Line, ex.Column);
        _failed = true;
        _context.EndJournal();
        _context.ResetTiming();
        _snapshot = null;
        _formingStarted = false;
        _formingBarIndex = -1;
    }

    private void EnsureSnapshot()
    {
        if (_snapshot is not null) return;
        _snapshot = _globalFrame!.Capture();
        _context!.BeginJournal();
    }

    private void Commit(PineBar bar)
    {
        _globalFrame!.PushSeries();
        _context!.Drawings.RememberHeld();
        _committedBars.Add(bar);
    }
}
