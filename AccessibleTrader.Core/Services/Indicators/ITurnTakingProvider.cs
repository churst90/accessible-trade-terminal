using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Indicators
{
    /// <summary>
    /// A provider whose full runs share the website's turns (Pine scripts: <see cref="PineScript.Host.PineRunTurns"/>).
    /// The engine waits for the turn before it starts the work, so a run waiting its turn holds no thread.
    /// </summary>
    public interface ITurnTakingProvider
    {
        /// <summary>
        /// The turn to hold while calculating <paramref name="code"/>, or null when none is needed (the desktop,
        /// or a live update that will not fall back to a full run). <paramref name="update"/> is true for
        /// <see cref="IIndicatorEngine.CalculateIncrementalAsync"/>.
        /// </summary>
        Task<IDisposable?> TakeTurnAsync(string code, IReadOnlyList<Ohlcv> data,
            Dictionary<string, object> parameters, bool update, CancellationToken ct);
    }
}
