using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineParserErrorTests
{
    [Fact]
    public void MissingVersionMessageAndSpan()
    {
        var tree = PineParser.Parse("x = 1");
        var d = Assert.Single(tree.Diagnostics, d => d.Code == PineDiagnosticCodes.MissingVersion);
        Assert.Equal("This script has no //@version line; only versions 5 and 6 run here.", d.Message);
        Assert.Equal(1, d.Span.Line);
        Assert.Equal(1, d.Span.Column);
        Assert.Equal(0, d.Span.Start);
        Assert.Equal(5, d.Span.Length);
        Assert.Single(tree.Statements);
    }

    [Theory]
    [InlineData(4, "This script is version 4; only versions 5 and 6 run here.")]
    [InlineData(7, "This script is version 7; only versions 5 and 6 run here.")]
    public void UnsupportedVersionMessageAndSpan(int version, string message)
    {
        string source = $"//@version={version}\nx = 1";
        var tree = PineParser.Parse(source);
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.UnsupportedVersion, d.Code);
        Assert.Equal(message, d.Message);
        Assert.Equal(0, d.Span.Start);
        Assert.Equal($"//@version={version}".Length, d.Span.Length);
        Assert.Equal(version, tree.Version);
        Assert.Single(tree.Statements);
    }

    [Fact]
    public void UnclosedParenthesisAtEndOfScript()
    {
        var tree = PineParser.Parse("//@version=6\nx = ta.sma(close, 14");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal("This opening parenthesis is never closed.", d.Message);
        Assert.Equal(2, d.Span.Line);
        Assert.Equal(11, d.Span.Column);
        Assert.Equal(1, d.Span.Length);
    }

    [Fact]
    public void UnclosedBracketAtEndOfScript()
    {
        var tree = PineParser.Parse("//@version=6\nx = a[1");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.UnclosedBracket, d.Code);
        Assert.Equal("This opening bracket is never closed.", d.Message);
        Assert.Equal(2, d.Span.Line);
        Assert.Equal(6, d.Span.Column);
        Assert.Equal(1, d.Span.Length);
    }

    [Fact]
    public void ExpectedValueAfterOperator()
    {
        var tree = PineParser.Parse("//@version=6\nx = 1 +* 2");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.ExpectedValue, d.Code);
        Assert.Equal("Expected a value after the plus sign, but found an asterisk.", d.Message);
        Assert.Equal(2, d.Span.Line);
        Assert.Equal(8, d.Span.Column);
        Assert.Equal(1, d.Span.Length);
    }

    [Fact]
    public void UnclosedString()
    {
        var tree = PineParser.Parse("//@version=6\ns = \"abc");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.UnclosedString, d.Code);
        Assert.Equal("This opening quote is never closed.", d.Message);
        Assert.Equal(2, d.Span.Line);
        Assert.Equal(5, d.Span.Column);
        Assert.Equal(4, d.Span.Length);
    }

    [Fact]
    public void BadColour()
    {
        var tree = PineParser.Parse("//@version=6\nc = #FF00");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.BadColour, d.Code);
        Assert.Equal("A colour is a hash sign followed by 6 or 8 digits or letters A to F.", d.Message);
        Assert.Equal(2, d.Span.Line);
        Assert.Equal(5, d.Span.Column);
        Assert.Equal(5, d.Span.Length);
    }

    [Fact]
    public void UnknownCharacterAt()
    {
        var tree = PineParser.Parse("//@version=6\nx = 1 @ 2");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.UnknownCharacter, d.Code);
        Assert.Equal("The character @ is not used in Pine Script.", d.Message);
        Assert.Equal(2, d.Span.Line);
        Assert.Equal(7, d.Span.Column);
        Assert.Equal(1, d.Span.Length);
    }

    [Fact]
    public void MissingBodies()
    {
        var ifTree = PineParser.Parse("//@version=6\nif a");
        var ifDiag = Assert.Single(ifTree.Diagnostics);
        Assert.Equal("This if has nothing inside it. Indent the next line by 4 spaces.", ifDiag.Message);
        Assert.Equal(2, ifDiag.Span.Line);
        Assert.Equal(1, ifDiag.Span.Column);
        Assert.Equal(2, ifDiag.Span.Length);

        var forTree = PineParser.Parse("//@version=6\nfor i = 0 to 3");
        var forDiag = Assert.Single(forTree.Diagnostics);
        Assert.Equal("This for has nothing inside it. Indent the next line by 4 spaces.", forDiag.Message);
        Assert.Equal(2, forDiag.Span.Line);
        Assert.Equal(1, forDiag.Span.Column);
        Assert.Equal(3, forDiag.Span.Length);

        var whileTree = PineParser.Parse("//@version=6\nwhile a");
        var whileDiag = Assert.Single(whileTree.Diagnostics);
        Assert.Equal("This while has nothing inside it. Indent the next line by 4 spaces.", whileDiag.Message);
        Assert.Equal(2, whileDiag.Span.Line);
        Assert.Equal(1, whileDiag.Span.Column);
        Assert.Equal(5, whileDiag.Span.Length);

        var switchTree = PineParser.Parse("//@version=6\nswitch");
        var switchDiag = Assert.Single(switchTree.Diagnostics);
        Assert.Equal("This switch has no cases. Indent the next line by 4 spaces.", switchDiag.Message);
        Assert.Equal(2, switchDiag.Span.Line);
        Assert.Equal(1, switchDiag.Span.Column);
        Assert.Equal(6, switchDiag.Span.Length);

        var funcTree = PineParser.Parse("//@version=6\nf(x) =>");
        var funcDiag = Assert.Single(funcTree.Diagnostics);
        Assert.Equal("This function has nothing after the arrow (=>).", funcDiag.Message);
        Assert.Equal(2, funcDiag.Span.Line);
        Assert.Equal(6, funcDiag.Span.Column);
    }

    [Fact]
    public void InconsistentDedent()
    {
        var tree = PineParser.Parse("//@version=6\nif a\n        b = 2\n    c = 3");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.InconsistentDedent, d.Code);
        Assert.Equal("This line's indentation does not match any block above it.", d.Message);
    }

    [Fact]
    public void RecoveryReportsEveryBrokenStatementAndKeepsGoodOnes()
    {
        string source =
            "//@version=6\n" +
            "a = 1\n" +
            "b = 1 +* 2\n" +
            "c = 2\n" +
            "d = 3\n" +
            "e = 1 +* 2\n" +
            "f = 4";
        var tree = PineParser.Parse(source);
        Assert.Equal(2, tree.Diagnostics.Count);
        Assert.Equal(new[] { 3, 6 }, tree.Diagnostics.Select(d => d.Span.Line).OrderBy(x => x));
        var dump = PineSyntaxDump.Statements(tree);
        Assert.Contains("(decl a 1)", dump);
        Assert.Contains("(decl c 2)", dump);
        Assert.Contains("(decl d 3)", dump);
        Assert.Contains("(decl f 4)", dump);
        Assert.DoesNotContain("(decl b", dump);
        Assert.DoesNotContain("(decl e", dump);
    }

    [Fact]
    public void UnclosedParenDoesNotSwallowFollowingStatements()
    {
        string source =
            "//@version=6\n" +
            "x = ta.sma(close, 14\n" +
            "y = a\n" +
            "z = 2";
        var tree = PineParser.Parse(source);
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal("This opening parenthesis is never closed.", d.Message);
        Assert.Equal(2, d.Span.Line);
        var dump = PineSyntaxDump.Statements(tree);
        Assert.Contains("(decl y a)", dump);
        Assert.Contains("(decl z 2)", dump);
    }

    [Fact]
    public void DeepNestingStopsWithDiagnosticNotStackOverflow()
    {
        string source = "//@version=6\nx = " + new string('(', 10000) + "1" + new string(')', 10000);
        var tree = PineParserTestSupport.ParseWithLargeStack(source);
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.TooDeep, d.Code);
        Assert.Equal("This line has too many brackets or calls inside each other.", d.Message);
    }

    [Fact]
    public void ParseNeverThrowsOnOddInput()
    {
        foreach (string source in new[]
                 {
                     "", "   \n\n", "// only comments\n", "\0\0\0", ")))]]]", "x = ((((", "x = \"unterminated",
                     "x = #", "x = 0x1F", "x = 2j", "x = 1_000",
                 })
        {
            var first = PineParser.Parse(source);
            var second = PineParser.Parse(source);
            Assert.Equal(PineSyntaxDump.Statements(first), PineSyntaxDump.Statements(second));
            Assert.Equal(first.Diagnostics.Count, second.Diagnostics.Count);
        }
    }

    [Fact]
    public void HexNumberIsNotAccepted()
    {
        var tree = PineParser.Parse("//@version=6\nx = 0x1F");
        Assert.NotEmpty(tree.Diagnostics);
    }
}
