using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.Tests;

internal static class PineParserTestSupport
{
    public static PineSyntaxTree Parse(params string[] lines) =>
        PineParser.Parse("//@version=6\n" + string.Join("\n", lines));

    public static PineSyntaxTree ParseSource(string source) => PineParser.Parse(source);

    public static string Dump(params string[] lines) => PineSyntaxDump.Statements(Parse(lines));

    public static string DumpSource(string source) => PineSyntaxDump.Statements(PineParser.Parse(source));

    public static PineSyntaxTree ParseWithLargeStack(string source)
    {
        PineSyntaxTree? tree = null;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                tree = PineParser.Parse(source);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        }, 256 * 1024 * 1024);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new Exception("parse threw", failure);
        return tree!;
    }
}
