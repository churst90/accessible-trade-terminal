using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryCollectionRollbackTests
{
    private static PineRunner RunForming(string body, double lastClose)
    {
        string source = "//@version=6\nindicator(\"rollback\")\n" + body;
        var bars = new List<PineBar>
        {
            new(1_700_000_000_000, 10, 11, 9, 1, 1),
            new(1_700_000_240_000, 10, 11, 9, 2, 1),
        };
        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(bars);
        Assert.Null(runner.Error);
        var forming = new PineBar(1_700_000_480_000, 10, 11, 9, lastClose, 1);
        runner.UpdateForming(forming);
        runner.UpdateForming(forming with { Close = lastClose + 1 });
        Assert.Null(runner.Error);
        return runner;
    }

    [Fact]
    public void ArrayPushAndSetRollBackOnFormingUpdates()
    {
        var push = RunForming("var a = array.new<float>(0)\narray.push(a, close)\nplot(array.size(a), \"v\")", 5);
        Assert.Equal(3.0, PineRuntimeTestSupport.Plot(push, "v").Last());
        var set = RunForming("var a = array.from(0.0)\narray.set(a, 0, close)\nplot(array.get(a, 0), \"v\")", 5);
        Assert.Equal(6.0, PineRuntimeTestSupport.Plot(set, "v").Last());
    }

    [Fact]
    public void ArraySortAndRemoveRollBackOnFormingUpdates()
    {
        var sort = RunForming("var a = array.from(3.0, 1.0, 2.0)\nif barstate.isrealtime\n    array.set(a, 0, close)\n    array.sort(a)\nplot(array.get(a, 0), \"v\")", 4);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(sort, "v").Last());
        var remove = RunForming("var a = array.from(1.0, 2.0, 3.0)\narray.remove(a, 0)\nplot(array.size(a), \"v\")", 5);
        Assert.Equal(0.0, PineRuntimeTestSupport.Plot(remove, "v").Last());
    }

    [Fact]
    public void MatrixSetAndAddRowRollBackOnFormingUpdates()
    {
        var set = RunForming("var m = matrix.new<float>(1, 1, 0.0)\nmatrix.set(m, 0, 0, close)\nplot(matrix.get(m, 0, 0), \"v\")", 5);
        Assert.Equal(6.0, PineRuntimeTestSupport.Plot(set, "v").Last());
        var add = RunForming("var m = matrix.new<float>(0, 1, 0.0)\nmatrix.add_row(m, m.rows(), array.from(close))\nplot(matrix.rows(m), \"v\")", 5);
        Assert.Equal(3.0, PineRuntimeTestSupport.Plot(add, "v").Last());
    }
}
