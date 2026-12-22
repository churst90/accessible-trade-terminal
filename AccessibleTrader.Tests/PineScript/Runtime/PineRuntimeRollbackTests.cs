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
    public void FormingUpdateRollsBackNewLibraryStates()
    {
        string source = """
//@version=6
indicator("rollback library")
plot(ta.cum(close), "cum")
plot(math.sum(close, 5), "msum")
plot(math.random(0, 1, 42), "rand")
plot(ta.atr(5), "atr")
plot(ta.stdev(close, 5), "sd")
plot(ta.variance(close, 5), "var")
plot(ta.dev(close, 5), "dev")
plot(ta.cci(close, 5), "cci")
plot(ta.rsi(close, 5), "rsi")
[m, s, h] = ta.macd(close, 3, 6, 4)
plot(m, "macd")
plot(s, "signal")
plot(h, "hist")
plot(ta.cross(close, open) ? 1 : 0, "cross")
plot(ta.barssince(close > open), "since")
plot(ta.highestbars(close, 5), "hb")
plot(ta.lowestbars(close, 5), "lb")
plot(ta.linreg(close, 5, 0), "lin")
plot(ta.median(close, 5), "median")
plot(ta.wma(close, 5), "wma")
plot(ta.vwma(close, 5), "vwma")
plot(ta.swma(close), "swma")
plot(ta.hma(close, 5), "hma")
plot(ta.alma(close, 5, 0.5, 6), "alma")
[b, bu, bl] = ta.bb(close, 5, 2)
plot(b, "bb")
plot(bu, "bbu")
plot(bl, "bbl")
plot(ta.bbw(close, 5, 2), "bbw")
[k, ku, kl] = ta.kc(close, 5, 2)
plot(k, "kc")
plot(ku, "kcu")
plot(kl, "kcl")
plot(ta.kcw(close, 5, 2), "kcw")
plot(ta.mom(close, 5), "mom")
plot(ta.roc(close, 5), "roc")
plot(ta.cmo(close, 5), "cmo")
plot(ta.stoch(close, high, low, 5), "stoch")
plot(ta.wpr(5), "wpr")
plot(ta.tsi(close, 3, 6), "tsi")
plot(ta.cog(close, 5), "cog")
plot(ta.mfi(close, 5), "mfi")
plot(ta.rci(close, 5), "rci")
[dp, dm, adx] = ta.dmi(5, 5)
plot(dp, "dp")
plot(dm, "dm")
plot(adx, "adx")
plot(ta.range(close, 5), "range")
plot(ta.max(close), "max")
plot(ta.min(close), "min")
plot(ta.mode(close, 5), "mode")
plot(ta.percentrank(close, 5), "pr")
plot(ta.percentile_linear_interpolation(close, 5, 50), "pl")
plot(ta.percentile_nearest_rank(close, 5, 50), "pn")
plot(ta.correlation(close, open, 5), "corr")
plot(ta.rising(close, 3) ? 1 : 0, "rising")
plot(ta.falling(close, 3) ? 1 : 0, "falling")
plot(ta.valuewhen(close > open, close, 0), "valuewhen")
plot(ta.pivothigh(close, 2, 2), "ph")
plot(ta.pivotlow(close, 2, 2), "plow")
plot(ta.sar(0.02, 0.02, 0.2), "sar")
[sst, sdir] = ta.supertrend(3, 5)
plot(sst, "supertrend")
plot(sdir, "stdir")
plot(array.get(ta.pivot_point_levels("Traditional", close > open), 0), "pivot")
plot(ta.vwap(close), "vwapFn")
[v0, v1, v2] = ta.vwap(close, close > open, 2)
plot(v0, "vwapBands")
plot(v1, "vwapUpper")
plot(v2, "vwapLower")
plot(ta.tr, "trVar")
plot(ta.vwap, "vwapVar")
plot(ta.obv, "obv")
plot(ta.accdist, "accdist")
plot(ta.iii, "iii")
plot(ta.nvi, "nvi")
plot(ta.pvi, "pvi")
plot(ta.pvt, "pvt")
plot(ta.wad, "wad")
plot(ta.wvad, "wvad")
""";
        CheckMultiBarRollback(source, "library", historyBars: 20, newBars: 3, updatesPerBar: 5);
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
