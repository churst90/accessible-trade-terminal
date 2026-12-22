using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineArrayLibraryTests
{
    [Fact]
    public void ArrayFunctionsHaveHandWorkedValues()
    {
        const string source = """
//@version=6
indicator("array")
a = array.new<float>(0)
array.push(a, 3.0)
array.push(a, 1.0)
array.push(a, 2.0)
array.insert(a, 1, 4.0)
plot(array.size(a), "size")
plot(array.get(a, 0), "first")
plot(array.last(a), "last")
array.set(a, 0, 5.0)
plot(array.first(a), "setfirst")
array.unshift(a, 0.0)
plot(array.shift(a), "shift")
array.push(a, 6.0)
plot(array.pop(a), "pop")
array.fill(a, 0, 0, 0)
plot(array.sum(a), "sum")
b = array.from(2.0, 4.0, 4.0, 8.0)
plot(array.avg(b), "avg")
plot(array.min(b), "min")
plot(array.max(b), "max")
plot(array.median(b), "median")
plot(array.mode(b), "mode")
plot(array.range(b), "range")
plot(array.stdev(b), "stdev")
plot(array.variance(b, false), "var")
plot(array.covariance(b, array.from(1.0, 2.0, 3.0, 4.0)), "cov")
plot(array.standardize(array.from(1.0, 2.0, 3.0)).get(2), "std")
plot(array.percentile_linear_interpolation(array.from(1.0, 2.0, 3.0, 4.0), 50), "pli")
plot(array.percentile_nearest_rank(array.from(1.0, 2.0, 3.0, 4.0), 50), "pnr")
plot(array.percentrank(array.from(1.0, 2.0, 3.0, 4.0), 2), "pr")
c = array.copy(b)
plot(array.get(c, 0), "copy")
array.reverse(c)
plot(array.get(c, 0), "rev")
plot(array.includes(b, 4.0) ? 1 : 0, "inc")
plot(array.indexof(b, 4.0), "idx")
plot(array.lastindexof(b, 4.0), "lidx")
plot(array.every(array.from(true, true)) ? 1 : 0, "every")
plot(array.some(array.from(false, true)) ? 1 : 0, "some")
array.sort(c)
plot(array.get(c, 0), "sorted")
si = array.sort_indices(b)
plot(array.get(si, 0), "sortidx")
plot(array.binary_search(c, 4.0), "bs")
plot(array.binary_search_leftmost(c, 4.0), "bsl")
plot(array.binary_search_rightmost(c, 4.0), "bsr")
plot(array.abs(array.from(-2.0, 3.0)).get(0), "abs")
d = array.concat(array.from(1.0), array.from(2.0))
plot(array.size(d), "concat")
plot(array.join(array.from("a", "b"), "-") == "a-b" ? 1 : 0, "join")
plot(array.get(array.slice(b, 1, 3), 0), "slice")
array.remove(d, 0)
plot(array.size(d), "removed")
array.clear(d)
plot(array.size(d), "cleared")
plot(array.size(array.new<bool>(2, false)), "newbool")
plot(array.size(array.new<int>(2, 1)), "newint")
plot(array.size(array.new<string>(2, "x")), "newstr")
plot(array.size(array.new<color>(2, color.red)), "newcolor")
plot(array.get(array.new_float(1, 1.0), 0), "newfloat")
plot(array.get(array.new_color(1, color.red), 0) == color.red ? 1 : 0, "newcolor2")
plot(array.get(array.new_bool(1, true), 0) ? 1 : 0, "newbool2")
plot(array.get(array.new_int(1, 7), 0), "newint2")
plot(array.get(array.new_string(1, "s"), 0) == "s" ? 1 : 0, "newstr2")
""";
        var runner = PineRuntimeTestSupport.Run(source, 1);
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal(4.0, PineRuntimeTestSupport.Plot(runner, "size")[0]);
        Assert.Equal(2.0, PineRuntimeTestSupport.Plot(runner, "last")[0]);
        Assert.Equal(5.0, PineRuntimeTestSupport.Plot(runner, "setfirst")[0]);
        Assert.Equal(0.0, PineRuntimeTestSupport.Plot(runner, "shift")[0]);
        Assert.Equal(6.0, PineRuntimeTestSupport.Plot(runner, "pop")[0]);
        Assert.Equal(12.0, PineRuntimeTestSupport.Plot(runner, "sum")[0]);
        Assert.Equal(4.5, PineRuntimeTestSupport.Plot(runner, "avg")[0]);
        Assert.Equal(4.0, PineRuntimeTestSupport.Plot(runner, "mode")[0]);
        Assert.Equal(Math.Sqrt(4.75), PineRuntimeTestSupport.Plot(runner, "stdev")[0], 9);
        Assert.Equal(Math.Sqrt(1.5), PineRuntimeTestSupport.Plot(runner, "std")[0], 9);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "inc")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "idx")[0]);
        Assert.Equal(2.0, PineRuntimeTestSupport.Plot(runner, "lidx")[0]);
        Assert.Equal(0.0, PineRuntimeTestSupport.Plot(runner, "sortidx")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "removed")[0]);
        Assert.Equal(0.0, PineRuntimeTestSupport.Plot(runner, "cleared")[0]);
    }

    [Fact]
    public void ArrayNaRulesAndSearchMissingReturnNaOrMinusOne()
    {
        const string source = """
//@version=6
indicator("array na")
a = array.from(1.0, na, 3.0)
plot(array.sum(a), "sum")
plot(array.avg(a), "avg")
plot(na(array.percentile_linear_interpolation(a, 50)) ? 1 : 0, "plina")
plot(array.percentile_nearest_rank(a, 50), "pnr")
plot(na(array.standardize(a).get(1)) ? 1 : 0, "stdna")
s = array.from(3.0, na, 1.0)
array.sort(s)
plot(na(array.get(s, 2)) ? 1 : 0, "sortna")
plot(array.binary_search(array.from(1.0, 2.0), 9.0), "missing")
plot(array.every(array.from(true)) ? 1 : 0, "everyna")
""";
        var runner = PineRuntimeTestSupport.Run(source, 1);
        Assert.Null(runner.Error);
        Assert.Equal(4.0, PineRuntimeTestSupport.Plot(runner, "sum")[0]);
        Assert.Equal(2.0, PineRuntimeTestSupport.Plot(runner, "avg")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "plina")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "stdna")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "sortna")[0]);
        Assert.Equal(-1.0, PineRuntimeTestSupport.Plot(runner, "missing")[0]);
    }

    [Fact]
    public void ArrayIndexOutOfRangeIsARuntimeError()
    {
        const string source = """
//@version=6
indicator("array error")
a = array.from(1.0, 2.0)
plot(array.get(a, 5), "x")
""";
        var runner = PineRuntimeTestSupport.Run(source, 1);
        Assert.NotNull(runner.Error);
        Assert.Equal(PineErrorCodes.ArrayIndexOutOfRange, runner.Error!.Code);
    }
}
