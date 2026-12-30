using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using NSubstitute;

namespace AccessibleTrader.Tests;

/// <summary>
/// Cody 2026-12-29: a guest has two chart tabs of their own. Refused in the one place every way of
/// opening a tab goes through (the store), said once on the Interface channel, never for a shared
/// chart's tab, never for a signed-in user, and a restored session keeps the first two.
/// </summary>
public sealed class GuestTabLimitTests
{
    private const string Refusal = "Guests can have two chart tabs. Sign in for more: open Settings with F12 and choose Sign in.";

    private static (WorkspaceStore Store, List<AnnouncementEvent> Said, VisitorSession Visitor) Build(bool guest)
    {
        var bus = new EventBus();
        var visitor = new VisitorSession();
        if (guest) visitor.MarkGuest(announce: false);
        var store = new WorkspaceStore(bus, new ViewportRangeCalculator(), new ViewportNavigationService(),
            new VolumeStateService(), visitor);
        var said = new List<AnnouncementEvent>();
        bus.Subscribe<AnnouncementEvent>(said.Add);
        return (store, said, visitor);
    }

    [Fact]
    public void A_guests_third_tab_is_refused_once_on_the_Interface_channel()
    {
        var (store, said, _) = Build(guest: true);
        store.Dispatch(new AddTabAction());                         // 2 of 2
        Assert.Equal(2, store.State.TabCount);
        said.Clear();

        store.Dispatch(new AddTabAction());

        Assert.Equal(2, store.State.TabCount);
        var line = Assert.Single(said);
        Assert.Equal(Refusal, line.Message);
        Assert.Equal(SpeechChannel.Interface, line.Channel);
    }

