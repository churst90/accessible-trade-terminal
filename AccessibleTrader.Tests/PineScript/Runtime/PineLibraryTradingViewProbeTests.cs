using System.Globalization;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

// TradingView's own values for the ta library on inputs built from bar_index alone
// (captured 2026-12-22; ta1 to ta4 on two symbols, which agreed), so any bars reproduce them.
// Each line holds one plot's values for the file's first bars (60, or 1001 for tmap).
public class PineLibraryTradingViewProbeTests
{
    internal static string LibraryDir()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineScript", "Runtime", "Library");
        if (Directory.Exists(inOutput)) return inOutput;
        return Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineScript", "Runtime", "Library");
    }

    public static IEnumerable<object[]> ProbeFiles() =>
        Directory.GetFiles(LibraryDir(), "*.pine")
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    private static List<string> ExpectedLines(string name) =>
        File.ReadAllLines(Path.Combine(LibraryDir(), name + ".expected.tsv"))
            .Where(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("#", StringComparison.Ordinal))
            .ToList();

    [Fact]
    public void VacuitySixFilesOneHundredSeventyThreePlotLines()
    {
        var files = Directory.GetFiles(LibraryDir(), "*.pine");
        Assert.Equal(6, files.Length);
        var lines = files.SelectMany(f => ExpectedLines(Path.GetFileNameWithoutExtension(f))).ToList();
        Assert.Equal(173, lines.Count);
        Assert.All(lines, l => Assert.True(l.Split('\t').Length - 1 >= 60, l[..Math.Min(20, l.Length)]));
        Assert.Equal(1001, ExpectedLines("tmap")[0].Split('\t').Length - 1);
    }

    [Theory]
    [MemberData(nameof(ProbeFiles))]
    public void ProbeMatchesTradingViewPlotValues(string name)
    {
        string source = File.ReadAllText(Path.Combine(LibraryDir(), name + ".pine"));
        var bound = PineCompiler.Check(source);
        Assert.True(bound.Diagnostics.Count == 0,
            $"{name}: bind: {string.Join(" | ", bound.Diagnostics.Select(d => $"line {d.Span.Line}:{d.Span.Column} {d.Code} {d.Message}"))}");
        var runner = PineRunner.Create(bound, new PineRuntimeOptions());
        Assert.True(runner.Unsupported.Count == 0,
            $"{name}: unsupported: {string.Join(", ", runner.Unsupported.Select(u => u.Name))}");
        var expectedLines = ExpectedLines(name);
        int barsCompared = expectedLines[0].Split('\t').Length - 1;
        runner.RunHistory(PineRuntimeTestSupport.MakeBars(barsCompared + 5));
        Assert.Null(runner.Error);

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
            Assert.Equal(barsCompared, parts.Length - 1);
            for (int i = 0; i < barsCompared; i++)
            {
                string text = parts[i + 1].Trim();
                double actual = plot.Values[i];
                if (text == "na")
                {
                    if (!double.IsNaN(actual))
                    {
                        failures.Add($"'{title}' bar {i}: expected na, got {actual.ToString("R", CultureInfo.InvariantCulture)}");
                        break;
                    }
                    continue;
                }
                double expected = double.Parse(text, CultureInfo.InvariantCulture);
                double tolerance = 1e-9 * Math.Max(1.0, Math.Abs(expected));
                if (double.IsNaN(actual) || Math.Abs(actual - expected) > tolerance)
                {
                    failures.Add($"'{title}' bar {i}: expected {expected.ToString("R", CultureInfo.InvariantCulture)}, got {actual.ToString("R", CultureInfo.InvariantCulture)}");
                    break;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{name}: {failures.Count} plots differ: {string.Join("; ", failures)}");
    }
}
