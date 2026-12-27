using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryMatrices()
    {
        Register("matrix.trace", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            int n = Math.Min(m.Rows, m.Columns);
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                var value = m.Get(i, i);
                if (value.IsMissing || double.IsNaN(value.Number)) return PineValue.Na;
                sum += value.Number;
            }
            return PineValue.NumberValue(sum);
        });
        Register("matrix.avg", (ctx, args) =>
        {
            var values = MatrixNumbers(MatrixAt(args, 0));
            return values.Count == 0 ? PineValue.Na : PineValue.NumberValue(values.Average());
        });
        Register("matrix.median", (ctx, args) =>
        {
            var values = MatrixNumbers(MatrixAt(args, 0));
            if (values.Count == 0) return PineValue.Na;
            values.Sort();
            int count = values.Count;
            double median = count % 2 == 1 ? values[count / 2]
                : (values[count / 2 - 1] + values[count / 2]) / 2.0;
            return PineValue.NumberValue(median);
        });
        Register("matrix.mode", (ctx, args) =>
        {
            var values = MatrixNumbers(MatrixAt(args, 0));
            if (values.Count == 0) return PineValue.Na;
            var counts = new Dictionary<double, int>();
            foreach (double value in values)
                counts[value] = counts.TryGetValue(value, out int count) ? count + 1 : 1;
            int best = counts.Values.Max();
            return PineValue.NumberValue(counts.Where(p => p.Value == best).Select(p => p.Key).Min());
        });
        Register("matrix.min", (ctx, args) =>
        {
            var values = MatrixNumbers(MatrixAt(args, 0));
            return values.Count == 0 ? PineValue.Na : PineValue.NumberValue(values.Min());
        });
        Register("matrix.max", (ctx, args) =>
        {
            var values = MatrixNumbers(MatrixAt(args, 0));
            return values.Count == 0 ? PineValue.Na : PineValue.NumberValue(values.Max());
        });
        Register("matrix.sum", (ctx, args) => MatrixSumDiff(ctx, args, subtract: false));
        Register("matrix.diff", (ctx, args) => MatrixSumDiff(ctx, args, subtract: true));
        Register("matrix.mult", (ctx, args) => MatrixMult(ctx, args));
        Register("matrix.kron", (ctx, args) => MatrixKron(ctx, args));
        Register("matrix.transpose", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            var rows = new List<List<PineValue>>(m.Columns);
            for (int c = 0; c < m.Columns; c++)
            {
                var row = new List<PineValue>(m.Rows);
                for (int r = 0; r < m.Rows; r++) row.Add(m.Get(r, c));
                rows.Add(row);
            }
            return PineValue.ReferenceValue(NewMatrix(ctx, rows, m.Rows));
        });
        Register("matrix.reverse", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            var rows = CloneRows(m);
            rows.Reverse();
            foreach (var row in rows) row.Reverse();
            m.ReplaceAll(rows, m.Columns, ctx.Run);
            return PineValue.Na;
        });
        Register("matrix.reshape", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            int rowsCount = IntParam(args, 1, 0);
            int colsCount = IntParam(args, 2, 0);
            if (rowsCount < 0 || colsCount < 0)
                throw new PineRuntimeException(PineErrorCodes.MatrixSizeNegative,
                    "A matrix size cannot be negative");
            if ((long)rowsCount * colsCount != m.ElementsCount)
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    "The new matrix shape needs the same number of elements as the old matrix");
            PineMatrix.CheckSize(rowsCount, colsCount, m.MaxElements);
            var flat = new List<PineValue>(m.ElementsCount);
            for (int r = 0; r < m.Rows; r++)
                for (int c = 0; c < m.Columns; c++) flat.Add(m.Get(r, c));
            var rows = new List<List<PineValue>>(rowsCount);
            int index = 0;
            for (int r = 0; r < rowsCount; r++)
            {
                var row = new List<PineValue>(colsCount);
                for (int c = 0; c < colsCount; c++) row.Add(flat[index++]);
                rows.Add(row);
            }
            m.ReplaceAll(rows, colsCount, ctx.Run);
            return PineValue.Na;
        });
        Register("matrix.swap_rows", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            int a = IntParam(args, 1, 0), b = IntParam(args, 2, 0);
            CheckIndex(a, m.Rows, "row"); CheckIndex(b, m.Rows, "row");
            var rows = CloneRows(m);
            (rows[a], rows[b]) = (rows[b], rows[a]);
            m.ReplaceAll(rows, m.Columns, ctx.Run);
            return PineValue.Na;
        });
        Register("matrix.swap_columns", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            int a = IntParam(args, 1, 0), b = IntParam(args, 2, 0);
            CheckIndex(a, m.Columns, "column"); CheckIndex(b, m.Columns, "column");
            var rows = CloneRows(m);
            foreach (var row in rows) (row[a], row[b]) = (row[b], row[a]);
            m.ReplaceAll(rows, m.Columns, ctx.Run);
            return PineValue.Na;
        });
        Register("matrix.sort", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            int column = IntParam(args, 1, 0);
            CheckIndex(column, m.Columns, "column");
            bool descending = IsDescending(args, 2);
            var elementType = ArgType(ctx, 0)?.ElementType;
            var rows = CloneRows(m);
            var ordered = rows
                .Select((row, index) => (row, index))
                .OrderBy(pair => pair.row[column], Comparer<PineValue>.Create((x, y) =>
                    CompareForSort(x, y, elementType, descending)))
                .Select(pair => pair.row)
                .ToList();
            m.ReplaceAll(ordered, m.Columns, ctx.Run);
            return PineValue.Na;
        });
        Register("matrix.concat", (ctx, args) =>
        {
            var first = MatrixAt(args, 0);
            var second = MatrixAt(args, 1);
            if (first.Columns != second.Columns && first.Rows > 0 && second.Rows > 0)
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    "The matrices must have the same number of columns");
            int cols = first.Columns == 0 ? second.Columns : first.Columns;
            var rows = CloneRows(first);
            rows.AddRange(CloneRows(second));
            first.ReplaceAll(rows, cols, ctx.Run);
            return PineValue.ReferenceValue(first);
        });
        Register("matrix.submatrix", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            int fromRow = IntParam(args, 1, 0);
            int toRow = IntParam(args, 2, m.Rows);
            int fromCol = IntParam(args, 3, 0);
            int toCol = IntParam(args, 4, m.Columns);
            fromRow = Math.Clamp(fromRow, 0, m.Rows); toRow = Math.Clamp(toRow, fromRow, m.Rows);
            fromCol = Math.Clamp(fromCol, 0, m.Columns); toCol = Math.Clamp(toCol, fromCol, m.Columns);
            var rows = new List<List<PineValue>>(toRow - fromRow);
            for (int r = fromRow; r < toRow; r++)
            {
                var row = new List<PineValue>(toCol - fromCol);
                for (int c = fromCol; c < toCol; c++) row.Add(m.Get(r, c));
                rows.Add(row);
            }
            return PineValue.ReferenceValue(NewMatrix(ctx, rows, toCol - fromCol));
        });
        RegisterMatrixPredicates();
        RegisterMatrixAlgebra();
    }

    private static void RegisterMatrixPredicates()
    {
        Register("matrix.is_square", (ctx, args) =>
        {
            var m = MatrixAt(args, 0); return PineValue.BoolValue(m.Rows == m.Columns);
        });
        Register("matrix.is_zero", (ctx, args) => PineValue.BoolValue(
            MatrixAt(args, 0).RawRows.All(row => row.All(v => !v.IsMissing && v.Number == 0))));
        Register("matrix.is_binary", (ctx, args) => PineValue.BoolValue(
            MatrixAt(args, 0).RawRows.All(row => row.All(v => !v.IsMissing && (v.Number == 0 || v.Number == 1)))));
        Register("matrix.is_identity", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            if (m.Rows != m.Columns || m.Rows == 0) return PineValue.BoolValue(false);
            for (int r = 0; r < m.Rows; r++)
                for (int c = 0; c < m.Columns; c++)
                {
                    var v = m.Get(r, c);
                    if (v.IsMissing) return PineValue.BoolValue(false);
                    double expected = r == c ? 1 : 0;
                    if (v.Number != expected) return PineValue.BoolValue(false);
                }
            return PineValue.BoolValue(true);
        });
        Register("matrix.is_diagonal", (ctx, args) =>
            PineValue.BoolValue(IsDiagonalKind(MatrixAt(args, 0), anti: false, identity: false)));
        Register("matrix.is_antidiagonal", (ctx, args) =>
            PineValue.BoolValue(IsDiagonalKind(MatrixAt(args, 0), anti: true, identity: false)));
        Register("matrix.is_symmetric", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            if (m.Rows != m.Columns) return PineValue.BoolValue(false);
            for (int r = 0; r < m.Rows; r++)
                for (int c = 0; c < m.Columns; c++)
                {
                    var a = m.Get(r, c); var b = m.Get(c, r);
                    if (a.IsMissing || b.IsMissing || Math.Abs(a.Number - b.Number) > 1e-10 * Math.Max(1.0, Math.Max(Math.Abs(a.Number), Math.Abs(b.Number))))
                        return PineValue.BoolValue(false);
                }
            return PineValue.BoolValue(true);
        });
        Register("matrix.is_antisymmetric", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            if (m.Rows != m.Columns) return PineValue.BoolValue(false);
            for (int r = 0; r < m.Rows; r++)
                for (int c = 0; c < m.Columns; c++)
                {
                    var a = m.Get(r, c); var b = m.Get(c, r);
                    if (a.IsMissing || b.IsMissing || Math.Abs(a.Number + b.Number) > 1e-10 * Math.Max(1.0, Math.Max(Math.Abs(a.Number), Math.Abs(b.Number))))
                        return PineValue.BoolValue(false);
                }
            return PineValue.BoolValue(true);
        });
        Register("matrix.is_triangular", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            if (m.Rows != m.Columns) return PineValue.BoolValue(false);
            bool upper = true, lower = true;
            for (int r = 0; r < m.Rows; r++)
                for (int c = 0; c < m.Columns; c++)
                {
                    var v = m.Get(r, c);
                    if (v.IsMissing) return PineValue.BoolValue(false);
                    if (r > c && v.Number != 0) upper = false;
                    if (r < c && v.Number != 0) lower = false;
                }
            return PineValue.BoolValue(upper || lower);
        });
        Register("matrix.is_stochastic", (ctx, args) =>
        {
            var m = MatrixAt(args, 0);
            for (int r = 0; r < m.Rows; r++)
            {
                double sum = 0;
                for (int c = 0; c < m.Columns; c++)
                {
                    var v = m.Get(r, c);
                    if (v.IsMissing || v.Number < 0) return PineValue.BoolValue(false);
                    sum += v.Number;
                }
                if (Math.Abs(sum - 1.0) > 1e-9) return PineValue.BoolValue(false);
            }
            return PineValue.BoolValue(true);
        });
    }

    private static bool IsDiagonalKind(PineMatrix m, bool anti, bool identity)
    {
        if (m.Rows != m.Columns) return false;
        for (int r = 0; r < m.Rows; r++)
            for (int c = 0; c < m.Columns; c++)
            {
                var v = m.Get(r, c);
                if (v.IsMissing) return false;
                bool on = anti ? r + c == m.Rows - 1 : r == c;
                if (!on && v.Number != 0) return false;
                if (identity && (!on || v.Number != 1)) return false;
            }
        return true;
    }

    private static List<double> MatrixNumbers(PineMatrix m)
    {
        var values = new List<double>(m.ElementsCount);
        foreach (var row in m.RawRows)
            foreach (var value in row)
                if (!value.IsMissing && !double.IsNaN(value.Number)) values.Add(value.Number);
        return values;
    }

    private static List<List<PineValue>> CloneRows(PineMatrix m)
    {
        var rows = new List<List<PineValue>>(m.Rows);
        foreach (var row in m.RawRows) rows.Add(new List<PineValue>(row));
        return rows;
    }

    private static PineMatrix NewMatrix(in PineCallContext ctx, List<List<PineValue>> rows, int cols)
    {
        var matrix = new PineMatrix(ctx.Options.MaxCollectionElements);
        matrix.ReplaceAll(rows, cols);
        return matrix;
    }

    private static void CheckIndex(int index, int count, string what, bool allowEnd = false)
    {
        int limit = allowEnd ? count : count - 1;
        if (index < 0 || index > limit)
            throw new PineRuntimeException(PineErrorCodes.MatrixIndexOutOfRange,
                $"Matrix {what} index {index.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} is out of range for a matrix of {count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} {what}s");
    }
}
