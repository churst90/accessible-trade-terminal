using System.Globalization;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using Xunit;

namespace AccessibleTrader.Tests;

// TradingView's own values for the library on inputs built from bar_index alone
// or literals (captured 2026-12-22; ta1 to ta4 and the part B files on two symbols, which agreed,
// the others on one), so any bars reproduce them:
// ta1 to ta4 and tunsure for ta, tcolor and tcolor2 for color, tmap for map, a1 to a3 for array,
// m1 for matrix, s1 and s2 for str, t1 for time.
// Each line holds one plot's values for the file's first bars (60, 1001 for tmap, 1010 for a2 and a3,
// whose sizes and percentages cycle through every pairing in that many bars).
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

    // color.from_gradient at exactly a third of the way: TradingView is one lower on some channels
    // (174 for 175) and the rounding behind it was not found. Each listed bar must still differ, so the
    // day the rounding is found this list has to be emptied.
    private static readonly Dictionary<(string File, string Title), int[]> KnownDifferences = new()
    {
        [("tunsure", "grad na bottom")] = [3, 13, 23, 33, 43, 53],
        [("tunsure", "grad na top")] = [3, 13, 23, 33, 43, 53],
        [("tunsure", "grad na value")] = [3, 13, 23, 33, 43, 53],
    };

    [Fact]
    public void VacuityFifteenFilesFourHundredThirtyNinePlotLines()
    {
        var files = Directory.GetFiles(LibraryDir(), "*.pine");
        Assert.Equal(15, files.Length);
        var lines = files.SelectMany(f => ExpectedLines(Path.GetFileNameWithoutExtension(f))).ToList();
        Assert.Equal(439, lines.Count);
        Assert.All(lines, l => Assert.True(l.Split('\t').Length - 1 >= 60, l[..Math.Min(20, l.Length)]));
        Assert.Equal(1001, ExpectedLines("tmap")[0].Split('\t').Length - 1);
        Assert.Equal(1010, ExpectedLines("a2")[0].Split('\t').Length - 1);
        Assert.Equal(1010, ExpectedLines("a3")[0].Split('\t').Length - 1);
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
            int[] known = KnownDifferences.GetValueOrDefault((name, title), []);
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
                bool differs = double.IsNaN(actual) || Math.Abs(actual - expected) > tolerance;
                if (known.Contains(i))
                {
                    if (!differs)
                    {
                        failures.Add($"'{title}' bar {i}: listed as a known difference but now matches");
                        break;
                    }
                    continue;
                }
                if (differs)
                {
                    failures.Add($"'{title}' bar {i}: expected {expected.ToString("R", CultureInfo.InvariantCulture)}, got {actual.ToString("R", CultureInfo.InvariantCulture)}");
                    break;
                }
            }
        }
        Assert.True(failures.Count == 0, $"{name}: {failures.Count} plots differ: {string.Join("; ", failures)}");
    }
}
