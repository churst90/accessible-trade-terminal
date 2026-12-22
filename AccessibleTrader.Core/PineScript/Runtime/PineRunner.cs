using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public sealed class PineRunner
{
    private readonly IReadOnlyList<PineUnsupported> _unsupported;
    private readonly PineProgram? _program;
    private readonly PinePlotRecorder _plots = new();
    private readonly PineRunContext? _context;
    private readonly PineFrame? _globalFrame;
    private readonly List<PineBar> _committedBars = new();
    private FrameSnapshot? _snapshot;
    private bool _formingStarted;
    private int _formingBarIndex = -1;

    internal List<PineBar> CommittedBars => _committedBars;

    private PineRunner(PineBoundScript bound, PineRuntimeOptions options)
    {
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

    public void RunHistory(IReadOnlyList<PineBar> bars)
    {
        if (_program is null || _context is null || _globalFrame is null) return;
        ArgumentNullException.ThrowIfNull(bars);
        for (int i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            _context.BarIndex = _committedBars.Count;
            _context.CurrentBar = bar;
            _context.IsHistory = true;
            _context.IsNew = true;
            _context.IsConfirmed = true;
            _context.IsLast = i == bars.Count - 1;
            _context.IsLastConfirmedHistory = i == bars.Count - 1;
            _context.PendingCompletion = PineCompletion.None;
            _program.GlobalBody(_globalFrame);
            _context.PendingCompletion = PineCompletion.None;
            Commit(bar);
        }
    }

    public void UpdateForming(PineBar bar)
    {
        if (_program is null || _context is null || _globalFrame is null) return;
        EnsureSnapshot();
        _globalFrame.Restore(_snapshot!);
        int barIndex = _committedBars.Count;
        bool newBar = !_formingStarted || _formingBarIndex != barIndex;
        _context.BarIndex = barIndex;
        _context.CurrentBar = bar;
        _context.IsHistory = false;
        _context.IsNew = newBar;
        _context.IsConfirmed = false;
        _context.IsLast = true;
        _context.IsLastConfirmedHistory = false;
        _context.PendingCompletion = PineCompletion.None;
        _program.GlobalBody(_globalFrame);
        _context.PendingCompletion = PineCompletion.None;
        _formingStarted = true;
        _formingBarIndex = barIndex;
    }

    public void CloseBar(PineBar bar)
    {
        if (_program is null || _context is null || _globalFrame is null) return;
        EnsureSnapshot();
        _globalFrame.Restore(_snapshot!);
        int barIndex = _committedBars.Count;
        bool newBar = !_formingStarted || _formingBarIndex != barIndex;
        _context.BarIndex = barIndex;
        _context.CurrentBar = bar;
        _context.IsHistory = false;
        _context.IsNew = newBar;
        _context.IsConfirmed = true;
        _context.IsLast = true;
        _context.IsLastConfirmedHistory = false;
        _context.PendingCompletion = PineCompletion.None;
        _program.GlobalBody(_globalFrame);
        _context.PendingCompletion = PineCompletion.None;
        Commit(bar);
        _snapshot = null;
        _formingStarted = false;
        _formingBarIndex = -1;
    }

    private void EnsureSnapshot()
    {
        _snapshot ??= _globalFrame!.Capture();
    }

    private void Commit(PineBar bar)
    {
        _globalFrame!.PushSeries();
        _committedBars.Add(bar);
    }
}
