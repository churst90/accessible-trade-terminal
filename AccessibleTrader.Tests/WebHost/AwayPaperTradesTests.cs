using AccessibleTrader.Core.Services.ChangeLog;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Trading;
using AccessibleTrader.WebHost.Account;
using AccessibleTrader.WebHost.Services;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The words and bars of the away paper pass (<see cref="AwayPaperTrades"/>): what each paper
/// order update says in the email, which ones go past the day's limit, and which bars a look feeds.
/// </summary>
public sealed class AwayPaperTradesTests
{
    private static readonly DateTime T = new(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);

    private static OrderUpdate Fill(bool stop = false, bool tp = false, bool trailing = false, string? reason = null,
        OrderStatus status = OrderStatus.Filled, double? pnl = null) =>
        new("o1", "BTC/USDT", OrderSide.Sell, 1, 95, 0, status, stop, tp, T, pnl, trailing, reason);

    [Fact]
    public void A_resting_limit_fill_reads_as_the_terminal_says_it_with_Paper_in_front()
    {
        var n = AwayPaperTrades.NoticeFor(Fill());
        Assert.NotNull(n);
        Assert.Equal("Paper order filled. Sold 1 BTC/USDT at 95.00.", n!.Text);
        Assert.False(n.Critical);
        Assert.Null(n.StopLink);
    }

    [Theory]
    [InlineData(true, false, false, "Paper stop loss hit.")]
    [InlineData(true, false, true, "Paper trailing stop hit.")]
    [InlineData(false, true, false, "Paper take profit hit.")]
    [InlineData(false, true, true, "Paper trailing take profit hit.")]
    public void Stops_and_take_profits_name_themselves(bool stop, bool tp, bool trailing, string start)
    {
        var n = AwayPaperTrades.NoticeFor(Fill(stop, tp, trailing, pnl: -5));
        Assert.StartsWith(start, n!.Text);
        Assert.Contains("Loss 5.", n.Text);
        Assert.False(n.Critical);
    }

    [Fact]
    public void A_liquidation_says_so_and_is_sent_past_the_days_limit()
    {
        var u = Fill(reason: "LIQUIDATED: collateral exhausted");
        Assert.True(AwayPaperTrades.IsLiquidation(u));
        var n = AwayPaperTrades.NoticeFor(u);
        Assert.StartsWith("Paper position liquidated. Sold 1 BTC/USDT at 95.00.", n!.Text);
        Assert.Contains("LIQUIDATED: collateral exhausted.", n.Text);
        Assert.True(n.Critical);
    }

    [Fact]
    public void A_fill_with_another_reason_is_not_a_liquidation()
    {
        var u = Fill(reason: "Moved onto Kraken, where this symbol trades.");
        Assert.False(AwayPaperTrades.IsLiquidation(u));
        Assert.False(AwayPaperTrades.NoticeFor(u)!.Critical);
        Assert.False(AwayPaperTrades.IsLiquidation(Fill(status: OrderStatus.Rejected, reason: "LIQUIDATED")));
    }

    [Fact]
    public void A_refused_resting_order_says_why_and_a_cancel_says_nothing()
    {
        var n = AwayPaperTrades.NoticeFor(Fill(status: OrderStatus.Rejected, reason: "Not enough cash."));
        Assert.Equal("Paper order rejected for BTC/USDT. Not enough cash.", n!.Text);
        Assert.Equal("Paper order rejected for BTC/USDT.",
            AwayPaperTrades.NoticeFor(Fill(status: OrderStatus.Rejected))!.Text);

        Assert.Null(AwayPaperTrades.NoticeFor(Fill(status: OrderStatus.Cancelled)));
        Assert.Null(AwayPaperTrades.NoticeFor(Fill(status: OrderStatus.New)));
        Assert.Null(AwayPaperTrades.NoticeFor(Fill(status: OrderStatus.Expired)));
    }

    [Fact]
    public void The_change_log_gets_the_terminals_own_entry_for_each_fill()
    {
        var now = T.AddHours(1);
        Assert.Equal(ChangeLogRecorder.MapOrderFilled(new(Fill(), "Paper"), now),
            AwayPaperTrades.ChangeLogFor(Fill(), now));
        Assert.Equal(ChangeLogRecorder.MapStopHit(new(Fill(stop: true), "Paper"), now),
            AwayPaperTrades.ChangeLogFor(Fill(stop: true), now));
        Assert.Equal(ChangeLogRecorder.MapTakeProfitHit(new(Fill(tp: true), "Paper"), now),
            AwayPaperTrades.ChangeLogFor(Fill(tp: true), now));
        Assert.Null(AwayPaperTrades.ChangeLogFor(Fill(status: OrderStatus.Rejected), now));
    }

    private static Ohlcv Bar(int minute) => new(T.AddMinutes(minute), 1, 1, 1, 1, 1);

    [Fact]
    public void A_notification_is_titled_with_its_first_sentence_and_does_not_repeat_it()
    {
        Assert.Equal(("Paper order filled", "Sold 1 BTC/USDT at 95.00."),
            AwayPaperTrades.PushFor(new AwayNotice("Paper order filled. Sold 1 BTC/USDT at 95.00.")));
        Assert.Equal(("Paper order rejected for BTC/USDT", "Not enough balance."),
            AwayPaperTrades.PushFor(new AwayNotice("Paper order rejected for BTC/USDT. Not enough balance.")));
        Assert.Equal(("Paper trade", "Paper order rejected for BTC/USDT."),
            AwayPaperTrades.PushFor(new AwayNotice("Paper order rejected for BTC/USDT.")));
    }

    private static int[] Minutes(IEnumerable<Ohlcv> bars) => bars.Select(b => (int)(b.Date - T).TotalMinutes).ToArray();

    [Fact]
    public void The_first_look_since_the_server_started_feeds_the_newest_bar_only()
    {
        // An older bar fed first would become the yardstick for an order placed after it,
        // and a dip between the two would fill the order.
        Assert.Equal(new[] { 2 }, Minutes(AwayPaperTrades.BarsToFeed(null, new[] { Bar(2), Bar(0), Bar(1) })));
    }

    [Fact]
    public void A_heard_chart_is_fed_from_its_last_bar_oldest_first_and_never_steps_back()
    {
        var bars = new[] { Bar(3), Bar(0), Bar(1), Bar(2) };
        Assert.Equal(new[] { 2, 3 }, Minutes(AwayPaperTrades.BarsToFeed(T.AddMinutes(2), bars)));
        Assert.Empty(AwayPaperTrades.BarsToFeed(T.AddMinutes(9), bars));
        Assert.Empty(AwayPaperTrades.BarsToFeed(null, Array.Empty<Ohlcv>()));
    }
}
