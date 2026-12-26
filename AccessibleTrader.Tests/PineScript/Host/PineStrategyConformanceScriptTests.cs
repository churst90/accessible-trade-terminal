using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>
/// The scripts Cody runs on TradingView to export trade lists (docs/TODO.md, "Strategy step 4").
/// Each one has to load here with nothing refused, or the comparison has nothing to compare.
/// </summary>
public class PineStrategyConformanceScriptTests
{
    private static string Folder()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineStrategyConformance");
        return Directory.Exists(inOutput)
            ? inOutput
            : Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineStrategyConformance");
    }

    public static TheoryData<string> Scripts()
    {
        var data = new TheoryData<string>();
        foreach (string dir in Directory.GetDirectories(Folder()).OrderBy(d => d, StringComparer.Ordinal))
            data.Add(Path.GetFileName(dir));
        return data;
    }

    [Fact]
    public void There_are_sixteen_scripts()
    {
        Assert.Equal(16, Directory.GetDirectories(Folder()).Length);
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void Each_script_loads_with_nothing_refused(string name)
    {
        string source = File.ReadAllText(Path.Combine(Folder(), name, "script.pine"));

        var created = PineStrategy.Create(source, new PineRuntimeOptions { MinTick = 1 });

        Assert.True(created.Strategy is not null, name + ": " + string.Join(" | ", created.Problems));
        Assert.Empty(created.Problems);
    }
}
