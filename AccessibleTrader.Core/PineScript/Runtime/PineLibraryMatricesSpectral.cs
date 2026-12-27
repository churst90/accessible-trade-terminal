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
            {
                PineRunContext.CheckWork();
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
                if (Math.Abs(a[r, c] - a[c, r]) > 10 * n * n * CommonsEpsilon * Math.Max(Math.Abs(a[r, c]), Math.Abs(a[c, r])))
                {
                    symmetric = false; break;
                }
        if (symmetric) return SymmetricEigen(a, n);
        return GeneralEigen(a, n);
    }

    // TradingView's eigenvectors for a symmetric matrix carry the signs of Apache Commons Math 3's
    // EigenDecomposition (the m1 probe matched on all 60 bars), so this follows that algorithm: a Householder
    // reduction to tridiagonal form from the top-left, then implicit QL, then a descending sort.
    // Ported from Apache Commons Math 3 (TriDiagonalTransformer and EigenDecomposition.findEigenVectors),
    // Copyright The Apache Software Foundation, Apache License 2.0.
    private const double CommonsEpsilon = 1.1102230246251565e-16; // 2^-53, Commons Math's Precision.EPSILON

    private static (double[] Values, double[,] Vectors) SymmetricEigen(double[,] source, int n)
    {
        if (n == 0) return (Array.Empty<double>(), new double[0, 0]);
        var (main, secondary, z) = Tridiagonalize(source, n);
        var real = (double[])main.Clone();
        var e = new double[n];
        for (int i = 0; i < n - 1; i++) e[i] = secondary[i];
        double largest = 0;
        for (int i = 0; i < n; i++) largest = Math.Max(largest, Math.Max(Math.Abs(real[i]), Math.Abs(e[i])));
        if (largest != 0)
        {
            for (int i = 0; i < n; i++)
            {
                if (Math.Abs(real[i]) <= CommonsEpsilon * largest) real[i] = 0;
                if (Math.Abs(e[i]) <= CommonsEpsilon * largest) e[i] = 0;
            }
        }
        for (int j = 0; j < n; j++)
        {
            int iterations = 0;
            int m;
            do
            {
                for (m = j; m < n - 1; m++)
                {
                    double delta = Math.Abs(real[m]) + Math.Abs(real[m + 1]);
                    if (Math.Abs(e[m]) + delta == delta) break;
                }
                if (m == j) continue;
                if (iterations++ == 30)
                    throw new PineRuntimeException(PineErrorCodes.ScriptError, "The eigenvalues did not converge");
                double q = (real[j + 1] - real[j]) / (2 * e[j]);
                double t = Math.Sqrt(1 + q * q);
                q = real[m] - real[j] + e[j] / (q < 0 ? q - t : q + t);
                double u = 0, s = 1, c = 1;
                int i;
                for (i = m - 1; i >= j; i--)
                {
                    double p = s * e[i];
                    double h = c * e[i];
                    if (Math.Abs(p) >= Math.Abs(q))
                    {
                        c = q / p;
                        t = Math.Sqrt(c * c + 1);
                        e[i + 1] = p * t;
                        s = 1 / t;
                        c *= s;
                    }
                    else
                    {
                        s = p / q;
                        t = Math.Sqrt(s * s + 1);
                        e[i + 1] = q * t;
                        c = 1 / t;
                        s *= c;
                    }
                    if (e[i + 1] == 0)
                    {
                        real[i + 1] -= u;
                        e[m] = 0;
                        break;
                    }
                    q = real[i + 1] - u;
                    t = (real[i] - q) * s + 2 * c * h;
                    u = s * t;
                    real[i + 1] = q + u;
                    q = c * t - h;
                    for (int row = 0; row < n; row++)
                    {
                        p = z[row, i + 1];
                        z[row, i + 1] = s * z[row, i] + c * p;
                        z[row, i] = c * z[row, i] - s * p;
                    }
                }
                if (t == 0 && i >= j) continue;
                real[j] -= u;
                e[j] = q;
                e[m] = 0;
            } while (m != j);
        }
        for (int i = 0; i < n; i++)
        {
            int k = i;
            double p = real[i];
            for (int j = i + 1; j < n; j++)
                if (real[j] > p) { k = j; p = real[j]; }
            if (k == i) continue;
            real[k] = real[i];
            real[i] = p;
            for (int row = 0; row < n; row++) (z[row, i], z[row, k]) = (z[row, k], z[row, i]);
        }
        double largestValue = 0;
        for (int i = 0; i < n; i++) largestValue = Math.Max(largestValue, Math.Abs(real[i]));
        if (largestValue != 0)
            for (int i = 0; i < n; i++)
                if (Math.Abs(real[i]) < CommonsEpsilon * largestValue) real[i] = 0;
        return (real, z);
    }

    // Returns the tridiagonal's main and secondary diagonals and Q, with source = Q T Q^T.
    private static (double[] Main, double[] Secondary, double[,] Q) Tridiagonalize(double[,] source, int n)
    {
        var h = (double[,])source.Clone();
        var main = new double[n];
        var secondary = new double[Math.Max(0, n - 1)];
        var z = new double[n];
        for (int k = 0; k < n - 1; k++)
        {
            main[k] = h[k, k];
            double normSquared = 0;
            for (int j = k + 1; j < n; j++) normSquared += h[k, j] * h[k, j];
            double a = h[k, k + 1] > 0 ? -Math.Sqrt(normSquared) : Math.Sqrt(normSquared);
            secondary[k] = a;
            if (a == 0) continue;
            h[k, k + 1] -= a;
            double beta = -1 / (a * h[k, k + 1]);
            Array.Clear(z, k + 1, n - k - 1);
            for (int i = k + 1; i < n; i++)
            {
                double hKI = h[k, i];
                double zI = h[i, i] * hKI;
                for (int j = i + 1; j < n; j++)
                {
                    zI += h[i, j] * h[k, j];
                    z[j] += h[i, j] * hKI;
                }
                z[i] = beta * (z[i] + zI);
            }
            double gamma = 0;
            for (int i = k + 1; i < n; i++) gamma += z[i] * h[k, i];
            gamma *= beta / 2;
            for (int i = k + 1; i < n; i++) z[i] -= gamma * h[k, i];
            for (int i = k + 1; i < n; i++)
                for (int j = i; j < n; j++)
                    h[i, j] -= h[k, i] * z[j] + z[i] * h[k, j];
        }
        main[n - 1] = h[n - 1, n - 1];
        var qt = new double[n, n];
        for (int k = n - 1; k >= 1; k--)
        {
            qt[k, k] = 1;
            if (h[k - 1, k] == 0) continue;
            double inverse = 1 / (secondary[k - 1] * h[k - 1, k]);
            double beta = 1 / secondary[k - 1];
            qt[k, k] = 1 + beta * h[k - 1, k];
            for (int i = k + 1; i < n; i++) qt[k, i] = beta * h[k - 1, i];
            for (int j = k + 1; j < n; j++)
            {
                beta = 0;
                for (int i = k + 1; i < n; i++) beta += qt[j, i] * h[k - 1, i];
                beta *= inverse;
                qt[j, k] = beta * h[k - 1, k];
                for (int i = k + 1; i < n; i++) qt[j, i] += beta * h[k - 1, i];
            }
        }
        qt[0, 0] = 1;
        var q = new double[n, n];
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++) q[r, c] = qt[c, r];
        return (main, secondary, q);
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
            PineRunContext.CheckWork();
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
