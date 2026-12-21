using AccessibleTrader.StrategyLab.PineBank;

namespace AccessibleTrader.Tests;

public class PineConformanceTests
{
    private static string FixturesRoot()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineBank");
        if (Directory.Exists(inOutput)) return inOutput;
        return Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineBank");
    }

    private static string SelfTestDir() =>
        Path.Combine(FixturesRoot(), "harness-selftest");

    [Fact]
    public void Every_committed_case_loads_and_the_stub_is_not_implemented_or_passes_every_plot()
    {
        string root = FixturesRoot();
        Assert.True(Directory.Exists(root), $"Fixtures folder not found: {root}");
        var caseFolders = Directory.EnumerateDirectories(root)
            .Where(d => File.Exists(Path.Combine(d, "case.json")))
            .OrderBy(d => d, StringComparer.Ordinal)
            .ToList();
        Assert.True(caseFolders.Count >= 1, "Expected at least one committed Pine bank case.");

        var engine = new AttPineEngine();
        foreach (string folder in caseFolders)
        {
            PineCase c = PineCaseLoader.Load(folder);
            PineEngineResult result = engine.Run(c, CancellationToken.None);
            if (result.Status == PineEngineStatus.NotImplemented) continue;

            Assert.Equal(PineEngineStatus.Ok, result.Status);
            Assert.NotNull(result.Plots);
            PineCaseComparison comparison = PineComparer.Compare(c, result.Plots!);
            Assert.True(comparison.Passed,
                $"Case {c.Id} received Ok from the ATT engine but did not pass: " +
                $"{comparison.PlotsPassed} of {comparison.PlotsTotal} plots matched.");
        }
    }

    [Fact]
    public void Self_test_capture_passes_against_itself_and_fails_when_one_value_changes()
    {
        PineCase c = PineCaseLoader.Load(SelfTestDir());
        var asOutput = new Dictionary<string, double[]>(
            c.PlotValues.ToDictionary(p => p.Key, p => (double[])p.Value.Clone()));

        PineCaseComparison same = PineComparer.Compare(c, asOutput);
        Assert.True(same.Passed);
        Assert.Equal(3, same.PlotsPassed);
        Assert.Equal(3, same.PlotsTotal);

        asOutput["close"][5] += 1.0;
        PineCaseComparison changed = PineComparer.Compare(c, asOutput);
        Assert.False(changed.Passed);
        Assert.True(changed.PlotsPassed < 3);
        Assert.False(changed.Plots.Single(p => p.Title == "close").Passed);
    }
}
