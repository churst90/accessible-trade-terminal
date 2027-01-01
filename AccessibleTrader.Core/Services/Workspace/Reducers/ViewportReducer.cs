using System.Collections.Immutable;
using AccessibleTrader.Core.Services.Charts;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Workspace.Reducers
{
    /// <summary>
    /// Reduces viewport / navigation actions: cursor position, pan/zoom,
    /// Home/End, live-edge jump, granularity, and the fresh-data sync that
    /// runs on every <see cref="UpdateDataAction"/>.
    ///
    /// All state computation is pure apart from the <see cref="IViewportNavigationService"/>
    /// calls, which own the pan/zoom arithmetic and viewport clamping.
    /// </summary>
    internal static class ViewportReducer
    {
        public static WorkspaceState Reduce(
            WorkspaceState state,
            WorkspaceAction action,
            IViewportNavigationService navService) => action switch
        {
            UpdateDataAction a          => UpdateData(state, a.NewData, a.IsInitialLoad, navService),
            NavigateAction a            => navService.Navigate(state, a.NewIndex),
            NavigateRelativeAction a    => navService.Navigate(state, state.CurrentDataIndex + a.Delta),
            SetCursorAction a           => CursorOnlyJump(state, a.NewIndex),
            PanAction a                 => navService.Pan(state, a.Delta),
            ZoomAction a                => navService.ClampViewportToData(SetZoom(state, a.NewLength)),
            WheelZoomAction a           => WheelZoom(state, a, navService),
            WorkspacePanEvent a         => navService.Pan(state,
                                              Math.Max(1, (int)Math.Round(state.ViewportLength * state.PanningGranularity / 100.0)) * a.Direction),
            WorkspaceZoomEvent a        => navService.Zoom(state, a.Direction),
            JumpToLatestAction          => state with
            {
                CurrentDataIndex = state.Data.Count - 1,
                ViewportStartIndex = Math.Max(0, state.Data.Count - (state.ViewportLength - state.RightMarginBars))
            },
            AdjustGranularityAction a   => state with
            {
                PanningGranularity = SnapToStep5(Math.Clamp(state.PanningGranularity + a.Delta, 5, 100))
            },
            _ => state
        };

        /// <summary>
        /// A set zoom: a fresh chart's default (DataManager, after its first load) or a restored
        /// tab's saved one (WorkspaceInitializer). Both are the candles' zoom, so on a built chart
        /// that is what is remembered, and the bricks are fitted from it
        /// (PlaybackReducer.FitBricks). Dispatched straight after the first bricks, the default
        /// used to undo their fit and put seventeen bricks in the left sixth of the view again.
        /// The user's own zooming (keys, wheel) has its own actions and is never refitted.
        /// </summary>
        private static WorkspaceState SetZoom(WorkspaceState state, int newLength)
        {
            if (!state.ChartStyle.IsBrickStyle())
                return state with { ViewportLength = Math.Clamp(newLength, state.RightMarginBars + 10, 5000) };
            // The remembered zoom is the candles', so it is clamped by the candles' margin.
            int length = Math.Clamp(newLength, PlaybackReducer.TimeBarsMargin + 10, 5000);
            if (state.Data.Count == 0)
                return state with { TimeBarsViewportLength = length, ViewportLength = length };
            return state with
            {
                TimeBarsViewportLength = length,
                RightMarginBars = PlaybackReducer.BrickMargin(state.Data.Count),
                ViewportLength = PlaybackReducer.FitBricks(length, state.Data.Count),
            };
        }

        /// <summary>
        /// Handles live bar appends / intra-bar updates / historical prepends from
        /// an <see cref="UpdateDataAction"/>. Preserves the user's focus and only
        /// advances the viewport when it was already at the live edge.
        /// </summary>
        private static WorkspaceState UpdateData(
            WorkspaceState state,
            TimeSeriesBuffer<Ohlcv> list,
            bool initial,
            IViewportNavigationService navService)
        {
            if (state.ChartStyle.IsBrickStyle())
                return UpdateBrickData(state, list, initial, navService);

            return UpdateDataCore(state, state.Data, list, initial, navService);
        }

        /// <summary>
        /// A feed update on a brick chart. The incoming list is the REAL time bars; the box is
        /// frozen (re-resolved only on the first load of a symbol/timeframe while Renko) and
        /// the bricks are rebuilt. Everything downstream — cursor, viewport, indicator arrays —
        /// then runs on the bricks, which are what the chart draws.
        /// </summary>
        private static WorkspaceState UpdateBrickData(
            WorkspaceState state,
            TimeSeriesBuffer<Ohlcv> timeBars,
            bool initial,
            IViewportNavigationService navService)
        {
            double box = state.BrickBoxSize;
            bool haveBox = box > 0 && !double.IsNaN(box) && !double.IsInfinity(box);

            // A frozen box (chosen here, restored from a tab, or saved with the workspace) is
            // never re-resolved on a load; a new symbol/timeframe clears it in SetIdentityAction
            // and a settings change resolves it in PlaybackReducer, so a missing box is the only
            // case that needs the ATR here.
            if (!haveBox)
            {
                if (!BuiltCharts.TryResolveBox(state.ChartStyle, timeBars, state.Renko, out box, out _))
                {
                    var empty = state with
                    {
                        TimeBars = timeBars,
                        Data = TimeSeriesBuffer<Ohlcv>.Empty,
                        BrickSpans = ImmutableArray<BrickSpan>.Empty,
                        BrickBoxSize = 0,
                        CurrentDataIndex = 0,
                        ViewportStartIndex = 0,
                        DataStatus = DataStatus.Ready,
                    };
                    return navService.ClampViewportToData(empty);
                }
            }

            var built = BuiltCharts.Build(
                state.ChartStyle, timeBars, state.Renko, box, BrickChartBuilder.BarLength(state.Identity, timeBars));

            var withBricks = state with
            {
                TimeBars = timeBars,
                Data = built.Ok ? built.Bricks : TimeSeriesBuffer<Ohlcv>.Empty,
                BrickSpans = built.Ok ? built.Spans : ImmutableArray<BrickSpan>.Empty,
                BrickBoxSize = box,
            };

            // The first bricks of a built chart restored before its data (a saved Renko tab)
            // fit the view the way choosing Renko does (PlaybackReducer.FitBricks); later loads
            // keep whatever zoom the user has since chosen.
            if (built.Ok && (initial || state.Data.Count == 0))
            {
                int timeLength = PlaybackReducer.TimeBarsLength(state);
                withBricks = withBricks with
                {
                    TimeBarsViewportLength = timeLength,
                    RightMarginBars = PlaybackReducer.BrickMargin(built.Bricks.Count),
                    ViewportLength = PlaybackReducer.FitBricks(timeLength, built.Bricks.Count),
                };
            }

            return UpdateDataCore(withBricks, state.Data, withBricks.Data, initial, navService);
        }

        private static WorkspaceState UpdateDataCore(
            WorkspaceState state,
            TimeSeriesBuffer<Ohlcv> previousData,
            TimeSeriesBuffer<Ohlcv> list,
            bool initial,
            IViewportNavigationService navService)
        {
            int newIdx = state.CurrentDataIndex;
            int newStart = state.ViewportStartIndex;

            // Effective data slots available in the viewport (total slots minus right margin).
            int effectiveWindow = Math.Max(1, state.ViewportLength - state.RightMarginBars);

            if (initial || newIdx == -1)
            {
                // Fresh load: show the most recent bars with cursor on the live edge.
                newIdx   = list.Count - 1;
                newStart = Math.Max(0, list.Count - effectiveWindow);
            }
            else if (list.Count > previousData.Count
                     && previousData.Count > 0
                     && list[0].Date < previousData[0].Date)
            {
                // PREPEND DETECTION: older bars were added to the front.
                // Keep the user on the same bar by its TIME. The count difference is not the number
                // of older bars when new bars closed at the end in the same update.
                int was      = Math.Clamp(state.CurrentDataIndex,   0, previousData.Count - 1);
                int wasStart = Math.Clamp(state.ViewportStartIndex, 0, previousData.Count - 1);
                newIdx   = NearestIndex(list, previousData[was].Date);
                newStart = Math.Clamp(NearestIndex(list, previousData[wasStart].Date), 0, Math.Max(0, list.Count - effectiveWindow));
            }
            else
            {
                // APPEND or intra-bar update. Preserve user focus — do NOT move the
                // cursor based on live data arrivals; only an explicit JumpToLatest
                // command should do that. Advance the viewport only if it was already
                // showing the live edge (so live watchers keep up), never otherwise.
                int prevLastVisible     = state.ViewportStartIndex + effectiveWindow - 1;
                bool viewportWasAtLive  = prevLastVisible >= previousData.Count - 1;
                // A newer last bar is an append even when the list did not grow: a rolling window
                // (the buffer cap, or the owner's window) drops its oldest bar as a new one closes.
                bool isAppend           = list.Count > previousData.Count
                                          || (list.Count > 0 && previousData.Count > 0 && list[^1].Date > previousData[^1].Date);

                if (viewportWasAtLive && isAppend)
                    newStart = Math.Max(0, list.Count - effectiveWindow);

                // list.Count == 0 would make this clamp throw (min 0 > max -1). No caller
                // dispatches an empty update today, but the cost of being wrong about that is
                // an exception inside Dispatch.
                newIdx = list.Count == 0 ? 0 : Math.Clamp(newIdx, 0, list.Count - 1);

                // The FRONT of the list moved without older bars being added (the list was cut
                // at the front, or replaced by a longer or shorter window of the same chart):
                // an index would now point at another bar. Keep the cursor and the view on the
                // same bar TIMES, or on the nearest bar when that time is gone.
                if (list.Count > 0 && previousData.Count > 0 && list[0].Date != previousData[0].Date)
                {
                    int was = Math.Clamp(state.CurrentDataIndex, 0, previousData.Count - 1);
                    newIdx = NearestIndex(list, previousData[was].Date);
                    int wasStart = Math.Clamp(state.ViewportStartIndex, 0, previousData.Count - 1);
                    newStart = NearestIndex(list, previousData[wasStart].Date);
                    if (viewportWasAtLive && isAppend) newStart = Math.Max(0, list.Count - effectiveWindow);
                    newStart = Math.Clamp(newStart, 0, Math.Max(0, list.Count - 1));
                }
            }

            var updated = state with
            {
                Data = list,
                CurrentDataIndex = newIdx,
                ViewportStartIndex = newStart,
                DataStatus = DataStatus.Ready
            };

            // SYNC VIRTUAL DATA: Price and Volume lines/bars are backed by the main
            // OHLCV list. We must sync their component data so renderers find it.
            var syncedSeries = SyncMappedComponentData(updated.ActiveSeries, list, initial);
            if (syncedSeries != updated.ActiveSeries)
                updated = updated with { ActiveSeries = syncedSeries };

            // CRITICAL: Clamp viewport length after every data update.
            return navService.ClampViewportToData(updated);
        }

        /// <summary>The index of the bar at this time, or of the closest bar when there is none.</summary>
        private static int NearestIndex(TimeSeriesBuffer<Ohlcv> list, DateTime date)
        {
            int lo = 0, hi = list.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (list[mid].Date < date) lo = mid + 1; else hi = mid;
            }
            if (lo > 0 && list[lo].Date != date
                && (date - list[lo - 1].Date) <= (list[lo].Date - date)) lo--;
            return lo;
        }

        private static ImmutableList<ChartSeries> SyncMappedComponentData(
            ImmutableList<ChartSeries> series,
            TimeSeriesBuffer<Ohlcv> list,
            bool initial)
        {
            // The one mapper the full recalculation uses, so a live tick writes what a reload
            // would. This kept its own list without "hl2", so the newest High-low bar was NaN on
            // every tick and made no sound (Cody, 2026-11-20).
            static double ExtractValue(Ohlcv bar, string mapping) =>
                Indicators.IndicatorStateMapper.MapBar(mapping) is { } field ? field(bar) : double.NaN;

            return series.Select(s =>
            {
                bool needsSync = s.Components.Any(c => !string.IsNullOrEmpty(c.DataMapping));
                if (!needsSync) return s;

                SeriesDataBuffer? updatedBuffer = null;

                // ── DO THESE ARRAYS STILL DESCRIBE THESE BARS? ──────────────────────────
                //
                // Array LENGTHS cannot tell an append from a prepend, and the incremental
                // branch below assumed they could: "one longer than last time" was read as a
                // new live bar every time. A scrollback fetch that brings back exactly ONE bar
                // has the same arithmetic, so Array.Copy put every old value back at 0..n-1
                // with a new bar inserted in front of them — the close line and both candle
                // wicks then sat one bar to the LEFT of the bar they were measured from, which
                // on a chart reading left-to-right is a one-bar look-ahead. It stuck until some
                // later update happened to change the length by more than one.
                //
                // FirstBarDate is the stamp IndicatorOrchestrator already uses for exactly this
                // (see SeriesDataBuffer.FirstBarDate); this reducer never carried it. A null
                // stamp means "built somewhere that does not stamp" and is treated as aligned,
                // matching that convention — every buffer gets stamped below on its first pass
                // through here, and the initial load is a full rebuild regardless.
                bool aligned = !s.Data.FirstBarDate.HasValue
                               || (list.Count > 0 && s.Data.FirstBarDate.Value == list[0].Date);

                foreach (var c in s.Components)
                {
                    if (string.IsNullOrEmpty(c.DataMapping)) continue;

                    var currentData = s.GetComponentData(c.Name);
                    if (!aligned || currentData.Length != list.Count)
                    {
                        updatedBuffer ??= s.Data.Clone();

                        var compValues = new double[list.Count];
                        bool isIncremental = aligned && currentData.Length == list.Count - 1 && !initial;

                        if (isIncremental)
                        {
                            Array.Copy(currentData, compValues, currentData.Length);
                            compValues[^1] = ExtractValue(list[^1], c.DataMapping);
                        }
                        else
                        {
                            for (int i = 0; i < list.Count; i++)
                                compValues[i] = ExtractValue(list[i], c.DataMapping);
                        }

                        updatedBuffer.ComponentData[c.Name] = compValues;
                    }
                    else if (!initial && list.Count > 0)
                    {
                        // INTRA-BAR REPLACEMENT: count unchanged — the live bar was updated in place.
                        // Sync only the last element so the renderer and speech reflect the current tick.
                        updatedBuffer ??= s.Data.Clone();
                        var arr = (double[])currentData.Clone();
                        arr[^1] = ExtractValue(list[^1], c.DataMapping);
                        updatedBuffer.ComponentData[c.Name] = arr;
                    }
                }

                // Stamp whatever we just wrote, so the alignment check above has something to
                // work with on the next update. Buffers that needed no write keep whatever
                // stamp they had — they are already in step with these bars by definition.
                if (updatedBuffer != null && list.Count > 0)
                    updatedBuffer.FirstBarDate = list[0].Date;

                return updatedBuffer != null ? s.WithData(updatedBuffer) : s;
            }).ToImmutableList();
        }

        /// <summary>
        /// Home/End semantics: move the cursor within the currently visible data, never
        /// scroll. Clamps target into <c>[ViewportStartIndex, ViewportStartIndex + visibleCount - 1]</c>
        /// and further clamps to the last real data index, so the cursor can never land
        /// in the right-margin future-space or past the end of data.
        /// </summary>
        private static WorkspaceState CursorOnlyJump(WorkspaceState state, int target)
        {
            if (state.Data == null || state.Data.Count == 0) return state;

            int effectiveWindow      = Math.Max(1, state.ViewportLength - state.RightMarginBars);
            int barsAvailableToRight = Math.Max(0, state.Data.Count - state.ViewportStartIndex);
            bool atLiveEdge          = barsAvailableToRight <= effectiveWindow;
            int visibleCount         = atLiveEdge ? effectiveWindow : state.ViewportLength;

            int maxVisibleIdx = state.ViewportStartIndex + visibleCount - 1;
            int dataMax       = state.Data.Count - 1;
            int rightLimit    = Math.Min(maxVisibleIdx, dataMax);

            int clamped = Math.Clamp(target, state.ViewportStartIndex, rightLimit);
            if (clamped == state.CurrentDataIndex) return state;
            return state with { CurrentDataIndex = clamped };
        }

        private static int SnapToStep5(int value)
        {
            int snapped = (int)Math.Round(value / 5.0) * 5;
            return Math.Max(5, snapped);
        }

        /// <summary>
        /// Scroll-wheel zoom centred on a cursor fraction. Computes the absolute bar
        /// index under the cursor BEFORE zoom, applies a 10% multiplicative length
        /// change, then repositions ViewportStartIndex so that same absolute bar remains
        /// at the same screen fraction. Direction +1 = shrink (zoom in); -1 = grow.
        /// </summary>
        private static WorkspaceState WheelZoom(
            WorkspaceState state,
            WheelZoomAction a,
            IViewportNavigationService navService)
        {
            double frac = Math.Clamp(a.AnchorFraction, 0.0, 1.0);
            double anchorBar = state.ViewportStartIndex + frac * state.ViewportLength;

            // 10% per wheel notch matches the feel of TradingView / MT5. Multiplicative
            // so repeated scrolls don't slow down as the viewport shrinks.
            double factor = a.Direction > 0 ? 1.0 / 1.10 : 1.10;
            int newLength = Math.Clamp(
                (int)Math.Round(state.ViewportLength * factor),
                state.RightMarginBars + 10,
                5000);

            int newStart = (int)Math.Round(anchorBar - frac * newLength);
            if (newStart < 0) newStart = 0;

            var zoomed = state with
            {
                ViewportLength = newLength,
                ViewportStartIndex = newStart,
            };
            return navService.ClampViewportToData(zoomed);
        }
    }
}
