using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineParserGoldenTests
{
    public static IEnumerable<object[]> Cases()
    {
        yield return new object[] { "x = a + b * c", "(decl x (+ a (* b c)))" };
        yield return new object[] { "x = (a + b) * c", "(decl x (* (+ a b) c))" };
        yield return new object[] { "x = a - b - c", "(decl x (- (- a b) c))" };
        yield return new object[] { "x = -a[1]", "(decl x (neg (hist a 1)))" };
        yield return new object[] { "x = not a and b or c", "(decl x (or (and (not a) b) c))" };
        yield return new object[] { "x = a > b == c < d", "(decl x (== (> a b) (< c d)))" };
        yield return new object[] { "x = c ? a : d ? e : f", "(decl x (?: c a (?: d e f)))" };
        yield return new object[] { "x = a ? b : c + 1", "(decl x (?: a b (+ c 1)))" };
        yield return new object[] { "x = ta.sma(close, 14)[1]", "(decl x (hist (call (member ta sma) close 14) 1))" };
        yield return new object[] { "x = (high + low)[2] / 2", "(decl x (/ (hist (+ high low) 2) 2))" };
        yield return new object[] { "plot(x, \"My plot\", color = color.new(color.red, 50), linewidth=2)", "(call plot x \"My plot\" (arg color (call (member color new) (member color red) 50)) (arg linewidth 2))" };
        yield return new object[] { "var float s = na", "(decl var {float} s na)" };
        yield return new object[] { "varip int n = 0", "(decl varip {int} n 0)" };
        yield return new object[] { "series float y = close", "(decl {series float} y close)" };
        yield return new object[] { "var a = array.new<float>(0)", "(decl var a (call (member array new) (targs {float}) 0))" };
        yield return new object[] { "float[] b = array.new_float(5, 0.0)", "(decl {float[]} b (call (member array new_float) 5 0.0))" };
        yield return new object[] { "map<string,float> m = map.new<string, float>()", "(decl {map<string, float>} m (call (member map new) (targs {string} {float})))" };
        yield return new object[] { "s := s + 1\ns += 1", "(:= s (+ s 1))\n(+= s 1)" };
        yield return new object[] { "[m, sig, h] = ta.macd(close, 12, 26, 9)", "(tdecl (m sig h) (call (member ta macd) close 12 26 9))" };
        yield return new object[] { "x = a +\n     b", "(decl x (+ a b))" };
        yield return new object[] { "x = ta.sma(close,\n  14)\ny = a\n   + b", "(decl x (call (member ta sma) close 14))\n(decl y (+ a b))" };
        yield return new object[] { "f(x, y = 2) => x + y", "(func f (param x) (param y 2) (+ x y))" };
        yield return new object[] { "f(float src, simple int len = 14) =>\n    s = ta.sma(src, len)\n    s * 2", "(func f (param {float} src) (param {simple int} len 14) (block (decl s (call (member ta sma) src len)) (* s 2)))" };
        yield return new object[] { "if a > b\n    x := 1\nelse if a < b\n    x := 2\nelse\n    x := 3", "(if (> a b) (block (:= x 1)) (elif (< a b) (block (:= x 2))) (else (block (:= x 3))))" };
        yield return new object[] { "y = if a\n    1\nelse\n    2", "(decl y (if a (block 1) (else (block 2))))" };
        yield return new object[] { "z = switch mode\n    \"A\" => 1\n    \"B\" =>\n        t = 2\n        t\n    => 0", "(decl z (switch mode (case \"A\" 1) (case \"B\" (block (decl t 2) t)) (default 0)))" };
        yield return new object[] { "switch\n    a > b => x := 1\n    => x := 0", "(switch (case (> a b) (:= x 1)) (default (:= x 0)))" };
        yield return new object[] { "for i = 0 to len - 1 by 2\n    s += close[i]", "(for i 0 (- len 1) (by 2) (block (+= s (hist close i))))" };
        yield return new object[] { "for [i, v] in arr\n    if v > 0\n        break\n    continue", "(forin (i v) arr (block (if (> v 0) (block (break))) (continue)))" };
        yield return new object[] { "for v in arr\n    s += v", "(forin v arr (block (+= s v)))" };
        yield return new object[] { "while i < 10\n    i += 1", "(while (< i 10) (block (+= i 1)))" };
        yield return new object[] { "type Pivot\n    float price = na\n    int bar\n    chart.point pt", "(type Pivot (field {float} price na) (field {int} bar) (field {chart.point} pt))" };
        yield return new object[] { "method update(Pivot this, float p) =>\n    this.price := p", "(func method update (param {Pivot} this) (param {float} p) (block (:= (member this price) p)))" };
        yield return new object[] { "enum Mode\n    fast = \"Fast\"\n    slow", "(enum Mode (item fast \"Fast\") (item slow))" };
        yield return new object[] { "import TradingView/ta/7 as tav", "(import TradingView ta 7 tav)" };
        yield return new object[] { "export f(x) => x", "(func export f (param x) x)" };
        yield return new object[] { "p = Pivot.new(close, bar_index)", "(decl p (call (member Pivot new) close bar_index))" };
        yield return new object[] { "a = 1, b = 2", "(decl a 1)\n(decl b 2)" };
        yield return new object[] { "f() => [a, b]", "(func f (tuple a b))" };
        yield return new object[] { "c = #FF000080\ns = 'it\\'s'\nn = 1e-3\nm = .5\nt = true", "(decl c #FF000080)\n(decl s 'it\\'s')\n(decl n 1e-3)\n(decl m .5)\n(decl t true)" };
        yield return new object[] { "i = input.int(14, \"Length\", minval = 1)", "(decl i (call (member input int) 14 \"Length\" (arg minval 1)))" };
        yield return new object[] { "x = not na(a)", "(decl x (not (call na a)))" };
        yield return new object[] { "for i = 0 to 3\n    if i == 2\n        x := i\ny = 1", "(for i 0 3 (block (if (== i 2) (block (:= x i)))))\n(decl y 1)" };
        yield return new object[] { "for i = 0 to 3\n\tif i == 2\n\t\tx := i\ny = 1", "(for i 0 3 (block (if (== i 2) (block (:= x i)))))\n(decl y 1)" };
        yield return new object[] { "x = a // trailing comment\n\n    // indented comment\ny = b", "(decl x a)\n(decl y b)" };
        yield return new object[] { "type Bar\n    varip float v = 0.0", "(type Bar (field varip {float} v 0.0))" };
        yield return new object[] { "x = a % b\nx2 = -1\nx3 = +a", "(decl x (% a b))\n(decl x2 (neg 1))\n(decl x3 (pos a))" };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Golden(string source, string expected)
    {
        var tree = PineParserTestSupport.ParseSource("//@version=6\n" + source);
        Assert.Empty(tree.Diagnostics);
        Assert.Equal(expected, PineSyntaxDump.Statements(tree));
    }

    [Fact]
    public void AnnotationAndLiteralValues()
    {
        var tree = PineParser.Parse("//@version=6\n//@description Foo bar\nindicator(\"t\")\n");
        Assert.Empty(tree.Diagnostics);
        Assert.Equal(6, tree.Version);
        Assert.Equal(2, tree.Annotations.Count);
        Assert.Equal("version", tree.Annotations[0].Name);
        Assert.Equal("6", tree.Annotations[0].Text);
        Assert.Equal("description", tree.Annotations[1].Name);
        Assert.Equal("Foo bar", tree.Annotations[1].Text);

        var str = PineParser.Parse("//@version=6\nx = \"a\\\"b\"\ny = #FF000080\nz = 1e-3\nw = 14\nv = \"one\n  two\"\n");
        Assert.Empty(str.Diagnostics);
        var decls = str.Statements.OfType<PineVariableDeclaration>().ToList();
        var strLit = Assert.IsType<PineLiteralExpression>(decls[0].Value);
        Assert.Equal(PineLiteralKind.String, strLit.Kind);
        Assert.Equal("a\"b", strLit.Value);
        var colour = Assert.IsType<PineLiteralExpression>(decls[1].Value);
        Assert.Equal(PineLiteralKind.Colour, colour.Kind);
        Assert.Equal(0x80FF0000u, colour.Value);
        var flt = Assert.IsType<PineLiteralExpression>(decls[2].Value);
        Assert.Equal(PineLiteralKind.Float, flt.Kind);
        Assert.Equal(1e-3, Assert.IsType<double>(flt.Value), 12);
        var integer = Assert.IsType<PineLiteralExpression>(decls[3].Value);
        Assert.Equal(PineLiteralKind.Int, integer.Kind);
        Assert.Equal(14L, integer.Value);
        var wrapped = Assert.IsType<PineLiteralExpression>(decls[4].Value);
        Assert.Equal("onetwo", wrapped.Value);
    }

    [Fact]
    public void SpansCoverCallAndTabColumn()
    {
        var tree = PineParser.Parse("//@version=6\nx = ta.sma(close, 14)");
        var decl = Assert.IsType<PineVariableDeclaration>(Assert.Single(tree.Statements));
        var call = Assert.IsType<PineCallExpression>(decl.Value);
        Assert.Equal(2, call.Span.Line);
        Assert.Equal(5, call.Span.Column);
        Assert.Equal(21, call.Span.EndColumn);
        var callee = Assert.IsType<PineMemberExpression>(call.Callee);
        var close = Assert.IsType<PineNameExpression>(call.Arguments[0].Value);
        Assert.Equal(12, close.Span.Column);
        _ = callee;

        var tabTree = PineParser.Parse("//@version=6\nif a\n\tx := 1");
        var ifExpr = Assert.IsType<PineExpressionStatement>(tabTree.Statements[0]).Expression as PineIfExpression;
        var inner = Assert.IsType<PineBlockStatement>(Assert.IsType<PineIfExpression>(ifExpr!).Then);
        var reassign = Assert.IsType<PineReassignment>(inner.Statements[0]);
        Assert.Equal(2, reassign.Span.Column);
        Assert.Equal(3, reassign.Span.Line);
    }

    [Fact]
    public void SwitchValueStatementFollowedByTupleDeclaration()
    {
        string source =
            "//@version=6\n" +
            "mode := switch flag\n" +
            "    \"A\" => 1\n" +
            "\n" +
            "[a, b] = ta.macd(close, 12, 26, 9)";
        var tree = PineParser.Parse(source);
        Assert.Empty(tree.Diagnostics);
        Assert.Equal(
            "(:= mode (switch flag (case \"A\" 1)))\n(tdecl (a b) (call (member ta macd) close 12 26 9))",
            PineSyntaxDump.Statements(tree));
    }

    [Fact]
    public void MultilineCallInsideParensWithBlockIndentDoesNotEndStatement()
    {
        var tree = PineParserTestSupport.Parse("x = ta.sma(", "    close,", "    14)");
        Assert.Empty(tree.Diagnostics);
        Assert.Equal("(decl x (call (member ta sma) close 14))", PineSyntaxDump.Statements(tree));
    }

    [Fact]
    public void ALongFunctionHeaderMayCloseOnALineOfItsOwn()
    {
        // TradingView's RelativeValue library writes long headers this way.
        var tree = PineParserTestSupport.Parse(
            "export averageAtTime(",
            "    series float source, simple int length = 5",
            ") =>",
            "    source * length",
            "[a, b] = [",
            "    1, 2",
            "]");
        Assert.Empty(tree.Diagnostics);
        Assert.Equal(
            "(func export averageAtTime (param {series float} source) (param {simple int} length 5) (block (* source length)))\n" +
            "(tdecl (a b) (tuple 1 2))",
            PineSyntaxDump.Statements(tree));
    }

    [Fact]
    public void LinesIndentedByNonMultipleOfFourContinuePreviousLine()
    {
        Assert.Equal("(decl x (* a b))", PineParserTestSupport.Dump("x = a", "  * b"));
        Assert.Equal("(decl x (* a b))", PineParserTestSupport.Dump("x = a", "   * b"));
    }
}
