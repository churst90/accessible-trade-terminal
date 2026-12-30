using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.BlazorClient.Components;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// The two screens of the guest limits (Cody 2026-12-29): the dialog a replaced browser tab shows,
/// and the + button's description and disabled-but-reachable state at two chart tabs.
/// </summary>
public sealed class GuestTabLimitUiTests
{
    private static string Source(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { RepoPaths.RepoRoot() }.Concat(parts).ToArray()));

    // ── the stopped dialog ──────────────────────────────────────────────────

    [Fact]
    public void The_stopped_dialog_is_an_alertdialog_labelled_by_its_heading_and_described_by_its_text()
    {
        using var ctx = new TestContext();
        var cut = ctx.RenderComponent<StoppedTabDialog>();

        var dialog = cut.Find("[role='alertdialog']");
        Assert.Equal("true", dialog.GetAttribute("aria-modal"));
        Assert.Equal("This tab has stopped", cut.Find("#" + dialog.GetAttribute("aria-labelledby")).TextContent);
        Assert.Equal("The guest chart is open in another browser tab, so this tab has stopped. Reloading this page brings it back here and stops the other tab.",
            cut.Find("#" + dialog.GetAttribute("aria-describedby")).TextContent);
        Assert.Equal("Stopped", dialog.GetAttribute("data-modal-name"));
    }

    [Fact]
    public void The_stopped_dialog_has_one_button_Reload_this_page_that_is_not_a_Blazor_handler()
    {
        using var ctx = new TestContext();
        var cut = ctx.RenderComponent<StoppedTabDialog>();

        var button = Assert.Single(cut.FindAll("button"));
        Assert.Equal("Reload this page", button.TextContent.Trim());
        Assert.NotNull(button.GetAttribute("data-stopped-reload"));
        // A Blazor click handler would render as a blazor:onclick attribute and die with the circuit.
        Assert.DoesNotContain(button.Attributes, a => a.Name.StartsWith("blazor:", StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("a"));
    }

    [Fact]
    public void The_stopped_dialogs_script_reloads_in_plain_script_and_takes_focus_when_it_appears()
    {
        string js = Source("AccessibleTrader.WebHost", "wwwroot", "js", "stopped.js");
        Assert.Contains("data-stopped-reload", js);
        Assert.Contains("window.location.reload()", js);
        Assert.Contains("focus()", js);
        Assert.DoesNotContain("DotNet", js);       // nothing here calls into a component
        // It ends the circuit and cuts off speech when the dialog appears (see the JS tests for the behaviour).
        Assert.Contains("Blazor.disconnect()", js);
        Assert.Contains("speechSynthesis.cancel()", js);
        // Loaded as a file after the framework (CSP script-src 'self': no inline script).
        Assert.Contains("<script src=\"js/stopped.js\"></script>", Source("AccessibleTrader.WebHost", "Components", "App.razor"));
    }

    [Fact]
    public void Escape_and_Tab_on_the_stopped_dialog_change_nothing_the_dialog_stays_and_the_button_is_its_only_stop()
    {
        using var ctx = new TestContext();
        var cut = ctx.RenderComponent<StoppedTabDialog>();

        // No element has a handler for a key press or a click (bUnit throws MissingEventHandlerException
        // when asked to press a key on one), so nothing can close the dialog or move focus off its button.
        Assert.Throws<Bunit.MissingEventHandlerException>(() =>
            cut.Find("#tab-stopped-dialog").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" }));
        Assert.Throws<Bunit.MissingEventHandlerException>(() =>
            cut.Find("#tab-stopped-reload").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Tab" }));
        Assert.Contains("data-modal-name=\"Stopped\"", cut.Markup);
        // The one button is the only tab stop.
        Assert.DoesNotContain("blazor:", cut.Markup);
        Assert.Single(cut.FindAll("button, a, input, select, textarea, [tabindex]"));
        // The layout puts "Stopped" on the modal stack and never takes it off: a stopped tab does not come back.
        string layout = Source("AccessibleTrader.BlazorClient.Components", "Layout", "MainLayout.razor");
        Assert.DoesNotContain("ModalStateChangedEvent(false, \"Stopped\"", layout);
        Assert.DoesNotContain("_stopped = false", layout);
    }

    [Fact]
    public void A_stopped_tab_goes_inert_gets_its_own_title_and_stops_chart_keys_without_a_second_announcement()
    {
        // MainLayout is too wide to render in a unit test (see PineOnTheWebsiteTests); pin its wiring.
        string layout = Source("AccessibleTrader.BlazorClient.Components", "Layout", "MainLayout.razor");
        Assert.Contains("inert=\"@_stopped\"", layout);
        Assert.Contains("<StoppedTabDialog />", layout);
        Assert.Contains("\"Stopped - Accessible Trade Terminal\"", layout);
        Assert.Contains("if (_stopped) return StoppedTitle;", layout);
        // The modal stack is applied directly: a published ModalStateChangedEvent is also SPOKEN.
        Assert.Contains("ModalStack.Apply(new ModalStateChangedEvent(true, \"Stopped\"", layout);
        Assert.DoesNotContain("Publish(new ModalStateChangedEvent(true, \"Stopped\"", layout);
        // The dialog sits outside the inert root (inert would make its own button unreachable).
        int root = layout.IndexOf("inert=\"@_stopped\"", StringComparison.Ordinal);
        int dialog = layout.IndexOf("<StoppedTabDialog />", StringComparison.Ordinal);
        int rootClose = layout.IndexOf("</div>\n\n@if (_stopped)", StringComparison.Ordinal);
        Assert.True(root < rootClose && rootClose < dialog, "the dialog must come after the closed inert root");
    }

    [Fact]
    public void The_reconnect_bar_and_its_announcements_give_way_to_the_stopped_dialog()
    {
        string reconnect = Source("AccessibleTrader.WebHost", "wwwroot", "js", "reconnect.js");
        Assert.Contains("function stopped() { return !!node('tab-stopped-dialog'); }", reconnect);
        Assert.Contains("if (stopped()) return;", reconnect);
        Assert.Contains("body:has(#tab-stopped-dialog) #components-reconnect-modal { display: none !important; }",
            Source("AccessibleTrader.WebHost", "wwwroot", "app.css"));
    }

    [Fact]
    public void The_visible_note_may_wrap_so_it_cannot_push_the_plus_button_off_a_narrow_screen()
    {
        string css = Source("AccessibleTrader.WebHost", "wwwroot", "app.css");
        int at = css.IndexOf(".tab-guest-note {", StringComparison.Ordinal);
        Assert.True(at >= 0, "the note's rule is gone");
        string rule = css[at..css.IndexOf('}', at)];
        Assert.DoesNotContain("nowrap", rule);                    // at 320 px or 400% zoom it wraps instead
        Assert.Contains("overflow-wrap", rule);
        Assert.Contains("min-width: 0", rule);                    // a flex item may shrink below its text
    }

    // ── the + button ────────────────────────────────────────────────────────

    private static (IRenderedComponent<TabBar> Cut, WorkspaceStore Store) Bar(TestContext ctx, bool guest)
    {
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var bus = new EventBus();
        var visitor = new VisitorSession();
        if (guest) visitor.MarkGuest(announce: false);
        var store = new WorkspaceStore(bus, new ViewportRangeCalculator(), new ViewportNavigationService(), new VolumeStateService(), visitor);
        ctx.Services.AddSingleton<IWorkspaceStore>(store);
        ctx.Services.AddSingleton<IEventBus>(bus);
        ctx.Services.AddSingleton(visitor);
        return (ctx.RenderComponent<TabBar>(), store);
    }

    [Fact]
    public async Task A_guests_plus_button_keeps_its_name_and_describes_how_many_of_two_are_used()
    {
        using var ctx = new TestContext();
        var (cut, store) = Bar(ctx, guest: true);

        var plus = cut.Find("button.tab-new");
        Assert.Equal("Open new chart tab", plus.GetAttribute("aria-label"));
        Assert.Equal("Guest: 1 of 2 chart tabs. Alt+Shift+N", cut.Find("#" + plus.GetAttribute("aria-describedby")).TextContent);
        Assert.Null(plus.GetAttribute("aria-disabled"));
        Assert.Null(plus.GetAttribute("disabled"));

        await cut.InvokeAsync(() => store.Dispatch(new AddTabAction()));
        cut.WaitForAssertion(() =>
            Assert.Equal("Guest limit reached. Press for how to sign in. Alt+Shift+N", cut.Find("#" + cut.Find("button.tab-new").GetAttribute("aria-describedby")).TextContent));
    }

    [Fact]
    public async Task At_two_the_plus_button_is_aria_disabled_not_disabled_and_a_press_says_why_once()
    {
        using var ctx = new TestContext();
        var (cut, store) = Bar(ctx, guest: true);
        var said = new List<AnnouncementEvent>();
        ctx.Services.GetRequiredService<IEventBus>().Subscribe<AnnouncementEvent>(said.Add);
        await cut.InvokeAsync(() => store.Dispatch(new AddTabAction()));
        said.Clear();

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("button.tab-new").GetAttribute("aria-disabled")));
        var plus = cut.Find("button.tab-new");
        Assert.Null(plus.GetAttribute("disabled"));                 // still reachable, so the press can say why
        Assert.Equal("Open new chart tab", plus.GetAttribute("aria-label"));

        plus.Click();

        Assert.Equal(2, store.State.TabCount);
        var line = Assert.Single(said);
        Assert.Equal(GuestTabLimit.Refusal, line.Message);
        Assert.Equal(SpeechChannel.Interface, line.Channel);
    }

    [Fact]
    public async Task The_visible_note_is_hidden_from_screen_readers_so_nothing_is_read_twice()
    {
        using var ctx = new TestContext();
        var (cut, store) = Bar(ctx, guest: true);
        await cut.InvokeAsync(() => store.Dispatch(new AddTabAction()));

        cut.WaitForAssertion(() =>
        {
            var visible = cut.Find(".tab-guest-note");
            Assert.Equal("true", visible.GetAttribute("aria-hidden"));
            Assert.Equal("Guest limit reached. Press for how to sign in.", visible.TextContent);
            Assert.Empty(cut.FindAll("[aria-live],[role='status'],[role='alert']"));    // no live region as well
        });
    }

    [Fact]
    public async Task Closing_a_tab_frees_the_button_at_once()
    {
        using var ctx = new TestContext();
        var (cut, store) = Bar(ctx, guest: true);
        await cut.InvokeAsync(() => store.Dispatch(new AddTabAction()));
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("button.tab-new").GetAttribute("aria-disabled")));

        await cut.InvokeAsync(() => store.Dispatch(new CloseTabAction(1)));

        cut.WaitForAssertion(() =>
        {
            Assert.Null(cut.Find("button.tab-new").GetAttribute("aria-disabled"));
            Assert.Equal("Guest: 1 of 2 chart tabs. Alt+Shift+N", cut.Find("#tab-new-desc").TextContent);
        });
    }

    [Fact]
    public async Task A_signed_in_users_plus_button_is_unchanged()
    {
        using var ctx = new TestContext();
        var (cut, store) = Bar(ctx, guest: false);
        for (int i = 0; i < 4; i++) await cut.InvokeAsync(() => store.Dispatch(new AddTabAction()));

        cut.WaitForAssertion(() => Assert.Equal(5, cut.FindAll("button[role='tab']").Count));
        var plus = cut.Find("button.tab-new");
        Assert.Null(plus.GetAttribute("aria-describedby"));
        Assert.Null(plus.GetAttribute("aria-disabled"));
        Assert.Empty(cut.FindAll(".tab-guest-note"));
        Assert.Empty(cut.FindAll("#tab-new-desc"));
    }
}
