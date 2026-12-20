using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Accessibility
{
    /// <summary>
    /// The words a bar-close announcement says before anything else, so a chart you are not
    /// looking at and the chart you are looking at name themselves the same way:
    /// "BTCUSDT 1h: ".
    ///
    /// <para>
    /// Cody, 2026-12-19: <i>"the bar close issue where the timeframe and symbol is read before
    /// each bar close, no need to combine, I just want to hear the timeframe and symbol so I
    /// know when I hear it."</i> A background tab's close already led with its chart; the
    /// focused tab's did not. The sentence is built in ONE function here rather than three
    /// inline copies that would eventually drift apart.
    /// </para>
    /// </summary>
    public static class ChartSpeechLead
    {
        /// <summary>
        /// "BTCUSDT 1h: " for symbol and timeframe; one of them alone when the other is blank
        /// or whitespace; "" when both are. The parts are joined by one space, as
        /// <c>BackgroundBarAnnouncer.BackgroundSentence</c> and <c>BrickNews.Sentence</c>
        /// already did.
        /// </summary>
        public static string For(ChartIdentity id)
        {
            string what = string.Join(" ", new[] { id.Symbol ?? "", id.Timeframe ?? "" }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
            return what.Length == 0 ? "" : what + ": ";
        }
    }
}
