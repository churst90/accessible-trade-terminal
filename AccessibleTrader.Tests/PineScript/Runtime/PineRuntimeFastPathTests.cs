using System.Globalization;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>
/// The lowering has fast paths for hot built-ins (plot, nz, math.max and math.min, input, fixnan, the
/// ta functions and array access) beside the registry's general implementations. Two copies of one
/// rule drift apart, so every script here runs both ways, through history and live updates, and the
/// plots must be identical.
/// </summary>
public class PineRuntimeFastPathTests
{
    private const string Edges = """
//@version=6
indicator("fast path edges")
len = input.int(3, "Length")
var hist = array.new<float>()
hist.push(close)
if hist.size() > 5
    hist.shift()
float gappy = bar_index % 3 == 0 ? na : close
plot(math.max(gappy, open), "max with na")
plot(math.min(high, low, gappy), "min of three")
plot(math.max(high, low), "max plain")
plot(nz(gappy), "nz")
plot(nz(gappy, -1), "nz replacement")
plot(ta.sma(gappy, 2), "sma with na")
plot(ta.ema(close, len), "ema")
plot(ta.rma(gappy, 2), "rma with na")
plot(ta.change(close), "change")
plot(ta.change(gappy, 2), "change two")
plot(ta.highest(3), "highest of high")
plot(ta.lowest(low, len), "lowest")
plot(ta.highest(gappy, 4), "highest with na")
plot(ta.crossover(close, ta.sma(close, 5)) ? 1 : 0, "crossover")
plot(ta.crossunder(gappy, open) ? 1 : 0, "crossunder with na")
plot(fixnan(gappy), "fixnan")
plot(hist.get(-1), "negative index")
plot(hist.first() + hist.last(), "first and last")
hist.set(0, hist.get(0) + 1)
plot(array.size(hist), "size")
work = array.new<float>()
work.push(1)
work.unshift(2)
work.insert(1, close)
work.remove(0)
float popped = work.pop()
plot(popped + work.size(), "pop and size")
work.clear()
plot(work.size(), "cleared")
float looped = 0.0
for i = 0 to 2
    looped += ta.sma(close, 3) + nz(gappy)
plot(looped, "in a loop")
plot(close, title = "named title")
""";

    private static List<PineBar> Bars(int count)
    {
        var bars = new List<PineBar>();
        long start = 1_700_000_000_000;
        for (int i = 0; i < count; i++)
        {
            double price = 100 + 10 * Math.Sin(i / 7.0) + (i % 5) * 0.37;
            bars.Add(new PineBar(start + i * 3_600_000L,
                price, price + 1.5 + (i % 3), price - 1 - (i % 4) * 0.5, price + ((i % 2 == 0) ? 0.8 : -0.6),
                1000 + i));
        }
        return bars;
    }

    public static IEnumerable<object[]> Scripts()
    {
        foreach (string file in Directory.GetFiles(PineRuntimeProbeTests.ProbesDir(), "*.pine")
                     .OrderBy(f => f, StringComparer.Ordinal))
            yield return new object[] { Path.GetFileNameWithoutExtension(file) };
        yield return new object[] { "performance indicator" };
        yield return new object[] { "edges" };
    }

    private static string SourceOf(string name) => name switch
    {
        "performance indicator" => PineRuntimePerformanceTests.Indicator,
        "edges" => Edges,
        _ => File.ReadAllText(Path.Combine(PineRuntimeProbeTests.ProbesDir(), name + ".pine")),
    };

    private static PineRunner Run(string source, bool fast)
    {
        var bound = PineCompiler.Check(source);
        Assert.True(bound.Diagnostics.Count == 0,
            "bind: " + string.Join(" | ", bound.Diagnostics.Select(d => $"line {d.Span.Line} {d.Code} {d.Message}")));
        var runner = PineRunner.Create(bound, new PineRuntimeOptions
        {
            TimeframeMultiplier = 60,
            TimeframePeriod = "60",
            DisableFastPaths = !fast,
            // Wall-clock limits made the general path fail now and then on a busy machine (PINE3008).
            HistoryTimeBudget = PineRuntimeTestSupport.Untimed.HistoryTimeBudget,
            UpdateTimeBudget = PineRuntimeTestSupport.Untimed.UpdateTimeBudget,
            BarTimeBudget = PineRuntimeTestSupport.Untimed.BarTimeBudget,
        });
        Assert.Empty(runner.Unsupported);
        var bars = Bars(260);
        runner.RunHistory(bars.Take(250).ToList());
        // Live: each remaining bar forms over three ticks, then closes.
        foreach (var bar in bars.Skip(250))
        {
            for (int tick = 1; tick <= 3; tick++)
                runner.UpdateForming(bar with { Close = bar.Close + tick * 0.25, High = bar.High + tick * 0.25 });
            runner.CloseBar(bar);
        }
        return runner;
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Fast_paths_give_the_same_plots_as_the_general_built_ins(string name)
    {
        string source = SourceOf(name);
        var fast = Run(source, fast: true);
        var general = Run(source, fast: false);

        Assert.Equal(general.Error?.Code, fast.Error?.Code);
        Assert.Equal(general.Plots.Select(p => p.Title), fast.Plots.Select(p => p.Title));
        for (int p = 0; p < general.Plots.Count; p++)
        {
            var expected = general.Plots[p].Values;
            var actual = fast.Plots[p].Values;
            Assert.Equal(expected.Count, actual.Count);
            for (int i = 0; i < expected.Count; i++)
            {
                // Bit for bit: the fast path must compute the same thing, not something close.
                bool same = double.IsNaN(expected[i]) ? double.IsNaN(actual[i]) : expected[i] == actual[i];
                Assert.True(same,
                    $"{name}: '{general.Plots[p].Title}' value {i}: general {expected[i].ToString("R", CultureInfo.InvariantCulture)}, fast {actual[i].ToString("R", CultureInfo.InvariantCulture)}");
            }
        }
    }

    [Fact]
    public void The_edges_script_runs_without_an_error_and_plots_every_line()
    {
        var runner = Run(Edges, fast: true);
        Assert.Null(runner.Error);
        Assert.Equal(23, runner.Plots.Count);
        Assert.All(runner.Plots, p => Assert.Contains(p.Values, v => !double.IsNaN(v)));
    }
}
