using System.Runtime.CompilerServices;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal sealed class PineEnumValue
{
    public PineEnumValue(string enumName, string memberName, string title)
    {
        EnumName = enumName;
        MemberName = memberName;
        Title = title;
    }

    public string EnumName { get; }
    public string MemberName { get; }
    public string Title { get; }
}

internal readonly struct PineMapKey : IEquatable<PineMapKey>
{
    public PineMapKey(PineValue value)
    {
        Value = value;
    }

    public PineValue Value { get; }

    public bool Equals(PineMapKey other)
    {
        var a = Value;
        var b = other.Value;
        if (a.Reference is not null || b.Reference is not null)
        {
            if (ReferenceEquals(a.Reference, b.Reference)) return true;
            if (a.Reference is string sa && b.Reference is string sb)
                return string.Equals(sa, sb, StringComparison.Ordinal);
            return false;
        }
        if (double.IsNaN(a.Number) && double.IsNaN(b.Number)) return true;
        return a.Number == b.Number;
    }

    public override bool Equals(object? obj) => obj is PineMapKey other && Equals(other);

    public override int GetHashCode()
    {
        var value = Value;
        if (value.Reference is string s) return StringComparer.Ordinal.GetHashCode(s);
        if (value.Reference is not null) return RuntimeHelpers.GetHashCode(value.Reference);
        if (double.IsNaN(value.Number)) return 0;
        double number = value.Number == 0 ? 0 : value.Number;
        return number.GetHashCode();
    }
}

internal sealed class PineMap
{
    private readonly List<PineValue> _keys = new();
    private readonly int _maxElements;

    public PineMap(int maxElements = PineLimits.MaxCollectionElements)
    {
        _maxElements = Math.Max(1, maxElements);
    }

    public int MaxElements => _maxElements;
    private readonly List<PineValue> _values = new();
    private readonly Dictionary<PineMapKey, int> _index = new();

    public bool IsVarip { get; set; }

    public int Count => _keys.Count;

    public IReadOnlyList<PineValue> KeysList => _keys;
    public IReadOnlyList<PineValue> ValuesList => _values;

    public PineValue Put(PineValue key, PineValue value, PineRunContext? run = null)
    {
        var wrapped = new PineMapKey(key);
        if (_index.TryGetValue(wrapped, out int existing))
        {
            var previous = _values[existing];
            if (run is { JournalActive: true } && !IsVarip)
                run.RecordUndo(this, () => _values[existing] = previous);
            _values[existing] = value;
            return previous;
        }
        if (_keys.Count >= _maxElements)
            throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                $"The map would hold more than {_maxElements.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} pairs");
        int newIndex = _keys.Count;
        if (run is { JournalActive: true } && !IsVarip)
            run.RecordUndo(this, () => RemoveDirect(newIndex));
        _index[wrapped] = newIndex;
        _keys.Add(key);
        _values.Add(value);
        return PineValue.Na;
    }

    // Only the pairs after the one removed or put back move; the others keep their places.
    private void RemoveDirect(int index)
    {
        _index.Remove(new PineMapKey(_keys[index]));
        _keys.RemoveAt(index);
        _values.RemoveAt(index);
        for (int i = index; i < _keys.Count; i++)
            _index[new PineMapKey(_keys[i])] = i;
    }

    private void InsertDirect(int index, PineValue key, PineValue value)
    {
        _keys.Insert(index, key);
        _values.Insert(index, value);
        for (int i = index; i < _keys.Count; i++)
            _index[new PineMapKey(_keys[i])] = i;
    }

    public bool TryGet(PineValue key, out PineValue value)
    {
        if (_index.TryGetValue(new PineMapKey(key), out int index))
        {
            value = _values[index];
            return true;
        }
        value = PineValue.Na;
        return false;
    }

    public PineValue Get(PineValue key) => TryGet(key, out var value) ? value : PineValue.Na;

    public bool ContainsKey(PineValue key) => _index.ContainsKey(new PineMapKey(key));

    public PineValue Remove(PineValue key, PineRunContext? run = null)
    {
        var wrapped = new PineMapKey(key);
        if (!_index.TryGetValue(wrapped, out int index)) return PineValue.Na;
        var removed = _values[index];
        var removedKey = _keys[index];
        if (run is { JournalActive: true } && !IsVarip)
            run.RecordUndo(this, () => InsertDirect(index, removedKey, removed));
        RemoveDirect(index);
        return removed;
    }

    public void Clear(PineRunContext? run = null)
    {
        if (run is { JournalActive: true } && !IsVarip && _keys.Count > 0)
        {
            var keys = new List<PineValue>(_keys);
            var values = new List<PineValue>(_values);
            run.RecordUndo(this, () =>
            {
                _keys.Clear();
                _values.Clear();
                _keys.AddRange(keys);
                _values.AddRange(values);
                _index.Clear();
                for (int i = 0; i < _keys.Count; i++)
                    _index[new PineMapKey(_keys[i])] = i;
            });
        }
        _keys.Clear();
        _values.Clear();
        _index.Clear();
    }

    public PineMap Copy()
    {
        var copy = new PineMap(_maxElements);
        for (int i = 0; i < _keys.Count; i++)
            copy.Put(_keys[i], _values[i]);
        return copy;
    }

    public void PutAll(PineMap other, PineRunContext? run = null)
    {
        for (int i = 0; i < other._keys.Count; i++)
            Put(other._keys[i], other._values[i], run);
    }
}

