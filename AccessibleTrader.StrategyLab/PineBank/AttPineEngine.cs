using System.Diagnostics;
using System.Globalization;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.StrategyLab.PineBank;

public sealed class AttPineEngine : IPineBankEngine
{
    public string Name => "ATT";

    public PineEngineResult Run(PineCase c, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        if (ct.IsCancellationRequested)
            return new PineEngineResult(PineEngineStatus.Error, null, "The run was cancelled.", stopwatch.Elapsed);

        PineBoundScript bound = PineCompiler.Check(c.Script);
        if (bound.Diagnostics.Count > 0)
        {
            string message = string.Join("; ", bound.Diagnostics.Take(5).Select(d =>
                $"line {d.Span.Line}:{d.Span.Column} {d.Code} {d.Message}"));
            return new PineEngineResult(PineEngineStatus.Error, null, message, stopwatch.Elapsed);
        }

        long multiplier = c.IntervalSeconds / 60;
        var options = new PineRuntimeOptions
        {
            TimeframeMultiplier = (int)Math.Clamp(multiplier, int.MinValue, int.MaxValue),
            TimeframePeriod = PeriodText(c.IntervalSeconds),
            CancellationToken = ct,
        };
        var runner = PineRunner.Create(bound, options);
        if (runner.Unsupported.Count > 0)
        {
            string names = string.Join(", ", runner.Unsupported.Select(u => u.Name).Distinct());
            return new PineEngineResult(PineEngineStatus.NotImplemented, null,
                "Not available yet: " + names, stopwatch.Elapsed);
        }

        var bars = new List<AccessibleTrader.Core.PineScript.Runtime.PineBar>(c.Bars.Count);
        foreach (var bar in c.Bars)
            bars.Add(new AccessibleTrader.Core.PineScript.Runtime.PineBar(
                bar.Time, bar.Open, bar.High, bar.Low, bar.Close, bar.Volume));
        runner.RunHistory(bars);
        if (runner.Error is { } error)
            return new PineEngineResult(PineEngineStatus.Error, null, error.Message, stopwatch.Elapsed);

        var plots = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var plot in runner.Plots)
            plots[plot.Title] = plot.Values.ToArray();
        return new PineEngineResult(PineEngineStatus.Ok, plots, null, stopwatch.Elapsed);
    }

    private static string PeriodText(long seconds) => seconds switch
    {
        60 => "1",
        300 => "5",
        900 => "15",
        3600 => "60",
        14400 => "240",
        86400 => "1D",
        604800 => "1W",
        2592000 => "1M",
        _ when seconds % 60 == 0 => (seconds / 60).ToString(CultureInfo.InvariantCulture),
        _ => seconds.ToString(CultureInfo.InvariantCulture) + "S",
    };
}
