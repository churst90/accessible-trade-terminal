using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>
/// Diagnostics are heard through a screen reader, which at its default punctuation level says nothing for
/// a bare comma, dot, bracket or colon. These pin that symbols are named in words, short keywords are
/// introduced as words, and an operator left with no value is reported on its own line.
/// </summary>
public class PineSpokenMessageTests
{
    private static PineDiagnostic Single(string body) =>
        Assert.Single(PineParser.Parse("//@version=6\n" + body).Diagnostics);

    [Theory]
    [InlineData("x = f(1,,2)", "Expected a value in the argument list, but found a comma.")]
    [InlineData("x = )", "Expected a value after the equals sign, but found a closing parenthesis.")]
    [InlineData("x = a.+1", "Expected a name after the dot, but found a plus sign.")]
    [InlineData("x = (1 ,", "Expected a closing parenthesis, but found a comma.")]
    [InlineData("x = a ? 1 2", "Expected a colon after the true branch of the condition, but found 2.")]
    [InlineData("x = 1 * ]", "Expected a value after the asterisk, but found a closing bracket.")]
    [InlineData("for i = 0 by 2\n    x = i", "Expected the word to after the start of the loop, but found the word by.")]
    public void SymbolsAndShortWordsAreNamed(string body, string message) =>
        Assert.Equal(message, Single(body).Message);

    [Fact]
    public void NoMessageEndsInBarePunctuation()
    {
        string[] bodies = { "x = f(1,,2)", "x = )", "x = a.+1", "x = (1 ,", "x = 1 * ]", "x = [1 2", "x = 1 ? :" };
        foreach (string body in bodies)
        {
            string message = Single(body).Message;
            Assert.Matches(@"[A-Za-z0-9)>]\.$", message);
            Assert.DoesNotMatch(@"found [,.()\[\]:?*+=<>/%-]", message);
        }
    }

    [Fact]
    public void NonAsciiCharacterIsShownWithItsCode()
    {
        var d = Single("x = é");
        Assert.Equal(PineDiagnosticCodes.UnknownCharacter, d.Code);
        Assert.Equal("The character é (U+00E9) is not used in Pine Script.", d.Message);
    }

    [Fact]
    public void ElseWithoutIfIsNamed()
    {
        var tree = PineParser.Parse("//@version=6\nx = 1\nelse\n    x := 2\ny = 3");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.ElseWithoutIf, d.Code);
        Assert.Equal("This else has no matching if above it at the same indentation.", d.Message);
        Assert.Equal(3, d.Span.Line);
        Assert.Equal(1, d.Span.Column);
        Assert.Contains("(decl y 3)", PineSyntaxDump.Statements(tree));
    }

    [Fact]
    public void OperatorWithNothingAfterItIsReportedOnItsOwnLine()
    {
        var tree = PineParser.Parse("//@version=6\nentryLong =\nx = 1");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.ExpectedValue, d.Code);
        Assert.Equal("Expected a value after the equals sign, but found the end of the line.", d.Message);
        Assert.Equal(2, d.Span.Line);
        Assert.Equal(12, d.Span.Column);
        Assert.Equal("(decl x 1)", PineSyntaxDump.Statements(tree).Trim());
    }

    [Fact]
    public void OperatorInsideABlockWithNothingAfterItIsReportedOnItsOwnLine()
    {
        var tree = PineParser.Parse("//@version=6\nif close > open\n    a = close +\n    b = 1\nc = 2");
        var d = Assert.Single(tree.Diagnostics);
        Assert.Equal(3, d.Span.Line);
        Assert.Equal("Expected a value after the plus sign, but found the end of the line.", d.Message);
        Assert.Contains("(decl c 2)", PineSyntaxDump.Statements(tree));
    }

    [Theory]
    [InlineData("x = close +\n     open")]
    [InlineData("x = close >\n  open")]
    [InlineData("x = close and\n    open > 1")]
    [InlineData("x = f(1,\n2)")]
    [InlineData("x = cond ?\n     1 :\n     2")]
    [InlineData("x = a or\n     b")]
    public void OperatorFollowedByAContinuationStillJoins(string body) =>
        Assert.Empty(PineParser.Parse("//@version=6\n" + body).Diagnostics);
}
