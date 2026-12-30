using System.Net;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.ChangeLog;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Trading;
using AccessibleTrader.Tests.Mocks;
using AccessibleTrader.WebHost.Account;
using AccessibleTrader.WebHost.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// Alerts while away, end to end on the hosted site: the monitor's real loop over real
/// account folders (only the bars are made up), the email it sends, and the stop link in it.
/// Only a confirmed address is ever mailed; a scanner's GET of the stop link changes nothing.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class AwayAlertsIntegrationTests : IClassFixture<HostedEmailWebHostFixture>
{
    private readonly HostedEmailWebHostFixture _host;

    public AwayAlertsIntegrationTests(HostedEmailWebHostFixture host) => _host = host;

    private static readonly DateTime Bar1 = new(2026, 12, 29, 10, 1, 0, DateTimeKind.Utc);

    private async Task<AppUser> SeedAsync(string email, bool confirmed, string alertId)
    {
        var user = await WebHostIntegration.SeedUserAsync(_host.Factory, email, HostedAccountTestSupport.Password);
        using var scope = _host.Factory.Services.CreateScope();
        if (confirmed)
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var fresh = await users.FindByIdAsync(user.Id);
            fresh!.EmailConfirmed = true;
            Assert.True((await users.UpdateAsync(fresh)).Succeeded);
        }
        ((CurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>()).Set(user.Id);
        scope.ServiceProvider.GetRequiredService<IWorkspaceLibraryService>().SaveAlerts(new[]
        {
            new AlertDefinition
            {
                Id = alertId, Name = "Above 100", Target = AlertTarget.Price, Condition = AlertCondition.CrossesAbove,
                Threshold = 100, Delivery = AlertDelivery.Both,
                Provider = "AwayTestFeed", Symbol = "AWAY/USD", Timeframe = "1m", Market = "Spot",
            },
        });
        return user;
    }

    private bool AlertActive(string userId, string alertId)
    {
        using var scope = _host.Factory.Services.CreateScope();
        ((CurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>()).Set(userId);
        return scope.ServiceProvider.GetRequiredService<IWorkspaceLibraryService>().LoadAlerts().Single(a => a.Id == alertId).IsActive;
    }

    private async Task<AccessibleTrader.Core.Services.Alerts.AlertsWhileAwayStatus> StatusForAsync(string? userId)
    {
        using var scope = _host.Factory.Services.CreateScope();
        if (userId != null) ((CurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>()).Set(userId);
        return await scope.ServiceProvider.GetRequiredService<AccessibleTrader.Core.Services.Alerts.IAlertsWhileAway>().StatusAsync();
    }

    [Fact]
    public async Task The_dialog_offers_the_switches_to_a_confirmed_account_only()
    {
        // The delivery panel shows "keep watching" and "email me" on AccountReady; the monitor
        // mails on the same rule. An unconfirmed account offered the switches would be told its
        // alerts are watched when they are not.
        var yes = await SeedAsync("away-status-yes@example.test", confirmed: true, alertId: "away-s1");
        var no = await SeedAsync("away-status-no@example.test", confirmed: false, alertId: "away-s2");

        var ready = await StatusForAsync(yes.Id);
        Assert.True(ready.AccountReady);
        Assert.True(ready.WatchOn);
        Assert.Null(ready.WhyNot);

        var unconfirmed = await StatusForAsync(no.Id);
        Assert.False(unconfirmed.AccountReady);
        Assert.Equal(AwayAlertsEligibility.NotConfirmed, unconfirmed.WhyNot);
    }

    [Fact]
    public async Task A_crossing_between_looks_emails_the_confirmed_account_only_and_its_link_stops_the_alert()
    {
        const string confirmed = "away-confirmed@example.test", unconfirmed = "away-unconfirmed@example.test";
        var yes = await SeedAsync(confirmed, confirmed: true, alertId: "away-a1");
        await SeedAsync(unconfirmed, confirmed: false, alertId: "away-a2");

        // First look: 98, under the level. By the second look that bar closed at 102 and the
        // next one is at 103. Bar against bar reads 102 then 103, never "below, then above".
        var bars = new List<Ohlcv> { new(Bar1.AddMinutes(-1), 97, 97.5, 96.5, 97, 1), new(Bar1, 97, 98, 96.8, 98, 1) };
        var services = _host.Factory.Services;
        var monitor = new HostedAlertMonitor(
            services.GetRequiredService<IServiceScopeFactory>(), new DemoPolicy(HostMode.Hosted),
            Path.Combine(_host.DataRoot, "users"), NullLogger<HostedAlertMonitor>.Instance,
            away: new HostedAlertMonitor.AwayDelivery(
                services.GetRequiredService<AwayAlertMailer>(), services.GetRequiredService<AlertStopLinks>(), Time: _host.Clock))
        {
            FetchForTests = (_, _) => Task.FromResult<List<Ohlcv>?>(bars.ToList()),
        };

        bool Mine(RecordedAccountEmail m) => m.To is confirmed or unconfirmed;
        await monitor.PollOnceAsync(default);
        Assert.DoesNotContain(_host.Email.Snapshot(), Mine);

        bars.RemoveAt(0);
        bars[0] = new(Bar1, 97, 102, 96.8, 102, 1);
        bars.Add(new(Bar1.AddMinutes(1), 102, 103, 102.5, 103, 1));
        await monitor.PollOnceAsync(default);
        var mail = Assert.Single(_host.Email.Snapshot(), Mine);
        Assert.Equal(confirmed, mail.To);
        Assert.Contains("Above 100", mail.Body);

        // The stop link: GET asks, POST turns the alert off.
        var m = Regex.Match(mail.Body, @"https://accessibletrader\.com/terminal(/account/stopalert\?t=[^\s]+)");
        Assert.True(m.Success, "the email had no stop link");
        var path = "/terminal" + m.Groups[1].Value;
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var get = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var html = await get.Content.ReadAsStringAsync();
        Assert.Contains("Turn off this alert", html);
        Assert.True(AlertActive(yes.Id, "away-a1"));

        var post = await client.PostAsync(path, WebHostIntegration.Form(
            ("__RequestVerificationToken", WebHostIntegration.ExtractAntiforgeryToken(html))));
        var done = WebUtility.HtmlDecode(await post.Content.ReadAsStringAsync());
        Assert.Contains("<h1>Alert stopped</h1>", done);
        Assert.Contains("The alert \"Above 100\" is off.", done);
        Assert.False(AlertActive(yes.Id, "away-a1"));
    }

    // ── Paper trades while away (Cody, 2026-12-29: "liquidation notices and limit fills") ──

    private sealed class RecordingPush : AccessibleTrader.WebHost.Services.Push.IWebPushSender
    {
        public readonly List<(string User, string Title, string Body)> Sent = new();
        public Task SendToUserAsync(string userKey, string title, string body, CancellationToken ct)
        {
            lock (Sent) Sent.Add((userKey, title, body));
            return Task.CompletedTask;
        }
    }

    private HostedAlertMonitor Monitor(Func<string, List<Ohlcv>?> barsFor, RecordingPush? push = null)
    {
        var services = _host.Factory.Services;
        return new HostedAlertMonitor(
            services.GetRequiredService<IServiceScopeFactory>(), new DemoPolicy(HostMode.Hosted),
            Path.Combine(_host.DataRoot, "users"), NullLogger<HostedAlertMonitor>.Instance,
            push: push,
            away: new HostedAlertMonitor.AwayDelivery(
                services.GetRequiredService<AwayAlertMailer>(), services.GetRequiredService<AlertStopLinks>(), Time: _host.Clock))
        {
            FetchForTests = (w, _) => Task.FromResult(barsFor(w.Symbol)),
        };
    }

    /// <summary>
    /// The user's one shared paper account with a tab on <paramref name="symbol"/> at 50, ready
    /// for an order. Dispose the result to close the tab. Bars from the "AWAY/USD" alert's chart
    /// stay at 50 so the alert never fires and only paper trades are in the mail.
    /// </summary>
    private (PaperTradingProvider Account, IDisposable Tab) PaperFor(string userId, string symbol)
    {
        using var scope = _host.Factory.Services.CreateScope();
        ((CurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>()).Set(userId);
        var paths = scope.ServiceProvider.GetRequiredService<IPlatformPathService>();
        var chart = new MockWorkspaceStore();
        chart.EmitState(WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Spot", "AwayTestFeed", symbol, "1m"),
            Data = new TimeSeriesBuffer<Ohlcv>(new Ohlcv(DateTime.UtcNow, 50, 50, 50, 50, 1)),
        });
        // Signing up already built the account (as the first tab does); this tab joins it.
        var account = _host.Factory.Services.GetRequiredService<PaperAccountHub>().ForUser(userId,
            () => new PaperTradingProvider(new MockWorkspaceStore(), paths, NullLogger<PaperTradingProvider>.Instance));
        return (account, account.Attach(chart));
    }

    private static List<Ohlcv> Flat(DateTime at) => new() { new(at.AddMinutes(-1), 50, 50, 50, 50, 1), new(at, 50, 50, 50, 50, 1) };

    private async Task<List<ChangeLogEntry>> ChangeLogOf(string userId)
    {
        using var scope = _host.Factory.Services.CreateScope();
        ((CurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>()).Set(userId);
        return (await scope.ServiceProvider.GetRequiredService<ChangeLogStore>().SnapshotAsync()).Entries;
    }

    [Fact]
    public async Task A_resting_limit_order_fills_with_the_browser_shut_and_only_a_confirmed_address_is_emailed()
    {
        const string to = "away-paper-limit@example.test", unconfirmedTo = "away-paper-limit-no@example.test";
        var yes = await SeedAsync(to, confirmed: true, alertId: "away-p1");
        var no = await SeedAsync(unconfirmedTo, confirmed: false, alertId: "away-p2");
        var (mine, myTab) = PaperFor(yes.Id, "PAPERA/USDT");
        var (theirs, theirTab) = PaperFor(no.Id, "PAPERA/USDT");
        await mine.PlaceOrderAsync(new TradeSignal("PAPERA/USDT", OrderSide.Buy, 1, OrderType.Limit, Price: 45));
        await theirs.PlaceOrderAsync(new TradeSignal("PAPERA/USDT", OrderSide.Buy, 1, OrderType.Limit, Price: 45));
        myTab.Dispose();
        theirTab.Dispose();

        // Bars after the orders were placed: the second dips to 44.
        var at = DateTime.UtcNow.AddMinutes(2);
        var paper = new List<Ohlcv> { new(at, 50, 51, 49, 50, 1), new(at.AddMinutes(1), 50, 50, 44, 46, 1) };
        var push = new RecordingPush();
        var monitor = Monitor(sym => sym == "PAPERA/USDT" ? paper.ToList() : Flat(at), push);
        bool Mine(RecordedAccountEmail m) => m.To is to or unconfirmedTo;

        await monitor.PollOnceAsync(default);
        var mail = Assert.Single(_host.Email.Snapshot(), Mine);
        Assert.Equal(to, mail.To);
        Assert.Contains("Paper order filled. Bought 1 PAPERA/USDT at 45.00.", mail.Body);
        // The notification's title is the news, and the body does not say it again.
        Assert.Equal((yes.Id, "Paper order filled", "Bought 1 PAPERA/USDT at 45.00."),
            Assert.Single(push.Sent, p => p.User == yes.Id));
        Assert.Empty(await mine.GetOpenOrdersAsync());
        Assert.Contains(await ChangeLogOf(yes.Id),
            e => e.Category == ChangeLogCategory.Money && e.Text.StartsWith("Order filled. Bought 1 PAPERA/USDT at 45", StringComparison.Ordinal));

        // The unconfirmed account's order fills too (Cody, 2026-12-29: "all orders should be
        // respected"); it goes in that account's change log and is not emailed.
        Assert.Empty(await theirs.GetOpenOrdersAsync());
        Assert.Contains(await ChangeLogOf(no.Id),
            e => e.Text.StartsWith("Order filled. Bought 1 PAPERA/USDT at 45", StringComparison.Ordinal));

        // The next look feeds the same bars again; the order is gone, nothing more is sent.
        await monitor.PollOnceAsync(default);
        Assert.Single(_host.Email.Snapshot(), Mine);
    }

    [Fact]
    public async Task A_liquidation_with_the_browser_shut_is_emailed()
    {
        const string to = "away-paper-liq@example.test";
        var yes = await SeedAsync(to, confirmed: true, alertId: "away-p3");
        var (mine, tab) = PaperFor(yes.Id, "PAPERB/USDT");
        // A short: liquidated at twice the entry, 100.
        await mine.PlaceOrderAsync(new TradeSignal("PAPERB/USDT", OrderSide.Sell, 1, OrderType.Market));
        tab.Dispose();

        var at = DateTime.UtcNow.AddMinutes(2);
        var monitor = Monitor(sym => sym == "PAPERB/USDT"
            ? new List<Ohlcv> { new(at, 50, 60, 50, 60, 1), new(at.AddMinutes(1), 60, 105, 60, 104, 1) }
            : Flat(at));

        await monitor.PollOnceAsync(default);
        var mail = Assert.Single(_host.Email.Snapshot(), m => m.To == to);
        Assert.Contains("Paper position liquidated. Bought 1 PAPERB/USDT at 100.00.", mail.Body);
        Assert.Contains("LIQUIDATED", mail.Body);
        Assert.Empty(await mine.GetPositionsAsync());
    }

    [Fact]
    public async Task With_a_tab_open_the_monitor_leaves_the_account_to_the_tab()
    {
        // An open tab feeds the account and says its fills. Feeding here too would race it.
        const string to = "away-paper-tab@example.test";
        var yes = await SeedAsync(to, confirmed: true, alertId: "away-p4");
        var (mine, tab) = PaperFor(yes.Id, "PAPERC/USDT");
        await mine.PlaceOrderAsync(new TradeSignal("PAPERC/USDT", OrderSide.Buy, 1, OrderType.Limit, Price: 45));
        tab.Dispose();

        var at = DateTime.UtcNow.AddMinutes(2);
        var monitor = Monitor(sym => sym == "PAPERC/USDT"
            ? new List<Ohlcv> { new(at, 50, 51, 49, 50, 1), new(at.AddMinutes(1), 50, 50, 44, 46, 1) }
            : Flat(at));

        using (WebHostBrowserCircuitHandler.HoldCircuitForTests(yes.Id))
        {
            await monitor.PollOnceAsync(default);
            Assert.Single(await mine.GetOpenOrdersAsync());
            Assert.DoesNotContain(_host.Email.Snapshot(), m => m.To == to);
        }

        // The tab closes: the next look fills it.
        await monitor.PollOnceAsync(default);
        Assert.Empty(await mine.GetOpenOrdersAsync());
        Assert.Contains("Paper order filled.", Assert.Single(_host.Email.Snapshot(), m => m.To == to).Body);
    }

    [Fact]
    public async Task With_the_email_switch_off_a_fill_is_logged_but_not_mailed()
    {
        const string to = "away-paper-noemail@example.test";
        var yes = await SeedAsync(to, confirmed: true, alertId: "away-p5");
        using (var scope = _host.Factory.Services.CreateScope())
        {
            ((CurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>()).Set(yes.Id);
            var settings = scope.ServiceProvider.GetRequiredService<ISettingsManager>();
            settings.SetSetting(HostedAlertMonitor.EmailSettingKey, false);
            settings.SaveSettings();
        }
        var (mine, tab) = PaperFor(yes.Id, "PAPERD/USDT");
        await mine.PlaceOrderAsync(new TradeSignal("PAPERD/USDT", OrderSide.Buy, 1, OrderType.Limit, Price: 45));
        tab.Dispose();

        var at = DateTime.UtcNow.AddMinutes(2);
        var monitor = Monitor(sym => sym == "PAPERD/USDT"
            ? new List<Ohlcv> { new(at, 50, 51, 49, 50, 1), new(at.AddMinutes(1), 50, 50, 44, 46, 1) }
            : Flat(at));

        await monitor.PollOnceAsync(default);
        Assert.Empty(await mine.GetOpenOrdersAsync());
        Assert.DoesNotContain(_host.Email.Snapshot(), m => m.To == to);
        Assert.Contains(await ChangeLogOf(yes.Id), e => e.Text.StartsWith("Order filled. Bought 1 PAPERD/USDT", StringComparison.Ordinal));
    }

    [Fact]
    public async Task With_watching_switched_off_a_stop_loss_still_fills()
    {
        // The watching switch is about alerts. A stop is an order the user already gave.
        const string to = "away-paper-watchoff@example.test";
        var yes = await SeedAsync(to, confirmed: true, alertId: "away-p8");
        using (var scope = _host.Factory.Services.CreateScope())
        {
            ((CurrentUser)scope.ServiceProvider.GetRequiredService<ICurrentUser>()).Set(yes.Id);
            var settings = scope.ServiceProvider.GetRequiredService<ISettingsManager>();
            settings.SetSetting(HostedAlertMonitor.SettingKey, false);
            settings.SaveSettings();
        }
        var (mine, tab) = PaperFor(yes.Id, "PAPERG/USDT");
        await mine.PlaceOrderAsync(new TradeSignal("PAPERG/USDT", OrderSide.Buy, 1, OrderType.Market, StopLoss: 45));
        Assert.Single(await mine.GetOpenOrdersAsync());
        tab.Dispose();

        var at = DateTime.UtcNow.AddMinutes(2);
        var monitor = Monitor(sym => sym == "PAPERG/USDT"
            ? new List<Ohlcv> { new(at, 50, 51, 49, 50, 1), new(at.AddMinutes(1), 50, 50, 44, 46, 1) }
            : Flat(at));

        await monitor.PollOnceAsync(default);
        Assert.Empty(await mine.GetOpenOrdersAsync());
        Assert.Empty(await mine.GetPositionsAsync());
        Assert.Contains("Paper stop loss hit.", Assert.Single(_host.Email.Snapshot(), m => m.To == to).Body);
    }

    [Fact]
    public async Task A_dip_while_the_server_restarted_still_fills_the_stop()
    {
        // The tab heard the 10:00 bar and then placed the stop, which saved the account. The
        // server restarts (the account is dropped from memory and rebuilt from its file), and
        // its first look finds the dip to 44 in the bar before the newest. Starting at the
        // newest bar, as it did before the account saved what it had heard, misses it.
        const string to = "away-paper-restart@example.test";
        var yes = await SeedAsync(to, confirmed: true, alertId: "away-p9");
        var (mine, tab) = PaperFor(yes.Id, "PAPERH/USDT");
        string stream = IPaperTradingProvider.StreamOf(new ChartIdentity("Spot", "AwayTestFeed", "PAPERH/USDT", "1m"));
        var t0 = DateTime.UtcNow.AddMinutes(1);
        mine.ProcessBar("PAPERH/USDT", new(t0, 50, 50, 50, 50, 1), stream);
        await mine.PlaceOrderAsync(new TradeSignal("PAPERH/USDT", OrderSide.Buy, 1, OrderType.Market, StopLoss: 45));
        Assert.Single(await mine.GetOpenOrdersAsync());
        tab.Dispose();
        Assert.True(_host.Factory.Services.GetRequiredService<PaperAccountHub>().Evict(yes.Id));

        var monitor = Monitor(sym => sym == "PAPERH/USDT"
            ? new List<Ohlcv>
            {
                new(t0, 50, 50, 50, 50, 1),
                new(t0.AddMinutes(1), 50, 50, 44, 48, 1),
                new(t0.AddMinutes(2), 48, 50, 48, 50, 1),
            }
            : Flat(t0));

        await monitor.PollOnceAsync(default);
        Assert.Contains("Paper stop loss hit.", Assert.Single(_host.Email.Snapshot(), m => m.To == to).Body);
        var rebuilt = _host.Factory.Services.GetRequiredService<PaperAccountHub>().ForUser(yes.Id,
            () => throw new InvalidOperationException("The monitor should have rebuilt the account."));
        Assert.Empty(await rebuilt.GetOpenOrdersAsync());
    }

    [Fact]
    public async Task A_dip_in_a_bar_that_closed_between_looks_fills_the_order()
    {
        // The second look must start where the first ended, not at the newest bar: the dip to
        // 44 is in the bar that closed in between, and the newest bar is back at 50.
        const string to = "away-paper-between@example.test";
        var yes = await SeedAsync(to, confirmed: true, alertId: "away-p6");
        var (mine, tab) = PaperFor(yes.Id, "PAPERE/USDT");
        await mine.PlaceOrderAsync(new TradeSignal("PAPERE/USDT", OrderSide.Buy, 1, OrderType.Limit, Price: 45));
        tab.Dispose();

        var at = DateTime.UtcNow.AddMinutes(2);
        var paper = new List<Ohlcv> { new(at, 50, 51, 49, 50, 1) };
        var monitor = Monitor(sym => sym == "PAPERE/USDT" ? paper.ToList() : Flat(at));

        await monitor.PollOnceAsync(default);
        Assert.Single(await mine.GetOpenOrdersAsync());

        paper[0] = new(at, 50, 51, 44, 48, 1);
        paper.Add(new(at.AddMinutes(1), 48, 50, 48, 50, 1));
        await monitor.PollOnceAsync(default);
        Assert.Empty(await mine.GetOpenOrdersAsync());
        Assert.Contains("Paper order filled.", Assert.Single(_host.Email.Snapshot(), m => m.To == to).Body);
    }

    [Fact]
    public async Task After_a_tab_session_a_bar_from_before_the_order_cannot_fill_it()
    {
        // The monitor last fed this chart at the 10-minute bar, while it stood at 50. Then a tab
        // opened, that bar dipped to 44, and the next bar was forming at 48 when the tab placed
        // a buy at 45. Picking up from the monitor's own last bar would feed the finished
        // 10-minute bar first; it opened before the order, so its 44 is judged against the
        // order's stamp of 48, looks like a new low, and fills an order placed after the dip.
        const string to = "away-paper-tabgap@example.test";
        var yes = await SeedAsync(to, confirmed: true, alertId: "away-p7");
        var (mine, tab) = PaperFor(yes.Id, "PAPERF/USDT");
        await mine.PlaceOrderAsync(new TradeSignal("PAPERF/USDT", OrderSide.Buy, 1, OrderType.Limit, Price: 10));
        string stream = IPaperTradingProvider.StreamOf(mine.ExposedIdentities().Single());
        tab.Dispose();

        var now = DateTime.UtcNow;
        var paper = new List<Ohlcv> { new(now.AddMinutes(-10), 50, 51, 50, 50, 1) };
        var monitor = Monitor(sym => sym == "PAPERF/USDT" ? paper.ToList() : Flat(now));
        await monitor.PollOnceAsync(default);

        using (WebHostBrowserCircuitHandler.HoldCircuitForTests(yes.Id))
        {
            await monitor.PollOnceAsync(default);
            paper[0] = new(now.AddMinutes(-10), 50, 51, 44, 49, 1);
            paper.Add(new(now.AddMinutes(-5), 49, 50, 48, 48, 1));
            (mine, tab) = PaperFor(yes.Id, "PAPERF/USDT");
            foreach (var bar in paper) mine.ProcessBar("PAPERF/USDT", bar, stream);
            await mine.PlaceOrderAsync(new TradeSignal("PAPERF/USDT", OrderSide.Buy, 1, OrderType.Limit, Price: 45));
            tab.Dispose();
        }

        paper.Add(new(now.AddMinutes(1), 48, 50, 48, 50, 1));
        await monitor.PollOnceAsync(default);
        Assert.Equal(2, (await mine.GetOpenOrdersAsync()).Count);
        Assert.DoesNotContain(_host.Email.Snapshot(), m => m.To == to);
    }

    [Fact]
    public async Task A_bad_stop_link_says_so_and_offers_nothing()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var html = await (await client.GetAsync("/terminal/account/stopalert?t=not-a-real-token")).Content.ReadAsStringAsync();
        Assert.Contains("That link is invalid, has expired, or names an alert that no longer exists.", html);
        Assert.Contains("<h1>Link not valid</h1>", html);
        Assert.DoesNotContain("Turn off this alert", html);
    }
}
