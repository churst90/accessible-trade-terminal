using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineRuntimeErrorTests
{
    private static PineRunner Run(string source, int bars = 1, PineRuntimeOptions? options = null)
    {
        var runner = PineRuntimeTestSupport.CreateRunner(source, options);
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(bars));
        return runner;
    }

    private static PineRuntimeError AssertError(PineRunner runner, string code, string message,
        int barIndex, int line)
    {
        Assert.NotNull(runner.Error);
        var error = runner.Error!;
        Assert.Equal(code, error.Code);
        Assert.Equal(message, error.Message);
        Assert.Equal(barIndex, error.BarIndex);
        Assert.Equal(line, error.Line);
        Assert.True(error.Column > 0, $"column was {error.Column}");
        return error;
    }

    [Fact]
    public void ArrayIndexOutOfRange()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\na = array.from(1.0, 2.0, 3.0)\nx = array.get(a, 5)\nplot(x, \"x\")");
        AssertError(runner, PineErrorCodes.ArrayIndexOutOfRange,
            "Index 5 is out of range for an array of 3 items, on bar 0.", 0, 4);
    }

    [Fact]
    public void ArrayIndexNa()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\na = array.from(1.0)\nint idx = na\nx = array.get(a, idx)\nplot(x, \"x\")");
        AssertError(runner, PineErrorCodes.ArrayIndexNa,
            "The array index is na, on bar 0.", 0, 5);
    }

    [Fact]
    public void MatrixIndexOutOfRange()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\nm = matrix.new<float>(2, 2, 0)\nx = m.get(2, 0)\nplot(x, \"x\")");
        AssertError(runner, PineErrorCodes.MatrixIndexOutOfRange,
            "Matrix row index 2 is out of range for a matrix of 2 rows, on bar 0.", 0, 4);
    }

    [Fact]
    public void CollectionTooLarge()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\na = array.new<float>()\narray.push(a, 1.0)\narray.push(a, 2.0)\narray.push(a, 3.0)",
            options: new PineRuntimeOptions { MaxCollectionElements = 2 });
        AssertError(runner, PineErrorCodes.CollectionTooLarge,
            "The array would hold more than 2 items, on bar 0.", 0, 6);
    }

    [Fact]
    public void HistoryTooDeep()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\nplot(close[6], \"h\")", bars: 10,
            options: new PineRuntimeOptions { MaxHistory = 5 });
        AssertError(runner, PineErrorCodes.HistoryTooDeep,
            "History of 6 bars back is more than the limit of 5, on bar 6.", 6, 3);
    }

    [Fact]
    public void RuntimeErrorUsesTheScriptMessageWithTheBar()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\nplot(close, \"c\")\nruntime.error(\"Stop now\")");
        AssertError(runner, PineErrorCodes.ScriptError, "Stop now, on bar 0.", 0, 4);
    }

    [Fact]
    public void StepBudget()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\nint n = 0\nfor i = 0 to 10\n    n += 1\nplot(n, \"n\")",
            options: new PineRuntimeOptions { MaxStepsPerBar = 5 });
        AssertError(runner, PineErrorCodes.StepBudget,
            "The script ran more than 5 steps on one bar, on bar 0.", 0, 4);
    }

    [Fact]
    public void HistoryTimeBudget()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\nplot(close, \"c\")",
            options: new PineRuntimeOptions { HistoryTimeBudget = TimeSpan.Zero });
        AssertError(runner, PineErrorCodes.TimeBudget,
            "The history run took more than 0 milliseconds, on bar 0.", 0, 1);
    }

    [Fact]
    public void UpdateTimeBudget()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\nplot(close, \"c\")",
            new PineRuntimeOptions { UpdateTimeBudget = TimeSpan.Zero });
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(2));
        Assert.Null(runner.Error);
        runner.UpdateForming(PineRuntimeTestSupport.MakeBars(3)[2]);
        AssertError(runner, PineErrorCodes.TimeBudget,
            "The update took more than 0 milliseconds, on bar 2.", 2, 1);
    }

    [Fact]
    public void Cancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var runner = Run(
            "//@version=6\nindicator(\"t\")\nplot(close, \"c\")", bars: 2,
            options: new PineRuntimeOptions { CancellationToken = cts.Token });
        AssertError(runner, PineErrorCodes.Cancelled, "The script was cancelled, on bar 0.", 0, 1);
    }

    [Fact]
    public void ReadingFieldOnNaObject()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\ntype P\n    float price = 0\nP p = na\nx = p.price");
        AssertError(runner, PineErrorCodes.NaObjectField,
            "Reading the field price on an object that is na, on bar 0.", 0, 6);
    }

    [Fact]
    public void NaCollection()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\narray<float> a = na\nx = array.get(a, 0)");
        AssertError(runner, PineErrorCodes.NaCollection,
            "The array is na or this value is not an array, on bar 0.", 0, 4);
    }

    [Fact]
    public void MatrixSizeNegative()
    {
        var runner = Run(
            "//@version=6\nindicator(\"t\")\nm = matrix.new<float>(-1, 1, 0)");
        AssertError(runner, PineErrorCodes.MatrixSizeNegative,
            "A matrix size cannot be negative, on bar 0.", 0, 3);
    }

    [Fact]
    public void RunnerStopsAfterTheErrorAndKeepsEarlierPlots()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\nplot(close, \"c\")\nif bar_index == 1\n    runtime.error(\"boom\")");
        var bars = PineRuntimeTestSupport.MakeBars(5);
        runner.RunHistory(bars);
        Assert.NotNull(runner.Error);
        Assert.Equal(1, runner.Error!.BarIndex);
        Assert.Equal(5, runner.Error.Line);
        var plot = PineRuntimeTestSupport.Plot(runner, "c");
        Assert.Equal(2, plot.Count);
        Assert.Equal(bars[0].Close, plot[0]);
        Assert.Equal(bars[1].Close, plot[1]);

        runner.UpdateForming(bars[1]);
        runner.CloseBar(bars[2]);
        Assert.Equal(1, runner.Error.BarIndex);
        Assert.Equal(2, PineRuntimeTestSupport.Plot(runner, "c").Count);
    }
}
