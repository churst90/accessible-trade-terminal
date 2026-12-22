using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Tests;

internal static class PineParserTestSupport
{
    public static PineSyntaxTree Parse(params string[] lines) =>
        PineParser.Parse("//@version=6\n" + string.Join("\n", lines));

    public static PineSyntaxTree ParseSource(string source) => PineParser.Parse(source);

    public static string Dump(params string[] lines) => PineSyntaxDump.Statements(Parse(lines));

    public static string DumpSource(string source) => PineSyntaxDump.Statements(PineParser.Parse(source));
}
