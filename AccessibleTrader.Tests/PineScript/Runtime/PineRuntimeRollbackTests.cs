using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineRuntimeRollbackTests
{
    private static void AssertSamePlots(PineRunner expected, PineRunner actual, string label)
    {
        Assert.Equal(expected.Plots.Count, actual.Plots.Count);
        for (int p = 0; p < expected.Plots.Count; p++)
        {
            var left = expected.Plots[p];
            var right = actual.Plots[p];
            Assert.Equal(left.Title, right.Title);
            Assert.Equal(left.Values.Count, right.Values.Count);
            for (int i = 0; i < left.Values.Count; i++)
            {
                double a = left.Values[i];
                double b = right.Values[i];
                if (double.IsNaN(a) || double.IsNaN(b))
                {
                    Assert.True(double.IsNaN(a) && double.IsNaN(b),
                        $"{label} plot {left.Title} bar {i}: {a} vs {b}");
                    continue;
                }
                double tolerance = 1e-9 * Math.Max(1.0, Math.Abs(a));
                Assert.True(Math.Abs(a - b) <= tolerance,
                    $"{label} plot {left.Title} bar {i}: {a} vs {b}");
            }
        }
    }

    private static void CheckRollback(string source, string label, int historyBars, int updates)
    {
        var random = new Random(4242);
        var history = PineRuntimeTestSupport.MakeBars(historyBars);
        var finalBar = new PineBar(history[^1].Time + 240_000L, 150, 155, 145, 152, 2000);

        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(history);
        for (int i = 0; i < updates; i++)
        {
            double close = 140 + random.NextDouble() * 20;
            runner.UpdateForming(new PineBar(finalBar.Time, close, close + 2, close - 2, close, 900 + i));
        }
        runner.CloseBar(finalBar);

        var reference = PineRuntimeTestSupport.CreateRunner(source);
        reference.RunHistory(history.Concat(new[] { finalBar }).ToList());

        AssertSamePlots(reference, runner, label);
    }

    public static IEnumerable<object[]> ProbeNames() =>
        Directory.GetFiles(PineRuntimeProbeTests.ProbesDir(), "*.pine")
            .Where(f => !File.ReadAllText(f).Contains("varip", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    [Theory]
    [MemberData(nameof(ProbeNames))]
    public void ProbeScriptRollbackMatchesHistoryRun(string name)
    {
        string source = File.ReadAllText(Path.Combine(PineRuntimeProbeTests.ProbesDir(), name + ".pine"));
        CheckRollback(source, name, 8, 5);
    }

    [Fact]
    public void StatefulBuiltinsAndVarRollbackMatchesHistoryRun()
    {
        string source = @"//@version=6
indicator(""rollback"")
var c = 0
c += 1
e = ta.ema(close, 3)
r = ta.rma(close, 4)
s = ta.sma(close, 3)
h = ta.highest(close, 3)
ch = ta.change(close)
x = ta.crossover(close, 150) ? 1 : 0
plot(c, ""c"")
plot(e, ""e"")
plot(r, ""r"")
plot(s, ""s"")
plot(h, ""h"")
plot(ch, ""ch"")
plot(x, ""x"")
plot(close, ""p"")";
        CheckRollback(source, "state", 10, 7);
    }

    private static void CheckMultiBarRollback(string source, string label, int historyBars, int newBars,
        int updatesPerBar)
    {
        var random = new Random(7373);
        var history = PineRuntimeTestSupport.MakeBars(historyBars);
        var appended = PineRuntimeTestSupport.MakeBars(historyBars + newBars)
            .Skip(historyBars).ToList();

        var runner = PineRuntimeTestSupport.CreateRunner(source);
        runner.RunHistory(history);
        long time = history[^1].Time + 240_000L;
        foreach (var confirmed in appended)
        {
            var confirmedBar = new PineBar(time, confirmed.Open, confirmed.High, confirmed.Low,
                confirmed.Close, confirmed.Volume);
            for (int i = 0; i < updatesPerBar; i++)
            {
                double close = 140 + random.NextDouble() * 20;
                runner.UpdateForming(new PineBar(time, close, close + 2, close - 2, close, 900 + i));
            }
            runner.CloseBar(confirmedBar);
            time += 240_000L;
        }

        var reference = PineRuntimeTestSupport.CreateRunner(source);
        reference.RunHistory(history.Concat(appended).ToList());
        AssertSamePlots(reference, runner, label);
    }

    [Fact]
    public void FormingUpdatesOverSeveralBarsMatchPlainHistoryRun()
    {
        string source = @"//@version=6
indicator(""multi"")
var acc = 0.0
acc := acc + close
var arr = array.new<float>()
array.push(arr, close)
if array.size(arr) > 3
    array.shift(arr)
e = ta.ema(close, 3)
s = ta.sma(close, 4)
ch = ta.change(close)
plot(acc, ""acc"")
plot(array.size(arr), ""n"")
plot(array.get(arr, 0), ""first"")
plot(e, ""e"")
plot(s, ""s"")
plot(ch, ""ch"")";
        CheckMultiBarRollback(source, "multi", historyBars: 5, newBars: 3, updatesPerBar: 5);
    }

    [Fact]
    public void FormingUpdateRollsBackVarArrayPush()
    {
        CheckRollback(
            "//@version=6\nindicator(\"t\")\nvar a = array.new<float>()\narray.push(a, close)\nplot(array.size(a), \"n\")\nplot(array.get(a, 0), \"f\")",
            "var-array", historyBars: 4, updates: 5);
    }

    [Fact]
    public void FormingUpdateRollsBackVarUserTypeFieldSet()
    {
        CheckRollback(
            "//@version=6\nindicator(\"t\")\ntype C\n    float v = 0\nvar c = C.new()\nc.v := c.v + close\nplot(c.v, \"v\")",
            "var-user-field", historyBars: 4, updates: 5);
    }

    [Fact]
    public void FormingUpdateRollsBackVarMapPut()
    {
        CheckRollback(
            "//@version=6\nindicator(\"t\")\nvar m = map.new<int, float>()\nm.put(1, nz(m.get(1)) + 1)\nm.put(bar_index + 10, close)\nif m.size() > 3\n    m.remove(bar_index + 7)\nplot(m.get(1), \"count\")\nplot(m.size(), \"s\")\nplot(m.keys().get(0), \"first key\")",
            "var-map", historyBars: 4, updates: 5);
    }

    [Fact]
    public void FormingUpdateRollsBackVarMatrixSet()
    {
        CheckRollback(
            "//@version=6\nindicator(\"t\")\nvar mx = matrix.new<float>(1, 1, 0)\nmx.set(0, 0, mx.get(0, 0) + 1)\nmx.add_row(mx.rows(), array.from(close))\nif mx.rows() > 3\n    mx.remove_row(1)\nplot(mx.get(0, 0), \"count\")\nplot(mx.rows(), \"rows\")\nplot(mx.get(1, 0), \"oldest kept\")",
            "var-matrix", historyBars: 4, updates: 5);
    }

    [Fact]
    public void VaripArrayKeepsEveryFormingUpdatePush()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\nvarip a = array.new<float>()\narray.push(a, close)\nplot(array.size(a), \"n\")");
        var bars = PineRuntimeTestSupport.MakeBars(2);
        runner.RunHistory(bars);
        Assert.Equal(new[] { 1.0, 2.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
        var forming = new PineBar(bars[^1].Time + 240_000L, 100, 101, 99, 100, 5);
        for (int k = 1; k <= 3; k++)
        {
            runner.UpdateForming(forming);
            Assert.Equal(2 + k, PineRuntimeTestSupport.Plot(runner, "n")[2]);
        }
        runner.CloseBar(forming);
        Assert.Equal(new[] { 1.0, 2.0, 6.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
    }

    [Fact]
    public void VaripUserTypeFieldKeepsChanges()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\ntype C\n    varip int n = 0\nvar c = C.new()\nc.n += 1\nplot(c.n, \"n\")");
        var bars = PineRuntimeTestSupport.MakeBars(2);
        runner.RunHistory(bars);
        Assert.Equal(new[] { 1.0, 2.0 }, PineRuntimeTestSupport.Plot(runner, "n"));
        var forming = new PineBar(bars[^1].Time + 240_000L, 100, 101, 99, 100, 5);
        for (int k = 1; k <= 3; k++)
        {
            runner.UpdateForming(forming);
            Assert.Equal(2 + k, PineRuntimeTestSupport.Plot(runner, "n")[2]);
        }
    }

    [Fact]
    public void VaripCountsEveryRunWhileVarDoesNot()
    {
        var runner = PineRuntimeTestSupport.CreateRunner(
            "//@version=6\nindicator(\"t\")\nvarip vc = 0\nvc += 1\nvar v = 0\nv += 1\nplot(vc, \"vc\")\nplot(v, \"v\")");
        var bars = PineRuntimeTestSupport.MakeBars(2);
        runner.RunHistory(bars);
        Assert.Equal(new[] { 1.0, 2.0 }, PineRuntimeTestSupport.Plot(runner, "vc"));
        Assert.Equal(new[] { 1.0, 2.0 }, PineRuntimeTestSupport.Plot(runner, "v"));
        var formingBar = new PineBar(bars[^1].Time + 240_000L, 100, 101, 99, 100, 5);
        for (int k = 1; k <= 3; k++)
        {
            runner.UpdateForming(formingBar);
            Assert.Equal(2 + k, PineRuntimeTestSupport.Plot(runner, "vc")[2]);
            Assert.Equal(3.0, PineRuntimeTestSupport.Plot(runner, "v")[2]);
        }
        runner.CloseBar(formingBar);
        Assert.Equal(new[] { 1.0, 2.0, 6.0 }, PineRuntimeTestSupport.Plot(runner, "vc"));
        Assert.Equal(new[] { 1.0, 2.0, 3.0 }, PineRuntimeTestSupport.Plot(runner, "v"));
    }
}
