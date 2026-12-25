using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.PineScript.Host;

// alert() calls: which ones reach the user, and when.
//
// A run records every call it made (PinePlotRecorder.AlertCall). Only a run on a live chart passes
// them on: the caller says so with LiveAlertsKey, which backtests and the strategy lab never set,
// so replaying history there says nothing. On a live chart:
//   - the chart's first run only takes note (its history is not news);
//   - a call on an older bar is history too, even when a full recalculation made it again;
//   - freq_all says every call, on every update of the bar;
//   - freq_once_per_bar (the default) says a call line's first call in a bar;
//   - freq_once_per_bar_close says a call only from the bar's closing run.
// A tick reruns the forming bar; a new bar closes the one before it and reruns the new one; a full
// recalculation (a background tab's poll) treats the bar before the forming one as just closed if
// it is newer than the last closed bar this chart has seen.
public sealed partial class PineIndicatorProvider
{
    /// <summary>Hidden parameter a live chart sets on its runs: alert() calls on it reach the user.
    /// A run without it (a backtest, the strategy lab) keeps them to itself.</summary>
    public const string LiveAlertsKey = "__live_alerts";

    internal const string AlertCallsComponent = "alert_calls";
    internal const string AlertCallsKind = "alertcall";
    internal const string AlertCallsDisplayName = "Any alert() call";

    /// <summary>The script calls alert() somewhere, so its hidden "Any alert() call" part exists.</summary>
    public bool CallsAlert => _callsAlert;

    // The hidden part's line: 1 on a bar whose run called alert(), 0 on one that did not.
    private static double[] AlertCallColumn(PineRunner? runner, int bars, int clipFrom)
    {
        var column = new double[bars];
        Array.Fill(column, double.NaN);
        if (runner is null) return column;
        var calls = runner.AlertCallBars;
        for (int i = 0; i < bars && i < clipFrom; i++)
            column[i] = i < calls.Count ? calls[i] : 0;
        return column;
    }

    private void DeliverAlertCalls(ChartState state, IReadOnlyDictionary<string, object> parameters,
        PineRunner runner, DateTime formingBar, DateTime? closedBar)
    {
        var calls = runner.TakeAlertCalls();
        if (_eventBus is null || !parameters.ContainsKey(LiveAlertsKey)) return;

        long forming = ToPineTime(formingBar);
        long closed = closedBar is { } c ? ToPineTime(c) : long.MinValue;
        bool closing = closed > state.LastClosedAlertBar;
        if (!state.AlertsPrimed)
        {
            state.AlertsPrimed = true;
            if (closedBar is not null) state.LastClosedAlertBar = closed;
            return;
        }

        var identity = new ChartIdentity(Text(parameters, "__market"), Text(parameters, "__provider"),
            Text(parameters, "__symbol"), Text(parameters, "__timeframe"));
        foreach (var call in calls)
        {
            bool onForming = call.BarTime == forming;
            bool onClosing = closing && call.BarTime == closed;
            if (!onForming && !onClosing) continue;
            bool say = call.Frequency switch
            {
                PineAlertFrequency.All => true,
                PineAlertFrequency.OncePerBarClose => onClosing,
                _ => state.FiredOncePerBar.Add((call.Line, call.BarTime)),
            };
            if (!say) continue;
            _eventBus.Publish(new PineAlertCallEvent(Code, identity, call.Message,
                DateTimeOffset.FromUnixTimeMilliseconds(call.BarTime).UtcDateTime));
        }

        if (closing) state.LastClosedAlertBar = closed;
        long oldest = closedBar is null ? forming : closed;
        state.FiredOncePerBar.RemoveWhere(f => f.BarTime < oldest);
    }

    private static long ToPineTime(DateTime date)
        => new DateTimeOffset(DateTime.SpecifyKind(date, DateTimeKind.Utc)).ToUnixTimeMilliseconds();

    private static string Text(IReadOnlyDictionary<string, object> parameters, string key)
        => parameters.TryGetValue(key, out var v) && v is string s ? s : "";
}
