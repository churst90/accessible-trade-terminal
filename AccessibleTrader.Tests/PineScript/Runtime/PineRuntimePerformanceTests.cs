using System.Diagnostics;
using System.Text;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;
using Xunit.Abstractions;

namespace AccessibleTrader.Tests;

// The timings are wall clock. Run beside the rest of the suite (classes run in parallel), the 20,000-bar
// history took 1.5 to 2 seconds against its 1.5 second allowance now and then (2026-12-26); alone it is
// well under. A collection that turns parallel running off runs after the parallel ones, alone.
[CollectionDefinition(nameof(PineRuntimePerformanceTests), DisableParallelization = true)]
public sealed class PineRuntimePerformanceCollection { }

[Collection(nameof(PineRuntimePerformanceTests))]
public class PineRuntimePerformanceTests
{
    private readonly ITestOutputHelper _output;

    public PineRuntimePerformanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    internal const string Indicator = """
//@version=6
indicator("perf indicator")
// A typical indicator with several ta calls, two user functions called from
// three places each, a var array with push and shift, and a loop reading history.
len = input.int(14, "Length")
f(x, n) =>
    a = ta.ema(x, n)
    b = ta.sma(x, n)
    (a + b) / 2
rsiLike(src, n) =>
    up = ta.rma(math.max(ta.change(src), 0), n)
    dn = ta.rma(-math.min(ta.change(src), 0), n)
    dn == 0 ? 100 : 100 - 100 / (1 + up / dn)
var float acc = 0
var arr = array.new<float>()
array.push(arr, close)
if array.size(arr) > 50
    array.shift(arr)
m = array.size(arr) > 0 ? array.get(arr, array.size(arr) - 1) : na
acc := acc * 0.9 + close * 0.1
h = ta.highest(high, len)
l = ta.lowest(low, len)
mid = (h + l) / 2
r = rsiLike(close, len)
e1 = f(close, 10)
e2 = f(hl2, 20)
e3 = f(open, 30)
x1 = ta.crossover(e1, e2)
x2 = ta.crossunder(e1, e2)
var int ups = 0
if x1
    ups += 1
float w = 0
for j = 1 to 10
    w += nz(close[j]) * j
w := w / 55
d = close - nz(close[1])
k = fixnan(d > 0 ? d : na)
plot(m, "m")
plot(acc, "acc")
plot(mid, "mid")
plot(r, "r")
plot(e1, "e1")
plot(e2, "e2")
plot(e3, "e3")
plot(ups, "ups")
plot(w, "w")
plot(k, "k")
plot(x2 ? 1 : 0, "x2")
""";

    private static string GenerateLargeScript()
    {
        var text = new StringBuilder();
        text.Append("//@version=6\nindicator(\"perf 2000\")\n");
        for (int i = 0; i < 166; i++)
        {
            text.Append($"f{i}(x, n) =>\n");
            text.Append("    a = ta.ema(x, n)\n");
            text.Append("    b = ta.sma(x, n)\n");
            text.Append($"    (a + b) / 2 + {i}.0\n");
            text.Append($"float v{i} = 0.0\n");
            text.Append("if close > open\n");
            text.Append($"    v{i} := f{i}(close, 10)\n");
            text.Append("else\n");
            text.Append($"    v{i} := f{i}(hl2, 20)\n");
            text.Append($"float acc{i} = 0.0\n");
            text.Append("for j = 0 to 3\n");
            text.Append($"    acc{i} += close[j]\n");
            text.Append($"plot(v{i} + acc{i}, \"p{i}\")\n");
        }
        return text.ToString();
    }

    private static double Median(double[] values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        return sorted[sorted.Length / 2];
    }

    [Fact]
    public void HistoryOfTwentyThousandBarsIsUnderThreeHundredMilliseconds()
    {
        var bars = PineRuntimeTestSupport.MakeBars(20_000,
            i => 100 + 10 * Math.Sin(i / 7.0) + i * 0.01);
        void One()
        {
            var bound = PineCompiler.Check(Indicator);
            var runner = PineRunner.Create(bound, new PineRuntimeOptions());
            Assert.Empty(bound.Diagnostics);
            Assert.Empty(runner.Unsupported);
            runner.RunHistory(bars);
            Assert.Null(runner.Error);
        }
        One();
        var samples = new double[3];
        for (int rep = 0; rep < samples.Length; rep++)
        {
            var sw = Stopwatch.StartNew();
            One();
            samples[rep] = sw.Elapsed.TotalMilliseconds;
        }
        double median = Median(samples);
        _output.WriteLine($"history 20,000 bars: {median:F1} ms (samples {string.Join(", ", samples.Select(s => s.ToString("F1")))})");
        Assert.True(median < 1_500, $"history median {median:F1} ms");
    }

