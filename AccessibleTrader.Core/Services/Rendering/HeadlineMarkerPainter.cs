using AccessibleTrader.Core.Services.Headlines;
using AccessibleTrader.Core.Services.MarketEvents;
using SkiaSharp;

namespace AccessibleTrader.Core.Services.Rendering
{
    /// <summary>
    /// A small triangle under each bar that carries a news headline, so a sighted helper or a
    /// low-vision reader can see where the news is without hearing it. The arrow keys already
    /// speak the headline; the marker only draws what is spoken.
    ///
    /// <para>
    /// Shape and size tell the levels apart, not colour: an important headline (High) gets a
    /// filled triangle 10 px x density tall and wide; any other gets a hollow triangle at 80% of
    /// that size with a 1.5 px x density outline. The ink is <see cref="FormationInk"/>.Text,
    /// held to 4.5:1 on every theme, with a background halo behind it so a wick or volume bar
    /// does not hide it. No text is drawn in the image.
    /// </para>
    ///
    /// <para>
    /// Price pane only, after the data layers. Brick charts never reach here: the bar map returns
    /// no placements for them.
    /// </para>
    /// </summary>
    public static class HeadlineMarkerPainter
    {
        internal const float ImportantSizePx = 10f;
        internal const float PlainSizePx = 8f;
        internal const float PlainStrokePx = 1.5f;
        internal const float BottomGapPx = 2f;

        /// <summary>
        /// One entry per bar that has at least one headline, in local bar coordinates (global
        /// bar index minus <paramref name="viewportStart"/>), only inside
        /// <c>[0, visibleCount)</c>. <c>Important</c> is true when ANY headline on the bar is
        /// <see cref="MarketEventImportance.High"/>. Sorted by index, no duplicates.
        /// </summary>
        internal static List<(int LocalIndex, bool Important)> Markers(
            IReadOnlyList<HeadlineBarPlacement> placements, int viewportStart, int visibleCount)
        {
            var byBar = new SortedDictionary<int, bool>();
            if (placements == null) return new List<(int LocalIndex, bool Important)>();
            foreach (var p in placements)
            {
                int local = p.BarIndex - viewportStart;
                if (local < 0 || local >= visibleCount) continue;
                bool important = p.Record.Importance == MarketEventImportance.High;
                if (byBar.TryGetValue(local, out bool already))
                    byBar[local] = already || important;
                else
                    byBar[local] = important;
            }
            return byBar.Select(kv => (kv.Key, kv.Value)).ToList();
        }

        /// <summary>The x the candle renderer uses for local bar <paramref name="localIndex"/>.</summary>
        internal static float BarCentreX(RenderContext ctx, int localIndex)
        {
            float barWidth = ctx.Width / ctx.ViewportLength;
            float xRaw = (localIndex * barWidth) + (barWidth / 2f);
            return (float)Math.Floor(xRaw) + 0.5f;
        }

        /// <summary>
        /// Draws the markers on the price pane. Overlapping markers (zoomed far out) are thinned:
        /// a later marker is drawn only when its centre is at least a marker width from the last
        /// drawn one, except that an Important marker always replaces a plain one it would cover.
        /// </summary>
        public static void Paint(RenderContext ctx, IReadOnlyList<(int LocalIndex, bool Important)> markers)
        {
            if (markers == null || markers.Count == 0) return;
            if (ctx.PaneName != "Main") return;

            float d = ctx.Density;
            var ink = FormationInk.For(ctx.Theme).Text;
            var chosen = new List<(float X, bool Important, float Width)>();

            // Choose first, paint second: an Important marker later in the list wins over a
            // plain one it overlaps, so the plain one must not be painted at all.
            foreach (var m in markers.OrderBy(m => m.LocalIndex))
            {
                float width = (m.Important ? ImportantSizePx : PlainSizePx) * d;
                float x = BarCentreX(ctx, m.LocalIndex);

                if (m.Important)
                    chosen.RemoveAll(e => !e.Important && Math.Abs(e.X - x) < Math.Max(width, e.Width));
                if (chosen.Any(e => Math.Abs(e.X - x) < Math.Max(width, e.Width))) continue;
                chosen.Add((x, m.Important, width));
            }

            foreach (var marker in chosen)
            {
                float size = (marker.Important ? ImportantSizePx : PlainSizePx) * d;
                float baseY = ctx.PaneRect.Bottom - BottomGapPx * d;
                float half = size / 2f;
                using var path = new SKPath();
                path.MoveTo(marker.X - half, baseY);
                path.LineTo(marker.X + half, baseY);
                path.LineTo(marker.X, baseY - size);
                path.Close();

                float strokeWidth = (marker.Important ? 0f : PlainStrokePx * d);
                using var paint = new SKPaint
                {
                    IsAntialias = true,
                    StrokeJoin = SKStrokeJoin.Miter,
                };

                // Halo first: one density-unit around the shape, in the chart's background.
                paint.Color = ctx.Theme.Background;
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = strokeWidth + 2f * d;
                ctx.Canvas.DrawPath(path, paint);

                paint.Color = ink;
                if (marker.Important)
                {
                    paint.Style = SKPaintStyle.Fill;
                    ctx.Canvas.DrawPath(path, paint);
                }
                else
                {
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = strokeWidth;
                    ctx.Canvas.DrawPath(path, paint);
                }
            }
        }
    }
}
