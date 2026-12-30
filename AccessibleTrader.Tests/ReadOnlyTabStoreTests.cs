using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// A read-only shared tab (docs/SHARED_CHARTS_DESIGN.md, "The store refuses too"): the store
    /// itself turns away what would change the chart, so no caller can forget to ask, and every
    /// workspace action is filed on purpose.
    /// </summary>
    public class ReadOnlyTabStoreTests
    {
        private static readonly TabLink Viewer = new(TabLinkRole.SharedViewer, "abc123", "Cody");

        private static (WorkspaceStore store, EventBus bus, List<string> said) Build(bool viewer = true)
        {
            var bus = new EventBus();
            var said = new List<string>();
            bus.Subscribe<AnnouncementEvent>(a => said.Add(a.Message));
            bus.Subscribe<FeedbackRequestEvent>(f => said.Add(f.Message ?? ""));
            var store = new WorkspaceStore(bus, new ViewportRangeCalculator(), new ViewportNavigationService(), new VolumeStateService());
            store.Dispatch(new UpdateSettingsAction(_ => WorkspaceState.Initial with
            {
                Identity = new ChartIdentity("Spot", "Binance", "BTCUSDT", "1h"),
                ActiveSeries = ImmutableList.Create(Series("sma", "SMA")),
            }));
            if (viewer) store.Dispatch(new SetTabLinkAction(Viewer));
            return (store, bus, said);
        }

        private static ChartSeries Series(string id, string code) =>
            new(new SeriesConfig { Id = id, Name = code, IndicatorCode = code }, new SeriesDataBuffer { SeriesId = id });

        [Fact]
        public void EveryWorkspaceActionIsFiled()
        {
            var all = typeof(WorkspaceAction).Assembly.GetTypes()
                .Where(t => typeof(WorkspaceAction).IsAssignableFrom(t) && !t.IsAbstract).ToList();
            Assert.True(all.Count > 40, "the scan found too few actions to mean anything");
            var unfiled = all.Where(t => !WorkspaceActionRules.All.ContainsKey(t)).Select(t => t.Name).ToList();
            Assert.True(unfiled.Count == 0,
                "File each new WorkspaceAction in WorkspaceActionRules (ChartChange or Allowed) so a "
                + "read-only shared tab treats it on purpose: " + string.Join(", ", unfiled));
            Assert.Contains(WorkspaceActionRules.All.Values, a => a == WorkspaceActionAccess.ChartChange);
            Assert.Contains(WorkspaceActionRules.All.Values, a => a == WorkspaceActionAccess.Allowed);
        }

        [Fact]
        public void A_read_only_tab_refuses_a_chart_type_and_a_scale_and_says_why()
        {
            var (store, _, said) = Build();
            store.Dispatch(new SetChartStyleAction(PriceChartStyle.Line, false));
            Assert.Equal(PriceChartStyle.Candles, store.State.ChartStyle);
            Assert.Single(said);
            store.Dispatch(new SetPriceScaleAction(PriceScaleMode.Percent, false));
            Assert.Equal(PriceScaleMode.Regular, store.State.ScaleMode);
            Assert.StartsWith("Read only. This is Cody's chart.", said[0]);
        }

        [Fact]
        public void A_read_only_tab_refuses_removing_an_indicator()
        {
            var (store, _, _) = Build();
            store.Dispatch(new RemoveSeriesAction("sma"));
            Assert.Contains(store.State.ActiveSeries, s => s.Id == "sma");
        }

        [Fact]
        public void Without_the_link_the_same_actions_go_through()
        {
            var (store, _, said) = Build(viewer: false);
            store.Dispatch(new SetChartStyleAction(PriceChartStyle.Line, false));
            store.Dispatch(new RemoveSeriesAction("sma"));
            Assert.Equal(PriceChartStyle.Line, store.State.ChartStyle);
            Assert.DoesNotContain(store.State.ActiveSeries, s => s.Id == "sma");
            Assert.Empty(said);
        }

        [Fact]
        public void Moving_around_and_listening_are_still_the_viewers()
        {
            var (store, _, said) = Build();
            store.Dispatch(new SetCursorAction(0));
            store.Dispatch(new ToggleSpeechAction());
            Assert.DoesNotContain(said, s => s.StartsWith("Read only"));
        }

        [Fact]
        public void The_owners_chart_arriving_goes_through_the_linked_apply_scope()
        {
            var (store, _, said) = Build();
            using (store.BeginLinkedApply())
                store.Dispatch(new SetChartStyleAction(PriceChartStyle.Area, false));
            Assert.Equal(PriceChartStyle.Area, store.State.ChartStyle);
            Assert.Empty(said);
            // And the scope ends: the next edit is refused again.
            store.Dispatch(new SetChartStyleAction(PriceChartStyle.Bars, false));
            Assert.Equal(PriceChartStyle.Area, store.State.ChartStyle);
        }

        [Fact]
        public void Pressing_again_says_less_and_the_sentence_is_said_once_per_press()
        {
            var (store, _, said) = Build();
            store.Dispatch(new SetChartStyleAction(PriceChartStyle.Line, false));
            store.Dispatch(new SetChartStyleAction(PriceChartStyle.Area, false));
            Assert.Equal(2, said.Count);
            Assert.StartsWith("Read only.", said[0]);
            Assert.True(said[1].Length < said[0].Length, "the repeat must be the short form");
        }

        [Fact]
        public void A_caller_that_asks_first_speaks_the_refusal_once()
        {
            var (store, bus, said) = Build();
            // What a dialog's Delete does: ask first, and stop when told no. Nothing is dispatched,
            // so nothing says "removed" and the store has nothing to add.
            Assert.True(WorkspaceActionRules.RefuseIfReadOnly(store, bus));
            Assert.Single(said, s => s.StartsWith("Read only"));
            Assert.Contains(store.State.ActiveSeries, s => s.Id == "sma");
        }
    
        [Fact]
        public void The_chart_commands_say_only_the_refusal_on_a_read_only_tab()
        {
            var (store, bus, said) = Build();
            _ = new ChartCommandManager(bus, NSubstitute.Substitute.For<IDataManager>(),
                NSubstitute.Substitute.For<IDrawingInteractionManager>(), NSubstitute.Substitute.For<ISeriesManagementService>(),
                store, undo: new ChartUndoStack());
            store.Dispatch(new SelectSeriesAction("sma"));
            bus.Publish(new ToggleHideEvent());
            bus.Publish(new DeleteSeriesEvent("sma"));
            bus.Publish(new RemoveAllDrawingsEvent());
            bus.Publish(new UndoChartEditEvent());
            bus.Publish(new RedoChartEditEvent());
            Assert.NotEmpty(said);
            Assert.All(said, m => Assert.StartsWith("Read only", m));
            var sma = Assert.Single(store.State.ActiveSeries, x => x.Id == "sma");
            Assert.True(sma.IsVisible);
        }
    }
}
