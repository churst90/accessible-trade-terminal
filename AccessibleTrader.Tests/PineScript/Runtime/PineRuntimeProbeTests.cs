using System.Globalization;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineRuntimeProbeTests
{
    internal static string ProbesDir()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineScript", "Runtime", "Probes");
        if (Directory.Exists(inOutput)) return inOutput;
        return Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineScript", "Runtime", "Probes");
    }

    private static List<PineBar> Bars(int count = 13)
    {
        var bars = new List<PineBar>();
        long start = 1_700_000_000_000;
        for (int i = 0; i < count; i++)
        {
            double price = 100 + i + 0.5;
            bars.Add(new PineBar(start + i * 4L * 3600L * 1000L,
                price, price + 2, price - 1, price + 1, 1000 + i));
        }
        return bars;
    }

    public static IEnumerable<object[]> ProbeFiles() =>
        Directory.GetFiles(ProbesDir(), "*.pine")
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    [Fact]
    public void VacuityEightFilesAndOneHundredTwentySevenPlotLines()
    {
        var files = Directory.GetFiles(ProbesDir(), "*.pine");
        Assert.Equal(8, files.Length);
        int lines = files.Sum(f =>
            File.ReadAllLines(Path.ChangeExtension(f, ".expected.tsv"))
                .Count(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("#", StringComparison.Ordinal)));
        Assert.Equal(127, lines);
    }

    [Theory]
    [MemberData(nameof(ProbeFiles))]
    public void ProbeMatchesTradingViewPlotValues(string name)
    {
        string source = File.ReadAllText(Path.Combine(ProbesDir(), name + ".pine"));
        var bound = PineCompiler.Check(source);
        Assert.True(bound.Diagnostics.Count == 0,
            $"{name}: bind: {string.Join(" | ", bound.Diagnostics.Select(d => $"line {d.Span.Line}:{d.Span.Column} {d.Code} {d.Message}"))}");
        var options = new PineRuntimeOptions
        {
            TimeframeMultiplier = 240,
            TimeframePeriod = "240",
        };
        var runner = PineRunner.Create(bound, options);
        Assert.True(runner.Unsupported.Count == 0,
            $"{name}: unsupported: {string.Join(", ", runner.Unsupported.Select(u => u.Name))}");
        runner.RunHistory(Bars());

        var expectedLines = File.ReadAllLines(Path.Combine(ProbesDir(), name + ".expected.tsv"))
            .Where(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("#", StringComparison.Ordinal))
            .ToList();
        var plotsByTitle = runner.Plots.ToDictionary(p => p.Title, p => p);
        foreach (string line in expectedLines)
        {
            string[] parts = line.Split('\t');
            string title = parts[0];
            Assert.True(plotsByTitle.TryGetValue(title, out var plot),
                $"{name}: plot '{title}' was not found. Plots: {string.Join("; ", runner.Plots.Select(p => p.Title))}");
            var values = plot!.Values;
            Assert.True(values.Count >= 13, $"{name}: plot '{title}' has only {values.Count} values.");
            for (int i = 0; i < 13; i++)
            {
                string text = parts[i + 1].Trim();
                bool expectedNa = text == "na";
                double actual = values[i];
                if (expectedNa)
                {
                    Assert.True(double.IsNaN(actual),
                        $"{name}: '{title}' bar {i}: expected na, got {actual.ToString("R", CultureInfo.InvariantCulture)}");
                    continue;
                }
                double expected = double.Parse(text, CultureInfo.InvariantCulture);
                Assert.False(double.IsNaN(actual), $"{name}: '{title}' bar {i}: expected {expected}, got na");
                double tolerance = 1e-9 * Math.Max(1.0, Math.Abs(expected));
                Assert.True(Math.Abs(actual - expected) <= tolerance,
                    $"{name}: '{title}' bar {i}: expected {expected.ToString("R", CultureInfo.InvariantCulture)}, got {actual.ToString("R", CultureInfo.InvariantCulture)}");
            }
        }
    }
}
