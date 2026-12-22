using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineBinderBankTests
{
    public static IEnumerable<object[]> Scripts() =>
        PineParserFixtureTests.AllFixtureScripts().Select(s => new object[] { s.Name });

    [Theory]
    [MemberData(nameof(Scripts))]
    public void BankScriptBindsWithNoDiagnostics(string name)
    {
        var scripts = PineParserFixtureTests.AllFixtureScripts();
        var source = scripts.First(s => s.Name == name).Source;
        var tree = PineParser.Parse(source);
        Assert.True(tree.Diagnostics.Count == 0,
            $"{name}: parse: {string.Join("; ", tree.Diagnostics.Select(d => d.Message))}");
        var bound = PineBinder.Bind(tree);
        Assert.True(bound.Diagnostics.Count == 0,
            $"{name}: {string.Join(" | ", bound.Diagnostics.Select(d => $"line {d.Span.Line}:{d.Span.Column} {d.Code} {d.Message}"))}");
    }

    [Fact]
    public void VacuitySixteenScriptsSeen()
    {
        Assert.Equal(16, Scripts().Count());
    }
}