    [Fact]
    public void Every_way_of_opening_a_tab_is_refused_at_two_because_they_all_go_through_the_store()
    {
        // Ctrl+T, the + button, Insert on the bar, the Go bar and the toolbar's "open in new tab" all
        // dispatch AddTabAction; MarketOrchestrator.LoadChartInNewTabAsync and the command
        // dispatcher do nothing else to add a tab. A scan keeps it that way.
        string root = RepoPaths.RepoRoot();
        var adders = Directory.EnumerateFiles(Path.Combine(root, "AccessibleTrader.Core"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "AccessibleTrader.BlazorClient.Components"), "*.razor", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "AccessibleTrader.WebHost"), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"Dispatch\(\s*new\s+(AddTabAction|AccessibleTrader\.Sdk\.Models\.AddTabAction)"))
            .Select(Path.GetFileName).OrderBy(n => n).ToList();
        // Each of these dispatches through the store, which holds the limit. A new file here must be checked.
        Assert.Equal(new[] { "CommandDispatcher.cs", "MarketOrchestrator.cs", "TabBar.razor", "WorkspaceInitializer.cs" }, adders);
    }

    [Fact]
    public void Each_ask_for_a_third_tab_is_refused_and_said_once_per_ask()
    {
        var (store, said, _) = Build(guest: true);
        store.Dispatch(new AddTabAction());
        int before = store.State.TabCount;
        store.Dispatch(new AddTabAction());
        store.Dispatch(new AddTabAction());
        Assert.Equal(before, store.State.TabCount);
        Assert.Equal(2, said.Count(a => a.Message == Refusal));     // once per ask, never doubled
    }

    [Fact]
    public void Closing_a_tab_frees_a_slot_at_once()
    {
        var (store, said, _) = Build(guest: true);
        store.Dispatch(new AddTabAction());
        store.Dispatch(new CloseTabAction(1));
        said.Clear();

        store.Dispatch(new AddTabAction());

        Assert.Equal(2, store.State.TabCount);
        Assert.DoesNotContain(said, a => a.Message == Refusal);
    }

    [Fact]
    public void A_signed_in_user_and_the_download_have_no_limit()
    {
        var (store, said, _) = Build(guest: false);
        for (int i = 0; i < 6; i++) store.Dispatch(new AddTabAction());
        Assert.Equal(7, store.State.TabCount);
        Assert.DoesNotContain(said, a => a.Message == Refusal);

        var bus = new EventBus();      // no visitor at all, as on the desktop
        var desktop = new WorkspaceStore(bus, new ViewportRangeCalculator(), new ViewportNavigationService(), new VolumeStateService());
        for (int i = 0; i < 4; i++) desktop.Dispatch(new AddTabAction());
        Assert.Equal(5, desktop.State.TabCount);
    }

    [Fact]
    public void Shared_chart_tabs_are_exempt_and_not_counted()
    {
        var (store, said, _) = Build(guest: true);
        var tabs = new WorkspaceLinkedTabSurface(store, null!);
        store.Dispatch(new AddTabAction());                                   // two own tabs
        tabs.OpenTab();                                                       // a shared chart's tab
        tabs.SetFrontLink(new TabLink(TabLinkRole.SharedViewer, "AbC", "Cody"));
        tabs.OpenTab();                                                       // and a helper's copy
        tabs.SetFrontLink(new TabLink(TabLinkRole.RemoteHelper, "Xy", "Pat"));

        Assert.Equal(4, store.State.TabCount);
        Assert.Equal(2, GuestTabLimit.OwnTabCount(store.State));
        Assert.DoesNotContain(said, a => a.Message == Refusal);

        // Their own two are still two: a third is still refused.
        store.Dispatch(new AddTabAction());
        Assert.Equal(4, store.State.TabCount);
        Assert.Contains(said, a => a.Message == Refusal);
    }

    // ── restore ─────────────────────────────────────────────────────────────

    private static (WorkspaceInitializer Init, WorkspaceStore Store, VisitorSession Visitor) Initializer(bool guest)
    {
        var (store, _, visitor) = Build(guest);
        var init = new WorkspaceInitializer(Substitute.For<ISeriesManagementService>(), store,
            Substitute.For<IIndicatorService>(), visitor: visitor);
        return (init, store, visitor);
    }

    private static WorkspaceConfiguration Config(int tabs, int active = 0)
    {
        var c = new WorkspaceConfiguration { ActiveTabIndex = active };
        for (int i = 0; i < tabs; i++)
            c.Tabs.Add(new TabConfiguration { Provider = "Bitstamp", Symbol = "SYM" + i, Timeframe = "1h", Market = "Spot" });
        return c;
    }

    [Fact]
    public void A_restored_session_of_five_tabs_keeps_the_first_two_and_says_what_is_true()
    {
        var (init, store, _) = Initializer(guest: true);

        init.RestoreWorkspace(Config(5));

        Assert.Equal(2, store.State.TabCount);
        Assert.Equal("Guests can have two chart tabs. Opened the first two; three others were not opened.", init.LastRestoreNotice);
        Assert.DoesNotContain("kept", init.LastRestoreNotice!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("saved", init.LastRestoreNotice!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_restored_session_of_three_says_one_other_was_not_opened_and_the_active_tab_stays_in_range()
    {
        var (init, store, _) = Initializer(guest: true);

        init.RestoreWorkspace(Config(3, active: 2));

        Assert.Equal(2, store.State.TabCount);
        Assert.InRange(store.State.ActiveTabIndex, 0, 1);
        Assert.Equal("Guests can have two chart tabs. Opened the first two; one other was not opened.", init.LastRestoreNotice);
    }

    [Fact]
    public void A_restore_within_the_limit_says_nothing_extra_and_a_signed_in_restore_keeps_all()
    {
        var (init, store, _) = Initializer(guest: true);
        init.RestoreWorkspace(Config(2));
        Assert.Equal(2, store.State.TabCount);
        Assert.Null(init.LastRestoreNotice);

        var (init2, store2, _) = Initializer(guest: false);
        init2.RestoreWorkspace(Config(5));
        Assert.Equal(5, store2.State.TabCount);
        Assert.Null(init2.LastRestoreNotice);
    }

    [Fact]
    public void Loading_a_workspace_into_a_guests_open_tabs_adds_only_what_fits()
    {
        var (init, store, _) = Initializer(guest: true);
        store.Dispatch(new SetIdentityAction(new ChartIdentity("Crypto", "Kraken", "BTCUSDT", "1h")));   // one own tab, with a chart

        init.AppendWorkspace(Config(4));

        Assert.Equal(2, store.State.TabCount);
        Assert.Equal("Guests can have two chart tabs. Opened the first one; three others were not opened.", init.LastRestoreNotice);
    }

    [Fact]
    public void The_spoken_texts_are_exactly_these()
    {
        Assert.Equal(Refusal, GuestTabLimit.Refusal);
        Assert.Equal("Guest: 1 of 2 chart tabs", GuestTabLimit.CountNote(1));
        Assert.Equal("Guest limit reached. Press for how to sign in.", GuestTabLimit.LimitReachedNote);
    }
}
