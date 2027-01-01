using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using NSubstitute;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Phase B (2026-04-27 e19) keyboard-close routing.
    ///
    /// <para>
    /// The audit found Escape didn't close any modal — `keyboard.js` forwarded the
    /// keystroke but `CommandDispatcher` had no handler. This was patched by adding
    /// `SystemCommand.CloseModal`, routing Escape through it whenever any modal is
    /// open, and tracking a modal-name stack so `CloseTopModalEvent` targets only
    /// the topmost open modal.
    /// </para>
    ///
    /// These tests pin that wiring so a future refactor can't silently revert it.
    /// </summary>
    public class ModalCloseDispatchTests
    {
        private static (CommandDispatcher dispatcher, IEventBus bus, List<CloseTopModalEvent> closeEvents)
            BuildDispatcher(WorkspaceState? initialState = null)
        {
            var bus = new EventBus();
            var nav = Substitute.For<INavigationEngine>();
            var store = Substitute.For<IWorkspaceStore>();
            store.State.Returns(_ => initialState ?? WorkspaceState.Initial);
            var bar = Substitute.For<IBarDetailService>();
            var crossing = new IndicatorCrossingEngine(store, bus);

            var dispatcher = new CommandDispatcher(bus, nav, store, bar, crossing);

            var captured = new List<CloseTopModalEvent>();
            bus.Subscribe<CloseTopModalEvent>(captured.Add);
            return (dispatcher, bus, captured);
        }

        [Fact]
        public void CloseModal_PublishesEvent_WhenSingleModalOpen()
        {
            var (dispatcher, bus, captured) = BuildDispatcher();
            bus.Publish(new ModalStateChangedEvent(true, "Help"));

            dispatcher.Dispatch(SystemCommand.CloseModal);

            Assert.Single(captured);
            Assert.Equal("Help", captured[0].ModalName);
        }

        [Fact]
        public void CloseModal_TargetsTopmostName_WhenStacked()
        {
            var (dispatcher, bus, captured) = BuildDispatcher();
            // Stack: Strategy ← Help (topmost). Pressing Escape should target Help.
            bus.Publish(new ModalStateChangedEvent(true, "Strategy manager"));
            bus.Publish(new ModalStateChangedEvent(true, "Help"));

            dispatcher.Dispatch(SystemCommand.CloseModal);
            Assert.Single(captured);
            Assert.Equal("Help", captured[0].ModalName);

            // Help closes; Strategy is now topmost.
            bus.Publish(new ModalStateChangedEvent(false, "Help"));

            dispatcher.Dispatch(SystemCommand.CloseModal);
            Assert.Equal(2, captured.Count);
            Assert.Equal("Strategy manager", captured[1].ModalName);
        }

        [Fact]
        public void CloseModal_ReadsTheSharedModalStack_WhenOneIsSupplied()
        {
            // DI hands the dispatcher the same ModalStack MainLayout pushes to the browser.
            // Escape must aim by THAT stack, not a private copy — otherwise the two readers
            // could disagree again, which is the defect the shared stack exists to end.
            var bus = new EventBus();
            var nav = Substitute.For<INavigationEngine>();
            var store = Substitute.For<IWorkspaceStore>();
            store.State.Returns(_ => WorkspaceState.Initial);
            var bar = Substitute.For<IBarDetailService>();
            var crossing = new IndicatorCrossingEngine(store, bus);
            var shared = new ModalStack(new EventBus());   // on ANOTHER bus: the dispatcher must not feed it itself
            var dispatcher = new CommandDispatcher(bus, nav, store, bar, crossing, modalStack: shared);
            var captured = new List<CloseTopModalEvent>();
            bus.Subscribe<CloseTopModalEvent>(captured.Add);

            // Published on the bus, but the shared stack is unattached — so if the dispatcher
            // were counting for itself it would see a modal here and the shared stack would not.
            bus.Publish(new ModalStateChangedEvent(true, "Help"));
            Assert.False(dispatcher.IsAnyModalOpen);

            shared.Apply(new ModalStateChangedEvent(true, "Strategy manager"));
            shared.Apply(new ModalStateChangedEvent(true, "Help"));
            Assert.True(dispatcher.IsAnyModalOpen);

            dispatcher.Dispatch(SystemCommand.CloseModal);
            Assert.Single(captured);
            Assert.Equal("Help", captured[0].ModalName);
        }

        [Fact]
        public void ChartFocus_IsRequested_OnlyWhenTheLastModalCloses()
        {
            // A stacked close must NOT send focus to the chart: a dialog is still open and the
            // browser side puts focus back inside it. The last close must.
            var (dispatcher, bus, _) = BuildDispatcher();
            var focusRequests = new List<RequestChartFocusEvent>();
            bus.Subscribe<RequestChartFocusEvent>(focusRequests.Add);

            bus.Publish(new ModalStateChangedEvent(true, "Settings"));
            bus.Publish(new ModalStateChangedEvent(true, "Help"));
            bus.Publish(new ModalStateChangedEvent(false, "Help"));
            Assert.Empty(focusRequests);

            bus.Publish(new ModalStateChangedEvent(false, "Settings"));
            Assert.Single(focusRequests);
            Assert.False(dispatcher.IsAnyModalOpen);
        }

        [Fact]
        public void ChartFocus_IsNotRequested_WhenTheUpdateWindowClosesLast()
        {
            // The update window opens unasked, over whatever the user was in; closing it must
            // put them back there (keyboard.js), not on the chart.
            var (_, bus, _) = BuildDispatcher();
            var focusRequests = new List<RequestChartFocusEvent>();
            bus.Subscribe<RequestChartFocusEvent>(focusRequests.Add);

            bus.Publish(new ModalStateChangedEvent(true, ModalStack.UpdateWindow));
            bus.Publish(new ModalStateChangedEvent(false, ModalStack.UpdateWindow));
            Assert.Empty(focusRequests);

            // Any other last close still goes to the chart.
            bus.Publish(new ModalStateChangedEvent(true, "Settings"));
            bus.Publish(new ModalStateChangedEvent(false, "Settings"));
            Assert.Single(focusRequests);
        }

        [Fact]
        public void ChartFocus_IsNotRequested_WhenReportThisChartClosesLast()
        {
            // Opened from the shared-chart strip's Report button; closing goes back to it
            // (keyboard.js), not to the chart (lead rule 11, piece 6).
            var (_, bus, _) = BuildDispatcher();
            var focusRequests = new List<RequestChartFocusEvent>();
            bus.Subscribe<RequestChartFocusEvent>(focusRequests.Add);

            bus.Publish(new ModalStateChangedEvent(true, "ReportSharedChart"));
            bus.Publish(new ModalStateChangedEvent(false, "ReportSharedChart"));
            Assert.Empty(focusRequests);
        }

        [Fact]
        public void ChartFocus_IsNotRequested_WhenShareClosesLast()
        {
            // Opened from the toolbar's Share chart button or the key; closing goes back to where it
            // was opened from (keyboard.js), not to the chart. On the website too.
            var (_, bus, _) = BuildDispatcher();
            var focusRequests = new List<RequestChartFocusEvent>();
            bus.Subscribe<RequestChartFocusEvent>(focusRequests.Add);

            bus.Publish(new ModalStateChangedEvent(true, "Share"));
            bus.Publish(new ModalStateChangedEvent(false, "Share"));
            Assert.Empty(focusRequests);
        }

        [Fact]
        public void The_dialogs_that_return_focus_themselves_are_the_same_in_keyboard_js()
        {
            string js = File.ReadAllText(Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.BlazorClient.Components",
                "wwwroot", "js", "keyboard.js"));
            var m = System.Text.RegularExpressions.Regex.Match(js, @"_returnsFocusItself:\s*\[([^\]]*)\]");
            Assert.True(m.Success, "keyboard.js has no _returnsFocusItself list");
            var names = System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value, "'([^']*)'")
                .Select(x => x.Groups[1].Value).OrderBy(x => x).ToArray();
            Assert.Equal(ModalStack.ReturnsFocusItself.OrderBy(x => x).ToArray(), names);
        }

        [Fact]
        public void EscapeAsCancelDrawing_ReroutesToCloseModal_WhenModalOpen()
        {
            var (dispatcher, bus, captured) = BuildDispatcher();
            bus.Publish(new ModalStateChangedEvent(true, "Help"));

            // Keyboard binding for Escape is `CancelDrawing`. With a modal open the
            // dispatcher rewrites it to CloseModal so Esc closes the modal instead
            // of cancelling a non-existent drawing placement.
            dispatcher.Dispatch(SystemCommand.CancelDrawing);

            Assert.Single(captured);
            Assert.Equal("Help", captured[0].ModalName);
        }

        [Fact]
        public void OpenDrawingContextMenu_FiresEvent_ForFocusedDrawing()
        {
            // Build state with one drawing focused.
            var drawingSeries = new ChartSeries(
                new SeriesConfig
                {
                    Id = "drw-1",
                    Name = "Trendline",
                    FriendlyName = "Trendline",
                    Pane = "main",
                    IndicatorCode = "TrendLine",
                },
                new SeriesDataBuffer { SeriesId = "drw-1" })
            {
                Drawing = new DrawingData
                {
                    Type = DrawingType.TrendLine,
                    AnchorDate1 = System.DateTime.UtcNow,
                    AnchorPrice1 = 100.0,
                    AnchorDate2 = System.DateTime.UtcNow.AddMinutes(5),
                    AnchorPrice2 = 105.0,
                }
            };
            var state = WorkspaceState.Initial with
            {
                FocusedSeriesId = "drw-1",
                ActiveSeries = ImmutableList.Create(drawingSeries)
            };
            var (dispatcher, bus, _) = BuildDispatcher(state);
            dispatcher.SetChartActive(true);

            var captured = new List<OpenDrawingContextMenuEvent>();
            bus.Subscribe<OpenDrawingContextMenuEvent>(captured.Add);

            dispatcher.Dispatch(SystemCommand.OpenDrawingContextMenu);

            Assert.Single(captured);
            Assert.Equal("drw-1", captured[0].SeriesId);
            // Sentinel NaN coords signal "self-position centrally" to the menu component.
            Assert.True(double.IsNaN(captured[0].ViewportX));
            Assert.True(double.IsNaN(captured[0].ViewportY));
        }

        [Fact]
        public void OpenDrawingContextMenu_OpensChartMenu_WhenNoDrawingFocused()
        {
            // Phase B: the Application key with no drawing focused used to speak an
            // error ("No drawing focused."); it now opens the chart-level context
            // menu — full keyboard parity with mouse right-click on empty chart space.
            var (dispatcher, bus, _) = BuildDispatcher();
            dispatcher.SetChartActive(true);

            var drawingMenu = new List<OpenDrawingContextMenuEvent>();
            var chartMenu = new List<OpenChartContextMenuEvent>();
            bus.Subscribe<OpenDrawingContextMenuEvent>(drawingMenu.Add);
            bus.Subscribe<OpenChartContextMenuEvent>(chartMenu.Add);

            dispatcher.Dispatch(SystemCommand.OpenDrawingContextMenu);

            Assert.Empty(drawingMenu);
            var ev = Assert.Single(chartMenu);
            // Sentinel NaN coords = "self-position centrally" (keyboard origin).
            Assert.True(double.IsNaN(ev.ViewportX));
            Assert.True(double.IsNaN(ev.ViewportY));
        }
    }
}
