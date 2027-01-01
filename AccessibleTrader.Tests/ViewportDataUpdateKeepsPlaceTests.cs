using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// What a data update does to the cursor and the view on an ordinary chart (no shared chart in
    /// sight): they stay on the same bars by TIME. A list that slides (oldest bar dropped by the
    /// buffer cap, one new bar at the end), older bars added at the front together with new bars
    /// at the end, and a plain append each keep the cursor on its bar, and a viewer at the live
    /// edge stays at the live edge.
    /// </summary>
    public sealed class ViewportDataUpdateKeepsPlaceTests
    {
        private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static TimeSeriesBuffer<Ohlcv> Hours(int first, int last) =>
            new(Enumerable.Range(first, last - first + 1)
                .Select(h => new Ohlcv(T0.AddHours(h), 100 + h, 101 + h, 99 + h, 100.5 + h, 10)).ToList());

        private static WorkspaceStore Make()
        {
            var bus = new EventBus();
            return new WorkspaceStore(bus, new ViewportRangeCalculator(), new ViewportNavigationService(), new VolumeStateService());
        }

        private static int Window(WorkspaceState s) => Math.Max(1, s.ViewportLength - s.RightMarginBars);

        [Fact]
        public void A_rolling_window_keeps_a_cursor_in_the_middle_on_its_bar()
        {
            var store = Make();
            store.Dispatch(new UpdateDataAction(Hours(0, 299), IsInitialLoad: true));
            store.Dispatch(new NavigateAction(120));
            var bar = store.State.Data[store.State.CurrentDataIndex].Date;

            // The buffer cap dropped hour 0 and a new bar closed at hour 300.
            store.Dispatch(new UpdateDataAction(Hours(1, 300), IsInitialLoad: false));

            Assert.Equal(bar, store.State.Data[store.State.CurrentDataIndex].Date);
        }

        [Fact]
        public void A_rolling_window_keeps_a_viewer_at_the_live_edge_at_the_live_edge()
        {
            var store = Make();
            store.Dispatch(new UpdateDataAction(Hours(0, 299), IsInitialLoad: true));
            var s = store.State;
            Assert.True(s.ViewportStartIndex > 0, "the test needs a window smaller than the data");
            Assert.Equal(s.Data.Count - Window(s), s.ViewportStartIndex);   // at the live edge to begin with

            store.Dispatch(new UpdateDataAction(Hours(1, 300), IsInitialLoad: false));

            var after = store.State;
            Assert.Equal(after.Data.Count - Window(after), after.ViewportStartIndex);
            Assert.Equal(T0.AddHours(300), after.Data[^1].Date);
        }

        [Fact]
        public void Older_bars_at_the_front_together_with_new_bars_at_the_end_keep_the_cursor_on_its_bar()
        {
            var store = Make();
            store.Dispatch(new UpdateDataAction(Hours(50, 249), IsInitialLoad: true));
            store.Dispatch(new NavigateAction(10));
            var bar = store.State.Data[store.State.CurrentDataIndex].Date;   // hour 60

            // 50 older bars came in at the front and 10 new ones at the end, in one update.
            store.Dispatch(new UpdateDataAction(Hours(0, 259), IsInitialLoad: false));

            Assert.Equal(bar, store.State.Data[store.State.CurrentDataIndex].Date);
            Assert.Equal(60, store.State.CurrentDataIndex);
        }

        [Fact]
        public void A_plain_prepend_and_a_plain_append_keep_the_cursor_on_its_bar()
        {
            var store = Make();
            store.Dispatch(new UpdateDataAction(Hours(50, 249), IsInitialLoad: true));
            store.Dispatch(new NavigateAction(10));
            var bar = store.State.Data[store.State.CurrentDataIndex].Date;

            store.Dispatch(new UpdateDataAction(Hours(0, 249), IsInitialLoad: false));   // older history loaded
            Assert.Equal(bar, store.State.Data[store.State.CurrentDataIndex].Date);

            store.Dispatch(new UpdateDataAction(Hours(0, 250), IsInitialLoad: false));   // a bar closed
            Assert.Equal(bar, store.State.Data[store.State.CurrentDataIndex].Date);
        }
    }
}
