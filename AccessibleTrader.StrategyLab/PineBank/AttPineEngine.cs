namespace AccessibleTrader.StrategyLab.PineBank;

public sealed class AttPineEngine : IPineBankEngine
{
    public string Name => "ATT";

    public PineEngineResult Run(PineCase c, CancellationToken ct)
    {
        // Phase 3 replaces this
        return new PineEngineResult(
            PineEngineStatus.NotImplemented,
            null,
            "The Pine runtime is not built yet (phase 3 onwards)",
            TimeSpan.Zero);
    }
}
