using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Alerts
{
    /// <summary>
    /// Turns a Pine script's <c>alert()</c> call (<see cref="PineAlertCallEvent"/>) into the alerts
    /// it fires: each active <see cref="AlertCondition.CallsAlert"/> alert on that script whose
    /// scope takes in the chart. What is said is the alert's name and the script's message as the
    /// script built it; TradingView does not fill <c>{{placeholders}}</c> in an alert() message,
    /// so neither does this. The provider has already applied the call's frequency, and for
    /// <c>freq_all</c> its spacing: a call that stands for others not said ends by counting them.
    /// </summary>
    public static class ScriptAlertCalls
    {
        /// <summary>The alerts <paramref name="call"/> fires among <paramref name="alerts"/>, on
        /// the chart <paramref name="symbolDisplayName"/> / <paramref name="identity"/>.</summary>
        public static IEnumerable<AlertFired> Fire(IEnumerable<AlertDefinition> alerts, PineAlertCallEvent call,
            string? symbolDisplayName, ChartIdentity identity)
        {
            if (!SameChart(call.Identity, identity)) yield break;
            foreach (var alert in alerts)
            {
                if (!alert.IsActive || alert.Condition != AlertCondition.CallsAlert) continue;
                if (alert.Target != AlertTarget.Indicator) continue;
                if (!string.Equals(alert.IndicatorCode, call.IndicatorCode, StringComparison.Ordinal)) continue;
                if (!AlertScope.AppliesTo(alert, symbolDisplayName, identity)) continue;
                string message = string.IsNullOrWhiteSpace(call.Message) ? "alert() called." : call.Message.Trim();
                if (call.Repeats > 0)
                    message += (char.IsPunctuation(message[^1]) ? " " : ". ")
                        + (call.Repeats == 1 ? "Repeated once more." : $"Repeated {call.Repeats} more times.");
                yield return new AlertFired(alert, 1, null, $"{alert.Name}: {message}", symbolDisplayName);
            }
        }

        // The chart the call ran on, read as the orchestrators stamp it (an empty part = unknown).
        public static bool SameChart(ChartIdentity a, ChartIdentity b) =>
            Same(a.Symbol, b.Symbol) && Same(a.Provider, b.Provider)
            && Same(a.Timeframe, b.Timeframe) && Same(a.Market, b.Market);

        private static bool Same(string? x, string? y) => string.Equals(x ?? "", y ?? "", StringComparison.Ordinal);
    }
}
