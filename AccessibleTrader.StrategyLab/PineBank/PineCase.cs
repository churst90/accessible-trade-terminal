using System.Collections.Generic;

namespace AccessibleTrader.StrategyLab.PineBank;

public readonly record struct PineBar(
    long Time,
    double Open,
    double High,
    double Low,
    double Close,
    double Volume);

public sealed class PineCase
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string ScriptFile { get; init; }
    public required string CaptureFile { get; init; }
    public required string Symbol { get; init; }
    public required long IntervalSeconds { get; init; }
    public required string Captured { get; init; }
    public required string Source { get; init; }
    public required string Licence { get; init; }
    public double Tolerance { get; init; } = 1e-9;
    public required IReadOnlyList<string> Plots { get; init; }
    public string Notes { get; init; } = "";
    public AccessibleTrader.Core.PineScript.Runtime.PineSymbolInfo? SymbolInfo { get; init; }
    // The capture's last bar was still forming, so TradingView had run it as live updates.
    public bool LastBarForming { get; init; }
    public required string Script { get; init; }
    // The libraries the script imports, by import path ("TradingView/ta/7"), with their sources.
    public IReadOnlyDictionary<string, string> Libraries { get; init; } = new Dictionary<string, string>();
    // Bars at timeframes below the chart's, for request.security_lower_tf, by Pine timeframe ("60"):
    // another case's captured bars.
    public IReadOnlyDictionary<string, IReadOnlyList<PineBar>> LowerBars { get; init; } =
        new Dictionary<string, IReadOnlyList<PineBar>>();
    // Bars at daily and longer timeframes above the chart's, by Pine timeframe ("D"), for the periods
    // before the chart's first bar: another case's captured bars.
    public IReadOnlyDictionary<string, IReadOnlyList<PineBar>> HigherBars { get; init; } =
        new Dictionary<string, IReadOnlyList<PineBar>>();
    public required IReadOnlyList<PineBar> Bars { get; init; }
    public required IReadOnlyDictionary<string, double[]> PlotValues { get; init; }
}

public sealed class PineCaseException : Exception
{
    public PineCaseException(string message) : base(message) { }
    public PineCaseException(string message, Exception inner) : base(message, inner) { }
}
