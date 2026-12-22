using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

internal static class PineRuntimeTestSupport
{
    public static List<PineBar> MakeBars(int count, Func<int, double>? close = null)
    {
        var bars = new List<PineBar>();
        long start = 1_700_000_000_000;
        for (int i = 0; i < count; i++)
        {
            double price = close is null ? 100 + i : close(i);
            bars.Add(new PineBar(start + i * 240_000L, price, price + 2, price - 1, price, 1000 + i));
        }
        return bars;
    }

    public static PineRunner CreateRunner(string source, PineRuntimeOptions? options = null)
    {
        var bound = PineCompiler.Check(source);
        Assert.True(bound.Diagnostics.Count == 0,
            "bind: " + string.Join(" | ", bound.Diagnostics.Select(d => $"line {d.Span.Line}:{d.Span.Column} {d.Code} {d.Message}")));
        var runner = PineRunner.Create(bound, options ?? new PineRuntimeOptions());
        Assert.True(runner.Unsupported.Count == 0,
            "unsupported: " + string.Join(", ", runner.Unsupported.Select(u => u.Name)));
        return runner;
    }

    public static PineRunner Run(string source, int bars = 5, PineRuntimeOptions? options = null,
        IReadOnlyList<PineBar>? barList = null)
    {
        var runner = CreateRunner(source, options);
        runner.RunHistory(barList ?? MakeBars(bars));
        return runner;
    }

    public static IReadOnlyList<double> Plot(PineRunner runner, string title)
    {
        var plot = runner.Plots.FirstOrDefault(p => p.Title == title);
        Assert.True(plot is not null, $"plot '{title}' not found; have: {string.Join("; ", runner.Plots.Select(p => p.Title))}");
        return plot!.Values;
    }

    public static double[] PlotArray(string source, string title, int bars = 5, PineRuntimeOptions? options = null)
    {
        var runner = Run(source, bars, options);
        return Plot(runner, title).ToArray();
    }
}
