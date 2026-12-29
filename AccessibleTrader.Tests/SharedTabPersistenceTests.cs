using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests;

/// <summary>
/// A share belongs to its tab (Cody 2026-12-29): the tab's saved form keeps the share it sends
/// to, so a reload brings the link back on the same tab. Only the owner's tab keeps it, it never
/// crosses to anyone else, and a restore gives it to one tab only.
/// </summary>
public sealed class SharedTabPersistenceTests
{
    private static readonly ChartIdentity Btc = new("Crypto", "Kraken", "BTCUSDT", "1h");
    private static readonly ChartIdentity Eth = new("Crypto", "Kraken", "ETHUSDT", "4h");

    private static WorkspaceStore NewStore() =>
        new(new SpyEventBus(), new MockViewportRangeCalculator(), new MockViewportNavigationService(), new MockVolumeStateService());

    [Theory]
    [InlineData(TabLinkRole.SharedOwner, "abc123")]
    [InlineData(TabLinkRole.SharedViewer, null)]
    [InlineData(TabLinkRole.RemoteHelper, null)]
    public void Only_the_owners_shared_tab_saves_its_share_in_front_and_behind(TabLinkRole role, string? saved)
    {
        var link = new TabLink(role, "abc123", "");
        var front = WorkspaceState.Initial with { Identity = Btc, ActiveTabLink = link };
        Assert.Equal(saved, WorkspaceLibraryService.CreateTabConfig(front).SharedChartId);

        // Behind: tab 0 is saved from its snapshot, a different line from the tab in front.
        using var store = NewStore();
        store.Dispatch(new SetIdentityAction(Btc));
        store.Dispatch(new SetTabLinkAction(link));
        store.Dispatch(new AddTabAction());
        store.Dispatch(new SetIdentityAction(Eth));
        var lib = new WorkspaceLibraryService(NullLogger<WorkspaceLibraryService>.Instance, new TempWorkspacePaths());
        var config = lib.CaptureWorkspace(store);
        Assert.Equal(1, config.ActiveTabIndex);
        Assert.Equal(saved, config.Tabs[0].SharedChartId);
        Assert.Null(config.Tabs[1].SharedChartId);
    }

    [Fact]
    public void The_share_id_never_crosses_out_or_in()
    {
        var state = WorkspaceState.Initial with { Identity = Btc, ActiveTabLink = new TabLink(TabLinkRole.SharedOwner, "abc123", "") };
        string sent = LinkedTabForm.Capture(state, _ => true);
        Assert.DoesNotContain("abc123", sent);

        string sneaky = LinkedTabForm.Write(new TabConfiguration
            { Provider = "Kraken", Symbol = "BTCUSDT", Timeframe = "1h", SharedChartId = "theirs99" });
        Assert.True(LinkedTabForm.TryRead(sneaky, out var read, out var why), why);
        Assert.Null(read.SharedChartId);
    }

    private static List<TabLink?> LinksOf(WorkspaceStore store)
    {
        var links = new List<TabLink?>();
        int front = store.State.ActiveTabIndex;
        for (int i = 0; i < store.State.TabCount; i++)
        {
            store.Dispatch(new SwitchTabAction(i));
            links.Add(store.State.ActiveTabLink);
        }
        store.Dispatch(new SwitchTabAction(front));
        return links;
    }

    [Fact]
    public void A_restore_puts_the_share_back_on_its_tab_once_and_skips_a_bad_id()
    {
        using var store = NewStore();
        var initializer = new WorkspaceInitializer(
            Substitute.For<ISeriesManagementService>(), store, Substitute.For<IIndicatorService>());
        var config = new WorkspaceConfiguration
        {
            ActiveTabIndex = 1,
            Tabs =
            {
                new TabConfiguration { Provider = "Kraken", Symbol = "BTCUSDT", Timeframe = "1h", Market = "Crypto" },
                new TabConfiguration { Provider = "Kraken", Symbol = "ETHUSDT", Timeframe = "4h", Market = "Crypto", SharedChartId = "abc123" },
                new TabConfiguration { Provider = "Kraken", Symbol = "SOLUSDT", Timeframe = "1d", Market = "Crypto", SharedChartId = "../x" },
            },
        };

        initializer.RestoreWorkspace(config);
        var owner = new TabLink(TabLinkRole.SharedOwner, "abc123", "");
        Assert.Equal(new[] { null, owner, null }, LinksOf(store));

        // The same workspace opened again as new tabs: its copy of the shared tab is a plain tab.
        initializer.AppendWorkspace(config);
        Assert.Equal(new[] { null, owner, null, null, null, null }, LinksOf(store));
    }
}
