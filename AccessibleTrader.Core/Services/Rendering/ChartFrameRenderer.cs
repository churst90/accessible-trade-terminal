using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;
using SkiaSharp;

namespace AccessibleTrader.Core.Services.Rendering
{
    /// <summary>
    /// Draws the chart onto a canvas: one chart, full size, every frame.
    ///
    /// <para>
    /// It exists because a frame is not just <c>ChartRenderer.Render</c> — the formations layer
    /// has to be resolved from the pattern cache against the chart's identity and the whole
    /// series, which the renderer cannot do because it only ever sees the visible slice, and
    /// detecting on a moving window would make formations appear and disappear as the user pans.
    /// Two heads draw the chart (the WebHost's offscreen surface and the MAUI head's
    /// <c>SKCanvasView</c>), so that resolution lives here rather than being written twice.
    /// </para>
    ///
    /// <para>
    /// This replaces <c>SplitViewCoordinator</c>, which drew a second tab's frozen snapshot beside
    /// the active chart. Split view is gone: the second pane was READ-ONLY by construction —
    /// keyboard navigation, speech, sonification and trading all continued to address the active
    /// tab — so the terminal drew a chart it could not say anything about, and the one user who
    /// most needs to compare two markets was the one user it did not serve. The comparison itself
    /// is worth having; the shape it should take is an OVERLAY series on the existing axis, which
    /// Page Up / Page Down already reaches, Up / Down already walks, and the sonifier already
    /// plays against the same viewport.
    /// </para>
    /// </summary>
    public interface IChartFrameRenderer
    {
        /// <summary>Draws the active chart across the whole canvas.</summary>
        void Render(SKCanvas canvas, int width, int height, WorkspaceState state, float density);
    }

    /// <inheritdoc cref="IChartFrameRenderer"/>
    public sealed class ChartFrameRenderer : IChartFrameRenderer
    {
        // Nullable so a caller can construct one without standing up the renderer's six-service
        // dependency graph; a null renderer resolves the formations and draws nothing.
        private readonly ChartRenderer? _renderer;
        private readonly Analysis.IChartPatternCache? _patternCache;
        private readonly IAppSettings? _settings;
        private readonly Analysis.IChartPatternFocus? _patternFocus;
        private readonly Headlines.IHeadlineBarMap? _headlineMap;

        public ChartFrameRenderer(
            ChartRenderer? renderer,
            Analysis.IChartPatternCache? patternCache = null,
            IAppSettings? settings = null,
            Analysis.IChartPatternFocus? patternFocus = null,
            Headlines.IHeadlineBarMap? headlineMap = null)
        {
            _renderer = renderer;
            _patternCache = patternCache;
            _settings = settings;
            _patternFocus = patternFocus;
            _headlineMap = headlineMap;
        }

        public void Render(SKCanvas canvas, int width, int height, WorkspaceState state, float density)
        {
            if (width <= 0 || height <= 0) return;

            // A render throwing must never escape onto the Blazor dispatcher — an unhandled
            // exception there tears down the whole circuit, which kills keyboard input and
            // freezes the session. Keep the last good frame instead.
            try
            {
                var formations = Formations(state.Identity, state.Data);
                var (lead, chosen) = Lead(state, formations);
                var headlineMarkers = HeadlineMarkers(state);
                _renderer?.Render(
                    canvas, width, height, state.Data, state.ActiveSeries, state.CurrentDataIndex,
                    state.ViewportStartIndex, state.ViewportLength, state.ViewportRange, state.PaneRanges,
                    state.IsHeikinAshi, state.IsLogScale, density, state.PaneHeightRatios,
                    state.RightMarginBars, formations,
                    // So an indicator pane's crosshair badge reads the component the user is on.
                    state.FocusedSeriesId, state.FocusedComponentIndex,
                    // So the price pane's status block is measured with its symbol line.
                    state.Identity,
                    // So each pane's status band is as tall as the DOM text ChartArea draws in
                    // it, which grows with Settings > Appearance > Text size.
                    (_settings?.UiScale ?? 100) / 100f,
                    lead, chosen, state.ChartStyle, state.ScaleMode, state.IsPriceInverted,
                    // Settings > Appearance > Draw day separators.
                    _settings?.ShowDaySeparators == true,
                    // Settings > Appearance > Draw headline markers.
                    headlineMarkers);
            }
            catch { /* keep the last good frame */ }
        }