internal sealed class PineMatrix
{
    private readonly List<List<PineValue>> _rows = new();
    private readonly int _maxElements;
    private int _cols;

    public bool IsVarip { get; set; }
    public int MaxElements => _maxElements;

    public PineMatrix(int rows, int cols, PineValue initial, int maxElements = PineLimits.MaxCollectionElements)
    {
        _maxElements = Math.Max(1, maxElements);
        if (rows < 0 || cols < 0)
            throw new PineRuntimeException(PineErrorCodes.MatrixSizeNegative,
                "A matrix size cannot be negative");
        CheckSize(rows, cols, _maxElements);
        _cols = cols;
        for (int r = 0; r < rows; r++)
        {
            var row = new List<PineValue>(cols);
            for (int c = 0; c < cols; c++) row.Add(initial);
            _rows.Add(row);
        }
    }

    public PineMatrix(int maxElements = PineLimits.MaxCollectionElements)
    {
        _maxElements = Math.Max(1, maxElements);
    }

    // Before a matrix is built: rows by columns within the limit, and rows or columns alone too, so a matrix
    // of no columns cannot hold a billion empty rows.
    internal static void CheckSize(long rows, long cols, int maxElements)
    {
        if (rows * cols > maxElements || rows > maxElements || cols > maxElements)
            throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                $"The matrix would hold more than {maxElements.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
    }

    internal List<List<PineValue>> RawRows => _rows;
    public int Rows => _rows.Count;
    public int Columns => _cols;
    public int ElementsCount => _rows.Count * _cols;

    internal void ReplaceAll(List<List<PineValue>> rows, int cols, PineRunContext? run = null)
    {
        if (cols < 0 || rows.Any(r => r.Count != cols))
            throw new PineRuntimeException(PineErrorCodes.MatrixIndexOutOfRange,
                "The matrix rows do not all have the requested number of columns");
        if ((long)rows.Count * cols > _maxElements)
            throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                $"The matrix would hold more than {_maxElements.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
        if (run is { JournalActive: true } && !IsVarip)
        {
            var savedRows = new List<List<PineValue>>(_rows.Count);
            foreach (var row in _rows) savedRows.Add(new List<PineValue>(row));
            int savedCols = _cols;
            run.RecordUndo(this, () =>
            {
                _rows.Clear();
                _rows.AddRange(savedRows);
                _cols = savedCols;
            });
        }
        _rows.Clear();
        _rows.AddRange(rows);
        _cols = cols;
    }

    public PineValue Get(int row, int col)
    {
        CheckRow(row, nameof(row));
        CheckCol(col, nameof(col));
        return _rows[row][col];
    }

    public void Set(int row, int col, PineValue value, PineRunContext? run = null)
    {
        CheckRow(row, nameof(row));
        CheckCol(col, nameof(col));
        var previous = _rows[row][col];
        if (run is { JournalActive: true } && !IsVarip)
            run.RecordUndo(this, () => _rows[row][col] = previous);
        _rows[row][col] = value;
    }

    public void AddRow(int index, IReadOnlyList<PineValue>? values, PineRunContext? run = null)
    {
        if (index < 0 || index > _rows.Count)
            throw new PineRuntimeException(PineErrorCodes.MatrixIndexOutOfRange,
                $"Matrix row index {index.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for a matrix of {_rows.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} rows");
        if (_rows.Count == 0 && _cols == 0 && values is { Count: > 0 })
            _cols = values.Count;
        var row = new List<PineValue>(_cols);
        for (int c = 0; c < _cols; c++)
            row.Add(values is not null && c < values.Count ? values[c] : PineValue.Na);
        CheckSize(_rows.Count + 1L, _cols, _maxElements);
        int oldCols = _cols;
        if (run is { JournalActive: true } && !IsVarip)
            run.RecordUndo(this, () => { _rows.RemoveAt(index); _cols = oldCols; });
        _rows.Insert(index, row);
    }

