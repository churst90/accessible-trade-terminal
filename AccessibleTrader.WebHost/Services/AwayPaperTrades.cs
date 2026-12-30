using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.ChangeLog;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Trading;
using AccessibleTrader.WebHost.Account;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// What a website paper account did while its owner was away, as email lines, change-log
    /// entries and the bars to feed it. The pure half of the monitor's paper pass.
    ///
    /// <para>
    /// <b>Why the monitor feeds paper accounts at all.</b> On the website a paper order fills
    /// only when a bar reaches the account, and only an open tab fetched bars. With the browser
    /// shut, a stop resting since yesterday could not trigger, so there was nothing to email.
    /// Cody, 2026-12-29: "I want liquidation notices and limit fills to be sent to the user by
    /// email as well." So while none of an account's tabs is open, the monitor brings
    /// the bars for every chart the account has a position or resting order on, and what
    /// fills is emailed with the alerts from the same look.
    /// </para>
    ///
    /// <para>
    /// Emailed: fills of orders that were resting (limit, stop, take profit, trailing), fills
    /// nobody asked for (a liquidation, always sent, past the day's limit), and a resting order
    /// the account refused when it triggered. Not emailed: cancellations, which here are only
    /// the other half of a pair that just filled, and already in the fill's email.
    /// </para>
    /// </summary>
    internal static class AwayPaperTrades
    {
        /// <summary>The paper broker's forced close names itself this way (PaperTradingProvider.ForceClose).</summary>
        internal static bool IsLiquidation(OrderUpdate u) =>
            u.Status == OrderStatus.Filled
            && u.Reason?.Contains("LIQUIDATED", StringComparison.Ordinal) == true;

        /// <summary>What the email says, or null for an update it leaves out. Pure.</summary>
        internal static AwayNotice? NoticeFor(OrderUpdate u)
        {
            switch (u.Status)
            {
                // Paper fills whole: it never sends PartialFill.
                case OrderStatus.Filled:
                    if (IsLiquidation(u))
                        return new AwayNotice(AccessibilityFeedbackCoordinator.FormatFill("Paper position liquidated", u), Critical: true);
                    return new AwayNotice(AccessibilityFeedbackCoordinator.FormatFill("Paper " + Prefix(u), u));
                case OrderStatus.Rejected:
                    string why = string.IsNullOrWhiteSpace(u.Reason) ? "" : " " + u.Reason.TrimEnd('.') + ".";
                    return new AwayNotice($"Paper order rejected for {u.Symbol}.{why}");
                default:
                    return null;
            }
        }

        /// <summary>
        /// A browser notification for a notice: its first sentence as the title ("Paper order
        /// filled"), the rest as the body, so a phone reading title then body does not say it
        /// twice. Pure.
        /// </summary>
        internal static (string Title, string Body) PushFor(AwayNotice notice)
        {
            string text = notice.Text.Trim();
            int end = text.IndexOf(". ", StringComparison.Ordinal);
            return end > 0 ? (text[..end], text[(end + 2)..].Trim()) : ("Paper trade", text);
        }

        /// <summary>The words the terminal says for this fill, lower-cased to follow "Paper".</summary>
        private static string Prefix(OrderUpdate u) =>
            u.StopTriggered ? (u.Trailing ? "trailing stop hit" : "stop loss hit")
            : u.TakeProfitTriggered ? (u.Trailing ? "trailing take profit hit" : "take profit hit")
            : "order filled";

        /// <summary>
        /// The Alt+U entry, worded as the terminal words it, so the account's change log holds the
        /// fill whether a tab or the monitor saw it. Null for what the in-terminal log leaves out.
        /// </summary>
        internal static ChangeLogEntry? ChangeLogFor(OrderUpdate u, DateTime nowUtc)
        {
            if (u.Status != OrderStatus.Filled) return null;
            if (u.StopTriggered) return ChangeLogRecorder.MapStopHit(new StopHitEvent(u, "Paper"), nowUtc);
            if (u.TakeProfitTriggered) return ChangeLogRecorder.MapTakeProfitHit(new TakeProfitHitEvent(u, "Paper"), nowUtc);
            return ChangeLogRecorder.MapOrderFilled(new OrderFilledEvent(u, "Paper"), nowUtc);
        }

        /// <summary>
        /// The bars to feed the account this look, oldest first. Pure.
        /// <list type="bullet">
        /// <item>When the account has heard this chart before (an open tab fed it, or an earlier
        /// look): from the bar it last heard, fed again as a tab feeds a forming bar on every
        /// tick, to the newest. Never steps backwards.</item>
        /// <item>When it has heard none since the server started but had saved the time of the
        /// last one (<c>PaperTradingProvider.LastBarDate</c>): from that bar, so a restart
        /// skips no price.</item>
        /// <item>Otherwise (a chart it has never heard, or a file saved before 2.22): the newest
        /// bar only.</item>
        /// </list>
        /// <para>
        /// Why from the account's own last bar and nowhere earlier: an order placed part way
        /// through a bar is stamped with what that chart's last bar had printed
        /// (<c>PaperOrder.StampFor</c>), and any bar opened before the order is judged against
        /// that stamp. An older bar fed afterwards, whose dip came before the order, looks like
        /// a new low and fills it. Starting late can delay a fill to the next look, or miss a dip
        /// in bars nobody fed, and never invents one.
        /// </para>
        /// </summary>
        internal static IReadOnlyList<Ohlcv> BarsToFeed(DateTime? lastHeard, IReadOnlyList<Ohlcv> bars)
        {
            var sorted = bars.OrderBy(b => b.Date).ToList();
            if (sorted.Count == 0) return sorted;
            if (lastHeard is { } last) return sorted.Where(b => b.Date >= last).ToList();
            return new[] { sorted[^1] };
        }
    }
}
