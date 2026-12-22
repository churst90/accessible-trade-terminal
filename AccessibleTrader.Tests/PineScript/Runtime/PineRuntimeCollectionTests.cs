using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineRuntimeCollectionTests
{
    private static PineRunner Run(string body, int bars = 4, PineRuntimeOptions? options = null,
        IReadOnlyList<PineBar>? barList = null) =>
        PineRuntimeTestSupport.Run("//@version=6\nindicator(\"t\")\n" + body, bars, options, barList);

    [Fact]
    public void EnumValuesCompareHaveHistoryVarTostringTitleAndInputDefault()
    {
        var runner = Run(
            "enum Dir\n    up = \"Going up\"\n    flat\nd = bar_index % 2 == 0 ? Dir.up : Dir.flat\n" +
            "plot(d == Dir.up ? 1 : 0, \"eq\")\n" +
            "plot(str.tostring(d) == \"Going up\" ? 1 : 0, \"title\")\n" +
            "plot(str.tostring(d) == \"flat\" ? 1 : 0, \"name\")\n" +
            "plot(d[1] == Dir.up ? 1 : 0, \"hist\")\n" +
            "var Dir last = Dir.flat\nif d == Dir.up\n    last := Dir.up\nplot(last == Dir.up ? 1 : 0, \"var\")\n" +
            "e = input.enum(Dir.flat)\nplot(e == Dir.flat ? 1 : 0, \"input\")");
        Assert.Equal(new[] { 1.0, 0.0, 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "eq"));
        Assert.Equal(new[] { 1.0, 0.0, 1.0, 0.0 }, PineRuntimeTestSupport.Plot(runner, "title"));
        Assert.Equal(new[] { 0.0, 1.0, 0.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "name"));
        Assert.Equal(new[] { 0.0, 1.0, 0.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "hist"));
        Assert.Equal(new[] { 1.0, 1.0, 1.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "var"));
        Assert.Equal(new[] { 1.0, 1.0, 1.0, 1.0 }, PineRuntimeTestSupport.Plot(runner, "input"));
    }

    [Fact]
    public void UserMethodMutatesObjectAndWorksAsPlainFunction()
    {
        var runner = Run(
            "type Counter\n    int v = 0\nmethod bump(Counter this, int n) =>\n    this.v += n\n    this.v\n" +
            "var c = Counter.new()\na = c.bump(2)\nb = bump(c, 3)\nplot(a, \"a\")\nplot(b, \"b\")", 2);
        Assert.Equal(new[] { 2.0, 7.0 }, PineRuntimeTestSupport.Plot(runner, "a"));
        Assert.Equal(new[] { 5.0, 10.0 }, PineRuntimeTestSupport.Plot(runner, "b"));
    }

    [Fact]
    public void UserMethodWorksOnFloatAndArrayReceivers()
    {
        var runner = Run(
            "method sm(float x, int n) =>\n    ta.sma(x, n)\n" +
            "method total(array<float> a) =>\n    float s = 0\n    for x in a\n        s += x\n    s\n" +
            "plot(close.sm(2), \"sma\")\nplot(array.from(1.0, 2.0, bar_index).total(), \"tot\")",
            3, barList: PineRuntimeTestSupport.MakeBars(3, i => 10 + i));
        Assert.True(double.IsNaN(PineRuntimeTestSupport.Plot(runner, "sma")[0]));
        Assert.Equal(new[] { 10.5, 11.5 }, PineRuntimeTestSupport.Plot(runner, "sma").Skip(1).ToArray());
        Assert.Equal(new[] { 3.0, 4.0, 5.0 }, PineRuntimeTestSupport.Plot(runner, "tot"));
    }

    [Fact]
    public void MethodTaStateIsSeparatePerWrittenCallSite()
    {
        var runner = Run(
            "method sm(float x, int n) =>\n    ta.sma(x, n)\n" +
            "a = close.sm(2)\nb = (close * 2).sm(2)\nplot(a, \"a\")\nplot(b, \"b\")",
            4, barList: PineRuntimeTestSupport.MakeBars(4, i => 10 + i));
        var a = PineRuntimeTestSupport.Plot(runner, "a").ToArray();
        var b = PineRuntimeTestSupport.Plot(runner, "b").ToArray();
        Assert.True(double.IsNaN(a[0]) && double.IsNaN(b[0]));
        for (int i = 1; i < a.Length; i++)
            Assert.True(Math.Abs(b[i] - 2 * a[i]) < 1e-9, $"bar {i}: a={a[i]} b={b[i]}");
    }

    [Fact]
    public void MapKeepsInsertionOrderAndRePutKeepsPlace()
    {
        var runner = Run(
            "m = map.new<int, int>()\nm.put(3, 1)\nm.put(1, 2)\nm.put(2, 3)\n" +
            "prev = m.put(1, 9)\nkeys = m.keys()\nvals = m.values()\n" +
            "plot(keys.get(0), \"k0\")\nplot(keys.get(1), \"k1\")\nplot(prev, \"prev\")\n" +
            "plot(vals.get(0), \"v0\")\nplot(m.size(), \"size\")", 1);
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "k0"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "k1"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "prev"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "v0"));
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "size"));
    }

    [Fact]
    public void MapFloatAndIntKeysAreOneKeyAndMissingIsNa()
    {
        var runner = Run(
            "m = map.new<float, int>()\nm.put(1, 5)\nplot(m.get(1.0), \"v\")\nplot(m.contains(1.0) ? 1 : 0, \"c\")\n" +
            "plot(m.get(2.0), \"miss\")\nplot(m.remove(1.0), \"rem\")\nplot(m.size(), \"size\")", 1);
        Assert.Equal(new[] { 5.0 }, PineRuntimeTestSupport.Plot(runner, "v"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "c"));
        Assert.True(double.IsNaN(PineRuntimeTestSupport.Plot(runner, "miss")[0]));
        Assert.Equal(new[] { 5.0 }, PineRuntimeTestSupport.Plot(runner, "rem"));
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "size"));
    }

    [Fact]
    public void MapReferenceIsSharedWithoutCopy()
    {
        var runner = Run(
            "m = map.new<int, int>()\nm.put(1, 5)\nalias = m\nalias.put(1, 9)\n" +
            "c = m.copy()\nc.put(1, 7)\nc.put(2, 8)\n" +
            "plot(m.get(1), \"m\")\nplot(c.get(1), \"c1\")\nplot(c.size(), \"cs\")\nplot(m.size(), \"ms\")", 1);
        Assert.Equal(new[] { 9.0 }, PineRuntimeTestSupport.Plot(runner, "m"));
        Assert.Equal(new[] { 7.0 }, PineRuntimeTestSupport.Plot(runner, "c1"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "cs"));
        Assert.Equal(new[] { 1.0 }, PineRuntimeTestSupport.Plot(runner, "ms"));
    }

    [Fact]
    public void MapClearAndPutAllWork()
    {
        var runner = Run(
            "a = map.new<int, int>()\na.put(1, 10)\nb = map.new<int, int>()\nb.put_all(a)\na.clear()\n" +
            "b.put_all(a)\nplot(a.size(), \"as\")\nplot(b.get(1), \"bv\")", 1);
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "as"));
        Assert.Equal(new[] { 10.0 }, PineRuntimeTestSupport.Plot(runner, "bv"));
    }

    [Fact]
    public void MapClearAndPutAllWorkAsFunctions()
    {
        var runner = Run(
            "a = map.new<int, int>()\nmap.put(a, 1, 10)\nmap.put(a, 2, 20)\nb = map.new<int, int>()\nmap.put(b, 2, 5)\n" +
            "map.put_all(b, a)\nmap.clear(a)\nplot(map.size(a), \"as\")\nplot(map.size(b), \"bs\")\nplot(map.get(b, 2), \"b2\")", 1);
        Assert.Equal(new[] { 0.0 }, PineRuntimeTestSupport.Plot(runner, "as"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "bs"));
        Assert.Equal(new[] { 20.0 }, PineRuntimeTestSupport.Plot(runner, "b2"));
    }

    [Fact]
    public void MaxBarsBackChangesNoValue()
    {
        var runner = Run("max_bars_back(close, 500)\nplot(close[2], \"c\")", 4);
        Assert.Null(runner.Error);
        Assert.Empty(runner.Unsupported);
        var plain = Run("plot(close[2], \"c\")", 4);
        Assert.Equal(PineRuntimeTestSupport.Plot(plain, "c"), PineRuntimeTestSupport.Plot(runner, "c"));
        Assert.Equal(2, PineRuntimeTestSupport.Plot(runner, "c").Count(v => !double.IsNaN(v)));
    }

    [Fact]
    public void MatrixSeededFunctionsWork()
    {
        var runner = Run(
            "m = matrix.new<float>(2, 2, 0)\nm.set(1, 1, 7)\n" +
            "plot(m.get(1, 1), \"get\")\nplot(m.rows(), \"rows\")\nplot(m.columns(), \"cols\")\n" +
            "plot(m.elements_count(), \"count\")\n" +
            "m.add_row(0, array.from(1.0, 2.0))\nplot(m.rows(), \"rows2\")\n" +
            "m.add_col(0, array.from(3.0, 4.0, 5.0))\nplot(m.columns(), \"cols2\")\n" +
            "plot(m.get(1, 0), \"col\")\n" +
            "r = m.row(0)\nplot(r.get(0), \"r0\")\n" +
            "mc = m.copy()\nmc.set(0, 0, 99)\nplot(m.get(0, 0), \"orig\")\n" +
            "m.remove_row(0)\nplot(m.rows(), \"rows3\")\n" +
            "m.remove_col(0)\nplot(m.columns(), \"cols3\")\n" +
            "m.fill(8.0)\nplot(m.get(0, 0), \"fill\")", 1);
        Assert.Equal(new[] { 7.0 }, PineRuntimeTestSupport.Plot(runner, "get"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "rows"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "cols"));
        Assert.Equal(new[] { 4.0 }, PineRuntimeTestSupport.Plot(runner, "count"));
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "rows2"));
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "cols2"));
        Assert.Equal(new[] { 4.0 }, PineRuntimeTestSupport.Plot(runner, "col"));
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "r0"));
        Assert.Equal(new[] { 3.0 }, PineRuntimeTestSupport.Plot(runner, "orig"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "rows3"));
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "cols3"));
        Assert.Equal(new[] { 8.0 }, PineRuntimeTestSupport.Plot(runner, "fill"));
    }

    [Fact]
    public void MatrixColReturnsColumnArrays()
    {
        var runner = Run(
            "m = matrix.new<float>(2, 2, 0)\nm.set(0, 1, 4)\nm.set(1, 1, 5)\n" +
            "c = m.col(1)\nplot(c.size(), \"size\")\nplot(c.get(1), \"v\")", 1);
        Assert.Equal(new[] { 2.0 }, PineRuntimeTestSupport.Plot(runner, "size"));
        Assert.Equal(new[] { 5.0 }, PineRuntimeTestSupport.Plot(runner, "v"));
    }

    [Fact]
    public void MatrixOutOfRangeIndexesAreRuntimeErrors()
    {
        foreach (string body in new[]
                 {
                     "m = matrix.new<float>(2, 2, 0)\nplot(m.get(2, 0), \"x\")",
                     "m = matrix.new<float>(2, 2, 0)\nm.set(0, -1, 1.0)",
                     "m = matrix.new<float>(2, 2, 0)\nm.remove_row(5)",
                     "m = matrix.new<float>(2, 2, 0)\nm.remove_col(5)",
                     "m = matrix.new<float>(2, 2, 0)\nm.add_row(5, array.from(1.0, 2.0))",
                 })
        {
            var runner = Run(body, 1);
            Assert.NotNull(runner.Error);
            Assert.Equal(PineErrorCodes.MatrixIndexOutOfRange, runner.Error!.Code);
        }
    }
}