    public List<PineValue> RemoveRow(int index, PineRunContext? run = null)
    {
        CheckRow(index, nameof(index));
        var removed = _rows[index];
        if (run is { JournalActive: true } && !IsVarip)
            run.RecordUndo(this, () => _rows.Insert(index, removed));
        _rows.RemoveAt(index);
        return removed;
    }

    public void AddCol(int index, IReadOnlyList<PineValue>? values, PineRunContext? run = null)
    {
        if (index < 0 || index > _cols)
            throw new PineRuntimeException(PineErrorCodes.MatrixIndexOutOfRange,
                $"Matrix column index {index.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for a matrix of {_cols.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} columns");
        if ((long)_rows.Count * (_cols + 1) > _maxElements)
            throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                $"The matrix would hold more than {_maxElements.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} items");
        int oldCols = _cols;
        if (run is { JournalActive: true } && !IsVarip)
            run.RecordUndo(this, () =>
            {
                for (int r = 0; r < _rows.Count; r++) _rows[r].RemoveAt(index);
                _cols = oldCols;
            });
        for (int r = 0; r < _rows.Count; r++)
        {
            var value = values is not null && r < values.Count ? values[r] : PineValue.Na;
            _rows[r].Insert(index, value);
        }
        _cols++;
    }

    public List<PineValue> RemoveCol(int index, PineRunContext? run = null)
    {
        CheckCol(index, nameof(index));
        var removed = new List<PineValue>(_rows.Count);
        for (int r = 0; r < _rows.Count; r++)
            removed.Add(_rows[r][index]);
        if (run is { JournalActive: true } && !IsVarip)
            run.RecordUndo(this, () =>
            {
                for (int r = 0; r < _rows.Count; r++) _rows[r].Insert(index, removed[r]);
                _cols++;
            });
        for (int r = 0; r < _rows.Count; r++) _rows[r].RemoveAt(index);
        _cols--;
        return removed;
    }

    public List<PineValue> RowValues(int row)
    {
        CheckRow(row, nameof(row));
        return new List<PineValue>(_rows[row]);
    }

    public List<PineValue> ColValues(int col)
    {
        CheckCol(col, nameof(col));
        var values = new List<PineValue>(_rows.Count);
        for (int r = 0; r < _rows.Count; r++) values.Add(_rows[r][col]);
        return values;
    }

    public PineMatrix Copy()
    {
        var copy = new PineMatrix(_maxElements);
        copy._cols = _cols;
        foreach (var row in _rows) copy._rows.Add(new List<PineValue>(row));
        return copy;
    }

    public void Fill(PineValue value, int fromRow, int toRow, int fromCol, int toCol,
        PineRunContext? run = null)
    {
        if (_rows.Count == 0 || _cols == 0) return;
        fromRow = Math.Clamp(fromRow, 0, _rows.Count);
        toRow = Math.Clamp(toRow, 0, _rows.Count);
        fromCol = Math.Clamp(fromCol, 0, _cols);
        toCol = Math.Clamp(toCol, 0, _cols);
        if (run is { JournalActive: true } && !IsVarip)
        {
            var saved = new List<List<PineValue>>(_rows.Count);
            foreach (var row in _rows) saved.Add(new List<PineValue>(row));
            run.RecordUndo(this, () =>
            {
                _rows.Clear();
                _rows.AddRange(saved);
            });
        }
        for (int r = fromRow; r < toRow; r++)
            for (int c = fromCol; c < toCol; c++)
                _rows[r][c] = value;
    }

    private void CheckRow(int row, string name)
    {
        if (row < 0 || row >= _rows.Count)
            throw new PineRuntimeException(PineErrorCodes.MatrixIndexOutOfRange,
                $"Matrix row index {row.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for a matrix of {_rows.Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} rows");
    }

    private void CheckCol(int col, string name)
    {
        if (col < 0 || col >= _cols)
            throw new PineRuntimeException(PineErrorCodes.MatrixIndexOutOfRange,
                $"Matrix column index {col.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for a matrix of {_cols.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} columns");
    }
}
