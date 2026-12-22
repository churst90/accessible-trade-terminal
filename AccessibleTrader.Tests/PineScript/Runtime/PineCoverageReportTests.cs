using AccessibleTrader.StrategyLab.PineBank;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineCoverageReportTests
{
    [Fact]
    public void CommittedCoverageReportMatchesTheGeneratedReport()
    {
        string path = Path.Combine(RepoPaths.RepoRoot(), "docs", "PINE_COVERAGE.md");
        Assert.True(File.Exists(path), "docs/PINE_COVERAGE.md is missing");
        string expected = PineCoverageReport.Generate(RepoPaths.RepoRoot());
        string actual = File.ReadAllText(path).Replace("\r\n", "\n");
        Assert.Equal(expected.Replace("\r\n", "\n"), actual);
    }
}
