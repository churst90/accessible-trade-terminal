using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.WebHost.Account;
using AccessibleTrader.WebHost.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The pieces of the website's alerts while away (2026-12-29), each on its own: the price
/// window between two looks, the evaluator reading a bar's range for a crossing, the email
/// limit, the stock cadence and the stop link.
/// </summary>
// Enrolled although it boots no host: the bridge scan is per file, and this file uses
// RecordingAccountEmailSender, which the scan counts as touching the bridge.
[Collection("ProviderCredentialBridge")]
public sealed class AwayAlertsUnitTests
{
    private static readonly DateTime T0 = new(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);
    private static Ohlcv Bar(int minute, double o, double h, double l, double c) => new(T0.AddMinutes(minute), o, h, l, c, 1);

    // ── The price window ─────────────────────────────────────────────

    [Fact]
    public void First_look_reads_the_last_two_bars_as_before()
    {
        var bars = new[] { Bar(0, 90, 96, 89, 95), Bar(1, 95, 98, 94, 97) };
        var w = AwayPriceWindow.Since(null, bars);
        Assert.Equal((bars[0], bars[1]), w);
    }

    [Fact]
    public void A_spike_between_looks_is_in_the_window_and_one_already_seen_is_not()
    {
        var seen = new AwayPriceWindow.Seen(T0.AddMinutes(1), Close: 97, High: 98, Low: 94);

        // Same forming bar, now with a high of 101 made since the last look.
        var w = AwayPriceWindow.Since(seen, new[] { Bar(0, 90, 96, 89, 95), Bar(1, 95, 101, 94, 97) })!.Value;
        Assert.Equal(97, w.Previous.Close);
        Assert.Equal(101, w.Newest.High);
        Assert.Equal(97, w.Newest.Close);

        // The bar's low of 94 was there at the last look: it is not new, so the window's low is the close.
        Assert.Equal(97, w.Newest.Low);

        // The next look: the 101 spike was read last time and not beaten since. It is not read again.
        var after = new AwayPriceWindow.Seen(T0.AddMinutes(1), Close: 97, High: 101, Low: 94);
        var again = AwayPriceWindow.Since(after, new[] { Bar(0, 90, 96, 89, 95), Bar(1, 95, 101, 94, 99) })!.Value;
        // Price went 97 -> 99 with no new extreme, so the window is just where it stands now.
        Assert.Equal(99, again.Newest.High);
        Assert.Equal(99, again.Newest.Low);
        Assert.Equal(97, again.Previous.Close);
    }

    [Fact]
    public void A_bar_that_closed_between_looks_counts_in_full()
    {
        // Last look inside the 10:01 bar at 97; it then ran to 103 and closed 102; 10:02 is at 101.
        var seen = new AwayPriceWindow.Seen(T0.AddMinutes(1), Close: 97, High: 98, Low: 94);
        var w = AwayPriceWindow.Since(seen, new[] { Bar(1, 95, 103, 94, 102), Bar(2, 102, 102, 100.5, 101) })!.Value;
        Assert.Equal(97, w.Previous.Close);
        Assert.Equal(103, w.Newest.High);
        Assert.Equal(100.5, w.Newest.Low);
        Assert.Equal(T0.AddMinutes(2), w.Newest.Date);
    }

    [Fact]
    public void An_older_answer_opens_no_window_and_does_not_move_the_last_look_back()
    {
        var window = new AwayPriceWindow();
        window.Look("k", new[] { Bar(1, 95, 98, 94, 97), Bar(2, 97, 99, 96, 98) });
        Assert.Null(window.Look("k", new[] { Bar(0, 90, 96, 89, 95), Bar(1, 95, 98, 94, 97) }));
        Assert.Equal(T0.AddMinutes(2), window.LastBarSeen("k"));
    }

    [Fact]
    public void Only_fixed_price_and_candle_crossings_and_touches_read_the_window()
    {
        AlertDefinition A(AlertTarget t, AlertCondition c, string? line = null) => new()
        {
            Id = "a", Name = "a", Target = t, Condition = c, Threshold = 100, Delivery = AlertDelivery.Both,
            LineIndicatorCode = line, LineComponentName = line == null ? null : "Value",
        };
        Assert.True(AwayPriceWindow.ReadsTheWindow(A(AlertTarget.Price, AlertCondition.CrossesAbove)));
        Assert.True(AwayPriceWindow.ReadsTheWindow(A(AlertTarget.Candle, AlertCondition.Touches)));
        Assert.False(AwayPriceWindow.ReadsTheWindow(A(AlertTarget.Price, AlertCondition.CrossesAbove, line: "SMA")));
        Assert.False(AwayPriceWindow.ReadsTheWindow(A(AlertTarget.Indicator, AlertCondition.CrossesAbove)));
        Assert.False(AwayPriceWindow.ReadsTheWindow(A(AlertTarget.Candle, AlertCondition.ChangesDirection)));
    }

    // ── The evaluator reads the range only when asked ─────────────────

