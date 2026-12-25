namespace AccessibleTrader.Core.PineScript.Runtime;

public enum PineDrawingKind
{
    Line,
    Label,
    Box,
    Linefill,
    Polyline,
    Table,
}

/// <summary>
/// A line, label, box, linefill, polyline or table a script drew. A script that deletes one, or draws past its
/// limit, sees it as na from then on; the app sees only the live ones (PineRunner.Drawings).
/// </summary>
public abstract class PineDrawing
{
    private protected PineDrawing(PineDrawingKind kind, long serial, int createdBar)
    {
        Kind = kind;
        Serial = serial;
        CreatedBar = createdBar;
    }

    public PineDrawingKind Kind { get; }
    // Creation order across the whole run (the order of line.all and the others).
    public long Serial { get; }
    public int CreatedBar { get; }
    // 1 for the first line the run made, 2 for the second, and so on per kind: what the app calls it ("Line 3").
    // Trimming and deleting leave the others' numbers alone; a forming bar's rolled-back drawing gives its back.
    public int Number { get; internal set; }
    public bool IsDeleted { get; internal set; }

    internal abstract PineDrawing CopyAs(long serial, int createdBar);
}

public abstract class PineDrawing<TState> : PineDrawing where TState : class
{
    private protected PineDrawing(PineDrawingKind kind, long serial, int createdBar, TState state)
        : base(kind, serial, createdBar)
    {
        State = state;
    }

    public TState State { get; private set; }

    // Every change goes through here, so a forming bar's run can be rolled back.
    internal void Change(PineRunContext run, Func<TState, TState> change)
    {
        var before = State;
        State = change(before);
        run.RecordUndo(this, () => State = before);
    }
}

/// <summary>x is a bar index, or a time in milliseconds when ByTime.</summary>
public sealed record PineLineState(
    double X1, double Y1, double X2, double Y2, bool ByTime, string Extend, uint? Color, string Style, int Width);

public sealed class PineLine : PineDrawing<PineLineState>
{
    internal PineLine(long serial, int createdBar, PineLineState state)
        : base(PineDrawingKind.Line, serial, createdBar, state) { }

    internal override PineDrawing CopyAs(long serial, int createdBar) => new PineLine(serial, createdBar, State);
}

/// <summary>Colours are null when the script left TradingView's default (or passed na). Size is a size word or a
/// number of points written as text.</summary>
public sealed record PineLabelState(
    double X, double Y, bool ByTime, string YLoc, string Text, uint? Color, string Style, uint? TextColor,
    string Size, string TextAlign, string? Tooltip, string FontFamily);

public sealed class PineLabel : PineDrawing<PineLabelState>
{
    internal PineLabel(long serial, int createdBar, PineLabelState state)
        : base(PineDrawingKind.Label, serial, createdBar, state) { }

    // Its x was set on a bar after the one that made it: a label that follows the price (the app says so once
    // instead of announcing it as new).
    public bool Moved { get; private set; }

    internal void MarkMoved(PineRunContext run)
    {
        if (Moved || run.BarIndex <= CreatedBar) return;
        Moved = true;
        run.RecordUndo(this, () => Moved = false);
    }

    internal override PineDrawing CopyAs(long serial, int createdBar) => new PineLabel(serial, createdBar, State);
}

public sealed record PineBoxState(
    double Left, double Top, double Right, double Bottom, bool ByTime, uint? BorderColor, int BorderWidth,
    string BorderStyle, string Extend, uint? BackgroundColor, string Text, string TextSize, uint? TextColor,
    string TextHAlign, string TextVAlign, string TextWrap, string FontFamily);

public sealed class PineBox : PineDrawing<PineBoxState>
{
    internal PineBox(long serial, int createdBar, PineBoxState state)
        : base(PineDrawingKind.Box, serial, createdBar, state) { }

    internal override PineDrawing CopyAs(long serial, int createdBar) => new PineBox(serial, createdBar, State);
}

public sealed record PineLinefillState(PineLine Line1, PineLine Line2, uint? Color);

public sealed class PineLinefill : PineDrawing<PineLinefillState>
{
    internal PineLinefill(long serial, int createdBar, PineLinefillState state)
        : base(PineDrawingKind.Linefill, serial, createdBar, state) { }

    internal override PineDrawing CopyAs(long serial, int createdBar) => new PineLinefill(serial, createdBar, State);
}

/// <summary>A chart.point: a time, a bar index and a price, any of them na.</summary>
public readonly record struct PineChartPoint(double Time, double Index, double Price);

public sealed record PinePolylineState(
    IReadOnlyList<PineChartPoint> Points, bool Curved, bool Closed, bool ByTime, uint? LineColor,
    uint? FillColor, string LineStyle, int LineWidth);

