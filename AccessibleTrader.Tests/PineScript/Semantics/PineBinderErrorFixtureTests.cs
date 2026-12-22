using System.Text.RegularExpressions;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineBinderErrorFixtureTests
{
    internal static string ErrorDir()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineScript", "Binder", "errors");
        if (Directory.Exists(inOutput)) return inOutput;
        return Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineScript", "Binder", "errors");
    }

    public static IEnumerable<object[]> Fixtures()
    {
        foreach (string file in Directory.GetFiles(ErrorDir(), "*.pine").OrderBy(f => f, StringComparer.Ordinal))
            yield return new object[] { Path.GetFileName(file) };
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void FixtureGivesExactlyTheExpectedDiagnostic(string fileName)
    {
        string path = Path.Combine(ErrorDir(), fileName);
        string source = File.ReadAllText(path);
        var match = Regex.Match(source, @"// expect (PINE\d{4}) at (\d+):(\d+)");
        Assert.True(match.Success, $"{fileName}: no expect line");
        string expectedCode = match.Groups[1].Value;
        int expectedLine = int.Parse(match.Groups[2].Value);
        int expectedColumn = int.Parse(match.Groups[3].Value);

        var tree = PineParser.Parse(source);
        Assert.True(tree.Diagnostics.Count == 0,
            $"{fileName}: parse errors: {string.Join("; ", tree.Diagnostics.Select(d => d.Message))}");
        var bound = PineBinder.Bind(tree);
        Assert.True(bound.Diagnostics.Count == 1,
            $"{fileName}: expected 1 diagnostic, got {bound.Diagnostics.Count}: " +
            string.Join(" | ", bound.Diagnostics.Select(d => $"{d.Code} at {d.Span.Line}:{d.Span.Column} {d.Message}")));
        var d = bound.Diagnostics[0];
        Assert.Equal(expectedCode, d.Code);
        Assert.Equal(expectedLine, d.Span.Line);
        Assert.Equal(expectedColumn, d.Span.Column);
    }

    [Fact]
    public void VacuitySixtyFourFilesSeen()
    {
        Assert.Equal(64, Fixtures().Count());
    }
}
