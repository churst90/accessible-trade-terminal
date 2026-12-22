using System.Diagnostics;
using System.Text;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;
using Xunit.Abstractions;

namespace AccessibleTrader.Tests;

public class PineBinderPerformanceTests
{
    private readonly ITestOutputHelper _output;

    public PineBinderPerformanceTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void TwoThousandLineScriptParsesAndBindsUnderHalfASecond()
    {
        var fixtures = PineParserFixtureTests.AllFixtureScripts();
        var sb = new StringBuilder();
        int lineCount = 0;
        int index = 0;
        while (lineCount < 2000)
        {
            string script = fixtures[index % fixtures.Count].Source;
            sb.Append(script);
            if (!script.EndsWith('\n')) sb.Append('\n');
            lineCount += script.Count(c => c == '\n') + (script.EndsWith('\n') ? 0 : 1);
            index++;
        }
        string source = sb.ToString();

        var warmTree = PineParser.Parse(source);
        PineBinder.Bind(warmTree);

        var stopwatch = Stopwatch.StartNew();
        var tree = PineParser.Parse(source);
        var bound = PineBinder.Bind(tree);
        stopwatch.Stop();

        _output.WriteLine($"parse+bind of {lineCount} lines: {stopwatch.ElapsedMilliseconds} ms");
        Assert.True(tree.Statements.Count > 0);
        Assert.NotNull(bound);
        Assert.True(stopwatch.ElapsedMilliseconds < 500,
            $"parse+bind took {stopwatch.ElapsedMilliseconds} ms");
    }
}
