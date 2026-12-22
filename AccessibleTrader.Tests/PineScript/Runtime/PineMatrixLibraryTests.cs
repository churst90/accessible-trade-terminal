using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineMatrixLibraryTests
{
    [Fact]
    public void MatrixFunctionsHaveHandWorkedValuesAndCoverTheSurface()
    {
        const string source = """
//@version=6
indicator("matrix")
m = matrix.new<float>(2, 2, 0.0)
matrix.set(m, 0, 0, 2.0)
matrix.set(m, 0, 1, 4.0)
matrix.set(m, 1, 0, 6.0)
matrix.set(m, 1, 1, 8.0)
plot(matrix.rows(m), "rows")
plot(matrix.columns(m), "cols")
plot(matrix.elements_count(m), "count")
plot(matrix.get(m, 1, 0), "get")
plot(matrix.trace(m), "trace")
plot(matrix.det(m), "det")
plot(matrix.rank(matrix.new<float>(2, 2, 1.0)), "rankOnes")
plot(matrix.get(matrix.transpose(m), 0, 1), "transpose")
plot(matrix.get(matrix.inv(m), 0, 0), "inv00")
plot(matrix.get(matrix.pinv(m), 0, 0), "pinv00")
plot(matrix.get(matrix.pow(m, 2), 0, 0), "pow00")
plot(array.get(matrix.eigenvalues(matrix.copy(m)), 0), "eig0")
plot(matrix.get(matrix.eigenvectors(matrix.copy(m)), 0, 0), "evec")
plot(matrix.get(matrix.mult(m, m), 0, 0), "mult")
plot(matrix.get(matrix.mult(m, 2.0), 0, 0), "multScalar")
plot(matrix.get(matrix.sum(m, m), 0, 0), "sum")
plot(matrix.get(matrix.diff(m, 1.0), 0, 0), "diff")
plot(matrix.get(matrix.kron(m, matrix.new<float>(1, 1, 2.0)), 1, 1), "kron")
plot(matrix.get(matrix.submatrix(m, 0, 1, 0, 1), 0, 0), "submatrix")
plot(matrix.avg(m), "avg")
plot(matrix.min(m), "min")
plot(matrix.max(m), "max")
plot(matrix.median(m), "median")
plot(matrix.mode(m), "mode")
plot(matrix.is_square(m) ? 1 : 0, "square")
plot(matrix.is_symmetric(m) ? 1 : 0, "sym")
plot(matrix.is_diagonal(matrix.new<float>(2, 2, 0.0)) ? 1 : 0, "diag")
plot(matrix.is_antidiagonal(matrix.new<float>(2, 2, 0.0)) ? 1 : 0, "anti")
plot(matrix.is_binary(matrix.new<float>(2, 2, 1.0)) ? 1 : 0, "binary")
plot(matrix.is_zero(matrix.new<float>(2, 2, 0.0)) ? 1 : 0, "zero")
plot(matrix.is_identity(matrix.new<float>(2, 2, 0.0)) ? 1 : 0, "identityFalse")
plot(matrix.is_triangular(m) ? 1 : 0, "tri")
plot(matrix.is_stochastic(matrix.new<float>(1, 2, 0.5)) ? 1 : 0, "stoch")
plot(matrix.is_antisymmetric(matrix.new<float>(2, 2, 0.0)) ? 1 : 0, "antiSym")
r = matrix.copy(m)
plot(matrix.get(r, 0, 0), "copy")
matrix.swap_rows(r, 0, 1)
plot(matrix.get(r, 0, 0), "swapRows")
matrix.swap_columns(r, 0, 1)
plot(matrix.get(r, 0, 0), "swapCols")
matrix.reverse(r)
plot(matrix.get(r, 0, 0), "reverse")
matrix.sort(r, 0, order.ascending)
matrix.sort(r, 0, order.descending)
matrix.reshape(r, 4, 1)
plot(matrix.rows(r), "reshape")
rows = matrix.row(m, 0)
cols = matrix.col(m, 0)
plot(array.get(rows, 0), "row")
plot(array.get(cols, 0), "col")
matrix.add_row(r, 4, array.from(1.0))
matrix.add_col(r, 1, array.from(1.0, 1.0, 1.0, 1.0, 1.0))
matrix.fill(r, 3.0, 0, 1, 0, 1)
matrix.remove_row(r, 0)
matrix.remove_col(r, 0)
plot(matrix.rows(r), "rowsAfter")
matrix.concat(r, matrix.new<float>(1, r.columns(), 2.0))
plot(matrix.rows(r), "concatRows")
""";
        var runner = PineRuntimeTestSupport.Run(source, 1);
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal(2.0, PineRuntimeTestSupport.Plot(runner, "rows")[0]);
        Assert.Equal(2.0, PineRuntimeTestSupport.Plot(runner, "cols")[0]);
        Assert.Equal(4.0, PineRuntimeTestSupport.Plot(runner, "count")[0]);
        Assert.Equal(6.0, PineRuntimeTestSupport.Plot(runner, "get")[0]);
        Assert.Equal(10.0, PineRuntimeTestSupport.Plot(runner, "trace")[0]);
        Assert.Equal(-8.0, PineRuntimeTestSupport.Plot(runner, "det")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "rankOnes")[0]);
        Assert.Equal(6.0, PineRuntimeTestSupport.Plot(runner, "transpose")[0]);
        Assert.Equal(-1.0, PineRuntimeTestSupport.Plot(runner, "inv00")[0], 9);
        Assert.Equal(-1.0, PineRuntimeTestSupport.Plot(runner, "pinv00")[0], 9);
        Assert.Equal(5.0 + Math.Sqrt(33.0), PineRuntimeTestSupport.Plot(runner, "eig0")[0], 9);
        Assert.Equal(28.0, PineRuntimeTestSupport.Plot(runner, "pow00")[0]);
    }

    [Fact]
    public void SingularInverseIsASpokenRuntimeErrorAndSizeNegativeIsRejected()
    {
        const string singular = """
//@version=6
indicator("singular")
m = matrix.new<float>(2, 2, 1.0)
plot(matrix.get(matrix.inv(m), 0, 0), "x")
""";
        var runner = PineRuntimeTestSupport.Run(singular, 1);
        Assert.NotNull(runner.Error);
        Assert.Equal(PineErrorCodes.MatrixSingular, runner.Error!.Code);
        Assert.Contains("cannot be inverted", runner.Error.Message);
        Assert.DoesNotContain("matrix.inv", runner.Error.Message);

        const string negative = """
//@version=6
indicator("negative")
m = matrix.new<float>(-1, 2, 0.0)
plot(matrix.rows(m), "x")
""";
        var runner2 = PineRuntimeTestSupport.Run(negative, 1);
        Assert.NotNull(runner2.Error);
        Assert.Equal(PineErrorCodes.MatrixSizeNegative, runner2.Error!.Code);
    }
}
