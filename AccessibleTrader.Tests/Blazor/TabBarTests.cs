using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Regression: a workspace tab created from OUTSIDE the tab bar's own DOM events
/// (the Ctrl+T / Alt+Shift+N keyboard command, or "Open in New Tab" from the Toolbar)
/// used to not appear until an unrelated click on the bar forced a re-render, because
/// TabBar read Store.State directly but never subscribed to Store.StateStream. This
/// pins the subscription: dispatching AddTabAction re-renders the bar immediately.
/// </summary>
public sealed class TabBarTests
{
    private static WorkspaceStore NewStore()
        => new WorkspaceStore(
            new EventBus(),
            new ViewportRangeCalculator(),
            new ViewportNavigationService(),
            new VolumeStateService());

    [Fact]
    public async Task New_tab_appears_in_the_bar_without_a_click()
    {
        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var store = NewStore();
        ctx.Services.AddSingleton<IWorkspaceStore>(store);
        ctx.Services.AddSingleton<IEventBus>(new EventBus());

        var cut = ctx.RenderComponent<AccessibleTrader.BlazorClient.Components.TabBar>();
        Assert.Single(cut.FindAll("button[role='tab']"));

        // Dispatch from outside the component — no DOM event on the bar.
        await cut.InvokeAsync(() => store.Dispatch(new AddTabAction()));

        // The bar re-renders on the state stream, so wait for it: completing the dispatcher
        // action does not complete the stream's render, and asserting synchronously is the race
        // that took five other bUnit tests red on CI while passing locally every run (2026-08-24).
        cut.WaitForAssertion(() =>
            Assert.Equal(2, cut.FindAll("button[role='tab']").Count));
    }

    [Fact]
    public async Task Close_is_a_named_button_beside_the_tab_never_nested_inside_it()
    {
        // Two regressions guarded at once. (1) The close control was once a <button> nested
        // inside the role="tab" button — invalid HTML the parser hoists out, corrupting the
        // tablist's owned elements (tab, close, tab, close…). (2) It was then an aria-hidden
        // span, which fixed the nesting by making the control invisible to a screen reader's
        // browse mode. Cody asked for "a delete button too next to each tab" (2026-09-05): a
        // real button, a sibling of the tab, with a name that says which tab it closes.
        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var store = NewStore();
        ctx.Services.AddSingleton<IWorkspaceStore>(store);
        ctx.Services.AddSingleton<IEventBus>(new EventBus());

        var cut = ctx.RenderComponent<AccessibleTrader.BlazorClient.Components.TabBar>();
        // Blocking so the assertions below are a real claim rather than a read of a DOM that
        // has not re-rendered yet — the same race that took five bUnit tests red on CI while
        // passing locally (2026-08-24).
        await cut.InvokeAsync(() => store.Dispatch(new AddTabAction()));   // 2 tabs → closable

        Assert.Empty(cut.FindAll("button[role='tab'] button"));       // never nested
        Assert.Empty(cut.FindAll("button[role='tab'] .tab-close"));   // not even as a span
        var closes = cut.FindAll("button.tab-close");
        Assert.Equal(2, closes.Count);
        Assert.All(closes, c =>
        {
            Assert.StartsWith("Close tab ", c.GetAttribute("aria-label"));
            Assert.Equal("-1", c.GetAttribute("tabindex"));           // Delete is the keyboard route
            Assert.Null(c.GetAttribute("aria-hidden"));
        });
    }

