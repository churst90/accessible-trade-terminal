using System.Text.RegularExpressions;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineBinderMessageTests
{
    private static readonly Regex ParenthesisedAfterWord = new(@"(?<=[A-Za-z]) ?\([^()]*\)", RegexOptions.Compiled);

    [Fact]
    public void EveryCodeHasASpeakableMessage()
    {
        var messages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string path in Directory.GetFiles(PineBinderErrorFixtureTests.ErrorDir(), "*.pine").OrderBy(p => p, StringComparer.Ordinal))
        {
            var bound = PineBinderTestSupport.BindSource(File.ReadAllText(path));
            var d = Assert.Single(bound.Diagnostics);
            messages[d.Code] = d.Message;
        }

        var noMatchingForm = PineBinderTestSupport.BindSource("//@version=6\nindicator(\"t\")\np = plot(close)\nh = hline(50)\nfill(p, h)");
        var nmf = Assert.Single(noMatchingForm.Diagnostics);
        Assert.Equal(PineDiagnosticCodes.NoMatchingForm, nmf.Code);
        messages[nmf.Code] = nmf.Message;

        for (int n = 2001; n <= 2037; n++)
        {
            string code = "PINE" + n;
            Assert.True(messages.ContainsKey(code), $"missing message for {code}");
        }
        Assert.Equal(37, messages.Count);

        foreach (var (code, message) in messages)
        {
            string spoken = ParenthesisedAfterWord.Replace(message, "");
            Assert.False(spoken.Contains('('), $"{code} still has an opening parenthesis: {message}");
            foreach (char symbol in "<>[]=!:")
                Assert.False(spoken.Contains(symbol), $"{code} still has {symbol}: {message}");
            Assert.DoesNotContain("  ", message);
            Assert.False(message.Contains("the the", StringComparison.OrdinalIgnoreCase), $"{code} repeats the word the: {message}");
        }
    }



    [Fact]
    public void ArrayTypeIsSpokenWithOfNotAngleBrackets()
    {
        var d = PineBinderTestSupport.Single("a = array.new_float(0)\nplot(a)");
        Assert.Equal(PineDiagnosticCodes.ArgumentType, d.Code);
        Assert.Contains("an array of float", d.Message);
        Assert.DoesNotContain("<", d.Message);
        Assert.DoesNotContain(">", d.Message);
    }

    [Theory]
    [InlineData("01-unknown-name.pine", "There is no variable called foo. Did you mean low?")]
    [InlineData("10-redeclared-global.pine", "x is already declared on line 5. To change its value, use the colon-equals sign (:=).")]
    [InlineData("18-argument-series-for-simple.pine", "The length argument of ta.ema needs a value that is fixed when the script starts, simple, but this argument can change on every bar, series. Use an input or a fixed value instead.")]
    [InlineData("25-too-many-arguments.pine", "ta.ema takes at most 2 arguments, but this call gives 3.")]
    [InlineData("29-string-plus-number.pine", "The plus sign cannot be used between text, string and a whole number, int.")]
    [InlineData("31-if-number-condition-v6.pine", "This needs true or false, but it is a whole number, int. In version 6, numbers are not true or false by themselves; compare it, for example with not equal to (!=) zero.")]
    [InlineData("43-when-removed-v6.pine", "The when argument was removed in version 6. Put the call inside an if block instead.")]
    [InlineData("48-if-branches-differ.pine", "The branches give different types, a whole number, int and text, string.")]
    [InlineData("51-variable-called.pine", "x is a variable, not a function.")]
    [InlineData("58-missing-declaration.pine", "The script needs an indicator, strategy or library declaration, for example indicator(\"My script\").")]
    [InlineData("60-request-in-block-v5.pine", "In version 5, request.security cannot be inside an if, for, while or switch block unless dynamic_requests is on. Move it to the top level, or turn on dynamic_requests in the declaration.")]
    public void PinnedMessagesMatch(string fixture, string expected)
    {
        string source = File.ReadAllText(Path.Combine(PineBinderErrorFixtureTests.ErrorDir(), fixture));
        var d = Assert.Single(PineBinderTestSupport.BindSource(source).Diagnostics);
        Assert.Equal(expected, d.Message);
    }

    [Fact]
    public void V5AndV6RequestInBlockMessagesDiffer()
    {
        var v5 = PineBinderTestSupport.Single(
            "if close > open\n    v = request.security(syminfo.tickerid, \"D\", close)", 5, "indicator(\"t\")");
        var v6 = PineBinderTestSupport.Single(
            "if close > open\n    v = request.security(syminfo.tickerid, \"D\", close)", 6, "indicator(\"t\", dynamic_requests = false)");
        Assert.StartsWith("In version 5,", v5.Message);
        Assert.DoesNotContain("In version 5", v6.Message);
    }
}