    private static AlertEvaluator Evaluator(bool range) => new(
        new AccessibleTrader.Core.Services.Accessibility.SdkCandlePatternAnalyzer(),
        new AccessibleTrader.Core.Services.Accessibility.IndicatorContextAnalyzer()) { CrossingsReadTheRange = range };

    [Theory]
    [InlineData(AlertCondition.CrossesAbove, 101.0, 96.0, true)]
    [InlineData(AlertCondition.CrossesBelow, 99.0, 94.0, true)]
    [InlineData(AlertCondition.CrossesAbove, 99.0, 96.0, false)]
    public void A_crossing_counts_the_high_or_low_with_the_option_and_never_without(
        AlertCondition condition, double high, double low, bool fires)
    {
        double prev = condition == AlertCondition.CrossesAbove ? 97 : 98;
        double level = condition == AlertCondition.CrossesAbove ? 100 : 95;
        var alert = new AlertDefinition
        {
            Id = "x", Name = "x", Target = AlertTarget.Price, Condition = condition, Threshold = level,
            Delivery = AlertDelivery.Both,
        };
        var previous = Bar(0, prev, prev, prev, prev);
        var newest = Bar(1, prev, high, low, prev);
        var state = WorkspaceState.Initial with
        {
            SymbolDisplayName = "BTC/USD",
            Data = new TimeSeriesBuffer<Ohlcv>(new List<Ohlcv> { previous, newest }),
            CurrentDataIndex = 1,
        };

        Assert.Equal(fires, Evaluator(true).EvaluateAlerts(new[] { alert }, state, newest, previous, new Dictionary<string, double>()).Any());
        Assert.Empty(Evaluator(false).EvaluateAlerts(new[] { alert }, state, newest, previous, new Dictionary<string, double>()));
    }

    // ── The email limit ──────────────────────────────────────────────

