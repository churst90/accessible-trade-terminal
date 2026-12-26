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

        var libraries = new PineLibrarySourceMap();
        foreach (var (path, source) in c.Libraries)
        {
            var parts = path.Split('/');
            libraries.Add(parts[0], parts[1], int.Parse(parts[2], CultureInfo.InvariantCulture), source);
        }
        PineBoundScript bound = PineCompiler.Check(c.Script, libraries);
        if (bound.Diagnostics.Count > 0)
        {
            string message = string.Join("; ", bound.Diagnostics.Take(5).Select(d =>
                $"line {d.Span.Line}:{d.Span.Column} {d.Code} {d.Message}"));
            return new PineEngineResult(PineEngineStatus.Error, null, message, stopwatch.Elapsed);
        }

        var (multiplier, period) = Timeframe(c.IntervalSeconds);
        string timeZone = c.Symbol.StartsWith("BATS:", StringComparison.Ordinal) ||
                          c.Symbol.StartsWith("NYSE:", StringComparison.Ordinal) ||
                          c.Symbol.StartsWith("NASDAQ:", StringComparison.Ordinal)
            ? "America/New_York"
            : "Etc/UTC";
        var options = new PineRuntimeOptions
        {
            TimeframeMultiplier = multiplier,
            TimeframePeriod = period,
            TimeZone = c.SymbolInfo?.Timezone ?? timeZone,
            // The case's symbol is the chart's ticker id, as TradingView spells it.
            SymbolInfo = c.SymbolInfo ?? new PineSymbolInfo { TickerId = c.Symbol },
            LowerBars = OtherBars(c.LowerBars),
            HigherBars = OtherBars(c.HigherBars),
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
                bar.Time * 1000L, bar.Open, bar.High, bar.Low, bar.Close, bar.Volume));
        if (c.LastBarForming && bars.Count > 1)
        {
            // TradingView ran the forming bar once per update; two updates leave barstate.isnew false,
            // as it was after the first tick.
            runner.RunHistory(bars.Take(bars.Count - 1).ToList());
            runner.UpdateForming(bars[^1]);
            runner.UpdateForming(bars[^1]);
        }
        else
        {
            runner.RunHistory(bars);
        }
        if (runner.Error is { } error)
            return new PineEngineResult(PineEngineStatus.Error, null, error.Message, stopwatch.Elapsed);

        var plots = new Dictionary<string, double[]>(StringComparer.Ordinal);
        // bgcolor and barcolor carry colours, not numbers, and the bank compares numbers.
        foreach (var plot in runner.Plots)
        {
            if (plot.Kind is PinePlotKind.Background or PinePlotKind.BarColour) continue;
            plots[plot.Title] = plot.Values.ToArray();
        }
        return new PineEngineResult(PineEngineStatus.Ok, plots, null, stopwatch.Elapsed);
    }

    // The case's bars at other timeframes; a timeframe it has none for gives none.
    private static Func<string, IReadOnlyList<AccessibleTrader.Core.PineScript.Runtime.PineBar>?> OtherBars(
        IReadOnlyDictionary<string, IReadOnlyList<PineBar>> bars)
    {
        var lower = bars.ToDictionary(kv => kv.Key,
            kv => (IReadOnlyList<AccessibleTrader.Core.PineScript.Runtime.PineBar>)kv.Value.Select(bar =>
                new AccessibleTrader.Core.PineScript.Runtime.PineBar(
                    bar.Time * 1000L, bar.Open, bar.High, bar.Low, bar.Close, bar.Volume)).ToList(),
            StringComparer.Ordinal);
        return tf => lower.TryGetValue(tf, out var bars) ? bars : [];
    }

    // TradingView's timeframe.period and timeframe.multiplier: minutes are written bare ("240"), longer
    // intervals with a unit ("1D", "1W", "1M"), and the multiplier is the number before the unit, so a
    // daily chart's multiplier is 1, not 1,440. A bank month is 30 days.
    internal static (int Multiplier, string Period) Timeframe(long seconds)
    {
        static (int, string) Unit(long count, string unit) =>
            ((int)count, count.ToString(CultureInfo.InvariantCulture) + unit);
        if (seconds > 0 && seconds % 2_592_000 == 0) return Unit(seconds / 2_592_000, "M");
        if (seconds > 0 && seconds % 604_800 == 0) return Unit(seconds / 604_800, "W");
        if (seconds > 0 && seconds % 86_400 == 0) return Unit(seconds / 86_400, "D");
        if (seconds > 0 && seconds % 60 == 0) return Unit(seconds / 60, "");
        return Unit(Math.Max(1, seconds), "S");
    }
}
