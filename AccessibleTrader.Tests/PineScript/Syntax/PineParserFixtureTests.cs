using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineParserFixtureTests
{
    internal static string BankDir()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineScript", "Parser", "bank");
        if (Directory.Exists(inOutput)) return inOutput;
        return Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineScript", "Parser", "bank");
    }

    internal static string HarnessScript()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineBank", "harness-selftest", "script.pine");
        if (File.Exists(inOutput)) return inOutput;
        return Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineBank", "harness-selftest", "script.pine");
    }

    internal static List<(string Name, string Source)> AllFixtureScripts()
    {
        var list = new List<(string, string)>();
        foreach (string file in Directory.GetFiles(BankDir(), "*.pine").OrderBy(f => f, StringComparer.Ordinal))
            list.Add((Path.GetFileName(file), File.ReadAllText(file)));
        list.Add(("harness-selftest/script.pine", File.ReadAllText(HarnessScript())));
        return list;
    }

    [Fact]
    public void AllSixteenFixtureScriptsParseWithNoDiagnostics()
    {
        var scripts = AllFixtureScripts();
        Assert.Equal(16, scripts.Count);
        int statementCount = 0;
        foreach (var (name, source) in scripts)
        {
            var tree = PineParser.Parse(source);
            Assert.True(tree.Diagnostics.Count == 0,
                $"{name}: {string.Join("; ", tree.Diagnostics.Select(d => $"line {d.Span.Line}: {d.Message}"))}");
            statementCount += PineSyntaxWalker.AllStatements(tree).Count();
        }
        Assert.True(statementCount > 300, $"only {statementCount} statements");
    }
}
