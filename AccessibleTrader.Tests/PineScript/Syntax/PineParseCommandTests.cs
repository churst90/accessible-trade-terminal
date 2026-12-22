using AccessibleTrader.StrategyLab.PineParse;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineParseCommandTests
{
    [Fact]
    public void ReportsRejectsAndSummary()
    {
        string dir = TestTemp.NewDir("pine-parse-");
        try
        {
            File.WriteAllText(Path.Combine(dir, "good.pine"), "//@version=6\nx = 1\n");
            File.WriteAllText(Path.Combine(dir, "bad.pine"), "//@version=6\nx = 1 +* 2\n");
            var output = new StringWriter();
            var error = new StringWriter();
            int exit = PineParseCommand.Run(new[] { dir }, output, error);
            Assert.Equal(0, exit);
            string text = output.ToString();
            string badPath = Path.Combine(dir, "bad.pine");
            Assert.Contains($"{badPath}: line 2, column 8: Expected a value after the plus sign, but found an asterisk.", text);
            Assert.Contains("Parsed 1 of 2 files with no problems; 1 files have problems.", text);
            Assert.Equal(string.Empty, error.ToString());
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void WritesTsvAndComparesWithPyneVerdicts()
    {
        string dir = TestTemp.NewDir("pine-parse-compare-");
        try
        {
            File.WriteAllText(Path.Combine(dir, "good.pine"), "//@version=6\nx = 1\n");
            File.WriteAllText(Path.Combine(dir, "bad.pine"), "//@version=6\nx = 1 +* 2\n");
            string tsv = Path.Combine(dir, "out.tsv");
            string verdicts = Path.Combine(dir, "verdicts.tsv");
            File.WriteAllText(verdicts,
                "good.pine\tACCEPT\t0.10\t\n" +
                "bad.pine\tREJECT\t0.20\tSyntaxError: nope\n");
            var output = new StringWriter();
            var error = new StringWriter();
            int exit = PineParseCommand.Run(
                new[] { dir, "--compare", verdicts, "--tsv", tsv }, output, error);
            Assert.Equal(0, exit);
            string text = output.ToString();
            Assert.Contains("Both accept: 1.", text);
            Assert.Contains("Both reject: 1.", text);
            Assert.Contains("pynescript timed out or has no verdict: 0", text);
            var lines = File.ReadAllLines(tsv);
            Assert.Equal(2, lines.Length);
            Assert.Contains(lines, l => l.Contains("good.pine\tACCEPT\t"));
            Assert.Contains(lines, l => l.Contains("bad.pine\tREJECT\t") &&
                l.EndsWith("Expected a value after the plus sign, but found an asterisk."));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public void BadArgumentsExitTwo()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        Assert.Equal(2, PineParseCommand.Run(Array.Empty<string>(), output, error));
        Assert.Equal(2, PineParseCommand.Run(new[] { "--nope" }, output, error));
        Assert.Equal(2, PineParseCommand.Run(new[] { "--tsv" }, output, error));
        Assert.Equal(2, PineParseCommand.Run(new[] { "definitely-missing-file.pine" }, output, error));
    }
}