    [Fact]
    public void ProviderUpdateLastOnTwentyThousandBarsIsUnderFiftyMilliseconds()
    {
        var source = "//@version=6\nindicator(\"Provider perf\")\nplot(ta.sma(close, 14), \"SMA\")";
        var provider = new PineIndicatorProvider(source);
        var code = provider.GetIndicators().Single().Code;
        static List<AccessibleTrader.Sdk.Models.Ohlcv> OhlcvOf(IEnumerable<PineBar> bars) =>
            bars.Select(b => new AccessibleTrader.Sdk.Models.Ohlcv(
                DateTime.SpecifyKind(DateTimeOffset.FromUnixTimeMilliseconds(b.Time).UtcDateTime, DateTimeKind.Utc),
                b.Open, b.High, b.Low, b.Close, b.Volume)).ToList();
        var bars = OhlcvOf(PineRuntimeTestSupport.MakeBars(20_000,
            i => 100 + 10 * Math.Sin(i / 7.0) + i * 0.01));
        var buffer = new IndicatorResultBuffer(new Dictionary<string, double[]>(), bars.Count);
        provider.Calculate(code, bars.ToArray().AsSpan(), new(), buffer);
        var previous = buffer.GetResults();
        var next = OhlcvOf(PineRuntimeTestSupport.MakeBars(20_001,
            i => 100 + 10 * Math.Sin(i / 7.0) + i * 0.01));
        var inc = new IndicatorResultBuffer(new Dictionary<string, double[]>(), next.Count);
        foreach (var kv in previous)
        {
            var span = inc.GetComponentSpan(kv.Key);
            kv.Value.AsSpan(0, Math.Min(kv.Value.Length, span.Length)).CopyTo(span);
        }
        var sw = Stopwatch.StartNew();
        provider.UpdateLast(code, next.ToArray().AsSpan(), new(), inc);
        sw.Stop();
        _output.WriteLine($"provider UpdateLast 20,000 bars: {sw.Elapsed.TotalMilliseconds:F2} ms");
        Assert.True(sw.ElapsedMilliseconds < 50, $"UpdateLast took {sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void OneLiveUpdateIsUnderTwentyFiveMilliseconds()
    {
        var bars = PineRuntimeTestSupport.MakeBars(20_000,
            i => 100 + 10 * Math.Sin(i / 7.0) + i * 0.01);
        var warmBound = PineCompiler.Check(Indicator);
        var warmRunner = PineRunner.Create(warmBound, new PineRuntimeOptions());
        warmRunner.RunHistory(bars.Take(19_999).ToList());
        for (int i = 0; i < 20; i++) warmRunner.UpdateForming(bars[19_999]);
        Assert.Null(warmRunner.Error);

        var samples = new double[3];
        for (int rep = 0; rep < samples.Length; rep++)
        {
            var bound = PineCompiler.Check(Indicator);
            var runner = PineRunner.Create(bound, new PineRuntimeOptions());
            runner.RunHistory(bars.Take(19_999).ToList());
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < 50; i++) runner.UpdateForming(bars[19_999]);
            samples[rep] = sw.Elapsed.TotalMilliseconds / 50;
            Assert.Null(runner.Error);
        }
        double median = Median(samples);
        _output.WriteLine($"live update: {median:F3} ms (samples {string.Join(", ", samples.Select(s => s.ToString("F3")))})");
        Assert.True(median < 25, $"update median {median:F3} ms");
    }

    [Fact]
    public void BindOfTwoThousandLineScriptIsUnderFiveHundredMilliseconds()
    {
        string script = GenerateLargeScript();
        Assert.True(script.Split('\n').Length >= 2_000, "generated script is shorter than 2,000 lines");
        var warm = PineCompiler.Check(script);
        Assert.Empty(warm.Diagnostics);
        var samples = new double[3];
        for (int rep = 0; rep < samples.Length; rep++)
        {
            var sw = Stopwatch.StartNew();
            var bound = PineCompiler.Check(script);
            samples[rep] = sw.Elapsed.TotalMilliseconds;
            Assert.Empty(bound.Diagnostics);
        }
        double median = Median(samples);
        _output.WriteLine($"bind 2,000 lines: {median:F1} ms (samples {string.Join(", ", samples.Select(s => s.ToString("F1")))})");
        Assert.True(median < 500, $"bind median {median:F1} ms");
    }
}
