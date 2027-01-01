using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Tests;

/// <summary>
/// What the real tabs say when a shared chart opens and when it is taken down (shared charts
/// piece 6, lead rules 2 and 14): opening is said once, by startup's greeting, so the new tab
/// itself says nothing; a taken-down tab closing says the tab now in front, and the attachment's
/// "This chart was taken down. Its tab is closed." follows it.
/// </summary>
public class LinkedTabSurfaceSpeechTests
{
    private static (EventBus Bus, WorkspaceStore Store, WorkspaceLinkedTabSurface Tabs, List<string> Said) Build()
    {
        var bus = new EventBus();
        var store = new WorkspaceStore(bus, new ViewportRangeCalculator(), new ViewportNavigationService(), new VolumeStateService());
        var said = new List<string>();
        bus.Subscribe<AnnouncementEvent>(e => said.Add(e.Message));
        // Opening, linking and closing never apply a form, so no applier is needed here.
        return (bus, store, new WorkspaceLinkedTabSurface(store, null!), said);
    }

    [Fact]
    public void Opening_a_shared_chart_in_a_new_tab_says_nothing_of_the_tab()
    {
        var (bus, store, tabs, said) = Build();
        using var _ = bus;
        int before = store.State.TabCount;

        tabs.OpenTab();
        tabs.SetFrontLink(new TabLink(TabLinkRole.SharedViewer, "AbC", "Cody"));

        Assert.Equal(before + 1, store.State.TabCount);
        Assert.Equal("AbC", tabs.FrontLink?.Key);
        Assert.Empty(said);
    }

    [Fact]
    public void A_taken_down_tab_closing_says_the_tab_now_in_front()
    {
        var (bus, store, tabs, said) = Build();
        using var _ = bus;
        tabs.OpenTab();
        tabs.SetFrontLink(new TabLink(TabLinkRole.SharedViewer, "AbC", "Cody"));

        tabs.Remove("AbC");

        Assert.False(tabs.Has("AbC"));
        var line = Assert.Single(said);
        Assert.StartsWith($"Tab {store.State.ActiveTabIndex + 1}: ", line, StringComparison.Ordinal);
    }

    // The names a helper's tab bar lists (Cody 2026-12-29: "press the number of the tab they want"):
    // one per tab in order, the front from the live state and those behind from their snapshots.
    [Fact]
    public void Names_lists_every_tab_in_order_and_says_which_are_shared()
    {
        var (_, store, tabs, _) = Build();
        store.Dispatch(new SetIdentityAction(new ChartIdentity("Crypto", "Kraken", "BTCUSDT", "1h")));
        store.Dispatch(new SetTabLinkAction(new TabLink(TabLinkRole.SharedOwner, "abc123", "")));
        store.Dispatch(new AddTabAction());
        store.Dispatch(new SetIdentityAction(new ChartIdentity("Crypto", "Kraken", "ETHUSDT", "4h")));
        store.Dispatch(new SetTabLinkAction(new TabLink(TabLinkRole.SharedViewer, "def456", "Sam")));
        store.Dispatch(new AddTabAction());
        store.Dispatch(new SetIdentityAction(new ChartIdentity("Crypto", "Kraken", "SOLUSDT", "1d")));
        store.Dispatch(new SwitchTabAction(1));

        Assert.Equal(new[] { "BTCUSDT 1h, shared", "ETHUSDT 4h, read only", "SOLUSDT 1d" }, tabs.Names());
    }

    // A copy of a desktop share that a saved session brought back: found in any position, closed by
    // position, and the last tab is replaced by an empty one rather than leaving none.
    [Fact]
    public void Tabs_that_draw_from_the_shared_feed_are_found_and_closed_by_position()
    {
        var (bus, store, tabs, _) = Build();
        using var _ = bus;
        store.Dispatch(new SetIdentityAction(new ChartIdentity("MyData", "Shared chart", "BTCUSDT", "1h")));
        store.Dispatch(new AddTabAction());
        store.Dispatch(new SetIdentityAction(new ChartIdentity("Crypto", "Kraken", "ETHUSDT", "4h")));
        store.Dispatch(new AddTabAction());
        store.Dispatch(new SetIdentityAction(new ChartIdentity("MyData", "Shared chart", "ETHUSDT", "1h")));
        store.Dispatch(new SetTabLinkAction(new TabLink(TabLinkRole.SharedViewer, "def456", "Sam")));   // linked: not a kept copy
        store.Dispatch(new AddTabAction());   // the linked tab is now behind

        Assert.Equal(new[] { 0 }, tabs.KeptSharedFeedTabs().OrderBy(i => i).ToArray());
        tabs.CloseAt(0);
        Assert.Equal(3, store.State.TabCount);
        Assert.Empty(tabs.KeptSharedFeedTabs());

        var (bus2, store2, tabs2, _) = Build();
        using var _2 = bus2;
        store2.Dispatch(new SetIdentityAction(new ChartIdentity("MyData", "Shared chart", "BTCUSDT", "1h")));
        tabs2.CloseAt(0);
        Assert.Equal(1, store2.State.TabCount);
        Assert.Empty(tabs2.KeptSharedFeedTabs());
        Assert.True(tabs2.FrontIsBlank);
    }
}
