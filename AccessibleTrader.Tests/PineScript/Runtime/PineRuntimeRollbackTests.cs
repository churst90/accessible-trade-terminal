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
        new[] { "v5c", "v6d", "v6e" }
            .Select(name => new object[] { name });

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
