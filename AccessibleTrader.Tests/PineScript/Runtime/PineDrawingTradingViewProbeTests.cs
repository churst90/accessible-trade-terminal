using System.Globalization;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

// TradingView's own values for lines, labels, boxes, polylines, linefills and tables (captured 2026-12-25, d2 to
// d14): how many of each are kept, which go first when a script draws past its limit, which ones a variable keeps
// alive, what deleting a line does to its linefills, and one table per screen position. Every plotted value comes
// from bar_index or literals, so any bars reproduce it.
public class PineDrawingTradingViewProbeTests
{
    private static string DrawingsDir()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineScript", "Runtime", "Drawings");
        if (Directory.Exists(inOutput)) return inOutput;
        return Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineScript", "Runtime", "Drawings");
    }

    public static IEnumerable<object[]> ProbeFiles() =>
        Directory.GetFiles(DrawingsDir(), "*.pine")
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    private static List<string> ExpectedLines(string name) =>
        File.ReadAllLines(Path.Combine(DrawingsDir(), name + ".expected.tsv"))
            .Where(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("#", StringComparison.Ordinal))
            .ToList();

    [Fact]
    public void VacuityNineFilesFiftyFourPlotLinesSixHundredBarsEach()
    {
        var files = Directory.GetFiles(DrawingsDir(), "*.pine");
        Assert.Equal(9, files.Length);
        var lines = files.SelectMany(f => ExpectedLines(Path.GetFileNameWithoutExtension(f))).ToList();
        Assert.Equal(54, lines.Count);
        Assert.All(lines, l => Assert.Equal(600, l.Split('\t').Length - 1));
        // The trimming the files pin has to be in them: d2's 50 lines climb to 55 and drop back to 50.
        var d2Lines = ExpectedLines("d2").Single(l => l.StartsWith("lines\t", StringComparison.Ordinal)).Split('\t');
        Assert.Equal("55", d2Lines[55]);
        Assert.Equal("50", d2Lines[56]);
    }

    [Theory]
    [MemberData(nameof(ProbeFiles))]
    public void ProbeMatchesTradingViewPlotValues(string name)
    {
        string source = File.ReadAllText(Path.Combine(DrawingsDir(), name + ".pine"));
        var bound = PineCompiler.Check(source);
        Assert.True(bound.Diagnostics.Count == 0,
            $"{name}: bind: {string.Join(" | ", bound.Diagnostics.Select(d => $"line {d.Span.Line}:{d.Span.Column} {d.Code} {d.Message}"))}");
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        Assert.True(runner.Unsupported.Count == 0,
            $"{name}: unsupported: {string.Join(", ", runner.Unsupported.Select(u => u.Name))}");
        var expectedLines = ExpectedLines(name);
        int barsCompared = expectedLines[0].Split('\t').Length - 1;
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(barsCompared + 5));
        Assert.True(runner.Error is null, runner.Error?.Message);

        var plotsByTitle = runner.Plots.ToDictionary(p => p.Title, p => p);
        var failures = new List<string>();
        foreach (string line in expectedLines)
        {
            string[] parts = line.Split('\t');
            string title = parts[0];
            if (!plotsByTitle.TryGetValue(title, out var plot))
            {
                failures.Add($"'{title}' was not plotted");
                continue;
            }
            for (int i = 0; i < barsCompared; i++)
            {
                string text = parts[i + 1].Trim();
                double actual = plot.Values[i];
                bool same = text == "na"
                    ? double.IsNaN(actual)
                    : !double.IsNaN(actual) && Math.Abs(actual - double.Parse(text, CultureInfo.InvariantCulture)) <= 1e-9;
                if (!same)
                {
                    failures.Add($"'{title}' bar {i}: expected {text}, got {(double.IsNaN(actual) ? "na" : actual.ToString("R", CultureInfo.InvariantCulture))}");
                    break;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{name}: {failures.Count} plots differ: {string.Join("; ", failures)}");
    }
}
