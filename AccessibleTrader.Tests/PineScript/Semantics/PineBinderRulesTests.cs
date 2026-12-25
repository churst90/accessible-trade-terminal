using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineBinderRulesTests
{
    public static IEnumerable<object[]> PassingCases()
    {
        (string Name, string Body, int Version, string Declaration)[] cases =
        {
            ("declared variable", "x = 1\ny = x", 6, "indicator(\"t\")"),
            ("built-in variable", "y = close", 6, "indicator(\"t\")"),
            ("user variable shadows built-in variable", "close = 1.0\ny = close", 6, "indicator(\"t\")"),
            ("user function call", "f(x) => x\nv = f(1)", 6, "indicator(\"t\")"),
            ("built-in function call", "v = ta.ema(close, 9)", 6, "indicator(\"t\")"),
            ("parameter named alert calls built-in alert", "f(alert) =>\n    alert(\"x\", alert.freq_once_per_bar_close)\n    alert\nv = f(true)", 6, "indicator(\"t\")"),
            ("user type field", "type P\n    float a\np = P.new()\nv = p.a", 6, "indicator(\"t\")"),
            ("enum member", "enum E\n    A = \"a\"\nv = E.A", 6, "indicator(\"t\")"),
            ("array method", "a = array.new_float(0)\na.push(1.0)", 6, "indicator(\"t\")"),
            ("line method", "l = line.new(0, 1.0, 1, 2.0)\nline.set_x1(l, 3)", 6, "indicator(\"t\")"),
            ("shadowing in inner block", "x = 1\nif close > open\n    x = 2.0\n    y = x", 6, "indicator(\"t\")"),
            ("same function name different parameter count", "f(x) => x\nf(x, y) => x + y\nv = f(1) + f(1, 2)", 6, "indicator(\"t\")"),
            ("reassign declared variable", "x = 1\nx := 2", 6, "indicator(\"t\")"),
            ("compound assign declared variable", "x = 1\nx += 2", 6, "indicator(\"t\")"),
            ("int to float argument", "v = math.sqrt(1)", 6, "indicator(\"t\")"),
            ("const to simple argument", "v = ta.ema(close, 9)", 6, "indicator(\"t\")"),
            ("input to simple argument", "len = input.int(9)\nv = ta.ema(close, len)", 6, "indicator(\"t\")"),
            ("simple to series argument", "len = ta.ema(close, 9)\nv = math.abs(len)", 6, "indicator(\"t\")"),
            ("typed simple parameter given input", "f(simple int n) => n\nlen = input.int(9)\nv = f(len)", 6, "indicator(\"t\")"),
            ("optional argument left out", "plot(close)", 6, "indicator(\"t\")"),
            ("all user type fields optional", "type S\n    int a\n    float b\ns = S.new()", 6, "indicator(\"t\")"),
            ("exact positional count", "v = math.max(1, 2)", 6, "indicator(\"t\")"),
            ("variadic arguments", "v = str.format(\"{0} {1}\", 1, 2)", 6, "indicator(\"t\")"),
            ("known named argument", "plot(series = close, title = \"x\")", 6, "indicator(\"t\")"),
            ("v5 duplicate argument", "plot(close, title = \"a\", title = \"b\")", 5, "indicator(\"t\")"),
            ("overload chooses weakest qualifier", "v = math.abs(close)", 6, "indicator(\"t\")"),
            ("int plus float", "v = 1 + 2.0", 6, "indicator(\"t\")"),
            ("string plus string", "v = \"a\" + \"b\"", 6, "indicator(\"t\")"),
            ("display constants subtract", "plot(close, display = display.all - display.price_scale)", 6, "indicator(\"t\")"),
            ("display simple constant for plot", "plot(close, display = display.none)", 6, "indicator(\"t\")"),
            ("display branches of both kinds", "show = input.bool(true)\nd(s) => s ? display.all : display.data_window\nplot(close, display = d(show))", 6, "indicator(\"t\")"),
            ("v5 number condition", "if 1\n    x = 1", 5, "indicator(\"t\")"),
            ("v6 bool condition", "if close > open\n    x = 1", 6, "indicator(\"t\")"),
            ("v6 explicit comparison", "if not (close == 0)\n    x = 1", 6, "indicator(\"t\")"),
            ("function calls helper", "g(x) => x + 1\nf(x) => g(x)\nv = f(1)", 6, "indicator(\"t\")"),
            ("top-level function and type", "type P\n    int a\nf(x) => x\nv = f(1)", 6, "indicator(\"t\")"),
            ("int to float declaration", "float x = 1", 6, "indicator(\"t\")"),
            ("float variable reassigned int", "float x = 1.0\nx := 2", 6, "indicator(\"t\")"),
            ("float na", "float x = na", 6, "indicator(\"t\")"),
            ("var float na", "var float x = na", 6, "indicator(\"t\")"),
            ("v5 bool na", "bool b = na", 5, "indicator(\"t\")"),
            ("nz on series", "v = nz(close)", 6, "indicator(\"t\")"),
            ("na on series", "v = na(close)", 6, "indicator(\"t\")"),
            ("history on series", "v = close[1]", 6, "indicator(\"t\")"),
            ("history on user variable", "x = close\nv = x[1]", 6, "indicator(\"t\")"),
            ("parenthesised field history", "type P\n    float a\np = P.new()\nv = (p[1]).a", 6, "indicator(\"t\")"),
            ("v5 when argument", "strategy.entry(\"L\", strategy.long, when = close > open)", 5, "strategy(\"s\")"),
            ("v5 transp argument", "plot(close, transp = 50)", 5, "indicator(\"t\")"),
            ("matching tuple names", "[a, b] = request.security(syminfo.tickerid, \"D\", [close, open])\nv = a + b", 6, "indicator(\"t\")"),
            ("break inside loop", "for i = 0 to 3\n    break", 6, "indicator(\"t\")"),
            ("continue inside loop", "for i = 0 to 3\n    continue", 6, "indicator(\"t\")"),
            ("branches int and float", "x = close > open ? 1 : 2.0", 6, "indicator(\"t\")"),
            ("branches int and na", "x = close > open ? 1 : na", 6, "indicator(\"t\")"),
            ("if statement branches int and void", "if close > open\n    x = 1\nelse\n    alert(\"x\")", 6, "indicator(\"t\")"),
            ("void call as statement", "alert(\"hi\")", 6, "indicator(\"t\")"),
            ("variable used as value", "x = 1\ny = x", 6, "indicator(\"t\")"),
            ("built-in type", "float x = 1.0", 6, "indicator(\"t\")"),
            ("array type", "array<float> a = array.new_float(0)", 6, "indicator(\"t\")"),
            ("v6 built-in in v6", "v = ta.rci(close, 9)", 6, "indicator(\"t\")"),
            ("reassign user variable", "x = 1\nx := 2", 6, "indicator(\"t\")"),
            ("export in library", "export f(float x) => x", 6, "library(\"L\")"),
            ("indicator declaration", "x = 1", 6, "indicator(\"t\")"),
            ("strategy declaration", "x = 1", 6, "strategy(\"s\")"),
            ("one declaration", "x = 1", 6, "indicator(\"t\")"),
            ("request at top level", "v = request.security(syminfo.tickerid, \"D\", close)", 5, "indicator(\"t\")"),
            ("request inside function body", "f() =>\n    request.security(syminfo.tickerid, \"D\", close)\nv = f()", 5, "indicator(\"t\")"),
            ("v5 dynamic_requests true inside if", "if close > open\n    v = request.security(syminfo.tickerid, \"D\", close)", 5, "indicator(\"t\", dynamic_requests = true)"),
            ("v6 dynamic requests default inside if", "if close > open\n    v = request.security(syminfo.tickerid, \"D\", close)", 6, "indicator(\"t\")"),
            ("v6 static request at top level", "v = request.security(syminfo.tickerid, \"D\", close)", 6, "indicator(\"t\", dynamic_requests = false)"),
            ("plot at top level", "plot(close)", 6, "indicator(\"t\")"),
            ("plot inside function body", "f() =>\n    plot(close)\nf()", 6, "indicator(\"t\")"),
            ("global changed in top-level block", "x = 1\nif close > open\n    x := 2", 6, "indicator(\"t\")"),
            ("function reads global", "x = 1\nf() => x\nv = f()", 6, "indicator(\"t\")"),
            ("strategy function in strategy", "strategy.entry(\"L\", strategy.long)", 6, "strategy(\"s\")"),
            ("strategy variable in indicator", "x = strategy.long", 6, "indicator(\"t\")"),
            ("variable named matrix calls matrix function", "var matrix = matrix.new<string>(0, 6, na)\nf(a) =>\n    matrix.add_row(matrix, 0, array.from(a))\nf(\"x\")", 6, "indicator(\"t\")"),
            ("function returns last declaration", "f(x) =>\n    y = x + 1\nv = f(1)", 6, "indicator(\"t\")"),
            ("function returns last assignment", "f(x) =>\n    int y = 0\n    y := x\nv = f(1)", 6, "indicator(\"t\")"),
            ("function returns loop value", "f() =>\n    int y = 0\n    for i = 0 to 3\n        y := i\nv = f()", 6, "indicator(\"t\")"),
            ("input enum compared with member", "enum E\n    A = \"a\"\ns = input.enum(E.A)\nv = s == E.A", 6, "indicator(\"t\")"),
            ("array sort one argument", "a = array.new_float(0)\narray.sort(a)", 6, "indicator(\"t\")"),
            ("array fill two arguments", "a = array.new_float(0)\narray.fill(a, 1.0)", 6, "indicator(\"t\")"),
            ("matrix get returns element", "var m = matrix.new<string>(0, 1, na)\nv = matrix.get(m, 0, 0)", 6, "indicator(\"t\")"),
            ("strategy close when v5", "strategy.close(\"L\", when = close > open)", 5, "strategy(\"s\")"),
        };
        foreach (var c in cases)
            yield return new object[] { c.Name, c.Body, c.Version, c.Declaration };
    }

    [Theory]
    [MemberData(nameof(PassingCases))]
    public void PassingCaseGivesNoDiagnostics(string name, string body, int version, string declaration)
    {
        _ = name;
        var diagnostics = PineBinderTestSupport.Diagnostics(body, version, declaration);
        Assert.True(diagnostics.Count == 0,
            $"{name}: " + string.Join(" | ", diagnostics.Select(d => $"{d.Code} {d.Span.Line}:{d.Span.Column} {d.Message}")));
    }

    [Fact]
    public void NoMatchingFormReportsPine2012()
    {
        var d = PineBinderTestSupport.Single("p = plot(close)\nh = hline(50)\nfill(p, h)");
        Assert.Equal(PineDiagnosticCodes.NoMatchingForm, d.Code);
        Assert.Contains("None of the forms of fill takes these arguments,", d.Message);
    }

    [Fact]
    public void V6DuplicateArgumentReportsPine2011()
    {
        var d = PineBinderTestSupport.Single("plot(close, title = \"a\", title = \"b\")");
        Assert.Equal(PineDiagnosticCodes.DuplicateArgument, d.Code);
        Assert.Equal("In version 6, the title argument cannot be given twice.", d.Message);
    }

    [Fact]
    public void V5DynamicRequestsTrueAllowsRequestInBlock()
    {
        var d = PineBinderTestSupport.Diagnostics(
            "if close > open\n    v = request.security(syminfo.tickerid, \"D\", close)", 5, "indicator(\"t\", dynamic_requests = true)");
        Assert.Empty(d);
    }

    [Fact]
    public void V5DynamicRequestsFalseReportsPine2034WithV5Message()
    {
        var d = PineBinderTestSupport.Single(
            "if close > open\n    v = request.security(syminfo.tickerid, \"D\", close)", 5, "indicator(\"t\", dynamic_requests = false)");
        Assert.Equal(PineDiagnosticCodes.RequestInBlock, d.Code);
        Assert.Equal("In version 5, request.security cannot be inside an if, for, while or switch block unless dynamic_requests is on. Move it to the top level, or turn on dynamic_requests in the declaration.", d.Message);
    }

    [Fact]
    public void V6DynamicRequestsFalseReportsPine2034WithV6Message()
    {
        var d = PineBinderTestSupport.Single(
            "if close > open\n    v = request.security(syminfo.tickerid, \"D\", close)", 6, "indicator(\"t\", dynamic_requests = false)");
        Assert.Equal(PineDiagnosticCodes.RequestInBlock, d.Code);
        Assert.Equal("request.security cannot be inside an if, for, while or switch block while dynamic_requests is off. Move it to the top level, or turn on dynamic_requests in the declaration.", d.Message);
    }


    [Fact]
    public void FunctionBodyCannotUseGlobalDeclaredAfterTheFunction()
    {
        var d = PineBinderTestSupport.Single("f() => later\nlater = 1\nv = f()");
        Assert.Equal(PineDiagnosticCodes.UnknownName, d.Code);
        Assert.StartsWith("later is used before it is declared on line", d.Message);
    }

    [Fact]
    public void UserTypeConstructorAcceptsNamedFieldsAndOmitsOthers()
    {
        var d = PineBinderTestSupport.Diagnostics("type S\n    int a\n    float b\ns = S.new(b = 1.0)");
        Assert.Empty(d);
    }

    // Taken from scripts TradingView compiles (checked 2026-12-21).
    [Theory]
    [InlineData("int u = bar_index / 2")]
    [InlineData("int x = 5 / 2")]
    [InlineData("int u = bar_index\nu /= 2")]
    [InlineData("f(int a) => a\nv = f(bar_index / 3)")]
    public void IntDivisionCanBeStoredAsInt(string body) => PineBinderTestSupport.Clean(body);

    [Theory]
    [InlineData("k(simple array<float> w) => array.size(w)\nv = k(close > open ? array.from(1.0) : array.from(2.0))")]
    [InlineData("k(simple matrix<float> m) => matrix.rows(m)\nv = k(close > open ? matrix.new<float>(1, 1) : matrix.new<float>(2, 2))")]
    [InlineData("k(simple map<string, float> m) => m.size()\nv = k(close > open ? map.new<string, float>() : map.new<string, float>())")]
    [InlineData("k(simple label l) => label.get_x(l)\nv = k(label.new(bar_index, close, \"x\"))")]
    [InlineData("k(simple chart.point p) => p.price\nv = k(chart.point.now(close))")]
    public void ReferenceValuesAreNotQualifierChecked(string body) => PineBinderTestSupport.Clean(body);

    [Fact]
    public void ValueParametersAreStillQualifierChecked()
    {
        var d = PineBinderTestSupport.Single("k(simple color c) => c\nv = k(close > open ? color.red : color.blue)");
        Assert.Equal(PineDiagnosticCodes.ArgumentQualifier, d.Code);
    }

    // Corpus scripts use these, but TradingView rejects them in both versions (checked 2026-12-21).
    [Theory]
    [InlineData("v = math.isfinite(close)", 6, PineDiagnosticCodes.UnknownFunction)]
    [InlineData("v = math.isfinite(close)", 5, PineDiagnosticCodes.UnknownFunction)]
    [InlineData("v = ta.highest(close > open, 4)", 5, PineDiagnosticCodes.ArgumentType)]
    [InlineData("v = ta.lowest(close > open, 4)", 6, PineDiagnosticCodes.ArgumentType)]
    public void TradingViewRejectsTheseToo(string body, int version, string code) =>
        Assert.Equal(code, PineBinderTestSupport.Single(body, version).Code);

    // Not in the v6 reference, but TradingView compiles them (checked 2026-12-21); halftrend.pine uses them.
    [Theory]
    [InlineData("a = ta.highest(5)")]
    [InlineData("b = ta.highestbars(5)")]
    [InlineData("c = ta.lowest(5)")]
    public void OneArgumentHighestAndLowestBind(string body) => PineBinderTestSupport.Clean(body);
}
