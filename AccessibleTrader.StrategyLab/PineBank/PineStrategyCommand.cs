using System.Globalization;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;
using Newtonsoft.Json;

namespace AccessibleTrader.StrategyLab.PineBank;

public static class PineStrategyCommand
{
    public static int Run(
        string[] args,
        TextWriter? output = null,
        TextWriter? error = null,
        CancellationToken cancellationToken = default)
    {
        output ??= Console.Out;
        error ??= Console.Error;

        string? scriptPath = null;
        string? snapshotPath = null;
        string rules = "terminal";
        double mintick = double.NaN;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--script":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    scriptPath = args[i];
                    break;
                case "--snapshot":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    snapshotPath = args[i];
                    break;
                case "--rules":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    rules = args[i].ToLowerInvariant();
                    if (rules is not ("terminal" or "tradingview"))
                    {
                        error.WriteLine("pine-strategy: --rules must be terminal or tradingview");
                        return 2;
                    }
                    break;
                case "--mintick":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    if (!double.TryParse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture, out mintick) ||
                        !(mintick > 0))
                    {
                        error.WriteLine("pine-strategy: --mintick must be a positive number");
                        return 2;
                    }
                    break;
                default:
                    error.WriteLine($"pine-strategy: unknown argument '{arg}'");
                    return 2;
            }
        }

        if (rules == "tradingview")
        {
            output.WriteLine("TradingView rules are not built yet");
            return 2;
        }
        if (scriptPath is null)
        {
            error.WriteLine("pine-strategy: --script is needed");
            return 2;
        }
        if (snapshotPath is null)
        {
            error.WriteLine("pine-strategy: --snapshot is needed");
            return 2;
        }
        if (!File.Exists(scriptPath))
        {
            error.WriteLine($"pine-strategy: script not found: {scriptPath}");
            return 2;
        }
        if (!File.Exists(snapshotPath))
        {
            error.WriteLine($"pine-strategy: snapshot not found: {snapshotPath}");
            return 2;
        }

        cancellationToken.ThrowIfCancellationRequested();
        SnapshotFile? snapshot;
        try
        {
            snapshot = JsonConvert.DeserializeObject<SnapshotFile>(File.ReadAllText(snapshotPath));
        }
        catch (Exception ex)
        {
            error.WriteLine("pine-strategy: could not read snapshot: " + ex.Message);
            return 2;
        }
        if (snapshot is null)
        {
            error.WriteLine("pine-strategy: snapshot is empty");
            return 2;
        }

        string source = File.ReadAllText(scriptPath);
        var options = new PineRuntimeOptions
        {
            MinTick = mintick,
            CancellationToken = cancellationToken,
        };
        var created = PineStrategy.Create(source, options, FillRules.Terminal);

        if (created.Properties is { } readProperties)
            PrintProperties(output, readProperties);
        else
            output.WriteLine("Properties: not read");

        output.WriteLine("Refusals:");
        if (created.Problems.Count == 0)
        {
            output.WriteLine("- none");
        }
        else
        {
            foreach (string problem in created.Problems)
                output.WriteLine("- " + problem);
        }

        if (created.Strategy is null)
            return 2;

        var props = created.Properties ?? new StrategyProperties();
        var bars = snapshot.Bars ?? new List<Ohlcv>();
        var strategy = created.Strategy;
        var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), new TerminalFillModel(), bars);
        var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
        for (int i = 0; i < bars.Count - 1; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            runner.OnBar(bars[i], new StrategyMarket(bars[i], bars.Take(i + 1).ToList(), WorkspaceState.Initial, i));
        }
        if (bars.Count > 0) runner.Finish(bars[^1]);

        foreach (string note in strategy.Notes)
            error.WriteLine("note: " + note);

        var result = runner.Result(props);
        output.WriteLine("entry id,side,entry time,entry price,exit id,exit time,exit price,quantity,profit,commission");
        foreach (var t in result.Trades)
        {
            output.WriteLine(string.Join(",",
                Csv(t.EntryId),
                t.Side == AccessibleTrader.Sdk.Plugins.OrderSide.Buy ? "long" : "short",
                Time(t.EntryTime),
                Number(t.EntryPrice),
                Csv(t.ExitId),
                Time(t.ExitTime),
                Number(t.ExitPrice),
                Number(t.Quantity),
                Number(t.Pnl),
                Number(t.Commission)));
        }
        return 0;
    }

    private static void PrintProperties(TextWriter output, StrategyProperties p)
    {
        output.WriteLine("Properties:");
        output.WriteLine("capital=" + Number(p.Capital));
        output.WriteLine("size_mode=" + p.SizeMode);
        output.WriteLine("size_value=" + Number(p.SizeValue));
        output.WriteLine("pyramiding_limit=" + p.PyramidingLimit.ToString(CultureInfo.InvariantCulture));
        output.WriteLine("commission_kind=" + p.CommissionKind);
        output.WriteLine("commission_rate=" + Number(p.CommissionRate));
        output.WriteLine("slippage_unit=" + p.SlippageUnit);
        output.WriteLine("slippage_percent=" + Number(p.SlippagePercent));
        output.WriteLine("spread_percent=" + Number(p.SpreadPercent));
        output.WriteLine("fill_on_bar_close=" + (p.FillOnBarClose ? "true" : "false"));
        output.WriteLine("fill_rules=" + p.FillRules);
    }

    private static string Number(double value) =>
        value.ToString("R", CultureInfo.InvariantCulture);

    private static string Time(DateTime value) =>
        DateTime.SpecifyKind(value, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static string Csv(string value)
    {
        if (!value.Contains(',') && !value.Contains('"') && !value.Contains('\n') && !value.Contains('\r'))
            return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    private static bool TryNext(string[] args, ref int index, string flag, TextWriter error)
    {
        if (index + 1 >= args.Length)
        {
            error.WriteLine($"pine-strategy: {flag} needs a value");
            return false;
        }
        index++;
        return true;
    }
}
