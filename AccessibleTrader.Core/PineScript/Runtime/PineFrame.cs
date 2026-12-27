using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal static class PineLimits
{
    public const int MaxHistory = 5000;
    public const int MaxCollectionElements = 100_000;
    // TradingView's limits: maps hold 50,000 pairs, a polyline 10,000 points.
    public const int MaxMapPairs = 50_000;
    public const int MaxPolylinePoints = 10_000;
    // Ours, far past any text a chart shows: one piece of text no longer than a million characters, so no
    // one call can build gigabytes. What a script keeps in all is MaxMemoryBytes.
    public const int MaxTextLength = 1_000_000;
}

internal sealed class PineSeriesBuffer
{
    private PineValue[] _values;
    private readonly bool _dynamic;
    private readonly int _maxHistory;
    private int _next;
    private int _count;

    public PineSeriesBuffer(int capacity, bool dynamic, int maxHistory)
    {
        _maxHistory = Math.Max(1, maxHistory);
        capacity = Math.Min(capacity, _maxHistory + 1);
        _values = new PineValue[Math.Max(1, capacity)];
        _dynamic = dynamic;
    }

    // Every slot, filled or not, for PineMemory.
    internal PineValue[] Slots => _values;

    public void Push(PineValue value)
    {
        if (_count == _values.Length)
        {
            if (_dynamic && _values.Length < _maxHistory)
                Grow();
            else
            {
                _values[_next] = value;
                _next = (_next + 1) % _values.Length;
                return;
            }
        }
        _values[_next] = value;
        _next = (_next + 1) % _values.Length;
        if (_count < _values.Length) _count++;
    }

    public PineValue Get(int offset, PineValue defaultValue)
    {
        if (offset <= 0) return defaultValue;
        if (offset > _count) return defaultValue;
        if (offset > _maxHistory)
            throw new PineRuntimeException(PineErrorCodes.HistoryTooDeep,
                $"History of {offset.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} bars back is more than the limit of {_maxHistory.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}");
        if (offset > _values.Length)
            throw new PineRuntimeException(PineErrorCodes.HistoryTooDeep,
                $"History of {offset.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} bars back is more than the limit of {_maxHistory.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)}");
        int index = _next - offset;
        while (index < 0) index += _values.Length;
        return _values[index];
    }

    private void Grow()
    {
        int newLength = Math.Min(_maxHistory, _values.Length * 2);
        var grown = new PineValue[newLength];
        int oldest = _next - _count;
        while (oldest < 0) oldest += _values.Length;
        for (int i = 0; i < _count; i++)
            grown[i] = _values[(oldest + i) % _values.Length];
        _values = grown;
        _next = _count;
    }
}

internal sealed class PineSeriesSpec
{
    public int MaxLiteralOffset { get; set; }
    public bool Dynamic { get; set; }
}

internal sealed class PineFrameLayout
{
    public PineFrameLayout(int version)
    {
        Version = version;
    }

    public int Version { get; }
    public List<PineValueType?> SlotTypes { get; } = new();
    public List<string?> SlotNames { get; } = new();
    public List<bool> Varip { get; } = new();
    public List<PineSeriesSpec?> SeriesSpecs { get; } = new();
    public List<PineFrameLayout> ChildLayouts { get; } = new();
    // The request.security calls written in this frame's code, and whether this frame or any frame
    // under it has one (PineRequestSite.CatchUpAll walks only those).
    public List<PineRequestSite> RequestSites { get; } = new();
    public bool HasRequests { get; set; }
    public int StateCount { get; private set; }
    public PineValue[] SlotDefaults { get; private set; } = Array.Empty<PineValue>();

    public int AddSlot(PineValueType? type, bool varip = false, string? name = null)
    {
        SlotTypes.Add(type);
        SlotNames.Add(name);
        Varip.Add(varip);
        SeriesSpecs.Add(null);
        return SlotTypes.Count - 1;
    }

    public void MarkSeries(int slot, int? literalOffset)
    {
        var spec = SeriesSpecs[slot];
        if (spec is null)
        {
            spec = new PineSeriesSpec();
            SeriesSpecs[slot] = spec;
        }
        if (literalOffset is { } offset)
        {
            if (offset > spec.MaxLiteralOffset) spec.MaxLiteralOffset = offset;
        }
        else
        {
            spec.Dynamic = true;
        }
    }

    public int AddChildLayout(PineFrameLayout layout)
    {
        ChildLayouts.Add(layout);
        return ChildLayouts.Count - 1;
    }

    public int AddState()
    {
        return StateCount++;
    }

