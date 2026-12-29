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
}