    [Fact]
    public async Task Clicking_a_tabs_close_button_closes_that_tab_not_the_active_one()
    {
        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var store = NewStore();
        ctx.Services.AddSingleton<IWorkspaceStore>(store);
        ctx.Services.AddSingleton<IEventBus>(new EventBus());

        var cut = ctx.RenderComponent<AccessibleTrader.BlazorClient.Components.TabBar>();
        await cut.InvokeAsync(() => store.Dispatch(new AddTabAction()));
        await cut.InvokeAsync(() => store.Dispatch(new AddTabAction()));   // 3 tabs, active = 2
        Assert.Equal(3, store.State.TabCount);

        // Close tab 1 (index 0) while tab 3 is active.
        cut.FindAll("button.tab-close")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal(2, store.State.TabCount));
    }

    [Fact]
    public void With_one_tab_there_is_nothing_to_close_and_no_close_button()
    {
        using var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var store = NewStore();
        ctx.Services.AddSingleton<IWorkspaceStore>(store);
        ctx.Services.AddSingleton<IEventBus>(new EventBus());

        var cut = ctx.RenderComponent<AccessibleTrader.BlazorClient.Components.TabBar>();

        Assert.Single(cut.FindAll("button[role='tab']"));
        Assert.Empty(cut.FindAll("button.tab-close"));
    }

    // ── Remote assistance: the helper's bar lists the other person's tabs ─────
    // Cody 2026-12-29: "the remote person should do ctrl alt shift t then press the number of the
    // tab they want or use the arrows."

    private sealed class Remote
    {
        public RemoteTabList? Tabs;
        public ILinkedChartsPanel Panel { get; } = Substitute.For<ILinkedChartsPanel>();
        public ILinkedCharts Charts { get; } = Substitute.For<ILinkedCharts>();
        public List<int> Asked { get; } = new();

        public Remote(RemoteTabList? tabs)
        {
            Tabs = tabs;
            Panel.RemoteTabs.Returns(_ => Tabs);
            Panel.When(p => p.RemoteTabGo(Arg.Any<int>())).Do(c => Asked.Add(c.Arg<int>()));
        }

        public void Change(RemoteTabList? tabs)
        {
            Tabs = tabs;
            Panel.Changed += Raise.Event<Action>();
        }
    }

    private static readonly RemoteTabList SamsTabs = new("Sam", new[] { "ETHUSDT 4h", "LTCUSDT 1h", "SOLUSDT 1d, shared" }, 1);

    private static (TestContext Ctx, IRenderedComponent<AccessibleTrader.BlazorClient.Components.TabBar> Cut, Remote Remote, List<AnnouncementEvent> Said)
        RenderRemote(RemoteTabList? tabs) => RenderRemote(tabs, out _);

    private static (TestContext Ctx, IRenderedComponent<AccessibleTrader.BlazorClient.Components.TabBar> Cut, Remote Remote, List<AnnouncementEvent> Said)
        RenderRemote(RemoteTabList? tabs, out WorkspaceStore own)
    {
        var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var bus = new EventBus();
        var said = new List<AnnouncementEvent>();
        bus.Subscribe<AnnouncementEvent>(said.Add);
        own = NewStore();
        ctx.Services.AddSingleton<IWorkspaceStore>(own);
        ctx.Services.AddSingleton<IEventBus>(bus);
        var remote = new Remote(tabs);
        ctx.Services.AddSingleton(remote.Panel);
        ctx.Services.AddSingleton(remote.Charts);
        var cut = ctx.RenderComponent<AccessibleTrader.BlazorClient.Components.TabBar>();
        return (ctx, cut, remote, said);
    }

    [Fact]
    public void On_the_remote_chart_the_bar_lists_the_other_persons_tabs_under_their_name()
    {
        var (ctx, cut, _, _) = RenderRemote(SamsTabs);
        using var _ctx = ctx;

        var tabs = cut.FindAll("button[role='tab']");
        Assert.Equal(new[] { "Tab 1: ETHUSDT 4h", "Tab 2: LTCUSDT 1h", "Tab 3: SOLUSDT 1d, shared" },
            tabs.Select(t => t.TextContent.Trim()));
        Assert.Equal(new[] { "rm-tab-0", "rm-tab-1", "rm-tab-2" }, tabs.Select(t => t.Id));
        Assert.Equal(new[] { "false", "true", "false" }, tabs.Select(t => t.GetAttribute("aria-selected")));

        var bar = cut.Find("#workspace-tabbar");
        Assert.True(bar.HasAttribute("data-remote"));
        Assert.Equal("rm-tab-1", bar.GetAttribute("aria-activedescendant"));
        Assert.Equal("remote-tabs-caption", bar.GetAttribute("aria-labelledby"));
        Assert.Null(bar.GetAttribute("aria-label"));
        Assert.Equal("Sam's tabs", cut.Find("#remote-tabs-caption").TextContent.Trim());
        Assert.Contains("Escape goes back to your tabs", cut.Find("#" + bar.GetAttribute("aria-describedby")).TextContent);

        // Only Sam opens and closes their tabs.
        Assert.Empty(cut.FindAll("button.tab-close"));
        Assert.Empty(cut.FindAll("button.tab-new"));
    }

    [Fact]
    public void Without_a_remote_list_the_bar_is_the_persons_own()
    {
        var (ctx, cut, remote, _) = RenderRemote(null);
        using var _ctx = ctx;
        Assert.Equal("ws-tab-0", Assert.Single(cut.FindAll("button[role='tab']")).Id);
        Assert.Empty(cut.FindAll("#remote-tabs-caption"));
        Assert.False(cut.Find("#workspace-tabbar").HasAttribute("data-remote"));

        remote.Change(SamsTabs);
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("button[role='tab']").Count));
        remote.Change(null);
        cut.WaitForAssertion(() => Assert.Equal("ws-tab-0", Assert.Single(cut.FindAll("button[role='tab']")).Id));
    }

    [Theory]
    [InlineData("3", 2)]
    [InlineData("1", 0)]
    [InlineData("ArrowRight", 2)]
    [InlineData("ArrowDown", 2)]
    [InlineData("ArrowLeft", 0)]
    [InlineData("Home", 0)]
    [InlineData("End", 2)]
    public void A_number_or_an_arrow_asks_for_that_tab_of_theirs(string key, int index)
    {
        var (ctx, cut, remote, _) = RenderRemote(SamsTabs, out var own);
        using var _ctx = ctx;
        own.Dispatch(new AddTabAction());
        own.Dispatch(new AddTabAction());
        own.Dispatch(new SwitchTabAction(1));
        cut.Find("#workspace-tabbar").KeyDown(new KeyboardEventArgs { Key = key });
        Assert.Equal(new[] { index }, remote.Asked);
        Assert.Equal(1, own.State.ActiveTabIndex);   // the helper's own tabs stay as they were
    }

    [Fact]
    public void The_arrows_wrap_and_a_click_asks_too()
    {
        var (ctx, cut, remote, _) = RenderRemote(SamsTabs with { Front = 2 });
        using var _ctx = ctx;
        cut.Find("#workspace-tabbar").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        cut.Find("#rm-tab-1").Click();
        Assert.Equal(new[] { 0, 1 }, remote.Asked);
    }

    [Theory]
    [InlineData("Insert")]
    [InlineData("+")]
    [InlineData("Delete")]
    public void Opening_or_closing_one_of_their_tabs_is_refused(string key)
    {
        var (ctx, cut, remote, said) = RenderRemote(SamsTabs, out var own);
        using var _ctx = ctx;
        own.Dispatch(new AddTabAction());
        cut.Find("#workspace-tabbar").KeyDown(new KeyboardEventArgs { Key = key });
        var heard = Assert.Single(said);
        Assert.Equal("Only Sam can open or close their tabs.", heard.Message);
        Assert.Equal(SpeechChannel.Interface, heard.Channel);
        Assert.Empty(remote.Asked);
        Assert.Equal(2, own.State.TabCount);   // nor were the helper's own opened or closed
    }

    [Fact]
    public void Escape_goes_back_to_the_helpers_own_tabs()
    {
        var (ctx, cut, remote, said) = RenderRemote(SamsTabs);
        using var _ctx = ctx;
        remote.Charts.When(c => c.RemoteSwitch()).Do(_ => remote.Tabs = null);
        cut.Find("#workspace-tabbar").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        remote.Charts.Received(1).RemoteSwitch();
        var heard = Assert.Single(said);
        Assert.Equal("Back to your tabs.", heard.Message);
        Assert.False(heard.Interrupt);   // after the store names the tab, not over it
        Assert.Equal(SpeechChannel.Interface, heard.Channel);
    }

    [Fact]
    public void The_tab_bar_key_says_whose_tabs_these_are()
    {
        var (ctx, cut, _, said) = RenderRemote(SamsTabs);
        using var _ctx = ctx;
        ctx.Services.GetRequiredService<IEventBus>().Publish(new FocusTabBarEvent());
        cut.WaitForAssertion(() => Assert.Contains(said, a => a.Message == "Sam's tabs. Tab 2 of 3 selected."));
        Assert.Equal(SpeechChannel.Interface, said.Single(a => a.Message.StartsWith("Sam's")).Channel);
    }

    // Accessibility lead (after): without a name, the caption and every message say "they" and
    // "Their tabs" alike, never a blank or "Someone's".
    [Fact]
    public void Every_message_about_their_tabs_reads_with_or_without_a_name()
    {
        var named = new RemoteTabList("Sam", new[] { "ETHUSDT 4h", "LTCUSDT 1h" }, 1);
        Assert.Equal(("Sam's tabs", "Sam's"), (named.Caption, named.Whose));
        Assert.Equal("Sam has only 2 tabs.", named.OnlyHas);
        Assert.Equal("Sam has only 1 tab.", (named with { Names = new[] { "ETHUSDT 4h" }, Front = 0 }).OnlyHas);
        Assert.Equal("Sam is already on tab 2: LTCUSDT 1h.", named.AlreadyOn(1));
        Assert.Equal("Tab 3 is no longer open. Sam's tabs updated.", named.NoLongerOpen(2));
        Assert.Equal("Sam closed a tab. Now on tab 2: LTCUSDT 1h.", named.ClosedATab);
        Assert.Equal("Only Sam can open or close their tabs.", named.OnlyTheyOpenOrClose);

        var nameless = named with { Owner = " " };
        Assert.Equal(("Their tabs", "their"), (nameless.Caption, nameless.Whose));
        Assert.Equal("They have only 2 tabs.", nameless.OnlyHas);
        Assert.Equal("They are already on tab 2: LTCUSDT 1h.", nameless.AlreadyOn(1));
        Assert.Equal("Tab 3 is no longer open. Their tabs updated.", nameless.NoLongerOpen(2));
        Assert.Equal("They closed a tab. Now on tab 2: LTCUSDT 1h.", nameless.ClosedATab);
        Assert.Equal("Only the person you are helping can open or close their tabs.", nameless.OnlyTheyOpenOrClose);
    }

    [Fact]
    public void Without_a_name_the_bar_is_captioned_their_tabs()
    {
        var (ctx, cut, _, said) = RenderRemote(SamsTabs with { Owner = "" });
        using var _ctx = ctx;
        Assert.Equal("Their tabs", cut.Find("#remote-tabs-caption").TextContent.Trim());
        cut.Find("#workspace-tabbar").KeyDown(new KeyboardEventArgs { Key = "Delete" });
        Assert.Equal("Only the person you are helping can open or close their tabs.", Assert.Single(said).Message);
    }
}