public sealed class PinePolyline : PineDrawing<PinePolylineState>
{
    internal PinePolyline(long serial, int createdBar, PinePolylineState state)
        : base(PineDrawingKind.Polyline, serial, createdBar, state) { }

    internal override PineDrawing CopyAs(long serial, int createdBar) => new PinePolyline(serial, createdBar, State);
}

public sealed record PineTableState(
    string Position, int Columns, int Rows, uint? BackgroundColor, uint? FrameColor, int FrameWidth,
    uint? BorderColor, int BorderWidth);

/// <summary>Width and height are percentages of the chart (0 = fit the text).</summary>
public sealed record PineTableCell(
    string Text, double Width, double Height, uint? TextColor, string TextHAlign, string TextVAlign,
    string TextSize, uint? BackgroundColor, string? Tooltip, string FontFamily)
{
    internal static readonly PineTableCell Empty = new(string.Empty, 0, 0, null, "center", "center",
        "normal", null, null, "default");
}

public readonly record struct PineTableMerge(int StartColumn, int StartRow, int EndColumn, int EndRow);

public sealed class PineTable : PineDrawing<PineTableState>
{
    private readonly PineTableCell?[] _cells;
    private readonly List<PineTableMerge> _merges = new();

    internal PineTable(long serial, int createdBar, PineTableState state)
        : base(PineDrawingKind.Table, serial, createdBar, state)
    {
        _cells = new PineTableCell?[Math.Max(0, state.Columns) * Math.Max(0, state.Rows)];
    }

    public int Columns => State.Columns;
    public int Rows => State.Rows;
    public IReadOnlyList<PineTableMerge> Merges => _merges;

    /// <summary>The cell the script filled, or null for one it never touched (or cleared).</summary>
    public PineTableCell? Cell(int column, int row) =>
        InRange(column, row) ? _cells[row * State.Columns + column] : null;

    internal bool InRange(int column, int row) =>
        column >= 0 && row >= 0 && column < State.Columns && row < State.Rows;

    internal void SetCell(PineRunContext run, int column, int row, PineTableCell? cell)
    {
        int index = row * State.Columns + column;
        var before = _cells[index];
        _cells[index] = cell;
        run.RecordUndo(this, () => _cells[index] = before);
    }

    internal void Merge(PineRunContext run, PineTableMerge merge)
    {
        _merges.Add(merge);
        run.RecordUndo(this, () => _merges.Remove(merge));
    }

    internal void RemoveMergesWithin(PineRunContext run, int startColumn, int startRow, int endColumn, int endRow)
    {
        for (int i = _merges.Count - 1; i >= 0; i--)
        {
            var merge = _merges[i];
            if (merge.StartColumn < startColumn || merge.StartRow < startRow ||
                merge.EndColumn > endColumn || merge.EndRow > endRow) continue;
            _merges.RemoveAt(i);
            int at = i;
            run.RecordUndo(this, () => _merges.Insert(at, merge));
        }
    }

    internal override PineDrawing CopyAs(long serial, int createdBar) => new PineTable(serial, createdBar, State);
}

