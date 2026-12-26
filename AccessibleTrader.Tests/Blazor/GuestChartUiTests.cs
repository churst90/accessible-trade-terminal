using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.MyData;
using Bunit;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// A guest on the hosted chart (2026-12-26) sees the same chart as a signed-in user, with the
/// account parts swapped for a way to sign in: F12's Account group, the alert delivery panel
/// (email, Telegram, webhook and push send from the server, so they are for accounts) and the
/// My Data import (files on the server's disk). A signed-in user on the same head is unchanged.
/// </summary>
public class GuestChartUiTests
{
    private static BlazorTestHarness Hosted(bool guest)
    {
        var h = new BlazorTestHarness();
        h.With(new DemoPolicy(HostMode.Hosted));
        // Every hosted circuit has a VisitorSession; only a guest's is marked. Registering an
        // unmarked one for the signed-in case is what tells "is a guest" from "has a session".
        var visitor = new VisitorSession();
        if (guest) visitor.MarkGuest(announce: false);
        h.With(visitor);
        return h;
    }

    [Fact]
    public void F12_gives_a_guest_an_Account_group_with_sign_in_first()
    {
        using var h = Hosted(guest: true);

        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.SettingsModal>(
            bus => bus.Publish(new OpenSettingsEvent()));

        var links = cut.FindAll("fieldset a").Select(a => (a.GetAttribute("href"), a.TextContent.Trim())).ToList();
        Assert.Equal(("account/login", "Sign in"), links[0]);
        Assert.Equal(("account/register", "Create a free account"), links[1]);
        Assert.Contains("Your guest setup is not carried over.", cut.Find("#settings-guest-note").TextContent);
        Assert.Empty(cut.FindAll("a[href='account/manage']"));
        Assert.Empty(cut.FindAll("a[href='account/logout']"));
    }

    [Fact]
    public void F12_for_a_signed_in_user_on_the_same_head_is_unchanged()
    {
        using var h = Hosted(guest: false);

        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.SettingsModal>(
            bus => bus.Publish(new OpenSettingsEvent()));

        Assert.Single(cut.FindAll("a[href='account/manage']"));
        Assert.Empty(cut.FindAll("a[href='account/login']"));
        Assert.Empty(cut.FindAll("#settings-guest-note"));
    }

    [Fact]
    public async Task A_guests_alert_delivery_says_why_and_offers_sign_in_instead_of_the_channels()
    {
        using var h = Hosted(guest: true);
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.AlertsModal>(
            bus => bus.Publish(new OpenAlertsEvent()));
        await cut.InvokeAsync(() => cut.Find("button#alerts-delivery-open").Click());
        cut.WaitForAssertion(() => cut.Find("#alerts-delivery-title"));

        Assert.Contains("still sound and speak while this page is open", cut.Find("#alert-delivery-guest").TextContent);
        Assert.Equal("Sign in", cut.Find("a[href='account/login']").TextContent.Trim());
        Assert.Empty(cut.FindAll("input[type=email], input[type=password]"));
    }

    [Fact]
    public async Task A_signed_in_users_alert_delivery_still_shows_the_channels()
    {
        using var h = Hosted(guest: false);
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.AlertsModal>(
            bus => bus.Publish(new OpenAlertsEvent()));
        await cut.InvokeAsync(() => cut.Find("button#alerts-delivery-open").Click());
        cut.WaitForAssertion(() => cut.Find("#alerts-delivery-title"));

        Assert.Empty(cut.FindAll("#alert-delivery-guest"));
        Assert.NotEmpty(cut.FindAll("fieldset"));
    }

    [Fact]
    public void My_Data_opens_for_a_guest_with_its_heading_a_sign_in_link_and_Close()
    {
        using var h = Hosted(guest: true);
        h.With(Substitute.For<IMyDataStore>());

        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.MyDataModal>(
            bus => bus.Publish(new OpenMyDataEvent()));

        Assert.Single(cut.FindAll("#mydata-title"));
        Assert.Equal("Sign in to import your own data files.", cut.Find("#mydata-guest").TextContent.Trim());
        Assert.Single(cut.FindAll("a[href='account/login']"));
        Assert.Single(cut.FindAll("button[aria-label='Close my data dialog']"));
        Assert.Empty(cut.FindAll("input[type=file]"));
    }

    [Fact]
    public void My_Data_for_a_signed_in_user_still_imports()
    {
        using var h = Hosted(guest: false);
        h.With(Substitute.For<IMyDataStore>());

        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.MyDataModal>(
            bus => bus.Publish(new OpenMyDataEvent()));

        Assert.Empty(cut.FindAll("#mydata-guest"));
        Assert.NotEmpty(cut.FindAll("input[type=file]"));
    }
}
