using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterMatrixSpectral()
    {
        Register("matrix.pinv", (ctx, args) =>
            PineValue.ReferenceValue(PseudoInverse(ctx, MatrixAt(args, 0))));
        Register("matrix.eigenvalues", (ctx, args) =>
        {
            var (values, _) = EigenSystem(MatrixAt(args, 0));
            var items = values.Select(PineValue.NumberValue).ToList();
            return PineValue.ReferenceValue(new PineArray(items, ctx.Options.MaxCollectionElements));
        });
        Register("matrix.eigenvectors", (ctx, args) =>
        {
            var (_, vectors) = EigenSystem(MatrixAt(args, 0));
            int n = vectors.GetLength(0);
            var rows = new List<List<PineValue>>(n);
            for (int r = 0; r < n; r++)
            {
                var row = new List<PineValue>(n);
                for (int c = 0; c < n; c++) row.Add(PineValue.NumberValue(vectors[r, c]));
                rows.Add(row);
            }
            return PineValue.ReferenceValue(NewMatrix(ctx, rows, n));
        });
    }

    private static PineMatrix PseudoInverse(in PineCallContext ctx, PineMatrix matrix)
    {
        int m = matrix.Rows, n = matrix.Columns;
        if (m == 0 || n == 0)
        {
            var empty = new List<List<PineValue>>();
            return NewMatrix(ctx, empty, n);
        }
        var a = ToDoubles(matrix);
        double[,] pinv;
        if (m >= n)
        {
            pinv = PseudoInverseTall(a, m, n);
        }
        else
        {
            var transposed = new double[n, m];
            for (int r = 0; r < m; r++)
                for (int c = 0; c < n; c++) transposed[c, r] = a[r, c];
            var temp = PseudoInverseTall(transposed, n, m);
            pinv = new double[n, m];
            for (int r = 0; r < m; r++)
                for (int c = 0; c < n; c++) pinv[c, r] = temp[r, c];
        }
        var rows = new List<List<PineValue>>(n);
        for (int r = 0; r < n; r++)
        {
            var row = new List<PineValue>(m);
            for (int c = 0; c < m; c++) row.Add(PineValue.NumberValue(pinv[r, c]));
            rows.Add(row);
        }
        return NewMatrix(ctx, rows, m);
    }

    private static double[,] PseudoInverseTall(double[,] input, int m, int n)
    {
        var b = new double[m, n];
        var v = new double[n, n];
        for (int r = 0; r < m; r++)
            for (int c = 0; c < n; c++) b[r, c] = input[r, c];
        for (int i = 0; i < n; i++) v[i, i] = 1;
        for (int sweep = 0; sweep < 100; sweep++)
        {
            bool changed = false;
            for (int p = 0; p < n - 1; p++)
                for (int q = p + 1; q < n; q++)
                {
                    double alpha = 0, beta = 0, gamma = 0;
                    for (int i = 0; i < m; i++)
                    {
                        double bp = b[i, p], bq = b[i, q];
                        alpha += bp * bp; beta += bq * bq; gamma += bp * bq;
                    }
                    if (alpha == 0 || beta == 0 ||
                        Math.Abs(gamma) <= 1e-16 * Math.Sqrt(alpha * beta)) continue;
                    double zeta = (beta - alpha) / (2.0 * gamma);
                    double t = zeta >= 0
                        ? 1.0 / (zeta + Math.Sqrt(1.0 + zeta * zeta))
                        : -1.0 / (-zeta + Math.Sqrt(1.0 + zeta * zeta));
                    double c = 1.0 / Math.Sqrt(1.0 + t * t), s = c * t;
                    for (int i = 0; i < m; i++)
                    {
                        double bp = b[i, p], bq = b[i, q];
                        b[i, p] = c * bp - s * bq;
                        b[i, q] = s * bp + c * bq;
                    }
                    for (int i = 0; i < n; i++)
                    {
                        double vp = v[i, p], vq = v[i, q];
                        v[i, p] = c * vp - s * vq;
                        v[i, q] = s * vp + c * vq;
                    }
                    changed = true;
                }
            if (!changed) break;
        }
        var sigma = new double[n];
        double maxSigma = 0;
        for (int j = 0; j < n; j++)
        {
            double sum = 0;
            for (int i = 0; i < m; i++) sum += b[i, j] * b[i, j];
            sigma[j] = Math.Sqrt(sum);
            maxSigma = Math.Max(maxSigma, sigma[j]);
        }
        double tolerance = Math.Max(1e-12, 1e-11 * maxSigma) * Math.Max(m, n);
        var result = new double[n, m];
        for (int k = 0; k < n; k++)
        {
            if (sigma[k] <= tolerance) continue;
            double invSq = 1.0 / (sigma[k] * sigma[k]);
            for (int i = 0; i < n; i++)
            {
                double vik = v[i, k];
                if (vik == 0) continue;
                for (int j = 0; j < m; j++) result[i, j] += vik * b[j, k] * invSq;
            }
        }
        return result;
    }

    private static (double[] Values, double[,] Vectors) EigenSystem(PineMatrix matrix)
    {
        int n = matrix.Rows;
        if (n != matrix.Columns)
            throw new PineRuntimeException(PineErrorCodes.ScriptError, "The matrix must be square");
        var a = ToDoubles(matrix);
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
                if (double.IsNaN(a[r, c]))
                    return (Enumerable.Repeat(double.NaN, n).ToArray(), new double[n, n]);
        bool symmetric = true;
        for (int r = 0; r < n && symmetric; r++)
            for (int c = r + 1; c < n; c++)
                if (Math.Abs(a[r, c] - a[c, r]) > 1e-9 * Math.Max(1.0, Math.Max(Math.Abs(a[r, c]), Math.Abs(a[c, r]))))
                {
                    symmetric = false; break;
                }
        if (symmetric) return SymmetricEigen(a, n);
        return GeneralEigen(a, n);
    }

    private static (double[] Values, double[,] Vectors) SymmetricEigen(double[,] source, int n)
    {
        var a = new double[n, n];
        var v = new double[n, n];
        for (int r = 0; r < n; r++)
        {
            v[r, r] = 1;
            for (int c = 0; c < n; c++) a[r, c] = source[r, c];
        }
        double scale = 0;
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++) scale = Math.Max(scale, Math.Abs(a[r, c]));
        double tolerance = 1e-14 * Math.Max(1.0, scale);
        for (int iteration = 0; iteration < 100 * n * n; iteration++)
        {
            int p = 0, q = 1;
            double max = 0;
            for (int r = 0; r < n; r++)
                for (int c = r + 1; c < n; c++)
                    if (Math.Abs(a[r, c]) > max) { max = Math.Abs(a[r, c]); p = r; q = c; }
            if (max <= tolerance) break;
            double app = a[p, p], aqq = a[q, q], apq = a[p, q];
            double tau = (aqq - app) / (2.0 * apq);
            double t = tau >= 0
                ? 1.0 / (tau + Math.Sqrt(1.0 + tau * tau))
                : -1.0 / (-tau + Math.Sqrt(1.0 + tau * tau));
            double cs = 1.0 / Math.Sqrt(1.0 + t * t), s = cs * t;
            a[p, p] = app - t * apq;
            a[q, q] = aqq + t * apq;
            a[p, q] = a[q, p] = 0;
            for (int k = 0; k < n; k++)
            {
                if (k == p || k == q) continue;
                double akp = a[k, p], akq = a[k, q];
                a[k, p] = a[p, k] = cs * akp - s * akq;
                a[k, q] = a[q, k] = s * akp + cs * akq;
            }
            for (int k = 0; k < n; k++)
            {
                double vkp = v[k, p], vkq = v[k, q];
                v[k, p] = cs * vkp - s * vkq;
                v[k, q] = s * vkp + cs * vkq;
            }
        }
        var values = new double[n];
        for (int i = 0; i < n; i++) values[i] = a[i, i];
        var order = Enumerable.Range(0, n).OrderByDescending(i => values[i]).ToArray();
        var sortedValues = new double[n];
        var sortedVectors = new double[n, n];
        for (int j = 0; j < n; j++)
        {
            sortedValues[j] = values[order[j]];
            for (int r = 0; r < n; r++) sortedVectors[r, j] = v[r, order[j]];
        }
        return (sortedValues, sortedVectors);
    }

    private static (double[] Values, double[,] Vectors) GeneralEigen(double[,] source, int n)
    {
        // Real eigenvalues are found by unshifted QR iteration; for small matrices whose
        // eigenvalues are complex the pair is reported as na and the eigenvalues stay sorted.
        var a = (double[,])source.Clone();
        var qTotal = new double[n, n];
        for (int i = 0; i < n; i++) qTotal[i, i] = 1;
        for (int iteration = 0; iteration < 200 * n; iteration++)
        {
            var (q, r) = QrDecompose(a, n);
            a = MultiplySquare(r, q, n);
            qTotal = MultiplySquare(qTotal, q, n);
            double below = 0;
            for (int r0 = 1; r0 < n; r0++)
                for (int c0 = 0; c0 < r0; c0++) below = Math.Max(below, Math.Abs(a[r0, c0]));
            if (below <= 1e-12) break;
        }
        var values = new double[n];
        var order = new int[n];
        for (int i = 0; i < n; i++)
        {
            if (i < n - 1 && Math.Abs(a[i + 1, i]) > 1e-8)
            {
                values[i] = double.NaN; values[i + 1] = double.NaN; order[i] = i; order[i + 1] = i + 1;
                i++;
                continue;
            }
            values[i] = a[i, i];
            order[i] = i;
        }
        var sorted = Enumerable.Range(0, n).OrderByDescending(i => double.IsNaN(values[i]) ? double.NegativeInfinity : values[i]).ToArray();
        var sortedValues = new double[n];
        var vectors = new double[n, n];
        for (int j = 0; j < n; j++)
        {
            sortedValues[j] = values[sorted[j]];
            for (int r = 0; r < n; r++) vectors[r, j] = qTotal[r, sorted[j]];
        }
        return (sortedValues, vectors);
    }

    private static (double[,] Q, double[,] R) QrDecompose(double[,] a, int n)
    {
        var q = new double[n, n];
        var r = (double[,])a.Clone();
        for (int i = 0; i < n; i++) q[i, i] = 1;
        for (int k = 0; k < n - 1; k++)
        {
            double norm = 0;
            for (int i = k; i < n; i++) norm += r[i, k] * r[i, k];
            norm = Math.Sqrt(norm);
            if (norm <= 1e-15) continue;
            double sign = r[k, k] >= 0 ? 1 : -1;
            var v = new double[n];
            v[k] = r[k, k] + sign * norm;
            for (int i = k + 1; i < n; i++) v[i] = r[i, k];
            double vNorm = 0;
            for (int i = k; i < n; i++) vNorm += v[i] * v[i];
            if (vNorm <= 1e-30) continue;
            for (int c = k; c < n; c++)
            {
                double dot = 0;
                for (int i = k; i < n; i++) dot += v[i] * r[i, c];
                double factor = 2 * dot / vNorm;
                for (int i = k; i < n; i++) r[i, c] -= factor * v[i];
            }
            for (int row = 0; row < n; row++)
            {
                double dot = 0;
                for (int i = k; i < n; i++) dot += q[row, i] * v[i];
                double factor = 2 * dot / vNorm;
                for (int i = k; i < n; i++) q[row, i] -= factor * v[i];
            }
        }
        return (q, r);
    }

    private static double[,] MultiplySquare(double[,] a, double[,] b, int n)
    {
        var result = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int k = 0; k < n; k++)
            {
                double aik = a[i, k];
                if (aik == 0) continue;
                for (int j = 0; j < n; j++) result[i, j] += aik * b[k, j];
            }
        return result;
    }
}