/// <summary>
/// The drawings one run holds, in creation order per kind. Limits and trimming follow TradingView (probes d1-d13,
/// 2026-12-25): once a new drawing makes a kind more than five over its limit, the oldest go until it is back at
/// the limit, except ones a variable holds now or held at the end of the last bar. Tables: one per position.
/// </summary>
internal sealed class PineDrawingStore
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 500;
    public const int MaxPolylineLimit = 100;
    // TradingView lets a kind run this many over its limit before it trims back.
    public const int TrimSlack = 5;

    private readonly PineRunContext _run;
    private readonly List<PineDrawing>[] _live;
    private readonly int[] _limits = { DefaultLimit, DefaultLimit, DefaultLimit, DefaultLimit, DefaultLimit, int.MaxValue };
    private HashSet<PineDrawing> _heldLastBar = new(ReferenceEqualityComparer.Instance);
    private long _nextSerial;
    private readonly int[] _made = new int[Enum.GetValues<PineDrawingKind>().Length];
    private bool _declarationRead;

    public PineDrawingStore(PineRunContext run)
    {
        _run = run;
        _live = new List<PineDrawing>[Enum.GetValues<PineDrawingKind>().Length];
        for (int i = 0; i < _live.Length; i++) _live[i] = new List<PineDrawing>();
    }

    public IReadOnlyList<PineDrawing> Live(PineDrawingKind kind) => _live[(int)kind];

    public int Limit(PineDrawingKind kind) => _limits[(int)kind];

    // From indicator() or strategy(); linefills share the line limit (probe d9).
    public void SetLimit(PineDrawingKind kind, int count)
    {
        int max = kind == PineDrawingKind.Polyline ? MaxPolylineLimit : MaxLimit;
        int limit = Math.Clamp(count, 1, max);
        _limits[(int)kind] = limit;
        if (kind == PineDrawingKind.Line) _limits[(int)PineDrawingKind.Linefill] = limit;
    }

    public long NextSerial() => _nextSerial++;

    // True the first time it is asked only (ApplyDrawingLimits).
    public bool TakeDeclaration()
    {
        if (_declarationRead) return false;
        _declarationRead = true;
        return true;
    }

    public void Add(PineDrawing drawing)
    {
        var list = _live[(int)drawing.Kind];
        if (drawing is PineTable table) ReplaceTableAt(table.State.Position, table);
        list.Add(drawing);
        int kind = (int)drawing.Kind;
        drawing.Number = ++_made[kind];
        _run.RecordUndo(this, () =>
        {
            _made[kind]--;
            list.Remove(drawing);
            // A varip variable may still hold it after the rollback; it reads as na there.
            drawing.IsDeleted = true;
        });
        int limit = _limits[(int)drawing.Kind];
        if (drawing.Kind != PineDrawingKind.Table && list.Count > limit + TrimSlack) Trim(list, limit, drawing);
    }

    // A table moved onto a position another table holds deletes that one (probe d14).
    public void ReplaceTableAt(string position, PineTable keep)
    {
        foreach (var other in _live[(int)PineDrawingKind.Table].ToList())
            if (!ReferenceEquals(other, keep) && ((PineTable)other).State.Position == position) Delete(other);
    }

    public void Delete(PineDrawing drawing)
    {
        if (drawing.IsDeleted) return;
        var list = _live[(int)drawing.Kind];
        int index = list.IndexOf(drawing);
        drawing.IsDeleted = true;
        if (index >= 0) list.RemoveAt(index);
        _run.RecordUndo(this, () =>
        {
            drawing.IsDeleted = false;
            if (index >= 0) list.Insert(index, drawing);
        });
        // Deleting a line deletes the linefills that use it; a line dropped over the limit does not (probe d8).
        if (drawing is PineLine line)
        {
            foreach (var fill in _live[(int)PineDrawingKind.Linefill].ToList())
            {
                var state = ((PineLinefill)fill).State;
                if (ReferenceEquals(state.Line1, line) || ReferenceEquals(state.Line2, line)) Delete(fill);
            }
        }
    }

    private void Trim(List<PineDrawing> list, int limit, PineDrawing created)
    {
        var held = HeldNow();
        held.UnionWith(_heldLastBar);
        int i = 0;
        while (list.Count > limit && i < list.Count)
        {
            var candidate = list[i];
            if (ReferenceEquals(candidate, created) || held.Contains(candidate))
            {
                i++;
                continue;
            }
            // Trimmed, not deleted by the script: its linefills stay.
            int index = i;
            candidate.IsDeleted = true;
            list.RemoveAt(index);
            _run.RecordUndo(this, () =>
            {
                candidate.IsDeleted = false;
                list.Insert(index, candidate);
            });
        }
    }

    // Called when a bar is committed: what the variables hold now is what protects drawings on the next bar.
    public void RememberHeld()
    {
        // Runs on every bar of every script; one with no drawing at the bar's end holds none, so skip the walk.
        foreach (var list in _live)
            if (list.Count > 0) { _heldLastBar = HeldNow(); return; }
        if (_heldLastBar.Count > 0) _heldLastBar = new HashSet<PineDrawing>(ReferenceEqualityComparer.Instance);
    }

    // Drawings a variable holds directly, in any frame. A drawing inside an array or an object's field is not held
    // (probe d13).
    private HashSet<PineDrawing> HeldNow()
    {
        var held = new HashSet<PineDrawing>(ReferenceEqualityComparer.Instance);
        if (_run.Runner.GlobalFrame is { } global) Collect(global, held);
        return held;
    }

    private static void Collect(PineFrame frame, HashSet<PineDrawing> held)
    {
        foreach (var slot in frame.Slots)
            if (slot.Reference is PineDrawing drawing && !drawing.IsDeleted) held.Add(drawing);
        foreach (var child in frame.Children)
            if (child is not null) Collect(child, held);
    }

    public IReadOnlyList<PineDrawing> All()
    {
        var all = new List<PineDrawing>();
        foreach (var list in _live) all.AddRange(list);
        all.Sort((a, b) => a.Serial.CompareTo(b.Serial));
        return all;
    }
}
