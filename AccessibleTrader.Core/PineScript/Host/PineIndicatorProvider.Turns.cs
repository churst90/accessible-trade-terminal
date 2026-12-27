using System.Globalization;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

public sealed partial class PineIndicatorProvider : ITurnTakingProvider
{
    /// <summary>The website visitor's shared turns; null on the desktop, where scripts never wait.</summary>
    internal PineRunTurns? Turns { get; set; }

    public async Task<IDisposable?> TakeTurnAsync(string code, IReadOnlyList<Ohlcv> data,
        Dictionary<string, object> parameters, bool update, CancellationToken ct)
    {
        // Paused: no turn to wait for, the run itself says so.
        if (Turns is not { Enabled: true } turns || !NeedsTurn(code, data, parameters ?? new(), update)) return null;
        return await turns.TakeAsync(Code, wait => SayWait(wait, parameters ?? new()), ct).ConfigureAwait(false);
    }

    // A full run takes a turn; a live update only when it will fall back to one (UpdateLastLocked's tests).
    private bool NeedsTurn(string code, IReadOnlyList<Ohlcv> data, Dictionary<string, object> parameters, bool update)
    {
        lock (_sync)
        {
            if (!string.Equals(code, Code, StringComparison.OrdinalIgnoreCase) || _metadata.Count == 0) return false;
            if (!update) return true;
            int bars = data.Count;
            if (bars == 0) return false;
            if (!_charts.TryGetValue(ChartKey(parameters), out var state)) return true;
            if (state.Stopped) return false;
            if (state.Runner is not { } runner || state.SeenCount == 0 || state.FirstBarDate != data[0].Date) return true;
            return bars != state.SeenCount && bars != runner.CommittedBars.Count + 2;
        }
    }

    // The website has paused Pine scripts (Pine:Enabled): nothing runs, and with no runner kept the next
    // update runs in full, so the script starts again on its own once the switch is back on.
    private bool PausedLocked(int bars, IIndicatorResultBuffer buffer)
    {
        if (Turns is not { Enabled: false } turns) return false;
        WriteOutputs(null, bars, buffer, bars);
        if (turns.SayPausedNow())
            _eventBus?.Publish(new FeedbackRequestEvent(FeedbackType.Info, PineRunTurns.PausedSentence,
                Interrupt: false, IsUserInitiated: false, Channel: SpeechChannel.Interface));
        return true;
    }

    // Said only for the chart in front of the visitor, or a run they asked for.
    private void SayWait(PineTurnWait wait, IReadOnlyDictionary<string, object> parameters)
    {
        if (!parameters.ContainsKey(FocusedChartKey) && !parameters.ContainsKey(UserRunKey)) return;
        string text = WaitSentence(Name, wait);
        _eventBus?.Publish(new FeedbackRequestEvent(FeedbackType.Info, text,
            Interrupt: false, IsUserInitiated: false, Channel: SpeechChannel.Interface));
    }

    internal static string WaitSentence(string name, PineTurnWait wait)
    {
        if (wait.OverRate > TimeSpan.Zero)
        {
            int seconds = Math.Max(1, (int)Math.Ceiling(wait.OverRate.TotalSeconds));
            return $"{name} is slowed for {Count(seconds, "second")} because it ran too often. No action needed.";
        }
        return $"Waiting for the server: {Count(wait.Ahead, "script")} ahead of yours.";
    }

    private static string Count(int n, string noun) =>
        n.ToString(CultureInfo.InvariantCulture) + " " + noun + (n == 1 ? "" : "s");
}
