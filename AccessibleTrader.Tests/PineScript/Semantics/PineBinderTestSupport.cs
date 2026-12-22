using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

internal static class PineBinderTestSupport
{
    public static PineBoundScript BindSource(string source)
    {
        var tree = PineParser.Parse(source);
        Assert.True(tree.Diagnostics.Count == 0,
            "parse: " + string.Join("; ", tree.Diagnostics.Select(d => $"{d.Code} {d.Span.Line}:{d.Span.Column} {d.Message}")));
        return PineBinder.Bind(tree);
    }

    public static PineBoundScript BindBody(string body, int version = 6, string declaration = "indicator(\"t\")")
    {
        string source = $"//@version={version}\n{declaration}\n{body}";
        return BindSource(source);
    }

    public static IReadOnlyList<PineDiagnostic> Diagnostics(string body, int version = 6, string declaration = "indicator(\"t\")") =>
        BindBody(body, version, declaration).Diagnostics;

    public static PineDiagnostic Single(string body, int version = 6, string declaration = "indicator(\"t\")")
    {
        var diagnostics = Diagnostics(body, version, declaration);
        Assert.True(diagnostics.Count == 1,
            "expected 1 diagnostic, got " + diagnostics.Count + ": " +
            string.Join(" | ", diagnostics.Select(d => $"{d.Code} {d.Span.Line}:{d.Span.Column} {d.Message}")));
        return diagnostics[0];
    }

    public static void Clean(string body, int version = 6, string declaration = "indicator(\"t\")")
    {
        var diagnostics = Diagnostics(body, version, declaration);
        Assert.True(diagnostics.Count == 0,
            "expected no diagnostics, got: " +
            string.Join(" | ", diagnostics.Select(d => $"{d.Code} {d.Span.Line}:{d.Span.Column} {d.Message}")));
    }

    public static PineValueType TypeOfInitializer(string body, string name, int version = 6)
    {
        string source = $"//@version={version}\nindicator(\"t\")\n{body}";
        var tree = PineParser.Parse(source);
        Assert.True(tree.Diagnostics.Count == 0,
            "parse: " + string.Join("; ", tree.Diagnostics.Select(d => $"{d.Code} {d.Span.Line}:{d.Span.Column} {d.Message}")));
        var bound = PineBinder.Bind(tree);
        Assert.True(bound.Diagnostics.Count == 0,
            "bind: " + string.Join(" | ", bound.Diagnostics.Select(d => $"{d.Code} {d.Span.Line}:{d.Span.Column} {d.Message}")));
        var decl = tree.Statements.OfType<PineVariableDeclaration>().FirstOrDefault(d => d.Name == name);
        Assert.NotNull(decl);
        var type = bound.TypeOf(decl!.Value);
        Assert.NotNull(type);
        return type!;
    }
}
