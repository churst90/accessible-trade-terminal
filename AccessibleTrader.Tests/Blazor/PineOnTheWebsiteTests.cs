using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using Bunit;
using NSubstitute;
using Cmp = AccessibleTrader.BlazorClient.Components;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Pine on the website (Cody, 2026-12-27, in 2.20): the custom indicators dialog and its toolbar button are
/// on the website too, Pine only (C# would run on the server), with no tabs for a single language, and a
/// guest reads that what they save is kept only for the visit. The desktop dialog keeps both tabs.
/// </summary>
public class PineOnTheWebsiteTests
{
    private static BlazorTestHarness Head(HostMode mode, bool guest = false)
    {
        var h = new BlazorTestHarness();
        h.With(new DemoPolicy(mode));
        if (mode == HostMode.Hosted)
        {
            var visitor = new VisitorSession();
            if (guest) visitor.MarkGuest(announce: false);
            h.With(visitor);
        }
        h.WorkspaceStore.State.Returns(_ => WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
            CurrentDataShape = ProviderDataShape.Ohlcv,
        });
        return h;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("pine")]
    [InlineData("cs")] // the Go bar's C# request opens Pine: there is nothing else
    public void The_website_dialog_is_Pine_only_with_no_tabs(string? tab)
    {
        using var h = Head(HostMode.Hosted);

        var cut = h.OpenModal<Cmp.CustomScriptsModal>(bus => bus.Publish(new OpenCustomScriptsEvent(tab)));

        Assert.Equal("Pine Script indicators", cut.Find("#scripts-title").TextContent.Trim());
        Assert.Empty(cut.FindAll("[role='tablist']"));
        Assert.Empty(cut.FindAll("[role='tabpanel']"));
        Assert.Single(cut.FindAll("#pine-source"));
        Assert.Empty(cut.FindAll("[id^='cs-']"));
        Assert.Single(cut.FindAll("#pine-close"));
        Assert.Empty(cut.FindAll("#pine-guest-note")); // signed in
    }

    [Fact]
    public void A_guest_reads_that_scripts_last_the_visit_before_the_list()
    {
        using var h = Head(HostMode.Hosted, guest: true);

        var cut = h.OpenModal<Cmp.CustomScriptsModal>(bus => bus.Publish(new OpenCustomScriptsEvent()));

        var note = cut.Find("#pine-guest-note");
        Assert.Equal(Cmp.CustomScriptsModal.GuestNote, note.TextContent.Trim());
        Assert.Null(note.GetAttribute("role")); // the first add says it once; no alert on top
        Assert.True(cut.Markup.IndexOf("pine-guest-note", StringComparison.Ordinal)
                    < cut.Markup.IndexOf("pine-list-h", StringComparison.Ordinal), "the note comes before the list");
    }

    [Theory]
    [InlineData(HostMode.Hosted, "Pine Script indicators")]
    [InlineData(HostMode.Full, "Custom indicators")]
    public void The_window_is_named_as_its_heading_where_it_is_spoken(HostMode mode, string name)
    {
        using var h = Head(mode);
        var changes = new List<ModalStateChangedEvent>();
        h.EventBus.Subscribe<ModalStateChangedEvent>(changes.Add);

        var cut = h.OpenModal<Cmp.CustomScriptsModal>(bus => bus.Publish(new OpenCustomScriptsEvent("cs")));

        Assert.Equal(name, cut.Find("[role='dialog']").GetAttribute("data-modal-name"));
        Assert.Equal(new ModalStateChangedEvent(true, name), changes.Last());
        Assert.Equal("Not while " + name + " is open. Escape closes it.",
            "Not while " + AccessibleTrader.Core.Services.Input.CommandDispatcher.SpokenModalName(name) + " is open. Escape closes it.");
    }

    [Fact]
    public void The_website_dialog_closes_with_its_Close_button()
    {
        using var h = Head(HostMode.Hosted);
        var cut = h.OpenModal<Cmp.CustomScriptsModal>(bus => bus.Publish(new OpenCustomScriptsEvent("cs")));

        cut.Find("#pine-close").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog']")));
    }

    [Fact]
    public void Opened_by_the_C_sharp_request_the_website_dialog_still_asks_before_dropping_edits()
    {
        // With no C# tab on the website, a "cs" request must still leave the Pine panel in charge: else
        // Close (and Escape) would skip it and lose what was typed without asking.
        using var h = Head(HostMode.Hosted);
        var cut = h.OpenModal<Cmp.CustomScriptsModal>(bus => bus.Publish(new OpenCustomScriptsEvent("cs")));

        cut.Find("#pine-source").Input("//@version=5\nindicator(\"Mine\")");
        cut.Find("#pine-close").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-unsaved-box")));
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));
        cut.Find("#pine-unsaved-discard").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog']")));
    }

    [Fact]
    public void The_desktop_dialog_keeps_both_tabs_and_no_guest_note()
    {
        using var h = Head(HostMode.Full);

        var cut = h.OpenModal<Cmp.CustomScriptsModal>(bus => bus.Publish(new OpenCustomScriptsEvent("cs")));

        Assert.Equal("Custom indicators", cut.Find("#scripts-title").TextContent.Trim());
        Assert.Equal(new[] { "pine-tab", "cs-tab" }, cut.FindAll("[role='tab']").Select(t => t.Id));
        Assert.Equal("true", cut.Find("#cs-tab").GetAttribute("aria-selected"));
        Assert.Empty(cut.FindAll("#pine-guest-note"));
    }

    [Theory]
    [InlineData(HostMode.Hosted, "Pine Script indicators (Alt+Comma)")]
    [InlineData(HostMode.Full, "Custom indicators (Alt+Comma)")]
    public void The_toolbar_button_is_on_both_heads_named_for_what_it_opens(HostMode mode, string name)
    {
        using var h = Head(mode);
        var opened = new List<OpenCustomScriptsEvent>();
        h.EventBus.Subscribe<OpenCustomScriptsEvent>(opened.Add);

        var cut = h.Ctx.RenderComponent<Cmp.IndicatorBar>();

        var button = cut.FindAll("button").Single(b => b.GetAttribute("aria-label") == name);
        button.Click();
        Assert.Single(opened);
    }

    [Fact]
    public void The_layout_renders_the_dialog_on_every_head()
    {
        // MainLayout is too wide to render here; the dialog's own tests above prove what it shows. This pins
        // that the layout no longer gates it on C#.
        string layout = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.BlazorClient.Components", "Layout", "MainLayout.razor"));
        Assert.Contains("<CustomScriptsModal />", layout);
        Assert.DoesNotContain("AllowCustomScripts)    { <CustomScriptsModal", layout);
        Assert.Matches(@"(?m)^\s*<CustomScriptsModal />\s*$", layout);
    }
}