        private IReadOnlyList<(int, bool)>? HeadlineMarkers(WorkspaceState state)
        {
            if (_headlineMap == null || (_settings?.ShowHeadlineMarkers ?? true) != true) return null;
            var placements = _headlineMap.For(state);
            if (placements == null || placements.Count == 0) return null;
            var markers = HeadlineMarkerPainter.Markers(placements, state.ViewportStartIndex, VisibleBarCount(state));
            return markers.Count == 0 ? null : markers;
        }

        /// <summary>
        /// The number of bars the renderer's visible slice holds: <c>ChartRenderer.Render</c> takes
        /// <c>viewportLength</c> bars at the live edge minus the right margin, or the whole
        /// viewport when panned back, never past the end of the series.
        /// </summary>
        internal static int VisibleBarCount(WorkspaceState state)
        {
            int dataCount = state.Data?.Count ?? 0;
            if (dataCount <= 0 || state.ViewportLength <= 0) return 0;
            int effectiveWindow = Math.Max(1, state.ViewportLength - state.RightMarginBars);
            int lastEffectiveDataIdx = state.ViewportStartIndex + effectiveWindow - 1;
            bool atLiveEdge = (dataCount - 1) <= lastEffectiveDataIdx;
            int takeCount = atLiveEdge ? effectiveWindow : state.ViewportLength;
            int available = Math.Max(0, dataCount - state.ViewportStartIndex);
            return Math.Min(takeCount, available);
        }

        /// <summary>
        /// The formations to draw this frame, or null when the drawing is switched off.
        ///
        /// <para>
        /// Resolved here rather than inside the renderer because only this layer has the whole
        /// series and the chart's identity. The renderer sees just the visible slice, and
        /// detecting on a moving window would make formations appear and disappear as the user
        /// pans.
        /// </para>
        /// </summary>
        internal (IReadOnlyList<(Analysis.ChartPatternKind, DateTime, DateTime)>? Lead,
                  (Analysis.ChartPatternKind, DateTime, DateTime)? Chosen)
            Lead(WorkspaceState state, IReadOnlyList<Analysis.ChartPattern>? formations)
        {
            if (formations == null || formations.Count == 0) return (null, null);

            // The order the speech reads in at the cursor: the formation a landing there names
            // (ChartPatternNarrator.Landing — the semicolon choice when it is at the bar), then the
            // rest at the cursor as ranked there. The layer draws these first, so the
            // fully-labelled formation is the one being read; a choice elsewhere is labelled
            // "chosen" wherever it is drawn, but does not lead. Cody, 2026-11-13: "whatever
            // pattern is selected, it must visually on screen on the chart be correct as well as
            // correct through speech".
            string key = Analysis.ChartPatternCache.KeyFor(state.Identity);
            var chosen = _patternFocus?.PinnedIn(key, formations);
            var here = Analysis.ChartPatternNarrator.ByDominance(
                Analysis.ChartPatternNarrator.AtBar(formations, state.CurrentDataIndex)).ToList();
            var lead = new List<(Analysis.ChartPatternKind, DateTime, DateTime)>();
            if (Analysis.ChartPatternNarrator.Landing(here, state.CurrentDataIndex, chosen?.Identity) is { } first)
                lead.Add(first.Identity);
            foreach (var p in here)
                if (!lead.Contains(p.Identity)) lead.Add(p.Identity);
            return (lead, chosen?.Identity);
        }

        private IReadOnlyList<Analysis.ChartPattern>? Formations(ChartIdentity id, IReadOnlyList<Ohlcv>? data)
        {
            if (_patternCache == null || data == null) return null;
            if (_settings?.ShowChartPatternVisuals != true) return null;
            return _patternCache.For(id, data);
        }
    }
}
