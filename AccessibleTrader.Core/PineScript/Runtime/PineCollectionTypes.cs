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
    private readonly List<PineValue> _values = new();
    private readonly Dictionary<PineMapKey, int> _index = new();

    public int Count => _keys.Count;

    public IReadOnlyList<PineValue> KeysList => _keys;
    public IReadOnlyList<PineValue> ValuesList => _values;

    public PineValue Put(PineValue key, PineValue value)
    {
        var wrapped = new PineMapKey(key);
        if (_index.TryGetValue(wrapped, out int existing))
        {
            var previous = _values[existing];
            _values[existing] = value;
            return previous;
        }
        if (_keys.Count >= PineLimits.MaxCollectionElements)
            throw new PineRuntimeException(
                $"The map would hold more than {PineLimits.MaxCollectionElements:N0} items.");
        _index[wrapped] = _keys.Count;
        _keys.Add(key);
        _values.Add(value);
        return PineValue.Na;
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

    public PineValue Remove(PineValue key)
    {
        var wrapped = new PineMapKey(key);
        if (!_index.TryGetValue(wrapped, out int index)) return PineValue.Na;
        var removed = _values[index];
        _keys.RemoveAt(index);
        _values.RemoveAt(index);
        _index.Clear();
        for (int i = 0; i < _keys.Count; i++)
            _index[new PineMapKey(_keys[i])] = i;
        return removed;
    }

    public void Clear()
    {
        _keys.Clear();
        _values.Clear();
        _index.Clear();
    }

    public PineMap Copy()
    {
        var copy = new PineMap();
        for (int i = 0; i < _keys.Count; i++)
            copy.Put(_keys[i], _values[i]);
        return copy;
    }

    public void PutAll(PineMap other)
    {
        for (int i = 0; i < other._keys.Count; i++)
            Put(other._keys[i], other._values[i]);
    }
}

internal sealed class PineMatrix
{
    private readonly List<List<PineValue>> _rows = new();
    private int _cols;

    public PineMatrix(int rows, int cols, PineValue initial)
    {
        if (rows < 0 || cols < 0)
            throw new PineRuntimeException("A matrix size cannot be negative.");
        if ((long)rows * cols > PineLimits.MaxCollectionElements)
            throw new PineRuntimeException(
                $"The matrix would hold more than {PineLimits.MaxCollectionElements:N0} items.");
        _cols = cols;
        for (int r = 0; r < rows; r++)
        {
            var row = new List<PineValue>(cols);
            for (int c = 0; c < cols; c++) row.Add(initial);
            _rows.Add(row);
        }
    }

    public PineMatrix()
    {
    }

    public int Rows => _rows.Count;
    public int Columns => _cols;
    public int ElementsCount => _rows.Count * _cols;

    public PineValue Get(int row, int col)
    {
        CheckRow(row, nameof(row));
        CheckCol(col, nameof(col));
        return _rows[row][col];
    }

    public void Set(int row, int col, PineValue value)
    {
        CheckRow(row, nameof(row));
        CheckCol(col, nameof(col));
        _rows[row][col] = value;
    }

    public void AddRow(int index, IReadOnlyList<PineValue>? values)
    {
        if (index < 0 || index > _rows.Count)
            throw new PineRuntimeException($"Matrix row index {index} is out of range.");
        if (_rows.Count == 0 && _cols == 0 && values is { Count: > 0 })
            _cols = values.Count;
        var row = new List<PineValue>(_cols);
        for (int c = 0; c < _cols; c++)
            row.Add(values is not null && c < values.Count ? values[c] : PineValue.Na);
        if ((long)(_rows.Count + 1) * _cols > PineLimits.MaxCollectionElements)
            throw new PineRuntimeException(
                $"The matrix would hold more than {PineLimits.MaxCollectionElements:N0} items.");
        _rows.Insert(index, row);
    }

    public List<PineValue> RemoveRow(int index)
    {
        CheckRow(index, nameof(index));
        var removed = _rows[index];
        _rows.RemoveAt(index);
        return removed;
    }

    public void AddCol(int index, IReadOnlyList<PineValue>? values)
    {
        if (index < 0 || index > _cols)
            throw new PineRuntimeException($"Matrix column index {index} is out of range.");
        if ((long)_rows.Count * (_cols + 1) > PineLimits.MaxCollectionElements)
            throw new PineRuntimeException(
                $"The matrix would hold more than {PineLimits.MaxCollectionElements:N0} items.");
        for (int r = 0; r < _rows.Count; r++)
        {
            var value = values is not null && r < values.Count ? values[r] : PineValue.Na;
            _rows[r].Insert(index, value);
        }
        _cols++;
    }

    public List<PineValue> RemoveCol(int index)
    {
        CheckCol(index, nameof(index));
        var removed = new List<PineValue>(_rows.Count);
        for (int r = 0; r < _rows.Count; r++)
        {
            removed.Add(_rows[r][index]);
            _rows[r].RemoveAt(index);
        }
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
        var copy = new PineMatrix();
        copy._cols = _cols;
        foreach (var row in _rows) copy._rows.Add(new List<PineValue>(row));
        return copy;
    }

    public void Fill(PineValue value, int fromRow, int toRow, int fromCol, int toCol)
    {
        if (_rows.Count == 0 || _cols == 0) return;
        fromRow = Math.Max(0, fromRow);
        toRow = Math.Min(_rows.Count - 1, toRow);
        fromCol = Math.Max(0, fromCol);
        toCol = Math.Min(_cols - 1, toCol);
        for (int r = fromRow; r <= toRow; r++)
            for (int c = fromCol; c <= toCol; c++)
                _rows[r][c] = value;
    }

    private void CheckRow(int row, string name)
    {
        if (row < 0 || row >= _rows.Count)
            throw new PineRuntimeException(
                $"Matrix row index {row} is out of range for a matrix with {_rows.Count} rows.");
    }

    private void CheckCol(int col, string name)
    {
        if (col < 0 || col >= _cols)
            throw new PineRuntimeException(
                $"Matrix column index {col} is out of range for a matrix with {_cols} columns.");
    }
}
