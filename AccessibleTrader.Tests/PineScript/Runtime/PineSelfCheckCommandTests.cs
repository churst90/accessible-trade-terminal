using AccessibleTrader.StrategyLab.PineBank;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineSelfCheckCommandTests
{
    [Fact]
    public void SelfCheckReportsAgreeingAndDifferingExamplesWithReasons()
    {
        string folder = Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures",
            "PineScript", "Runtime", "SelfCheck");
        var output = new StringWriter();
        int code = PineSelfCheck.Run(new[] { "--reference", folder }, output);
        Assert.Equal(0, code);
        string text = output.ToString();
        Assert.Contains("mini.agree: same on 300 bars", text);
        Assert.Contains("mini.differ: first differs on 300 bars at bar 0: first", text);
        Assert.Contains("mini.four: same on 300 bars", text);
        Assert.Contains("mini.three: not compared, 3 plots", text);
        Assert.Contains("ta.ema: differs as explained, the example seeds with the first source value", text);
        Assert.Contains("Self-check: 2 same, 1 different, 1 explained, 1 not compared", text);
    }
}