    public void BuildDefaults()
    {
        SlotDefaults = new PineValue[SlotTypes.Count];
        for (int i = 0; i < SlotDefaults.Length; i++)
            SlotDefaults[i] = PineOps.Default(SlotTypes[i], Version);
    }
}

internal interface IPineRollbackState
{
    object Snapshot();
    void Restore(object snapshot);
}

internal sealed class FrameSnapshot
{
    public required PineValue[] Slots { get; init; }
    public required bool[] VarInitialized { get; init; }
    public required object?[] States { get; init; }
    public required FrameSnapshot?[] Children { get; init; }
}

internal sealed class PineFrame
{
    public PineFrame(PineFrameLayout layout, PineRunContext run, PineFrame? root = null, string path = "")
    {
        Layout = layout;
        Run = run;
        Root = root ?? this;
        Path = path;
        Slots = (PineValue[])layout.SlotDefaults.Clone();
        VarInitialized = new bool[layout.SlotTypes.Count];
        Series = new PineSeriesBuffer?[layout.SlotTypes.Count];
        for (int i = 0; i < Series.Length; i++)
        {
            var spec = layout.SeriesSpecs[i];
            if (spec is null) continue;
            int capacity = spec.Dynamic ? 16 : spec.MaxLiteralOffset + 1;
            Series[i] = new PineSeriesBuffer(capacity, spec.Dynamic, Run.Options.MaxHistory);
        }
        States = new object?[layout.StateCount];
        Children = new PineFrame?[layout.ChildLayouts.Count];
    }

    public PineFrameLayout Layout { get; }
    public PineRunContext Run { get; }
    public PineFrame Root { get; }
    // Where this frame sits under the global one, as child indexes ("/3/0"). The same script lowered
    // twice lays its frames out the same way, so a request.security call is found by this in both runners.
    public string Path { get; }
    public PineValue[] Slots { get; }
    public bool[] VarInitialized { get; }
    public PineSeriesBuffer?[] Series { get; }
    public object?[] States { get; }
    public PineFrame?[] Children { get; }

    public PineFrame GetChild(int index, PineFrameLayout childLayout)
    {
        var child = Children[index];
        if (child is null)
        {
            child = new PineFrame(childLayout, Run, Root, ChildPath(index));
            Children[index] = child;
        }
        return child;
    }

    private string ChildPath(int index) =>
        Path + "/" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public void PushSeries()
    {
        for (int i = 0; i < Series.Length; i++)
        {
            var buffer = Series[i];
            if (buffer is null) continue;
            var value = Slots[i];
            if (value.Reference is PineArray array)
                value = PineValue.ReferenceValue(new PineArray(new List<PineValue>(array.Items), array.MaxElements));
            buffer.Push(value);
        }
        for (int i = 0; i < States.Length; i++)
            if (States[i] is IPineBarState state) state.CommitBar();
        for (int i = 0; i < Children.Length; i++)
            Children[i]?.PushSeries();
    }

    public FrameSnapshot Capture()
    {
        var slots = (PineValue[])Slots.Clone();
        var varInit = (bool[])VarInitialized.Clone();
        var states = new object?[States.Length];
        for (int i = 0; i < States.Length; i++)
            states[i] = States[i] is IPineRollbackState state ? state.Snapshot() : States[i];
        var children = new FrameSnapshot?[Children.Length];
        for (int i = 0; i < Children.Length; i++)
            children[i] = Children[i]?.Capture();
        return new FrameSnapshot
        {
            Slots = slots,
            VarInitialized = varInit,
            States = states,
            Children = children,
        };
    }

    public void Restore(FrameSnapshot snapshot)
    {
        if (ReferenceEquals(this, Root)) Run.UndoJournal();
        for (int i = 0; i < Slots.Length; i++)
        {
            if (Layout.Varip[i]) continue;
            Slots[i] = snapshot.Slots[i];
            VarInitialized[i] = snapshot.VarInitialized[i];
        }
        for (int i = 0; i < States.Length; i++)
        {
            var saved = snapshot.States[i];
            if (saved is null)
            {
                States[i] = null;
                continue;
            }
            if (States[i] is IPineRollbackState state)
                state.Restore(saved);
            else
                States[i] = saved;
        }
        for (int i = 0; i < Children.Length; i++)
        {
            var savedChild = snapshot.Children[i];
            if (savedChild is null)
            {
                Children[i] = null;
                continue;
            }
            var child = Children[i];
            if (child is null)
            {
                child = new PineFrame(Layout.ChildLayouts[i], Run, Root, ChildPath(i));
                Children[i] = child;
            }
            child.Restore(savedChild);
        }
    }
}
