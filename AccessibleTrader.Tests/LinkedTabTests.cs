using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Core.Services.Workspace.Reducers;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.BlazorClient.Components;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// The mark a shared, followed or remote tab carries (docs/SHARED_CHARTS_DESIGN.md): it
    /// stays with its own tab through switching and closing, the tab's name says whose chart it
    /// is, and the keys that would change a chart that is not yours say why they did nothing.
    /// </summary>
    public class LinkedTabTests
    {
        private static ChartIdentity BTC => new("Spot", "Binance", "BTCUSDT", "1h");
        private static readonly TabLink Viewer = new(TabLinkRole.SharedViewer, "abc123", "Cody");
        private static readonly TabLink Remote = new(TabLinkRole.RemoteHelper, "sess1", "Sam");
        private static readonly TabLink Owner = new(TabLinkRole.SharedOwner, "own1", "");

        private static (CommandDispatcher dispatcher, EventBus bus, WorkspaceStore store) Build(ILinkedCharts? linked = null)
        {
            var bus = new EventBus();
            var store = new WorkspaceStore(bus, new MockViewportRangeCalculator(),
                new MockViewportNavigationService(), new MockVolumeStateService());
            var crossing = new IndicatorCrossingEngine(store, bus);
            var dispatcher = new CommandDispatcher(bus, Substitute.For<INavigationEngine>(), store,
                Substitute.For<IBarDetailService>(), crossing, linkedCharts: linked);
            store.Dispatch(new UpdateSettingsAction(_ => WorkspaceState.Initial with
            {
                Identity = BTC, ActiveTabIndex = 0, TabSnapshots = ImmutableList<TabSnapshot>.Empty,
            }));
            bus.Publish(new ChartFocusEvent());
            return (dispatcher, bus, store);
        }

        private static List<AnnouncementEvent> Said(EventBus bus)
        {
            var said = new List<AnnouncementEvent>();
            bus.Subscribe<AnnouncementEvent>(said.Add);
            return said;
        }

        [Fact]
        public void EverySystemCommandIsFiled()
        {
            var unfiled = Enum.GetValues<SystemCommand>().Where(c => LinkedTabCommands.Access(c) is null).ToList();
            Assert.True(unfiled.Count == 0,
                "File each new command in LinkedTabCommands (View, ChartChange, NotOnRemote, NotOnLinked "
                + "or TabSwitch) so a shared or remote tab treats it on purpose: " + string.Join(", ", unfiled));
            // Vacuity: the lists are not all one kind.
            Assert.Contains(LinkedTabCommands.All.Values, a => a == LinkedTabAccess.ChartChange);
            Assert.Contains(LinkedTabCommands.All.Values, a => a == LinkedTabAccess.NotOnRemote);
        }

        [Theory]
        // Cody 2026-12-29: no trading commands for a helper, live or paper, dashboard or Go bar.
        [InlineData(SystemCommand.OpenTradingDashboard)]
        [InlineData(SystemCommand.QuickPlaceMarket)]
        [InlineData(SystemCommand.QuickPlaceLimit)]
        [InlineData(SystemCommand.QuickArmRisk1)]
        [InlineData(SystemCommand.TypedBuy)]
        [InlineData(SystemCommand.TypedSell)]
        [InlineData(SystemCommand.TypedFlat)]
        [InlineData(SystemCommand.OpenSettings)]
        [InlineData(SystemCommand.OpenApiKeys)]
        [InlineData(SystemCommand.OpenAlerts)]
        [InlineData(SystemCommand.OpenPineScript)]
        [InlineData(SystemCommand.ShareChart)]
        public void MoneyKeysSettingsAndScriptsAreRefusedOnARemoteTab(SystemCommand command)
        {
            Assert.NotNull(LinkedTabCommands.Refusal(command, Remote));
        }

        [Theory]
        [InlineData(SystemCommand.ToggleLogScale)]
        [InlineData(SystemCommand.OpenIndicators)]
        [InlineData(SystemCommand.DrawTrend)]
        [InlineData(SystemCommand.ShowRenkoChart)]
        [InlineData(SystemCommand.ChangeSymbol)]
        [InlineData(SystemCommand.OpenPineScript)]
        public void ChartChangesAreRefusedOnAReadOnlyTabAndAllowedOnARemoteOne(SystemCommand command)
        {
            Assert.StartsWith("Read only. This is Cody's chart.", LinkedTabCommands.Refusal(command, Viewer));
            if (command != SystemCommand.OpenPineScript)
                Assert.Null(LinkedTabCommands.Refusal(command, Remote));
        }

        [Theory]
        [InlineData(SystemCommand.NavLeft)]
        [InlineData(SystemCommand.ZoomIn)]
        [InlineData(SystemCommand.PlayChart)]
        [InlineData(SystemCommand.ToggleSpeech)]
        [InlineData(SystemCommand.ContextSummary)]
        public void ReadingAndListeningWorkOnEveryLinkedTab(SystemCommand command)
        {
            Assert.Null(LinkedTabCommands.Refusal(command, Viewer));
            Assert.Null(LinkedTabCommands.Refusal(command, Remote));
        }

        [Fact]
        public void AViewerKeepsTheirOwnAlertsAndDashboard()
        {
            Assert.Null(LinkedTabCommands.Refusal(SystemCommand.OpenTradingDashboard, Viewer));
            Assert.Null(LinkedTabCommands.Refusal(SystemCommand.OpenAlerts, Viewer));
        }

        [Fact]
        public void TheOwnersSharedTabRefusesNothing()
        {
            foreach (var c in Enum.GetValues<SystemCommand>())
                Assert.Null(LinkedTabCommands.Refusal(c, Owner));
        }

        [Fact]
        public void TabNamesSayWhoseChartItIs()
        {
            Assert.Equal("BTCUSDT 1h on Binance, Cody's chart, read only", TabLabel.For(BTC, Viewer));
            Assert.Equal("BTCUSDT 1h on Binance, Sam's chart, remote", TabLabel.For(BTC, Remote));
            Assert.Equal("BTCUSDT 1h on Binance, shared", TabLabel.For(BTC, Owner));
            Assert.Equal("BTCUSDT 1h on Binance", TabLabel.For(BTC, null));
        }

        [Fact]
        public void TheLinkStaysWithItsTabThroughSwitchingAndClosing()
        {
            var (_, _, store) = Build();
            store.Dispatch(new SetTabLinkAction(Viewer));          // tab 0 = Cody's chart
            store.Dispatch(new AddTabAction());                     // tab 1, a new tab: no link
            Assert.Null(store.State.ActiveTabLink);
            store.Dispatch(new SetTabLinkAction(Remote));           // tab 1 = Sam's chart
            store.Dispatch(new AddTabAction());                     // tab 2: none
            Assert.Null(store.State.ActiveTabLink);

            store.Dispatch(new SwitchTabAction(0));
            Assert.Equal(Viewer, store.State.ActiveTabLink);
            store.Dispatch(new SwitchTabAction(1));
            Assert.Equal(Remote, store.State.ActiveTabLink);
            store.Dispatch(new SwitchTabAction(2));
            Assert.Null(store.State.ActiveTabLink);

            // Close tab 0: the remote tab moves down to 0 and keeps its own link.
            store.Dispatch(new SwitchTabAction(0));
            store.Dispatch(new CloseTabAction(0));
            store.Dispatch(new SwitchTabAction(0));
            Assert.Equal(Remote, store.State.ActiveTabLink);
            store.Dispatch(new SwitchTabAction(1));
            Assert.Null(store.State.ActiveTabLink);
        }

        [Fact]
        public void EndingALinkClearsItFromItsTabWhereverItIsAndLeavesTheOthers()
        {
            var (_, _, store) = Build();
            store.Dispatch(new SetTabLinkAction(Viewer));           // tab 0
            store.Dispatch(new AddTabAction());
            store.Dispatch(new SetTabLinkAction(Remote));           // tab 1, in front

            store.Dispatch(new ClearTabLinksAction(Viewer.Key));    // a tab behind
            Assert.Equal(1, store.State.ActiveTabIndex);            // nothing switched
            Assert.Equal(Remote, store.State.ActiveTabLink);
            store.Dispatch(new ClearTabLinksAction(Remote.Key));    // the tab in front
            Assert.Null(store.State.ActiveTabLink);

            store.Dispatch(new SwitchTabAction(0));
            Assert.Null(store.State.ActiveTabLink);
        }

        [Fact]
        public void ClosingTheRemoteTabFromBehindClosesThatTabOnly()
        {
            var (_, _, store) = Build();
            var surface = new WorkspaceLinkedTabSurface(store, null!);
            store.Dispatch(new AddTabAction());
            store.Dispatch(new SetTabLinkAction(Remote));           // tab 1
            store.Dispatch(new AddTabAction());                     // tab 2, in front
            Assert.Equal(3, store.State.TabCount);

            surface.Close(Remote.Key);
            Assert.Equal(2, store.State.TabCount);
            Assert.False(surface.Front(Remote.Key));
            Assert.Null(store.State.ActiveTabLink);

            // The last tab never closes; it is left as an ordinary tab.
            var (_, _, alone) = Build();
            var one = new WorkspaceLinkedTabSurface(alone, null!);
            alone.Dispatch(new SetTabLinkAction(Remote));
            one.Close(Remote.Key);
            Assert.Equal(1, alone.State.TabCount);
            Assert.Null(alone.State.ActiveTabLink);
        }

        [Fact]
        public void TheTabBarNamesSayWhoseChartItIs()
        {
            var (_, bus, store) = Build();
            store.Dispatch(new SetTabLinkAction(Viewer));
            store.Dispatch(new AddTabAction());
            store.Dispatch(new SetTabLinkAction(Remote));
            using var ctx = new TestContext();
            ctx.JSInterop.Mode = JSRuntimeMode.Loose;
            ctx.Services.AddSingleton<IWorkspaceStore>(store);
            ctx.Services.AddSingleton<IEventBus>(bus);
            var cut = ctx.RenderComponent<TabBar>();
            var names = cut.FindAll("[role=tab]").Select(t => t.TextContent.Trim()).ToList();
            Assert.Contains(names, n => n.Contains("BTCUSDT 1h, Cody's chart, read only"));
            Assert.Contains(names, n => n.Contains("Sam's chart, remote"));
        }

        [Fact]
        public void SwitchingToALinkedTabSaysWhoseItIs()
        {
            var (_, bus, store) = Build();
            store.Dispatch(new SetTabLinkAction(Viewer));
            store.Dispatch(new AddTabAction());
            var said = Said(bus);
            store.Dispatch(new SwitchTabAction(0));
            Assert.Contains(said, a => a.Message.Contains("BTCUSDT 1h on Binance, Cody's chart, read only"));
        }

        [Fact]
        public void AChartChangeOnAReadOnlyTabIsRefusedAloudThenShortly()
        {
            var (dispatcher, bus, store) = Build();
            store.Dispatch(new SetTabLinkAction(Viewer));
            var said = Said(bus);
            var now = new DateTime(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
            dispatcher.UtcNow = () => now;

            bool logBefore = store.State.IsLogScale;
            dispatcher.Dispatch(SystemCommand.ToggleLogScale);
            Assert.Equal(logBefore, store.State.IsLogScale);
            var first = Assert.Single(said);
            Assert.StartsWith("Read only. This is Cody's chart.", first.Message);
            Assert.Equal(SpeechChannel.Interface, first.Channel);

            now = now.AddSeconds(3);
            dispatcher.Dispatch(SystemCommand.ToggleLogScale);
            Assert.Equal("Read only.", said[^1].Message);

            now = now.AddSeconds(11);
            dispatcher.Dispatch(SystemCommand.ToggleLogScale);
            Assert.StartsWith("Read only. This is Cody's chart.", said[^1].Message);
        }

        [Fact]
        public void NextTabOnARemoteTabMovesAmongTheOtherPersonsTabs()
        {
            var linked = Substitute.For<ILinkedCharts>();
            var (dispatcher, _, store) = Build(linked);
            store.Dispatch(new AddTabAction());
            store.Dispatch(new SetTabLinkAction(Remote));
            int before = store.State.ActiveTabIndex;

            dispatcher.Dispatch(SystemCommand.SwitchTabNext);
            linked.Received(1).RemoteTabStep(1);
            dispatcher.Dispatch(SystemCommand.SwitchTabPrev);
            linked.Received(1).RemoteTabStep(-1);
            Assert.Equal(before, store.State.ActiveTabIndex);
        }

        [Fact]
        public void TheWebsiteOnlyCommandsSaySoInTheDownload()
        {
            var (dispatcher, bus, _) = Build(linked: null);
            var said = Said(bus);
            dispatcher.Dispatch(SystemCommand.ShareChart);
            Assert.Equal("Sharing charts and remote assistance are on the website only.", Assert.Single(said).Message);
        }

        [Fact]
        public void CtrlAltREndsASessionFromInsideADialog()
        {
            var linked = Substitute.For<ILinkedCharts>();
            linked.CanRemoteAssist.Returns(true);
            var bus = new EventBus();
            var store = new WorkspaceStore(bus, new MockViewportRangeCalculator(),
                new MockViewportNavigationService(), new MockVolumeStateService());
            var modals = new ModalStack(bus);
            var dispatcher = new CommandDispatcher(bus, Substitute.For<INavigationEngine>(), store,
                Substitute.For<IBarDetailService>(), new IndicatorCrossingEngine(store, bus),
                modalStack: modals, linkedCharts: linked);
            bus.Publish(new ModalStateChangedEvent(true, "Settings"));
            Assert.True(modals.IsAnyOpen);

            dispatcher.Dispatch(SystemCommand.RemoteAssist);
            linked.Received(1).RemoteAssist();
        }
    }
}
