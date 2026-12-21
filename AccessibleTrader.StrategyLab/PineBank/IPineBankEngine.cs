namespace AccessibleTrader.StrategyLab.PineBank;

public interface IPineBankEngine
{
    string Name { get; }
    PineEngineResult Run(PineCase c, CancellationToken ct);
}

public enum PineEngineStatus
{
    Ok,
    NotImplemented,
    Unavailable,
    Error,
}

public sealed record PineEngineResult(
    PineEngineStatus Status,
    IReadOnlyDictionary<string, double[]>? Plots,
    string? Message,
    TimeSpan Elapsed);
