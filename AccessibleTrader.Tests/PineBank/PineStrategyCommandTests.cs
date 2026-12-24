using AccessibleTrader.Sdk.Models;
using AccessibleTrader.StrategyLab;
using AccessibleTrader.StrategyLab.PineBank;
using Newtonsoft.Json;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineStrategyCommandTests
{
    private static readonly DateTime T0 = new(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc);

    private static (string Script, string Snapshot) Files(string script, string? snapshotArg = null)
    {
        string dir = TestTemp.NewDir("pine-strategy-cmd-");
        string scriptPath = Path.Combine(dir, "s.pine");
        string snapshotPath = Path.Combine(dir, "bars.json");
        File.WriteAllText(scriptPath, script);
        var snap = new SnapshotFile
        {
            Provider = "test",
            Symbol = "TEST",
            Timeframe = "1h",
            BarCount = 6,
            Bars = Enumerable.Range(0, 6).Select(i => new Ohlcv(
                T0.AddHours(i), 100, 101, 99, 100, 10)).ToList(),
        };
        File.WriteAllText(snapshotPath, JsonConvert.SerializeObject(snap));
        return (scriptPath, snapshotPath);
    }

    [Fact]
    public void Tradingview_rules_are_refused_with_exit_code_two()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        int code = PineStrategyCommand.Run(new[] { "--rules", "tradingview" }, output, error);
        Assert.Equal(2, code);
        Assert.Contains("TradingView rules are not built yet", output.ToString());
    }

    [Theory]
    [InlineData("--bogus")]
    [InlineData("--script")]
    [InlineData("--mintick", "0")]
    [InlineData("--rules", "other")]
    public void Bad_arguments_return_two_with_a_message(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        int code = PineStrategyCommand.Run(args, output, error);
        Assert.Equal(2, code);
        Assert.False(string.IsNullOrWhiteSpace(error.ToString()));
    }

    [Fact]
    public void Missing_script_or_snapshot_returns_two()
    {
        var output = new StringWriter();
        var error = new StringWriter();
        Assert.Equal(2, PineStrategyCommand.Run(new[] { "--script", "nope.pine", "--snapshot", "nope.json" }, output, error));
    }

    [Fact]
    public void A_script_runs_and_prints_properties_refusals_and_csv()
    {
        const string script = """
            //@version=5
            strategy("Cmd", initial_capital=50000, commission_type=strategy.commission.percent, commission_value=0.1, slippage=2)
            if bar_index == 2
                strategy.entry("Long", strategy.long)
            if bar_index == 4
                strategy.close("Long")
            """;
        var (scriptPath, snapshotPath) = Files(script);
        var output = new StringWriter();
        var error = new StringWriter();

        int code = PineStrategyCommand.Run(
            new[] { "--script", scriptPath, "--snapshot", snapshotPath, "--mintick", "0.01" },
            output, error);

        Assert.Equal(0, code);
        string text = output.ToString();
        Assert.Contains("capital=50000", text);
        Assert.Contains("commission_rate=0.001", text);
        Assert.Contains("slippage_percent=0.02", text);
        Assert.Contains("Refusals:\n- none", text);
        Assert.Contains("entry id,side,entry time,entry price,exit id,exit time,exit price,quantity,profit,commission", text);
        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        string header = Assert.Single(lines, l => l.StartsWith("entry id,"));
        int headerIndex = Array.IndexOf(lines, header);
        var row = lines[headerIndex + 1].Split(',');
        Assert.Equal("Long", row[0]);
        Assert.Equal("long", row[1]);
        Assert.Equal("2026-01-05T03:00:00Z", row[2]);
        Assert.Equal("100.02", row[3]);
        // The exit id is the close order's id; its comment ("Close Long") is a separate field.
        Assert.Equal("close Long", row[4]);
        Assert.Equal("2026-01-05T05:00:00Z", row[5]);
        Assert.Equal("99.98", row[6]);
        Assert.Equal("1", row[7]);
        Assert.NotEqual("0", row[9]);
    }

    [Fact]
    public void Refusals_are_printed_and_the_exit_code_is_two()
    {
        var (scriptPath, snapshotPath) = Files("//@version=5\nstrategy(\"R\", calc_on_every_tick=true)\n");
        var output = new StringWriter();
        var error = new StringWriter();

        int code = PineStrategyCommand.Run(
            new[] { "--script", scriptPath, "--snapshot", snapshotPath, "--mintick", "0.01" },
            output, error);

        Assert.Equal(2, code);
        Assert.Contains("calc_on_every_tick", output.ToString());
        Assert.Contains("not available yet", output.ToString());
    }
}
