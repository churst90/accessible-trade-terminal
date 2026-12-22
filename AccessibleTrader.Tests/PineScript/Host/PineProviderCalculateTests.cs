using System.Diagnostics;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Tests.PineScript.Host;

public class PineProviderCalculateTests
{
    private static List<Ohlcv> Alternating(int n)
    {
        var bars = new List<Ohlcv>(n);
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < n; i++)
        {
            double o = 100 + i;
            double c = i % 2 == 0 ? o + 2 : o - 2;
            bars.Add(new Ohlcv(start.AddHours(i), o, Math.Max(o, c) + 1, Math.Min(o, c) - 1, c, 100 + i));
        }
        return bars;
    }

    private static InputResult Run(PineIndicatorProvider p, string code, IReadOnlyList<Ohlcv> bars,
        Dictionary<string, object>? parameters = null)
    {
        var dict = new Dictionary<string, double[]>();
        var buffer = new IndicatorResultBuffer(dict, bars.Count);
        p.Calculate(code, bars.ToArray().AsSpan(), parameters ?? new(), buffer);
        return new InputResult(dict, buffer);
    }

    private sealed record InputResult(Dictionary<string, double[]> Dict, IndicatorResultBuffer Buffer);

    [Fact]
    public void PlotValuesAndPerBarColoursAreWritten()
    {
        var source = "//@version=6\nindicator(\"C\", overlay=true)\nplot(close, \"Close\", color=close > open ? color.green : color.red)";
        var p = new PineIndicatorProvider(source);
        var meta = p.GetIndicators().Single();
        var bars = Alternating(8);
        var r = Run(p, meta.Code, bars).Dict;
        var v = r["p0"];
        var a = r["p0_argb"];
        for (int i = 0; i < bars.Count; i++)
        {
            Assert.Equal(bars[i].Close, v[i]);
            uint expected = bars[i].Close > bars[i].Open ? 0xFF4CAF50u : 0xFFF23645u;
            Assert.Equal((double)expected, a[i]);
        }
    }

    [Fact]
    public void NaColourWritesNaNButValueRemains()
    {
        var source = "//@version=6\nindicator(\"C\")\nplot(close, \"C\", color=bar_index % 2 == 0 ? color.green : na)";
        var p = new PineIndicatorProvider(source);
        var meta = p.GetIndicators().Single();
        var bars = Alternating(6);
        var r = Run(p, meta.Code, bars).Dict;
        Assert.Equal(bars[0].Close, r["p0"][0]);
        Assert.Equal((double)0xFF4CAF50u, r["p0_argb"][0]);
        Assert.True(double.IsNaN(r["p0_argb"][1]));
        Assert.Equal(bars[1].Close, r["p0"][1]);
    }

    [Fact]
    public void EveryCompanionKeyIsWrittenOnCalculate()
    {
        var source = """
            //@version=6
            indicator("C")
            plot(close, "Line", color=close > open ? color.green : color.red)
            plotcandle(open, high, low, close, "Candles", close > open ? color.green : color.red)
            """;
        var p = new PineIndicatorProvider(source);
        var meta = p.GetIndicators().Single();
        var bars = Alternating(5);
        var r = Run(p, meta.Code, bars).Dict;
        Assert.Contains("p0_argb", r.Keys);
        Assert.Contains("p1_argb", r.Keys);
        Assert.Contains("p1_open", r.Keys);
        Assert.Contains("p1_high", r.Keys);
        Assert.Contains("p1_low", r.Keys);
    }

    [Fact]
    public void HistoryPlusFormingUpdatesEqualsPlainHistoryRun()
    {
        var source = """
            //@version=6
            indicator("Parity")
            base = ta.sma(close, 4)
            plot(base, "SMA", color=close > base ? color.green : color.red)
            plotcandle(open, high, low, close, "Candles", close > open ? color.teal : color.maroon, wickcolor=color.gray, bordercolor=color.black)
            """;
        var bars = Alternating(40);
        var fullProvider = new PineIndicatorProvider(source);
        var code = fullProvider.GetIndicators().Single().Code;
        var expected = Run(fullProvider, code, bars).Dict;

        var incProvider = new PineIndicatorProvider(source);
        var current = new Dictionary<string, double[]>();
        InputResult last = null!;
        for (int n = 10; n <= bars.Count; n++)
        {
            var slice = bars.Take(n).ToList();
            var dict = new Dictionary<string, double[]>();
            var buffer = new IndicatorResultBuffer(dict, n);
            foreach (var kv in current)
            {
                var span = buffer.GetComponentSpan(kv.Key);
                kv.Value.AsSpan(0, Math.Min(kv.Value.Length, span.Length)).CopyTo(span);
            }
            if (n == 10)
                incProvider.Calculate(code, slice.ToArray().AsSpan(), new(), buffer);
            else
                incProvider.UpdateLast(code, slice.ToArray().AsSpan(), new(), buffer);
            last = new InputResult(dict, buffer);
            current = buffer.GetResults();
        }

        Assert.Equal(expected.Keys.Order(), current.Keys.Order());
        foreach (var key in expected.Keys)
        {
            Assert.Equal(expected[key].Length, current[key].Length);
            for (int i = 0; i < bars.Count; i++)
            {
                double e = expected[key][i], a = current[key][i];
                if (double.IsNaN(e)) Assert.True(double.IsNaN(a), $"{key}[{i}] expected NaN, got {a}");
                else Assert.True(Math.Abs(e - a) < 1e-12, $"{key}[{i}] expected {e}, got {a}");
            }
        }
    }

    [Fact]
    public void SameBarUpdateAndNextBarDoNotDoFullRecalculate()
    {
        var source = "//@version=6\nindicator(\"Perf\")\nplot(ta.sma(close, 3), \"SMA\")";
        var p = new PineIndicatorProvider(source);
        var code = p.GetIndicators().Single().Code;
        var bars = Alternating(50);
        var state = Run(p, code, bars.Take(20).ToList()).Dict;
        int creates = p.CalculateRuns;
        var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), 20);
        p.UpdateLast(code, bars.Take(20).ToArray().AsSpan(), new(), Fill(buffer, state, 20));
        Assert.Equal(creates, p.CalculateRuns);
        var next = new IndicatorResultBuffer(new Dictionary<string, double[]>(), 21);
        foreach (var kv in buffer.GetResults())
        {
            var span = next.GetComponentSpan(kv.Key);
            kv.Value.AsSpan(0, Math.Min(kv.Value.Length, span.Length)).CopyTo(span);
        }
        p.UpdateLast(code, bars.Take(21).ToArray().AsSpan(), new(), next);
        Assert.Equal(creates, p.CalculateRuns);
    }

    private static IndicatorResultBuffer Fill(IndicatorResultBuffer buffer, Dictionary<string, double[]> prev, int length)
    {
        foreach (var kv in prev)
        {
            var span = buffer.GetComponentSpan(kv.Key);
            kv.Value.AsSpan(0, Math.Min(kv.Value.Length, span.Length)).CopyTo(span);
        }
        return buffer;
    }

    [Fact]
    public void HiddenParametersDriveTimeframeAndSymbol()
    {
        var source = """
            //@version=6
            indicator("Options")
            plot(timeframe.multiplier, "Mul")
            plot(timeframe.period == "240" ? 1 : 0, "Period")
            plot(syminfo.tickerid == "BATS:AEP" ? 1 : 0, "Id")
            plot(syminfo.ticker == "BATS:AEP" ? 1 : 0, "Ticker")
            """;
        var p = new PineIndicatorProvider(source);
        var code = p.GetIndicators().Single().Code;
        var bars = Alternating(4);
        var parameters = new Dictionary<string, object> { ["__timeframe"] = "240", ["__symbol"] = "BATS:AEP" };
        var r = Run(p, code, bars, parameters).Dict;
        Assert.All(r["p0"], v => Assert.Equal(240, v));
        Assert.All(r["p1"], v => Assert.Equal(1, v));
        Assert.All(r["p2"], v => Assert.Equal(1, v));
        Assert.All(r["p3"], v => Assert.Equal(1, v));
    }

    [Fact]
    public void PlotShapeZeroIsNoMarkerButNonZeroIsDrawn()
    {
        var source = "//@version=6\nindicator(\"Shapes\", overlay=true)\nplotshape(bar_index % 3 == 0, \"Mark\", style=shape.triangleup, location=location.belowbar)\nplotchar(bar_index % 4 == 1, \"Star\", \"★\", location=location.abovebar)";
        var p = new PineIndicatorProvider(source);
        var code = p.GetIndicators().Single().Code;
        var bars = Alternating(6);
        var r = Run(p, code, bars).Dict;
        for (int i = 0; i < 6; i++)
        {
            if (i % 3 == 0) Assert.Equal(1, r["p0"][i]); else Assert.True(double.IsNaN(r["p0"][i]));
            if (i % 4 == 1) Assert.Equal(1, r["p1"][i]); else Assert.True(double.IsNaN(r["p1"][i]));
        }
    }

    [Fact]
    public void FormingBarRevisedSeveralTimesThenClosedEqualsPlainRun()
    {
        // The live bar changes on every tick before it closes; the runner must roll each
        // forming update back, so state (ta.cum, var) never counts a revision twice.
        var source = """
            //@version=6
            indicator("Revisions")
            var float total = 0.0
            total += close
            plot(ta.cum(close), "Cum", color=close > open ? color.green : color.red)
            plot(total, "Var")
            """;
        var bars = Alternating(30);
        var plain = new PineIndicatorProvider(source);
        var code = plain.GetIndicators().Single().Code;
        var expected = Run(plain, code, bars).Dict;

        var live = new PineIndicatorProvider(source);
        Dictionary<string, double[]> current = Run(live, code, bars.Take(10).ToList()).Dict;
        for (int n = 10; n <= bars.Count; n++)
        {
            var real = bars[n - 1];
            var revisions = new[]
            {
                real with { Close = real.Close + 7 },
                real with { Close = real.Close - 5 },
                real,
            };
            foreach (var forming in revisions)
            {
                var slice = bars.Take(n - 1).Append(forming).ToArray();
                var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), n);
                foreach (var kv in current)
                {
                    var span = buffer.GetComponentSpan(kv.Key);
                    kv.Value.AsSpan(0, Math.Min(kv.Value.Length, span.Length)).CopyTo(span);
                }
                live.UpdateLast(code, slice.AsSpan(), new(), buffer);
                current = buffer.GetResults();
            }
        }

        foreach (var key in expected.Keys)
            for (int i = 0; i < bars.Count; i++)
            {
                double e = expected[key][i], a = current[key][i];
                if (double.IsNaN(e)) Assert.True(double.IsNaN(a), $"{key}[{i}] expected NaN, got {a}");
                else Assert.True(Math.Abs(e - a) < 1e-9, $"{key}[{i}] expected {e}, got {a}");
            }
    }

    [Fact]
    public void ParallelFullAndLiveRecalculationsOnManyChartsDoNotCorruptState()
    {
        // One provider serves every chart the script is on, and the orchestrator calls it
        // from pool threads; without the provider lock this throws or tears a runner.
        var source = """
            //@version=6
            indicator("Shared")
            plot(ta.sma(close, 5), "SMA", color=close > open ? color.green : color.red)
            """;
        var bars = Alternating(300).ToArray();
        var p = new PineIndicatorProvider(source);
        var code = p.GetIndicators().Single().Code;
        var expected = Run(p, code, bars).Dict["p0"];
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 400, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
        {
            var prm = new Dictionary<string, object> { ["__symbol"] = "S" + (i % 16), ["__timeframe"] = "1h" };
            var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Length);
            try
            {
                if (i % 3 == 0) p.Calculate(code, bars.AsSpan(), prm, buffer);
                else p.UpdateLast(code, bars.AsSpan(), prm, buffer);
                var got = buffer.GetResults()["p0"];
                for (int k = 0; k < bars.Length; k++)
                {
                    bool same = double.IsNaN(expected[k]) ? double.IsNaN(got[k]) : Math.Abs(expected[k] - got[k]) < 1e-9;
                    if (!same) { failures.Add($"run {i} bar {k}: {got[k]} vs {expected[k]}"); break; }
                }
            }
            catch (Exception ex) { failures.Add($"run {i}: {ex.GetType().Name} {ex.Message}"); }
        });
        Assert.Empty(failures);
    }

    [Fact]
    public void EveryEntryPointWaitsForTheProviderLock()
    {
        // The parallel test above may pass by luck; this one cannot: while the lock is held,
        // no entry point may finish.
        var p = new PineIndicatorProvider("//@version=6\nindicator(\"Locked\")\nplot(close)");
        var code = p.GetIndicators().Single().Code;
        var bars = Alternating(20).ToArray();
        var prm = new Dictionary<string, object> { ["__symbol"] = "L", ["__timeframe"] = "1h" };
        var calls = new (string Name, Action Call)[]
        {
            ("Calculate", () => p.Calculate(code, bars.AsSpan(), prm,
                new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Length))),
            ("UpdateLast", () => p.UpdateLast(code, bars.AsSpan(), prm,
                new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Length))),
            ("TryGetStopped", () => p.TryGetStopped(code, prm, out _, out _)),
            ("StoppedChartKey", () => _ = p.StoppedChartKey),
        };
        foreach (var (name, call) in calls)
        {
            // A plain thread and an event, not a Task: the lock is a Monitor held on this thread.
            using var done = new ManualResetEventSlim();
            var thread = new Thread(() => { call(); done.Set(); }) { IsBackground = true };
            lock (p.SyncRoot)
            {
                thread.Start();
                Assert.False(done.Wait(300), name + " finished while the provider lock was held");
            }
            Assert.True(done.Wait(10_000), name + " never finished after the lock was released");
        }
    }

    [Fact]
    public void ArrowsCarryTheirOwnUpAndDownColoursPerBar()
    {
        // The arrow renderer is shared with built-in arrows, so a Pine arrow's down colour must
        // come from its own colour series, never from a second-colour rule in the renderer.
        var p = new PineIndicatorProvider("""
            //@version=6
            indicator("Arrows")
            plotarrow(bar_index == 0 ? 0 : close - open, "Plain")
            plotarrow(close - open, "Own", colordown=color.blue)
            """);
        var code = p.GetIndicators().Single().Code;
        var d = Run(p, code, Alternating(4)).Dict;
        Assert.True(double.IsNaN(d["p0_argb"][0]));                       // zero: no arrow, no colour
        Assert.Equal((double)0xFFFF0000, d["p0_argb"][1]);                // down: TradingView's default
        Assert.Equal((double)0xFF00FF00, d["p0_argb"][2]);                // up: TradingView's default
        Assert.Equal((double)0xFF2962FF, d["p1_argb"][1]);                // down: its own colordown
        Assert.Equal((double)0xFF00FF00, d["p1_argb"][2]);                // up: default, colorup not given
    }
}
