using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterMatrixAlgebra()
    {
        Register("matrix.det", (ctx, args) => PineValue.NumberValue(Determinant(MatrixAt(args, 0))));
        Register("matrix.inv", (ctx, args) => PineValue.ReferenceValue(Inverse(ctx, MatrixAt(args, 0))));
        Register("matrix.rank", (ctx, args) => PineValue.NumberValue(MatrixRank(MatrixAt(args, 0))));
        Register("matrix.pow", (ctx, args) => MatrixPower(ctx, args));
        RegisterMatrixSpectral();
    }

    private static PineValue MatrixSumDiff(in PineCallContext ctx, PineValue[] args, bool subtract)
    {
        var first = MatrixAt(args, 0);
        var secondValue = Arg(args, 1);
        if (secondValue.Reference is PineMatrix second)
        {
            NeedSameShape(first, second);
            var rows = new List<List<PineValue>>(first.Rows);
            for (int r = 0; r < first.Rows; r++)
            {
                var row = new List<PineValue>(first.Columns);
                for (int c = 0; c < first.Columns; c++)
                    row.Add(Combine(first.Get(r, c), second.Get(r, c), subtract));
                rows.Add(row);
            }
            return PineValue.ReferenceValue(NewMatrix(ctx, rows, first.Columns));
        }
        double scalar = secondValue.IsMissing ? double.NaN : secondValue.Number;
        var resultRows = new List<List<PineValue>>(first.Rows);
        for (int r = 0; r < first.Rows; r++)
        {
            var row = new List<PineValue>(first.Columns);
            for (int c = 0; c < first.Columns; c++)
                row.Add(CombineScalar(first.Get(r, c), scalar, subtract));
            resultRows.Add(row);
        }
        return PineValue.ReferenceValue(NewMatrix(ctx, resultRows, first.Columns));
    }

    private static PineValue Combine(PineValue a, PineValue b, bool subtract)
    {
        if (a.IsMissing || b.IsMissing || double.IsNaN(a.Number) || double.IsNaN(b.Number))
            return PineValue.Na;
        return PineValue.NumberValue(subtract ? a.Number - b.Number : a.Number + b.Number);
    }

    private static PineValue CombineScalar(PineValue a, double scalar, bool subtract)
    {
        if (a.IsMissing || double.IsNaN(a.Number) || double.IsNaN(scalar)) return PineValue.Na;
        return PineValue.NumberValue(subtract ? a.Number - scalar : a.Number + scalar);
    }

    private static PineValue MatrixMult(in PineCallContext ctx, PineValue[] args)
    {
        var first = MatrixAt(args, 0);
        var secondValue = Arg(args, 1);
        if (secondValue.Reference is PineMatrix second)
        {
            if (first.Columns != second.Rows)
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    "The first matrix columns must equal the second matrix rows");
            PineMatrix.CheckSize(first.Rows, second.Columns, ctx.Options.MaxCollectionElements);
            var rows = new List<List<PineValue>>(first.Rows);
            for (int r = 0; r < first.Rows; r++)
            {
                var row = new List<PineValue>(second.Columns);
                for (int c = 0; c < second.Columns; c++)
                {
                    double sum = 0;
                    bool na = false;
                    for (int k = 0; k < first.Columns; k++)
                    {
                        var a = first.Get(r, k);
                        var b = second.Get(k, c);
                        if (a.IsMissing || b.IsMissing || double.IsNaN(a.Number) || double.IsNaN(b.Number))
                        {
                            na = true; break;
                        }
                        sum += a.Number * b.Number;
                    }
                    row.Add(na ? PineValue.Na : PineValue.NumberValue(sum));
                }
                rows.Add(row);
            }
            return PineValue.ReferenceValue(NewMatrix(ctx, rows, second.Columns));
        }
        if (secondValue.Reference is PineArray vector)
        {
            if (vector.Items.Count != first.Columns)
                throw new PineRuntimeException(PineErrorCodes.ScriptError,
                    "The array length must equal the matrix columns");
            var items = new List<PineValue>(first.Rows);
            for (int r = 0; r < first.Rows; r++)
            {
                double sum = 0;
                bool na = false;
                for (int c = 0; c < first.Columns; c++)
                {
                    var a = first.Get(r, c);
                    var b = vector.Items[c];
                    if (a.IsMissing || b.IsMissing || double.IsNaN(a.Number) || double.IsNaN(b.Number))
                    {
                        na = true; break;
                    }
                    sum += a.Number * b.Number;
                }
                items.Add(na ? PineValue.Na : PineValue.NumberValue(sum));
            }
            return PineValue.ReferenceValue(new PineArray(items, ctx.Options.MaxCollectionElements));
        }
        double scalar = secondValue.IsMissing ? double.NaN : secondValue.Number;
        var rowsScalar = new List<List<PineValue>>(first.Rows);
        for (int r = 0; r < first.Rows; r++)
        {
            var row = new List<PineValue>(first.Columns);
            for (int c = 0; c < first.Columns; c++)
            {
                var a = first.Get(r, c);
                row.Add(a.IsMissing || double.IsNaN(a.Number) || double.IsNaN(scalar)
                    ? PineValue.Na : PineValue.NumberValue(a.Number * scalar));
            }
            rowsScalar.Add(row);
        }
        return PineValue.ReferenceValue(NewMatrix(ctx, rowsScalar, first.Columns));
    }

    private static PineValue MatrixKron(in PineCallContext ctx, PineValue[] args)
    {
        var a = MatrixAt(args, 0);
        var b = MatrixAt(args, 1);
        PineMatrix.CheckSize((long)a.Rows * b.Rows, (long)a.Columns * b.Columns, ctx.Options.MaxCollectionElements);
        int rows = a.Rows * b.Rows, cols = a.Columns * b.Columns;
        var result = new List<List<PineValue>>(rows);
        for (int i = 0; i < a.Rows; i++)
            for (int k = 0; k < b.Rows; k++)
            {
                var row = new List<PineValue>(cols);
                for (int j = 0; j < a.Columns; j++)
                    for (int l = 0; l < b.Columns; l++)
                    {
                        var x = a.Get(i, j); var y = b.Get(k, l);
                        row.Add(x.IsMissing || y.IsMissing || double.IsNaN(x.Number) || double.IsNaN(y.Number)
                            ? PineValue.Na : PineValue.NumberValue(x.Number * y.Number));
                    }
                result.Add(row);
            }
        return PineValue.ReferenceValue(NewMatrix(ctx, result, cols));
    }

    private static PineValue MatrixPower(in PineCallContext ctx, PineValue[] args)
    {
        var m = MatrixAt(args, 0);
        if (m.Rows != m.Columns)
            throw new PineRuntimeException(PineErrorCodes.ScriptError, "The matrix must be square");
        int power = IntParam(args, 1, 0);
        if (power < 0)
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                "The matrix power must be zero or a positive whole number");
        var result = Identity(m.Rows, ctx);
        var baseMatrix = m.Copy();
        while (power > 0)
        {
            if ((power & 1) != 0)
                result = MultiplyRaw(result, baseMatrix);
            power >>= 1;
            if (power > 0) baseMatrix = MultiplyRaw(baseMatrix, baseMatrix);
        }
        return PineValue.ReferenceValue(ToMatrix(ctx, result));
    }

    private static PineMatrix Identity(int n, in PineCallContext ctx)
    {
        var rows = new List<List<PineValue>>(n);
        for (int r = 0; r < n; r++)
        {
            var row = new List<PineValue>(n);
            for (int c = 0; c < n; c++) row.Add(PineValue.NumberValue(r == c ? 1 : 0));
            rows.Add(row);
        }
        return NewMatrix(ctx, rows, n);
    }

    private static PineMatrix MultiplyRaw(PineMatrix a, PineMatrix b)
    {
        var temp = new PineContextFree();
        var rows = new List<List<PineValue>>(a.Rows);
        for (int r = 0; r < a.Rows; r++)
        {
            PineRunContext.CheckWork();
            var row = new List<PineValue>(b.Columns);
            for (int c = 0; c < b.Columns; c++)
            {
                double sum = 0; bool na = false;
                for (int k = 0; k < a.Columns; k++)
                {
                    var x = a.Get(r, k); var y = b.Get(k, c);
                    if (x.IsMissing || y.IsMissing || double.IsNaN(x.Number) || double.IsNaN(y.Number))
                    { na = true; break; }
                    sum += x.Number * y.Number;
                }
                row.Add(na ? PineValue.Na : PineValue.NumberValue(sum));
            }
            rows.Add(row);
        }
        var result = new PineMatrix(temp.MaxElements);
        result.ReplaceAll(rows, b.Columns);
        return result;
    }

    private static PineMatrix ToMatrix(in PineCallContext ctx, PineMatrix source)
    {
        var rows = CloneRows(source);
        return NewMatrix(ctx, rows, source.Columns);
    }

    private static void NeedSameShape(PineMatrix a, PineMatrix b)
    {
        if (a.Rows != b.Rows || a.Columns != b.Columns)
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                "The matrices must have the same number of rows and columns");
    }

    private static double[,] ToDoubles(PineMatrix m)
    {
        var values = new double[m.Rows, m.Columns];
        for (int r = 0; r < m.Rows; r++)
            for (int c = 0; c < m.Columns; c++)
            {
                var value = m.Get(r, c);
                values[r, c] = value.IsMissing ? double.NaN : value.Number;
            }
        return values;
    }

    private static double Determinant(PineMatrix matrix)
    {
        if (matrix.Rows != matrix.Columns)
            throw new PineRuntimeException(PineErrorCodes.ScriptError, "The matrix must be square");
        int n = matrix.Rows;
        if (n == 0) return 1;
        var a = ToDoubles(matrix);
        double max = 0;
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
            {
                if (double.IsNaN(a[r, c])) return double.NaN;
                max = Math.Max(max, Math.Abs(a[r, c]));
            }
        double tolerance = 1e-12 * Math.Max(1.0, max);
        double det = 1;
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            for (int r = k + 1; r < n; r++)
                if (Math.Abs(a[r, k]) > Math.Abs(a[pivot, k])) pivot = r;
            if (Math.Abs(a[pivot, k]) <= tolerance) return 0;
            if (pivot != k)
            {
                for (int c = 0; c < n; c++) (a[k, c], a[pivot, c]) = (a[pivot, c], a[k, c]);
                det = -det;
            }
            det *= a[k, k];
            for (int r = k + 1; r < n; r++)
            {
                double factor = a[r, k] / a[k, k];
                for (int c = k + 1; c < n; c++) a[r, c] -= factor * a[k, c];
            }
        }
        return det;
    }

    private static PineMatrix Inverse(in PineCallContext ctx, PineMatrix matrix)
    {
        if (matrix.Rows != matrix.Columns)
            throw new PineRuntimeException(PineErrorCodes.ScriptError, "The matrix must be square");
        int n = matrix.Rows;
        var a = ToDoubles(matrix);
        double max = 0;
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++) max = Math.Max(max, Math.Abs(a[r, c]));
        double tolerance = 1e-12 * Math.Max(1.0, max);
        var inverse = new double[n, n];
        for (int i = 0; i < n; i++) inverse[i, i] = 1;
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            for (int r = k + 1; r < n; r++)
                if (Math.Abs(a[r, k]) > Math.Abs(a[pivot, k])) pivot = r;
            if (Math.Abs(a[pivot, k]) <= tolerance)
                throw new PineRuntimeException(PineErrorCodes.MatrixSingular,
                    "The matrix cannot be inverted because it is singular");
            if (pivot != k)
            {
                for (int c = 0; c < n; c++)
                {
                    (a[k, c], a[pivot, c]) = (a[pivot, c], a[k, c]);
                    (inverse[k, c], inverse[pivot, c]) = (inverse[pivot, c], inverse[k, c]);
                }
            }
            double pivotValue = a[k, k];
            for (int c = 0; c < n; c++) { a[k, c] /= pivotValue; inverse[k, c] /= pivotValue; }
            for (int r = 0; r < n; r++)
            {
                if (r == k) continue;
                double factor = a[r, k];
                if (factor == 0) continue;
                for (int c = 0; c < n; c++)
                {
                    a[r, c] -= factor * a[k, c];
                    inverse[r, c] -= factor * inverse[k, c];
                }
            }
        }
        var rows = new List<List<PineValue>>(n);
        for (int r = 0; r < n; r++)
        {
            var row = new List<PineValue>(n);
            for (int c = 0; c < n; c++) row.Add(PineValue.NumberValue(inverse[r, c]));
            rows.Add(row);
        }
        return NewMatrix(ctx, rows, n);
    }

    private static int MatrixRank(PineMatrix matrix)
    {
        int m = matrix.Rows, n = matrix.Columns;
        if (m == 0 || n == 0) return 0;
        var a = ToDoubles(matrix);
        double max = 0;
        foreach (double value in a) if (!double.IsNaN(value)) max = Math.Max(max, Math.Abs(value));
        double tolerance = 1e-10 * Math.Max(1.0, max) * Math.Max(m, n);
        int rank = 0;
        for (int col = 0; col < n && rank < m; col++)
        {
            int pivot = rank;
            for (int r = rank + 1; r < m; r++)
                if (Math.Abs(a[r, col]) > Math.Abs(a[pivot, col])) pivot = r;
            if (double.IsNaN(a[pivot, col]) || Math.Abs(a[pivot, col]) <= tolerance) continue;
            if (pivot != rank)
                for (int c = col; c < n; c++)
                    (a[rank, c], a[pivot, c]) = (a[pivot, c], a[rank, c]);
            for (int r = rank + 1; r < m; r++)
            {
                double factor = a[r, col] / a[rank, col];
                for (int c = col; c < n; c++) a[r, c] -= factor * a[rank, c];
            }
            rank++;
        }
        return rank;
    }

    private sealed class PineContextFree
    {
        public int MaxElements => PineLimits.MaxCollectionElements;
    }
}
