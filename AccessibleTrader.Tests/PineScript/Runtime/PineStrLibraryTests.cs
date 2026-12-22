using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineStrLibraryTests
{
    [Fact]
    public void TextFunctionsMatchHandWorkedValues()
    {
        const string source = """
//@version=6
indicator("str")
plot(str.length("abc"), "len")
plot(str.pos("abcabc", "bc"), "pos")
plot(str.pos("abc", "z"), "missing")
plot(str.contains("abc", "b") ? 1 : 0, "has")
plot(str.startswith("abc", "ab") ? 1 : 0, "starts")
plot(str.endswith("abc", "bc") ? 1 : 0, "ends")
plot(str.upper("Ab") == "AB" ? 1 : 0, "upper")
plot(str.lower("Ab") == "ab" ? 1 : 0, "lower")
plot(str.trim("  x  ") == "x" ? 1 : 0, "trim")
plot(str.substring("abcdef", 2, 4) == "cd" ? 1 : 0, "sub")
plot(str.replace("a-b-c", "-", "+", 1) == "a-b+c" ? 1 : 0, "rep")
plot(str.replace_all("a-b-c", "-", "+") == "a+b+c" ? 1 : 0, "repall")
plot(str.repeat("ab", 3, "-") == "ab-ab-ab" ? 1 : 0, "repeat")
parts = str.split("a,b,c", ",")
plot(array.size(parts), "parts")
plot(str.match("abc123", "\\d+") == "123" ? 1 : 0, "match")
plot(str.match("abc", "\\d+") == "" ? 1 : 0, "nomatch")
plot(str.tonumber("  -.5 "), "number")
plot(na(str.tonumber("1,000")) ? 1 : 0, "bad1")
plot(na(str.tonumber("0x10")) ? 1 : 0, "bad2")
plot(na(str.tonumber("1e3")) ? 1 : 0, "bad3")
plot(str.tostring(na) == "NaN" ? 1 : 0, "nan")
plot(str.format("{0}/{1,number,#.##}", 1, 1.236) == "1/1.24" ? 1 : 0, "fmt")
plot(str.format_time(0, "yyyy-MM-dd", "UTC") == "1970-01-01" ? 1 : 0, "ftime")
""";
        var runner = PineRuntimeTestSupport.Run(source, 1);
        Assert.Null(runner.Error);
        Assert.Equal(3.0, PineRuntimeTestSupport.Plot(runner, "len")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "pos")[0]);
        Assert.True(double.IsNaN(PineRuntimeTestSupport.Plot(runner, "missing")[0]));
        Assert.Equal(3.0, PineRuntimeTestSupport.Plot(runner, "parts")[0]);
        foreach (string title in new[]
                 {
                     "has", "starts", "ends", "upper", "lower", "trim", "sub", "rep", "repall",
                     "repeat", "match", "nomatch", "bad1", "bad2", "bad3", "nan", "ftime"
                 })
            Assert.True(PineRuntimeTestSupport.Plot(runner, title)[0] == 1.0, title);
        Assert.Equal(-0.5, PineRuntimeTestSupport.Plot(runner, "number")[0]);
        Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, "fmt")[0]);
    }

    [Fact]
    public void FormattingAndBoundsMatchWorkedRules()
    {
        const string source = """
//@version=6
indicator("fmt")
plot(str.length("abc"), "splitCount")
plot(str.pos("abc", "z"), "missing")
plot(str.substring("abcdef", 1, 3) == "bc" ? 1 : 0, "sub")
plot(str.format("{0}", 1234.5678) == "1,234.568" ? 1 : 0, "group")
plot(str.tostring(0.015, "#.##") == "0.02" ? 1 : 0, "round")
plot(str.tostring(2.5, "#") == "3" ? 1 : 0, "halfup")
plot(str.tostring(0, "#,###.0") == ".0" ? 1 : 0, "zero")
plot(str.tostring(-0.6, "#,###.0") == "-.6" ? 1 : 0, "negative")
plot(str.tostring(-0.0006, "#.##") == "0" ? 1 : 0, "minuszero")
plot(str.tostring(4.938, format.percent) == "4.94%" ? 1 : 0, "percent")
plot(str.tostring(na, format.percent) == "NaN%" ? 1 : 0, "percentna")
""";
        var runner = PineRuntimeTestSupport.Run(source, 1);
        Assert.Null(runner.Error);
        Assert.Equal(3.0, PineRuntimeTestSupport.Plot(runner, "splitCount")[0]);
        Assert.True(double.IsNaN(PineRuntimeTestSupport.Plot(runner, "missing")[0]));
        foreach (string title in new[]
                 {
                     "sub", "group", "round", "halfup", "zero", "negative", "minuszero",
                     "percent", "percentna"
                 })
            Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, title)[0]);
    }

    [Fact]
    public void RepeatZeroAndInvalidNumbersAndSplitEmptyAreHandled()
    {
        const string source = """
//@version=6
indicator("edge")
plot(str.repeat("ab", 0, "-") == "" ? 1 : 0, "emptyRepeat")
plot(array.size(str.split("abc", "")) == 3 ? 1 : 0, "splitEmpty")
plot(na(str.tonumber("abc")) ? 1 : 0, "bad")
plot(str.replace("abc", "z", "q", 0) == "abc" ? 1 : 0, "noMatchReplace")
""";
        var runner = PineRuntimeTestSupport.Run(source, 1);
        Assert.Null(runner.Error);
        foreach (string title in new[] { "emptyRepeat", "splitEmpty", "bad", "noMatchReplace" })
            Assert.Equal(1.0, PineRuntimeTestSupport.Plot(runner, title)[0]);
    }
}
