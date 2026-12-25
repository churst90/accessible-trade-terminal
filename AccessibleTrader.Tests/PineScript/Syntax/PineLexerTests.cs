using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLexerTests
{
    [Fact]
    public void KeywordsAndContextualNames()
    {
        var result = PineLexer.Lex("input.int(14, type = 1, series = 2, method = 3, enum = 4)");
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.Tokens, t => t.Kind == PineTokenKind.Name && t.Text == "input");
        Assert.Contains(result.Tokens, t => t.Kind == PineTokenKind.Name && t.Text == "type");
        Assert.Contains(result.Tokens, t => t.Kind == PineTokenKind.Name && t.Text == "series");
        Assert.Contains(result.Tokens, t => t.Kind == PineTokenKind.Name && t.Text == "method");
        Assert.Contains(result.Tokens, t => t.Kind == PineTokenKind.Name && t.Text == "enum");
    }

    [Theory]
    [InlineData("14", PineTokenKind.Number)]
    [InlineData("1.5", PineTokenKind.Number)]
    [InlineData(".5", PineTokenKind.Number)]
    [InlineData("1.", PineTokenKind.Number)]
    [InlineData("1e10", PineTokenKind.Number)]
    [InlineData("1.5e-3", PineTokenKind.Number)]
    [InlineData("2E+4", PineTokenKind.Number)]
    [InlineData("#RRGGBB", PineTokenKind.Invalid)]
    public void NumbersAndColours(string text, PineTokenKind expectedKind)
    {
        string source = text == "#RRGGBB" ? "#FF0000" : text;
        if (text == "#RRGGBB") expectedKind = PineTokenKind.Colour;
        var result = PineLexer.Lex(source);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(expectedKind, result.Tokens[0].Kind);
        Assert.Equal(source, result.Tokens[0].Text);
    }

    [Fact]
    public void NoHexOctalBinaryOrImaginaryNumbers()
    {
        var hex = PineLexer.Lex("0x1F");
        Assert.Equal(PineTokenKind.Number, hex.Tokens[0].Kind);
        Assert.Equal("0", hex.Tokens[0].Text);
        Assert.Equal(PineTokenKind.Name, hex.Tokens[1].Kind);

        var binary = PineLexer.Lex("0b101");
        Assert.Equal("0", binary.Tokens[0].Text);
        var octal = PineLexer.Lex("0o17");
        Assert.Equal("0", octal.Tokens[0].Text);
        var imaginary = PineLexer.Lex("2j");
        Assert.Equal("2", imaginary.Tokens[0].Text);
        Assert.Equal("j", imaginary.Tokens[1].Text);
    }

    [Theory]
    [InlineData("\"a\\\"b\"", "a\"b")]
    [InlineData("'it\\'s'", "it's")]
    [InlineData("\"line\\nnext\"", "line\nnext")]
    [InlineData("\"tab\\tend\"", "tab\tend")]
    [InlineData("\"back\\\\slash\"", "back\\slash")]
    [InlineData("\"\\\u2191\"", "\u2191")]
    [InlineData("\"a\n      b\"", "ab")]
    public void StringValues(string source, string expected)
    {
        var result = PineLexer.Lex(source);
        Assert.Empty(result.Diagnostics);
        Assert.Equal(PineTokenKind.String, result.Tokens[0].Kind);
        Assert.Equal(expected, PineLexer.UnescapeString(result.Tokens[0].Text));
    }

    [Fact]
    public void UnclosedStringReportsAtOpeningQuote()
    {
        var result = PineLexer.Lex("s = \"abc");
        var d = Assert.Single(result.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.UnclosedString, d.Code);
        Assert.Equal("This opening quote is never closed.", d.Message);
        Assert.Equal(5, d.Span.Column);
        Assert.Equal(4, d.Span.Length);
    }

    [Fact]
    public void CommentsAndAnnotations()
    {
        var result = PineLexer.Lex("//@version=6\n//@description Foo bar\nx = 1 // note\n");
        Assert.Empty(result.Diagnostics);
        Assert.Equal(2, result.Annotations.Count);
        Assert.Equal("version", result.Annotations[0].Name);
        Assert.Equal("6", result.Annotations[0].Text);
        Assert.Equal("description", result.Annotations[1].Name);
        Assert.Equal("Foo bar", result.Annotations[1].Text);
        var comment = Assert.Single(result.Comments);
        Assert.Equal("// note", comment.Text);
    }

    [Fact]
    public void AnAnnotationMayHaveSpacesAfterTheSlashes()
    {
        // TradingView's own RelativeValue library begins "// @version=6".
        var result = PineLexer.Lex("// @version=6\n//\t@description Foo\n// note @version=5\n");
        Assert.Empty(result.Diagnostics);
        Assert.Equal(2, result.Annotations.Count);
        Assert.Equal("version", result.Annotations[0].Name);
        Assert.Equal("6", result.Annotations[0].Text);
        Assert.Equal("description", result.Annotations[1].Name);
        var comment = Assert.Single(result.Comments);
        Assert.Equal("// note @version=5", comment.Text);

        var tree = PineParser.Parse("// @version=6\nindicator(\"x\")\nplot(close)\n");
        Assert.Equal(6, tree.Version);
        Assert.Empty(tree.Diagnostics);
    }

    [Fact]
    public void ColourTokenKeepsSourceText()
    {
        var result = PineLexer.Lex("#FF000080 #ff00aa");
        Assert.Empty(result.Diagnostics);
        Assert.Equal("#FF000080", result.Tokens[0].Text);
        Assert.Equal("#ff00aa", result.Tokens[1].Text);
    }

    [Fact]
    public void BadColourDiagnostic()
    {
        var result = PineLexer.Lex("c = #FF00");
        var d = Assert.Single(result.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.BadColour, d.Code);
        Assert.Equal("A colour is a hash sign followed by 6 or 8 digits or letters A to F.", d.Message);
        Assert.Equal("#FF00", result.Tokens.Single(t => t.Kind == PineTokenKind.Invalid).Text);
    }

    [Fact]
    public void IndentAndDedentTokens()
    {
        var result = PineLexer.Lex("a = 1\n    b = 2\n        c = 3\n    d = 4\ne = 5\n");
        Assert.Empty(result.Diagnostics);
        var kinds = result.Tokens.Select(t => t.Kind).ToList();
        Assert.Equal(2, kinds.Count(k => k == PineTokenKind.Indent));
        Assert.Equal(2, kinds.Count(k => k == PineTokenKind.Dedent));
        Assert.Equal(PineTokenKind.Eof, kinds[^1]);
    }

    [Fact]
    public void TabCountsAsFourIndentAndOneColumn()
    {
        var result = PineLexer.Lex("x = 1\n\ty = 2\n");
        Assert.Empty(result.Diagnostics);
        var y = result.Tokens.First(t => t.Kind == PineTokenKind.Name && t.Text == "y");
        Assert.Equal(2, y.Span.Line);
        Assert.Equal(2, y.Span.Column);
        Assert.Contains(result.Tokens, t => t.Kind == PineTokenKind.Indent);
    }

    [Fact]
    public void CarriageReturnAndLoneCrEndLines()
    {
        var crlf = PineLexer.Lex("x = 1\r\ny = 2\r\n");
        var cr = PineLexer.Lex("x = 1\ry = 2\r");
        Assert.Empty(crlf.Diagnostics);
        Assert.Empty(cr.Diagnostics);
        var y1 = crlf.Tokens.First(t => t.Kind == PineTokenKind.Name && t.Text == "y");
        var y2 = cr.Tokens.First(t => t.Kind == PineTokenKind.Name && t.Text == "y");
        Assert.Equal(2, y1.Span.Line);
        Assert.Equal(1, y1.Span.Column);
        Assert.Equal(2, y2.Span.Line);
        Assert.Equal(1, y2.Span.Column);
    }

    [Fact]
    public void ContinuationAfterOperatorAndNonMultipleOfFourIndent()
    {
        var result = PineLexer.Lex("x = a +\n     b\ny = a\n   + b\n");
        Assert.Empty(result.Diagnostics);
        Assert.DoesNotContain(result.Tokens, t => t.Kind == PineTokenKind.Indent);
    }

    [Fact]
    public void FirstStatementIndentedIsError()
    {
        var result = PineLexer.Lex("    x = 1\n");
        var d = Assert.Single(result.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.FirstStatementIndented, d.Code);
    }

    [Fact]
    public void InconsistentDedentIsError()
    {
        var result = PineLexer.Lex("a = 1\n        b = 2\n    c = 3\n");
        Assert.Contains(result.Diagnostics, d => d.Code == PineDiagnosticCodes.InconsistentDedent);
    }

    [Fact]
    public void UnknownCharacterIsReported()
    {
        var result = PineLexer.Lex("x = 1 @ 2");
        var d = Assert.Single(result.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.UnknownCharacter, d.Code);
        Assert.Equal("The character @ is not used in Pine Script.", d.Message);
        Assert.Equal(7, d.Span.Column);
    }

    [Fact]
    public void NonAsciiAndNullInStringsAndNamesDoNotThrow()
    {
        var result = PineLexer.Lex("\"caf\u00e9 \u00b5\"\nx\u00e9 = 1\n\0");
        Assert.NotEmpty(result.Diagnostics);
        Assert.Contains(result.Tokens, t => t.Kind == PineTokenKind.String);
    }
}
