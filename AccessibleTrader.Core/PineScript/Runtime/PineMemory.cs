using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

/// <summary>
/// About how many bytes a run keeps from bar to bar: its variables and their history, the arrays, maps,
/// matrices, objects and text they reach, its drawings, a forming bar's undo list, and the runners answering
/// its requests. Each thing reached counts once. The sizes are the interpreter's own, not the process's, so
/// the same script measures the same on every computer.
/// </summary>
internal static class PineMemory
{
    // A value slot (a number and a reference), one object's overhead, and one undo entry.
    private const long Slot = 16;
    private const long Object = 32;
    private const long Undo = 64;

    /// <summary>The total, or a little past stopAbove once it gets there (the walk stops early).</summary>
    public static long Measure(PineRunner runner, long stopAbove)
    {
        var walk = new Walk(stopAbove);
        walk.Runner(runner);
        return walk.Total;
    }

    public static string Words(long bytes) =>
        (bytes >> 20).ToString("N0", CultureInfo.InvariantCulture) + " MB";

    private sealed class Walk
    {
        private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
        private readonly Stack<object> _pending = new();
        private readonly long _stopAbove;

        public Walk(long stopAbove) => _stopAbove = stopAbove;

        public long Total { get; private set; }

        private bool Full => Total > _stopAbove;

        public void Runner(PineRunner runner)
        {
            if (Full || !_seen.Add(runner) || runner.GlobalFrame is not { } frame || runner.Context is not { } run)
                return;
            Frame(frame);
            foreach (var kind in Enum.GetValues<PineDrawingKind>())
                foreach (var drawing in run.Drawings.Live(kind))
                    Reach(drawing);
            Total += run.UndoCount * Undo;
            Drain();
            if (run.Requests is { } requests)
                foreach (var answering in requests.Runners())
                    Runner(answering);
        }

        private void Frame(PineFrame frame)
        {
            Total += Object + Slot * frame.Slots.Length + Object * frame.States.Length;
            foreach (var value in frame.Slots) Reach(value.Reference);
            foreach (var series in frame.Series)
            {
                if (series is null) continue;
                Total += Object + Slot * series.Slots.Length;
                foreach (var value in series.Slots) Reach(value.Reference);
            }
            Drain();
            foreach (var child in frame.Children)
                if (child is not null && !Full) Frame(child);
        }

        private void Reach(object? item)
        {
            if (item is null || !_seen.Add(item)) return;
            _pending.Push(item);
        }

        private void Drain()
        {
            while (_pending.Count > 0 && !Full)
            {
                switch (_pending.Pop())
                {
                    case string text:
                        Total += Object + 2L * text.Length;
                        break;
                    case PineArray array:
                        Total += Object + Slot * array.Items.Count;
                        foreach (var value in array.Items) Reach(value.Reference);
                        break;
                    case PineMap map:
                        // Keys and values, and the index from each key to its place.
                        Total += Object + (3 * Slot) * map.Count;
                        foreach (var value in map.KeysList) Reach(value.Reference);
                        foreach (var value in map.ValuesList) Reach(value.Reference);
                        break;
                    case PineMatrix matrix:
                        Total += Object + (Object + Slot * matrix.Columns) * matrix.Rows;
                        foreach (var row in matrix.RawRows)
                            foreach (var value in row) Reach(value.Reference);
                        break;
                    case PineObject obj:
                        Total += Object + Slot * obj.Fields.Length;
                        foreach (var value in obj.Fields) Reach(value.Reference);
                        break;
                    case PineLabel label:
                        Total += 4 * Object;
                        Reach(label.State.Text);
                        Reach(label.State.Tooltip);
                        break;
                    case PineBox box:
                        Total += 4 * Object;
                        Reach(box.State.Text);
                        break;
                    case PinePolyline polyline:
                        Total += 4 * Object + 3 * Slot * polyline.State.Points.Count;
                        break;
                    case PineTable table:
                        Total += 4 * Object + Slot * table.Columns * table.Rows;
                        for (int row = 0; row < table.Rows; row++)
                            for (int column = 0; column < table.Columns; column++)
                            {
                                if (table.Cell(column, row) is not { } cell) continue;
                                Total += 2 * Object;
                                Reach(cell.Text);
                                Reach(cell.Tooltip);
                            }
                        break;
                    default:
                        Total += Object;
                        break;
                }
            }
        }
    }
}
