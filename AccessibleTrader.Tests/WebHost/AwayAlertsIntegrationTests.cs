using System.Net;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Models;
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