    private static (AwayAlertMailer Mailer, RecordingAccountEmailSender Sent, TestTimeProvider Clock) Mailer(int perDay)
    {
        var sent = new RecordingAccountEmailSender();
        var clock = new TestTimeProvider(new DateTimeOffset(T0));
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [AwayAlertMailer.PerDayKey] = perDay.ToString() })
            .Build();
        return (new AwayAlertMailer(sent, config, clock, NullLogger<AwayAlertMailer>.Instance), sent, clock);
    }

    [Fact]
    public async Task The_limit_says_it_is_the_last_holds_the_rest_and_starts_again_tomorrow()
    {
        var (mailer, sent, clock) = Mailer(perDay: 2);
        var dir = TestTemp.NewDir("att-away-mail-");
        try
        {
            var one = new[] { new AwayNotice("BTC above 100") };
            Assert.Equal(AwayAlertMailer.Result.Sent, await mailer.SendAsync(dir, "a@example.test", one, default));
            Assert.Equal(AwayAlertMailer.Result.Sent, await mailer.SendAsync(dir, "a@example.test", one, default));
            Assert.DoesNotContain("last alert email today", sent.Snapshot()[0].Body);
            Assert.Contains("This is your last alert email today: the limit is 2 a day.", sent.Snapshot()[1].Body);

            Assert.Equal(AwayAlertMailer.Result.OverTheLimit, await mailer.SendAsync(dir, "a@example.test", one, default));
            Assert.Equal(AwayAlertMailer.Result.OverTheLimit,
                await mailer.SendAsync(dir, "a@example.test", new[] { new AwayNotice("x"), new AwayNotice("y") }, default));
            Assert.Equal(2, sent.Snapshot().Count);

            Assert.Equal(3, AwayAlertMailer.Read(dir).Held);

            // A liquidation goes out past the limit, and says how many were held back.
            Assert.Equal(AwayAlertMailer.Result.Sent,
                await mailer.SendAsync(dir, "a@example.test", new[] { new AwayNotice("Paper account liquidated", Critical: true) }, default));
            Assert.Equal(3, sent.Snapshot().Count);
            Assert.Contains("Email limit reached: 3 more alerts or paper trades were not emailed. They are in the change log", sent.Snapshot()[2].Body);
            Assert.Equal(0, AwayAlertMailer.Read(dir).Held);

            // A send that fails is not counted against the day.
            sent.Succeed = false;
            Assert.Equal(AwayAlertMailer.Result.NotSent,
                await mailer.SendAsync(dir, "a@example.test", new[] { new AwayNotice("liquidated", Critical: true) }, default));
            Assert.Equal(3, AwayAlertMailer.Read(dir).Sent);
            sent.Succeed = true;

            // Midnight UTC: the count starts again.
            clock.Advance(TimeSpan.FromDays(1));
            Assert.Equal(AwayAlertMailer.Result.Sent, await mailer.SendAsync(dir, "a@example.test", one, default));
            Assert.DoesNotContain("more alert", sent.Snapshot()[^1].Body);
            Assert.Equal(1, AwayAlertMailer.Read(dir).Sent);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void One_email_holds_every_notice_and_each_alert_gets_its_stop_link()
    {
        var (subject, body) = AwayAlertMailer.Compose(new[]
        {
            new AwayNotice("BTC/USD above 100: crosses above 100. Current value 101", StopLink: "https://x/stop?t=1"),
            new AwayNotice("Paper buy limit filled: 0.5 BTC/USD at 99"),
        }, heldBefore: 0, lastToday: false, perDay: 10);
        Assert.Equal("2 alerts and trades while you were away - Accessible Trader", subject);
        Assert.Contains("To stop this alert, open this link:" + Environment.NewLine + "https://x/stop?t=1", body);
        Assert.Contains("Paper buy limit filled", body);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(body, "To stop this alert"));
    }

    [Fact]
    public void One_notice_puts_the_news_first_in_the_subject_and_one_held_back_is_it()
    {
        var (subject, body) = AwayAlertMailer.Compose(new[] { new AwayNotice("Paper order filled. Sold 1 BTC/USDT at 95.00.") },
            heldBefore: 1, lastToday: false, perDay: 10);
        Assert.Equal("Paper order filled. Sold 1 BTC/USDT at 95.00. - Accessible Trader", subject);
        Assert.Contains("Email limit reached: 1 more alert or paper trade was not emailed. It is in the change log", body);
    }

    // ── Stocks: cadence, bars to ask for, the daily allowance ────────

    [Fact]
    public void Stock_charts_are_looked_at_every_5_minutes_open_and_hourly_shut()
    {
        Assert.True(HostedAlertMonitor.StockLookDue(null, T0, marketOpen: true));
        Assert.False(HostedAlertMonitor.StockLookDue(T0, T0.AddMinutes(4), marketOpen: true));
        Assert.True(HostedAlertMonitor.StockLookDue(T0, T0.AddMinutes(5), marketOpen: true));
        Assert.False(HostedAlertMonitor.StockLookDue(T0, T0.AddMinutes(59), marketOpen: false));
        Assert.True(HostedAlertMonitor.StockLookDue(T0, T0.AddMinutes(60), marketOpen: false));
    }

    [Theory]
    [InlineData(null, "1m", 3)]
    [InlineData(1.0, "1m", 3)]
    [InlineData(5.5, "1m", 8)]
    [InlineData(600.0, "1m", 30)]
    [InlineData(30.0, "1h", 3)]
    public void Enough_bars_are_asked_for_to_cover_every_bar_since_the_last_look(double? minutes, string tf, int expected)
    {
        Assert.Equal(expected, HostedAlertMonitor.BarsToFetch(minutes is { } m ? TimeSpan.FromMinutes(m) : null, tf));
    }

    [Fact]
    public void The_twelve_data_allowance_stops_for_the_day_and_starts_again_at_midnight()
    {
        var monitor = new HostedAlertMonitor(null!, new DemoPolicy(HostMode.Hosted), "/nonexistent",
            NullLogger<HostedAlertMonitor>.Instance, away: new HostedAlertMonitor.AwayDelivery(TwelveDataPerDay: 2));
        Assert.True(monitor.SpendTwelveData(T0));
        Assert.True(monitor.SpendTwelveData(T0));
        Assert.False(monitor.SpendTwelveData(T0.AddHours(1)));
        Assert.True(monitor.SpendTwelveData(T0.AddDays(1).Date));
    }

    // ── Who is watched ───────────────────────────────────────────────

    [Fact]
    public void Only_a_signed_in_confirmed_account_with_the_switch_on_is_watched_while_away()
    {
        Assert.Equal(AwayAlertsEligibility.NotSignedIn, AwayAlertsEligibility.WhyNot(null, true));
        Assert.Equal(AwayAlertsEligibility.NotConfirmed, AwayAlertsEligibility.WhyNot(new AppUser { EmailConfirmed = false }, true));
        Assert.Equal(AwayAlertsEligibility.TurnedOff, AwayAlertsEligibility.WhyNot(new AppUser { EmailConfirmed = true }, false));
        Assert.Null(AwayAlertsEligibility.WhyNot(new AppUser { EmailConfirmed = true }, true));
    }

    // ── The stop link ────────────────────────────────────────────────

    [Fact]
    public void A_stop_link_names_its_alert_and_an_altered_one_names_nothing()
    {
        var links = new AlertStopLinks(new EphemeralDataProtectionProvider(), new ConfigurationBuilder().Build());
        var token = links.Token("user-1", "alert-9");
        Assert.Equal(("user-1", "alert-9"), links.Read(token));
        Assert.Null(links.Read(token[..^2] + (token[^2] == 'A' ? "B" : "A") + token[^1]));
        Assert.Null(links.Read("not-a-token"));
        // A hand-written token naming someone's alert, with no signature: the link must be
        // signed by this server, or anyone could switch off anyone's alerts.
        Assert.Null(links.Read("user-1\nalert-9"));
        Assert.StartsWith("https://accessibletrader.com/terminal/account/stopalert?t=", links.LinkFor("user-1", "alert-9"));
    }
}
