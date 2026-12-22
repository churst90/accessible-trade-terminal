using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineRuntimeSelfCheckTests
{
    private static List<PineBar> Prices(int count = 300)
    {
        var bars = new List<PineBar>();
        long start = 1_700_000_000_000;
        for (int i = 0; i < count; i++)
        {
            double close = 100 + i * 0.1 + Math.Sin(i * 0.3) * 5;
            double open = close - 0.2;
            bars.Add(new PineBar(start + i * 240_000L, open, close + 1, close - 1, close, 1000 + i));
        }
        return bars;
    }

    private static void AssertSameSeries(IReadOnlyList<double> builtin, IReadOnlyList<double> pine, string name)
    {
        Assert.Equal(builtin.Count, pine.Count);
        for (int i = 0; i < builtin.Count; i++)
        {
            double a = builtin[i];
            double b = pine[i];
            if (double.IsNaN(a) || double.IsNaN(b))
            {
                Assert.True(double.IsNaN(a) && double.IsNaN(b), $"{name} bar {i}: {a} vs {b}");
                continue;
            }
            double tolerance = 1e-9 * Math.Max(1.0, Math.Abs(a));
            Assert.True(Math.Abs(a - b) <= tolerance, $"{name} bar {i}: {a} vs {b}");
        }
    }

    private static string Script(string builtin, string pineFunction, int length) => $@"//@version=6
indicator(""self check"")
{pineFunction}
plot({builtin}(close, {length}), ""builtin"")
plot(pine(close, {length}), ""pine"")";

    [Fact]
    public void PineSmaMatchesTaSmaOnThreeHundredBars()
    {
        string pine = @"pine(src, len) =>
    float sum = 0.0
    for i = 0 to len - 1
        sum += src[i]
    sum / len";
        var runner = PineRuntimeTestSupport.Run(Script("ta.sma", pine, 14), 300, barList: Prices());
        AssertSameSeries(PineRuntimeTestSupport.Plot(runner, "builtin"),
            PineRuntimeTestSupport.Plot(runner, "pine"), "sma");
    }

    [Fact]
    public void PineRmaMatchesTaRmaOnThreeHundredBars()
    {
        string pine = @"pine(src, len) =>
    var float prev = na
    float alpha = 1.0 / len
    float sum = 0.0
    for i = 0 to len - 1
        sum += src[i]
    float sma = sum / len
    float out = na
    if na(prev)
        out := sma
    else
        out := alpha * src + (1.0 - alpha) * prev
    prev := out
    out";
        var runner = PineRuntimeTestSupport.Run(Script("ta.rma", pine, 14), 300, barList: Prices());
        AssertSameSeries(PineRuntimeTestSupport.Plot(runner, "builtin"),
            PineRuntimeTestSupport.Plot(runner, "pine"), "rma");
    }

    [Fact]
    public void PineEmaMatchesTaEmaOnThreeHundredBars()
    {
        string pine = @"pine(src, len) =>
    var float prev = na
    float alpha = 2.0 / (len + 1.0)
    float sum = 0.0
    for i = 0 to len - 1
        sum += src[i]
    float sma = sum / len
    float out = na
    if na(prev)
        out := sma
    else
        out := alpha * src + (1.0 - alpha) * prev
    prev := out
    out";
        var runner = PineRuntimeTestSupport.Run(Script("ta.ema", pine, 14), 300, barList: Prices());
        AssertSameSeries(PineRuntimeTestSupport.Plot(runner, "builtin"),
            PineRuntimeTestSupport.Plot(runner, "pine"), "ema");
    }
}
