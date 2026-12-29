using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// What a chart's price did since the server last looked, as the two bars a price alert reads.
    ///
    /// <para>
    /// <b>Why.</b> The hosted monitor looks once a minute (stocks every few minutes), and the plain
    /// reading, this bar's close against the last bar's close, misses two things a person away
    /// from the screen most needs caught:
    /// <list type="bullet">
    /// <item>a spike: the price runs through 50,000 and back inside one look, so the close never
    /// shows it;</item>
    /// <item>a bar boundary: the last look saw the forming bar below the level, the bar then
    /// closed above it, and the next look compares the NEW bar against that close, which is
    /// already above. Nobody ever sees "below, then above".</item>
    /// </list>
    /// Here the "previous bar" is the price as it stood at the last look, and the "newest bar"
    /// spans every price traded since: the bars that closed in between and the forming one.
    /// For the bar the last look was inside, only highs and lows it made since count, so a spike
    /// already reported is not reported twice.
    /// </para>
    ///
    /// <para>
    /// Price and candle crossings and touches read this window; everything else (patterns,
    /// direction changes) reads the real bars. One per process, keyed by chart, shared by every
    /// user: the bars are the same for all of them. Memory only: after a restart the first look
    /// reads the plain last two bars, as before.
    /// </para>
    /// </summary>
    internal sealed class AwayPriceWindow
    {
        internal readonly record struct Seen(DateTime BarDate, double Close, double High, double Low);

        private readonly Dictionary<string, Seen> _seen = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The window for <paramref name="chart"/>, and remember this look for the next one.</summary>
        internal (Ohlcv Previous, Ohlcv Newest)? Look(string chart, IReadOnlyList<Ohlcv> bars)
        {
            Seen? last = _seen.TryGetValue(chart, out var s) ? s : null;
            var window = Since(last, bars);
            if (bars.Count > 0)
            {
                var newest = bars[^1];
                // Never step backwards: a venue answering with an older list must not re-open a
                // stretch of price already read.
                if (last is not { } l || newest.Date >= l.BarDate)
                    _seen[chart] = new Seen(newest.Date, newest.Close, newest.High, newest.Low);
            }
            return window;
        }

        internal void Forget(string chart) => _seen.Remove(chart);

        /// <summary>The open time of the bar the last look was inside, if there was a look.</summary>
        internal DateTime? LastBarSeen(string chart) => _seen.TryGetValue(chart, out var s) ? s.BarDate : null;

        /// <summary>Pure: the window given the last look (null = never looked).</summary>
        internal static (Ohlcv Previous, Ohlcv Newest)? Since(Seen? last, IReadOnlyList<Ohlcv> bars)
        {
            if (bars.Count < 2) return null;
            if (last is not { } s) return (bars[^2], bars[^1]);

            var newest = bars[^1];
            if (newest.Date < s.BarDate) return null;

            double high = newest.Close, low = newest.Close;
            foreach (var b in bars)
            {
                if (b.Date < s.BarDate) continue;
                if (b.Date == s.BarDate)
                {
                    // Inside the bar the last look saw: only a new extreme happened since.
                    if (b.High > s.High) high = Math.Max(high, b.High);
                    if (b.Low < s.Low) low = Math.Min(low, b.Low);
                }
                else
                {
                    high = Math.Max(high, b.High);
                    low = Math.Min(low, b.Low);
                }
            }

            // The previous "bar" is one price: where it stood at the last look. Dated just before
            // the newest bar so nothing reads it as the newest.
            var previous = new Ohlcv(newest.Date.AddTicks(-1), s.Close, s.Close, s.Close, s.Close, 0);
            return (previous, newest with { High = high, Low = low });
        }

        /// <summary>Whether an alert reads the window rather than the real bars.</summary>
        internal static bool ReadsTheWindow(AccessibleTrader.Sdk.Alerts.AlertDefinition alert) =>
            !alert.ComparesToLine() && alert.ConditionTree == null
            && alert.Target is AccessibleTrader.Sdk.Alerts.AlertTarget.Price or AccessibleTrader.Sdk.Alerts.AlertTarget.Candle
            && alert.Condition is AccessibleTrader.Sdk.Alerts.AlertCondition.CrossesAbove
                               or AccessibleTrader.Sdk.Alerts.AlertCondition.CrossesBelow
                               or AccessibleTrader.Sdk.Alerts.AlertCondition.Touches;
    }
}
