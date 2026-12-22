using SkiaSharp;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Theming;

namespace AccessibleTrader.Core.Services.Rendering
{
    public static class StandardRenderers
    {
        // ── Visual accessibility overrides (Phase D) ─────────────────────────

        /// <summary>
        /// Deuteranopia/protanopia-safe direction pair used when
        /// <see cref="ChartTheme.ColorVisionSafe"/> is on: up = blue, down =
        /// orange — the standard colorblind-friendly trading convention.
        /// Public so tests (and docs) can pin the exact values.
        /// </summary>
        public static readonly SKColor ColorVisionUp = new(64, 156, 255);
        public static readonly SKColor ColorVisionDown = new(255, 160, 32);

        /// <summary>
        /// When the color-vision override is on, replaces a resolved up/down
        /// pair with the safe pair. An override mode by design (like OS
        /// high-contrast): it takes precedence over per-component colors so
        /// the toggle is one switch, not a per-indicator recoloring chore.
        /// </summary>
        internal static (SKColor up, SKColor down) ApplyColorVision(ChartTheme theme, SKColor up, SKColor down)
            => theme.ColorVisionSafe ? (ColorVisionUp, ColorVisionDown) : (up, down);

        // ── Per-bar color helpers ─────────────────────────────────────────────

        /// <summary>
        /// Resolves the per-bar color for a component at the given data index.
        /// Returns <c>null</c> when the component has no ColorRules (use static paint).
        /// </summary>
        // Internal (not private): direct color-rule tests via InternalsVisibleTo.
        internal static SKColor? ResolveBarColor(ComponentConfig comp, double[] data, int dataIdx)
        {
            if (comp.ColorRules == null || comp.ColorRules.Count == 0) return null;
            if (dataIdx >= data.Length || double.IsNaN(data[dataIdx])) return null;

            double val = data[dataIdx];
            double prev = (dataIdx > 0 && !double.IsNaN(data[dataIdx - 1])) ? data[dataIdx - 1] : val;

            foreach (var rule in comp.ColorRules)
            {
                bool match = rule.Condition switch
                {
                    ColorCondition.AboveZero  => val >= 0,
                    ColorCondition.BelowZero  => val < 0,
                    ColorCondition.Rising     => val > prev,
                    ColorCondition.Falling    => val < prev,
                    ColorCondition.AboveLevel => val > rule.Level,
                    ColorCondition.BelowLevel => val <= rule.Level,
                    _                         => false,
                };
                if (match && SKColor.TryParse(rule.ColorHex, out var c)) return c;
            }
            return null;
        }

        // ── The colour a marker is painted, for the renderers and for speech ──
        //
        // "Say what signals look like" (MarkerLook) names the colour of the marker on a bar, and it
        // must name the colour the chart PAINTED, not the one the provider declared: a colour rule
        // or a Money Flow dot's sign repaints it per bar. So the per-bar choices live here, and the
        // renderers below take them from here too.

        /// <summary>Money Flow's zero-line dot: green-teal at or above zero, red below.</summary>
        internal static readonly SKColor ZeroDotUp   = new(38, 198, 130, 210);
        internal static readonly SKColor ZeroDotDown = new(255, 82, 82, 210);

        // Gradient anchor colours matching real Market Cipher A palette:
        //   teal (#00FF9F) = oversold/bearish WT (deeply negative)
        //   gray (#90A4AE) = neutral midpoint (WT near zero)
        //   red  (#FF3D00) = overbought/bullish WT (deeply positive)
        // gradAlpha = 230 (~90%) so dots are clearly visible against the chart background.
        private static readonly SKColor GradTeal = new(0, 255, 159);
        private static readonly SKColor GradGray = new(144, 164, 174);
        private static readonly SKColor GradRed  = new(255, 61, 0);
        private const byte GradAlpha = 230;

        /// <summary>A Dot's colour from its "_color" companion (Cipher A's WT Momentum ribbon).</summary>
        internal static SKColor DotGradientColor(double companion)
        {
            double wt = Math.Clamp(companion, -100.0, 100.0);
            // Power curve (exponent 0.6) saturates color faster at moderate WT values
            // so common readings of ±30–50 render vividly rather than near-gray.
            float t = (float)Math.Pow(Math.Abs(wt) / 100.0, 0.6);
            SKColor to = wt < 0 ? GradTeal : GradRed;
            return new SKColor(
                (byte)(GradGray.Red   + (to.Red   - GradGray.Red)   * t),
                (byte)(GradGray.Green + (to.Green - GradGray.Green) * t),
                (byte)(GradGray.Blue  + (to.Blue  - GradGray.Blue)  * t),
                GradAlpha);
        }

        /// <summary>The component's own colour, as <see cref="StylingService.GetPaint"/> makes it.</summary>
        internal static SKColor StaticColor(ComponentConfig comp) =>
            SKColor.TryParse(comp.ColorHex, out var c) ? c : SKColors.White;

        /// <summary>
        /// A Pine output's per-bar ARGB colour from its <c>_argb</c> companion.
        /// Returns false when the component has no companion (existing behaviour); true when the
        /// script supplies colours, with <paramref name="colour"/> null where the colour is na
        /// (the bar is not drawn, though its value is still a value).
        /// </summary>
        internal static bool TryPineArgb(ChartSeries series, ComponentConfig comp, int dataIdx, out SKColor? colour)
        {
            var argb = series.GetComponentData(comp.Name + ComponentCompanions.Argb);
            if (argb.Length == 0)
            {
                colour = null;
                return false;
            }
            if (dataIdx < 0 || dataIdx >= argb.Length || double.IsNaN(argb[dataIdx]))
            {
                colour = null;
                return true;
            }
            double packed = argb[dataIdx];
            colour = packed < 0 || packed > uint.MaxValue ? (SKColor?)null : new SKColor((uint)packed);
            return true;
        }

        /// <summary>Per-bar override for a marker, or the existing rule/paint colour.</summary>
        internal static bool MarkerPaint(ChartSeries series, ComponentConfig comp, double[] data, int dataIdx,
            SKPaint paint, out SKColor colour)
        {
            if (TryPineArgb(series, comp, dataIdx, out var pine))
            {
                if (pine is null) { colour = SKColors.Transparent; return false; }
                colour = pine.Value;
                return true;
            }
            colour = ResolveBarColor(comp, data, dataIdx) ?? paint.Color;
            return true;
        }

        /// <summary>
        /// The colour a marker component is painted at <paramref name="dataIdx"/>: a ZeroDot by its
        /// sign, a Dot by its "_color" companion when it has one, otherwise the first matching colour
        /// rule, otherwise the component's own colour.
        /// </summary>
        internal static SKColor MarkerColorAt(ChartSeries series, ComponentConfig comp, int dataIdx)
        {
            if (TryPineArgb(series, comp, dataIdx, out var pine))
                return pine ?? SKColors.Transparent;
            var data = series.GetComponentData(comp.Name);
            double val = data != null && dataIdx >= 0 && dataIdx < data.Length ? data[dataIdx] : double.NaN;
            if (comp.DisplayType == ComponentDisplayType.ZeroDot)
                return val >= 0 ? ZeroDotUp : ZeroDotDown;
            if (comp.DisplayType == ComponentDisplayType.Dot)
            {
                var colorData = series.GetComponentData(comp.Name + "_color");
                if (colorData != null && dataIdx >= 0 && dataIdx < colorData.Length && !double.IsNaN(colorData[dataIdx]))
                    return DotGradientColor(colorData[dataIdx]);
            }
            return (data != null ? ResolveBarColor(comp, data, dataIdx) : null) ?? StaticColor(comp);
        }

        /// <summary>
        /// The colour a line or area component is painted at <paramref name="dataIdx"/>, by the
        /// same precedence <see cref="RenderLine"/> uses: colour rules, then a sibling comparison,
        /// then a polarity split, otherwise the component's own colour; a ZeroArea by its sign, as
        /// <see cref="RenderZeroArea"/> paints it. For speech (MarkerLook):
        /// "Orange line." must name the colour on the chart.
        /// </summary>
        internal static SKColor LineColorAt(ChartSeries series, ComponentConfig comp, int dataIdx)
        {
            if (TryPineArgb(series, comp, dataIdx, out var pine))
                return pine ?? SKColors.Transparent;
            var data = series.GetComponentData(comp.Name);
            double val = data != null && dataIdx >= 0 && dataIdx < data.Length ? data[dataIdx] : double.NaN;
            SKColor own = StaticColor(comp);
            if (comp.DisplayType == ComponentDisplayType.ZeroArea)
                return !double.IsNaN(val) && val < 0 && SKColor.TryParse(comp.ColorHexSecondary, out var neg) ? neg : own;
            if (comp.ColorRules is { Count: > 0 })
                return (data != null ? ResolveBarColor(comp, data, dataIdx) : null) ?? own;
            // A wave filled per side (Cipher B's money flow and wave gap) is painted by
            // RenderHistogramArea in its two colours, split at ColorBaseline, whatever
            // UsePolarityColoring says (DataLayer routes it there before RenderLine).
            if (comp.AreaBySign && comp.IsAreaFillInEffect() && !double.IsNaN(val))
            {
                var (up, down) = DirectionalBarColors(null, comp);
                return val >= comp.ColorBaseline ? up : down;
            }
            if (!string.IsNullOrEmpty(comp.ColorAboveComponent))
                return ColorAgainstSibling(comp, series, dataIdx, val) ?? own;
            if (WantsPolaritySplit(comp) && !double.IsNaN(val))
                return PolarityColor(comp, val, own);
            return own;
        }

        // ── Sentiment phase colors for CandleColor overlay (Cipher S) ──────────
        // Index 0 = Max Fear … 10 = Max Euphoria.  Matches the 11-phase legend in
        // the Market Cycle Highs & Lows design: fear → cool hues, greed → warm hues.
        private static readonly SKColor[] PhaseColors =
        {
            SKColor.Parse("#00E676"),  // 0  Max Fear       — bright green (buy signal)
            SKColor.Parse("#00E5FF"),  // 1  Fear           — cyan
            SKColor.Parse("#00BCD4"),  // 2  Concern        — teal
            SKColor.Parse("#2196F3"),  // 3  Caution        — blue
            SKColor.Parse("#9C27B0"),  // 4  Mild Caution   — purple
            SKColor.Parse("#FFF176"),  // 5  Neutral        — pale yellow
            SKColor.Parse("#FFD54F"),  // 6  Mild Greed     — yellow
            SKColor.Parse("#FF9800"),  // 7  Greed          — orange
            SKColor.Parse("#FF5722"),  // 8  High Greed     — orange-red
            SKColor.Parse("#F44336"),  // 9  Extreme Greed  — red
            SKColor.Parse("#E91E63"),  // 10 Max Euphoria   — hot pink
        };

        /// <summary>Returns the SKColor for a sentiment phase index (0–10). Clamps out-of-range values.</summary>
        public static SKColor GetPhaseColor(int phaseIndex)
            => PhaseColors[Math.Clamp(phaseIndex, 0, PhaseColors.Length - 1)];

        // Phase 4 (2026-04-09): the degenerate-OHLCV detection hack
        // (IsDegenerateOhlcv + RenderCandlesAsLine) was removed after analytics
        // providers stopped masquerading as OHLCV. Single-value analytics providers
        // now seed a real Price indicator (CoreSeriesIds.Price) instead of faking a
        // Candles series with O=H=L=C, so there's no degenerate input reaching this
        // file. If you're digging for that fallback in git history, search for
        // "IsDegenerateOhlcv" before commit d5e2f325's descendants.

        /// <summary>
        /// The Line and Area chart types' whole picture: one line through the raw close of every
        /// visible bar, with the Area type's fill dropping from the line to the pane floor.
        ///
        /// <para>
        /// It reads <see cref="RenderContext.Data"/>, which the renderer has already sliced to
        /// the viewport. On these chart types the reducer clears Heikin-Ashi, and the renderer
        /// also skips its transform, so these are the real closes rather than an HA average.
        /// The fill fades to transparent at the bottom instead of ending on a hard edge; the
        /// <see cref="ComponentDisplayType.Gradient"/> path fills flat to the zero baseline,
        /// which is the pane floor for a price series but not a fade, so this reuses that
        /// picture's shape rather than its paint.
        /// </para>
        /// </summary>
        public static void RenderPriceLine(RenderContext ctx, bool area)
        {
            var data = ctx.Data;
            if (data == null || data.Count == 0 || ctx.ViewportLength <= 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2f;
            SKColor color = ctx.Theme.PriceChartLine;

            float X(int i) => i * barWidth + halfBar;
            float Y(double close) => ChartMath.MapY(close, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);

            using var linePath = new SKPath();
            bool first = true;
            for (int i = 0; i < ctx.ViewportLength && i < data.Count; i++)
            {
                double close = data[i].Close;
                if (double.IsNaN(close)) { first = true; continue; }
                if (first) { linePath.MoveTo(X(i), Y(close)); first = false; }
                else linePath.LineTo(X(i), Y(close));
            }

            if (area)
            {
                // One polygon per RUN of closes, each dropping to the floor at its own first and
                // last bar — the same shape RenderLine uses, so a gap never becomes a filled
                // triangle across the warm-up and the future margin stays empty.
                using var fillPath = new SKPath();
                bool run = false;
                float runLastX = 0f;
                void CloseRun()
                {
                    if (!run) return;
                    fillPath.LineTo(runLastX, ctx.Bottom);
                    fillPath.Close();
                    run = false;
                }
                for (int i = 0; i < ctx.ViewportLength && i < data.Count; i++)
                {
                    double close = data[i].Close;
                    if (double.IsNaN(close)) { CloseRun(); continue; }
                    float x = X(i);
                    if (!run) { fillPath.MoveTo(x, ctx.Bottom); run = true; }
                    fillPath.LineTo(x, Y(close));
                    runLastX = x;
                }
                CloseRun();

                using var shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, ctx.Top), new SKPoint(0, ctx.Bottom),
                    new[] { color.WithAlpha(110), color.WithAlpha(0) }, null, SKShaderTileMode.Clamp);
                using var fillPaint = new SKPaint { Shader = shader, Style = SKPaintStyle.Fill, IsAntialias = true };
                ctx.Canvas.DrawPath(fillPath, fillPaint);
            }

            using var linePaint = new SKPaint
            {
                Color = color,
                StrokeWidth = 2f * ctx.Density,
                Style = SKPaintStyle.Stroke,
                IsAntialias = true,
                StrokeJoin = SKStrokeJoin.Round,
                StrokeCap = SKStrokeCap.Round,
            };
            ctx.Canvas.DrawPath(linePath, linePaint);
        }

        /// <summary>
        /// Kagi: each line a vertical stroke at its bar from where it starts to where it ends,
        /// joined to the next by a horizontal at its end (the shoulder or waist). Thick lines draw
        /// wide in the up colour, thin ones narrow in the down colour, and a line that turns is
        /// split at the price it turned — the same thick and thin the speech reads
        /// (<see cref="Charts.KagiLines"/>). Colours are the body's, as on every built chart.
        /// </summary>
        public static void RenderKagi(RenderContext ctx, ChartSeries series)
        {
            var data = ctx.Data;
            if (data == null || data.Count == 0 || ctx.ViewportLength <= 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2f;
            float X(int i) => i * barWidth + halfBar;
            float Y(double price) => ChartMath.MapY(price, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);

            var part = series.Components.FirstOrDefault(c => c.DisplayType == ComponentDisplayType.Brick);
            SKColor thickColor = ctx.Theme.CandleBullishBody;
            SKColor thinColor = ctx.Theme.CandleBearishBody;
            if (part is { IsUserStyled: true })
            {
                SKColor.TryParse(part.ColorHex, out thickColor);
                SKColor.TryParse(part.ColorHexSecondary, out thinColor);
            }
            (thickColor, thinColor) = ApplyColorVision(ctx.Theme, thickColor, thinColor);

            using var thick = new SKPaint
            {
                Color = thickColor, StrokeWidth = 3f * ctx.Density, Style = SKPaintStyle.Stroke,
                IsAntialias = true, StrokeCap = SKStrokeCap.Square,
            };
            using var thin = new SKPaint
            {
                Color = thinColor, StrokeWidth = 1.25f * ctx.Density, Style = SKPaintStyle.Stroke,
                IsAntialias = true, StrokeCap = SKStrokeCap.Square,
            };

            Charts.KagiLines.Look LookAt(int i)
            {
                int abs = ctx.ViewportStart + i;
                return ctx.KagiLooks != null && abs >= 0 && abs < ctx.KagiLooks.Count
                    ? ctx.KagiLooks[abs]
                    : Charts.KagiLines.At(data, i);
            }

            int count = Math.Min(ctx.ViewportLength, data.Count);
            for (int i = 0; i < count; i++)
            {
                var line = data[i];
                if (double.IsNaN(line.Open) || double.IsNaN(line.Close)) continue;
                var look = LookAt(i);
                float x = X(i);

                // The line before, off the left edge: its shoulder still reaches this line.
                if (i == 0 && ctx.ViewportStart > 0)
                    ctx.Canvas.DrawLine(x - barWidth, Y(line.Open), x, Y(line.Open), look.ThickAtStart ? thick : thin);

                if (look.Turned)
                {
                    ctx.Canvas.DrawLine(x, Y(line.Open), x, Y(look.TurnAt), look.ThickAtStart ? thick : thin);
                    ctx.Canvas.DrawLine(x, Y(look.TurnAt), x, Y(line.Close), look.ThickAtEnd ? thick : thin);
                }
                else
                {
                    ctx.Canvas.DrawLine(x, Y(line.Open), x, Y(line.Close), look.ThickAtEnd ? thick : thin);
                }

                if (i + 1 < data.Count)
                    ctx.Canvas.DrawLine(x, Y(line.Close), X(i + 1), Y(line.Close), look.ThickAtEnd ? thick : thin);
            }
        }

        /// <summary>
        /// Point and figure: each column a stack of marks at its bar, one per box, X going up and
        /// O going down, from the level it moved from to its newest box — the same boxes the
        /// speech counts (<see cref="Charts.PriceSeriesShape.PnfBoxesKey"/>). Colours are the
        /// body's, as on every built chart. Where a box is too short on screen to hold a mark, the
        /// column is drawn as a plain bar, which is what the marks would blur into.
        /// </summary>
        public static void RenderPointFigure(RenderContext ctx, ChartSeries series)
        {
            var data = ctx.Data;
            if (data == null || data.Count == 0 || ctx.ViewportLength <= 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfMark = Math.Max(0.5f, barWidth * 0.4f);
            float X(int i) => i * barWidth + barWidth / 2f;
            float Y(double price) => ChartMath.MapY(price, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);

            var part = series.Components.FirstOrDefault(c => c.DisplayType == ComponentDisplayType.Brick);
            SKColor upColor = ctx.Theme.CandleBullishBody;
            SKColor downColor = ctx.Theme.CandleBearishBody;
            if (part is { IsUserStyled: true })
            {
                SKColor.TryParse(part.ColorHex, out upColor);
                SKColor.TryParse(part.ColorHexSecondary, out downColor);
            }
            (upColor, downColor) = ApplyColorVision(ctx.Theme, upColor, downColor);

            series.Data.ComponentData.TryGetValue(Charts.PriceSeriesShape.PnfBoxesKey, out var boxes);
            int Boxes(int i)
            {
                int abs = ctx.ViewportStart + i;
                return boxes != null && abs >= 0 && abs < boxes.Length && double.IsFinite(boxes[abs])
                    ? (int)boxes[abs]
                    : 0;
            }

            using var up = new SKPaint
            {
                Color = upColor, StrokeWidth = 1.5f * ctx.Density, Style = SKPaintStyle.Stroke,
                IsAntialias = true, StrokeCap = SKStrokeCap.Round,
            };
            using var down = new SKPaint
            {
                Color = downColor, StrokeWidth = 1.5f * ctx.Density, Style = SKPaintStyle.Stroke,
                IsAntialias = true,
            };

            // The plain bar a column becomes when its marks would blur is solid, as they would be.
            using var upFill = new SKPaint { Color = upColor, Style = SKPaintStyle.Fill, IsAntialias = true };
            using var downFill = new SKPaint { Color = downColor, Style = SKPaintStyle.Fill, IsAntialias = true };

            int count = Math.Min(ctx.ViewportLength, data.Count);
            for (int i = 0; i < count; i++)
            {
                var column = data[i];
                if (double.IsNaN(column.Open) || double.IsNaN(column.Close)) continue;
                bool rising = column.Close >= column.Open;
                var paint = rising ? up : down;
                float x = X(i);
                int n = Boxes(i);
                double box = n > 0 ? Math.Abs(column.Close - column.Open) / n : 0;
                float boxPx = n > 0 ? Math.Abs(Y(column.Open) - Y(column.Open + box)) : 0;

                if (n == 0 || boxPx < 4f * ctx.Density)
                {
                    float top = Y(Math.Max(column.Open, column.Close)), bottom = Y(Math.Min(column.Open, column.Close));
                    ctx.Canvas.DrawRect(new SKRect(x - halfMark, top, x + halfMark, Math.Max(bottom, top + 1)),
                        rising ? upFill : downFill);
                    continue;
                }

                double step = rising ? box : -box;
                for (int k = 0; k < n; k++)
                {
                    float yA = Y(column.Open + step * k), yB = Y(column.Open + step * (k + 1));
                    float top = Math.Min(yA, yB) + 1f, bottom = Math.Max(yA, yB) - 1f;
                    if (rising)
                    {
                        ctx.Canvas.DrawLine(x - halfMark, top, x + halfMark, bottom, paint);
                        ctx.Canvas.DrawLine(x - halfMark, bottom, x + halfMark, top, paint);
                    }
                    else
                    {
                        ctx.Canvas.DrawOval(new SKRect(x - halfMark, top, x + halfMark, bottom), paint);
                    }
                }
            }
        }

        /// <summary>The price part's up and down colours: the theme's candle body colours, or
        /// the user's when the part is styled by hand, through the colour-vision setting.</summary>
        private static (SKColor Up, SKColor Down) PriceColours(RenderContext ctx, ComponentConfig? part)
        {
            SKColor up = ctx.Theme.CandleBullishBody, down = ctx.Theme.CandleBearishBody;
            if (part is { IsUserStyled: true })
            {
                SKColor.TryParse(part.ColorHex, out up);
                SKColor.TryParse(part.ColorHexSecondary, out down);
            }
            return ApplyColorVision(ctx.Theme, up, down);
        }

        /// <summary>
        /// Bars (OHLC): a vertical stroke from the high to the low, the open a tick to the left
        /// and the close a tick to the right, in the up colour when the close is at or above the
        /// open — the four prices the bar's speech reads.
        /// </summary>
        public static void RenderOhlcBars(RenderContext ctx, ChartSeries series)
        {
            var data = ctx.Data;
            if (data == null || data.Count == 0 || ctx.ViewportLength <= 0) return;
            float barWidth = ctx.Width / ctx.ViewportLength;
            float tick = Math.Max(1f, (float)Math.Floor(barWidth * 0.35f));
            float Y(double price) => ChartMath.MapY(price, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            var (upColor, downColor) = PriceColours(ctx, series.Components.FirstOrDefault(c => c.Name == Charts.PriceSeriesShape.BarPart));
            using var up = new SKPaint { Color = upColor, StrokeWidth = Math.Max(1f, 1.5f * ctx.Density), Style = SKPaintStyle.Stroke, IsAntialias = false };
            using var down = new SKPaint { Color = downColor, StrokeWidth = Math.Max(1f, 1.5f * ctx.Density), Style = SKPaintStyle.Stroke, IsAntialias = false };

            int count = Math.Min(ctx.ViewportLength, data.Count);
            for (int i = 0; i < count; i++)
            {
                var bar = data[i];
                if (double.IsNaN(bar.High) || double.IsNaN(bar.Low)) continue;
                float x = (float)Math.Floor(i * barWidth + barWidth / 2f) + 0.5f;
                var paint = bar.Close >= bar.Open ? up : down;
                ctx.Canvas.DrawLine(x, Y(bar.High), x, Y(bar.Low), paint);
                if (!double.IsNaN(bar.Open)) ctx.Canvas.DrawLine(x - tick, Y(bar.Open), x, Y(bar.Open), paint);
                if (!double.IsNaN(bar.Close)) ctx.Canvas.DrawLine(x, Y(bar.Close), x + tick, Y(bar.Close), paint);
            }
        }

        /// <summary>
        /// High-low: each bar a solid block from its high to its low, no open, no close and no
        /// direction — the range its speech and its weight carry. One colour, the up body's.
        /// </summary>
        public static void RenderHighLow(RenderContext ctx, ChartSeries series)
        {
            var data = ctx.Data;
            if (data == null || data.Count == 0 || ctx.ViewportLength <= 0) return;
            float barWidth = ctx.Width / ctx.ViewportLength;
            float half = Math.Max(0.5f, (float)Math.Floor(barWidth * 0.3f));
            float Y(double price) => ChartMath.MapY(price, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            var (color, _) = PriceColours(ctx, series.Components.FirstOrDefault(c => c.Name == Charts.PriceSeriesShape.HighLowPart));
            using var fill = new SKPaint { Color = color, Style = SKPaintStyle.Fill, IsAntialias = false };

            int count = Math.Min(ctx.ViewportLength, data.Count);
            for (int i = 0; i < count; i++)
            {
                var bar = data[i];
                if (double.IsNaN(bar.High) || double.IsNaN(bar.Low)) continue;
                float x = (float)Math.Floor(i * barWidth + barWidth / 2f) + 0.5f;
                float top = Y(bar.High), bottom = Y(bar.Low);
                ctx.Canvas.DrawRect(new SKRect(x - half, top, x + half, Math.Max(bottom, top + 1)), fill);
            }
        }

        /// <summary>
        /// Baseline: the close line, green above the base and red below, each side filled to the
        /// base, and the base itself a dashed line (<see cref="Charts.PriceSeriesShape.BaselineBase"/>,
        /// the one rule the sound and the speech read it by). A segment that crosses the base is
        /// split where it crosses, so the colour changes exactly at the base.
        /// </summary>
        public static void RenderBaseline(RenderContext ctx, ChartSeries series)
        {
            var data = ctx.Data;
            if (data == null || data.Count == 0 || ctx.ViewportLength <= 0) return;
            double basePrice = Charts.PriceSeriesShape.BaselineBase(series, ctx.ViewportStart);
            if (!double.IsFinite(basePrice)) { RenderPriceLine(ctx, area: false); return; }

            float barWidth = ctx.Width / ctx.ViewportLength;
            float X(int i) => i * barWidth + barWidth / 2f;
            float Y(double price) => ChartMath.MapY(price, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            float baseY = Y(basePrice);
            var (upColor, downColor) = PriceColours(ctx, series.Components.FirstOrDefault(c => c.Name == Charts.PriceSeriesShape.BaselinePart));

            using var abovePath = new SKPath();
            using var belowPath = new SKPath();
            using var aboveFill = new SKPath();
            using var belowFill = new SKPath();

            // Each segment, split at the base where it crosses, goes to its side's line and fill.
            void Segment(float x1, float y1, float x2, float y2, bool above)
            {
                var line = above ? abovePath : belowPath;
                var fill = above ? aboveFill : belowFill;
                line.MoveTo(x1, y1); line.LineTo(x2, y2);
                fill.MoveTo(x1, baseY); fill.LineTo(x1, y1); fill.LineTo(x2, y2); fill.LineTo(x2, baseY); fill.Close();
            }

            int count = Math.Min(ctx.ViewportLength, data.Count);
            int prev = -1;
            for (int i = 0; i < count; i++)
            {
                double close = data[i].Close;
                if (double.IsNaN(close)) { prev = -1; continue; }
                if (prev >= 0)
                {
                    double c0 = data[prev].Close;
                    float x0 = X(prev), y0 = Y(c0), x1 = X(i), y1 = Y(close);
                    bool a0 = c0 >= basePrice, a1 = close >= basePrice;
                    if (a0 == a1) Segment(x0, y0, x1, y1, a0);
                    else
                    {
                        float t = (float)((basePrice - c0) / (close - c0));
                        float xc = x0 + (x1 - x0) * t;
                        Segment(x0, y0, xc, baseY, a0);
                        Segment(xc, baseY, x1, y1, a1);
                    }
                }
                prev = i;
            }

            using var aboveShade = new SKPaint { Color = upColor.WithAlpha(60), Style = SKPaintStyle.Fill, IsAntialias = true };
            using var belowShade = new SKPaint { Color = downColor.WithAlpha(60), Style = SKPaintStyle.Fill, IsAntialias = true };
            ctx.Canvas.DrawPath(aboveFill, aboveShade);
            ctx.Canvas.DrawPath(belowFill, belowShade);

            using var dash = SKPathEffect.CreateDash(new[] { 4f * ctx.Density, 4f * ctx.Density }, 0);
            using var basePaint = new SKPaint
            {
                Color = ctx.Theme.PriceChartLine.WithAlpha(160), StrokeWidth = 1f * ctx.Density,
                Style = SKPaintStyle.Stroke, PathEffect = dash, IsAntialias = true,
            };
            ctx.Canvas.DrawLine(0, baseY, ctx.Width, baseY, basePaint);

            using var aboveLine = new SKPaint { Color = upColor, StrokeWidth = 2f * ctx.Density, Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeCap = SKStrokeCap.Round };
            using var belowLine = new SKPaint { Color = downColor, StrokeWidth = 2f * ctx.Density, Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeCap = SKStrokeCap.Round };
            ctx.Canvas.DrawPath(abovePath, aboveLine);
            ctx.Canvas.DrawPath(belowPath, belowLine);
        }

        /// <summary>
        /// HLC area: the high, close and low lines, with the band from the high down to the close
        /// shaded in the up colour and from the close down to the low in the down colour. A line
        /// the user has hidden is not drawn, and neither is the shade it bounds.
        /// </summary>
        public static void RenderHlcArea(RenderContext ctx, ChartSeries series)
        {
            var data = ctx.Data;
            if (data == null || data.Count == 0 || ctx.ViewportLength <= 0) return;
            float barWidth = ctx.Width / ctx.ViewportLength;
            float X(int i) => i * barWidth + barWidth / 2f;
            float Y(double price) => ChartMath.MapY(price, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            bool Shown(string name) => series.Components.Any(c => c.Name == name && c.IsVisible && c.IsDrawn);
            bool showHigh = Shown(Charts.PriceSeriesShape.HlcHighPart), showLow = Shown(Charts.PriceSeriesShape.HlcLowPart);
            var (upColor, downColor) = PriceColours(ctx, series.Components.FirstOrDefault(c => c.Name == Charts.PriceSeriesShape.HlcClosePart));
            int count = Math.Min(ctx.ViewportLength, data.Count);

            // One band between two prices of each bar, run by run so a gap is never filled.
            void Band(Func<Ohlcv, double> upper, Func<Ohlcv, double> lower, SKColor color)
            {
                using var path = new SKPath();
                int runStart = -1;
                void CloseRun(int end)
                {
                    if (runStart < 0) return;
                    for (int k = end; k >= runStart; k--) path.LineTo(X(k), Y(lower(data[k])));
                    path.Close();
                    runStart = -1;
                }
                for (int i = 0; i < count; i++)
                {
                    var b = data[i];
                    if (double.IsNaN(upper(b)) || double.IsNaN(lower(b))) { CloseRun(i - 1); continue; }
                    if (runStart < 0) { path.MoveTo(X(i), Y(upper(b))); runStart = i; }
                    else path.LineTo(X(i), Y(upper(b)));
                }
                CloseRun(count - 1);
                using var shade = new SKPaint { Color = color.WithAlpha(55), Style = SKPaintStyle.Fill, IsAntialias = true };
                ctx.Canvas.DrawPath(path, shade);
            }

            void Line(Func<Ohlcv, double> price, SKColor color, float width)
            {
                using var path = new SKPath();
                bool first = true;
                for (int i = 0; i < count; i++)
                {
                    double v = price(data[i]);
                    if (double.IsNaN(v)) { first = true; continue; }
                    if (first) { path.MoveTo(X(i), Y(v)); first = false; }
                    else path.LineTo(X(i), Y(v));
                }
                using var paint = new SKPaint { Color = color, StrokeWidth = width * ctx.Density, Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round };
                ctx.Canvas.DrawPath(path, paint);
            }

            if (showHigh) Band(b => b.High, b => b.Close, upColor);
            if (showLow) Band(b => b.Close, b => b.Low, downColor);
            if (showHigh) Line(b => b.High, upColor, 1f);
            if (showLow) Line(b => b.Low, downColor, 1f);
            Line(b => b.Close, ctx.Theme.PriceChartLine, 2f);
        }

        public static void RenderCandles(RenderContext ctx, ChartSeries series, SKPaint paint, double[]? phaseData = null,
            double[]? barColourData = null)
        {
            var data = ctx.Data;
            if (data == null || !data.Any()) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2.0f;

            // THE THEME OWNS CANDLE COLOUR, unless the user has picked one by hand.
            //
            // This used to read the component's ColorHex unconditionally, which comes from
            // indicator metadata — a hardcoded TradingView teal and salmon. The consequence was
            // that ChartTheme.CandleBullishBody was dead code for the main chart: a theme could
            // repaint the background, the grid, the axes and the whole application chrome, and
            // the candles stayed teal. Which is to say the one element people actually look at
            // was the one element the theme could not touch.
            // The body, or on a brick chart the brick part (PriceSeriesShape) — its colours are the body's.
            var bodyComp = series.Components.FirstOrDefault(c => c.DisplayType is ComponentDisplayType.Candle or ComponentDisplayType.Brick);
            SKColor bullish = ctx.Theme.CandleBullishBody;
            SKColor bearish = ctx.Theme.CandleBearishBody;
            if (bodyComp is { IsUserStyled: true })
            {
                SKColor.TryParse(bodyComp.ColorHex, out bullish);
                SKColor.TryParse(bodyComp.ColorHexSecondary, out bearish);
            }
            (bullish, bearish) = ApplyColorVision(ctx.Theme, bullish, bearish);
            bool hollowUp = ctx.Theme.HollowUpCandles;

            // Wick colour: the theme's rising and falling wick colours, like the body. A colour the
            // user picked for the wick in the Properties modal is one colour for every candle.
            // (Until 2026-11-20 every wick took the rising colour, so a falling candle had a green
            // wick and CandleBearishWick was dead code, as the body colours once were.)
            var wickComp = series.Components.FirstOrDefault(c => c.DisplayType == ComponentDisplayType.Wick);
            SKColor wickUp = ctx.Theme.CandleBullishWick, wickDown = ctx.Theme.CandleBearishWick;
            if (wickComp is { IsUserStyled: true } && !string.IsNullOrEmpty(wickComp.ColorHex))
            {
                SKColor.TryParse(wickComp.ColorHex, out wickUp);
                wickDown = wickUp;
            }
            else
            {
                (wickUp, wickDown) = ApplyColorVision(ctx.Theme, wickUp, wickDown);
            }
            float wickThickness = wickComp?.Thickness ?? 1f;

            bool hasPhaseOverride = phaseData != null && phaseData.Length > 0;

            // HOLLOW CANDLES (TradingView's): colour by the close against the previous close,
            // hollow when the close is at or above its own open. VOLUME CANDLES: each body as wide
            // as its volume against the heaviest bar in view, never under a sixth of the full width.
            series.Data.ComponentData.TryGetValue(Charts.PriceSeriesShape.HollowGreenKey, out var hollowGreen);
            series.Data.ComponentData.TryGetValue(Charts.PriceSeriesShape.VolumeKey, out var volumes);
            double volumePeak = 0;
            if (volumes != null)
                for (int i = 0; i < ctx.ViewportLength; i++)
                {
                    int abs = ctx.ViewportStart + i;
                    if (abs >= 0 && abs < volumes.Length && double.IsFinite(volumes[abs]))
                        volumePeak = Math.Max(volumePeak, volumes[abs]);
                }

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                if (i >= data.Count) break;

                var bar = data[i];
                int barAbs = ctx.ViewportStart + i;
                // Pixel-align the bar center to a half-pixel so the 1-px-wide
                // wick stroke and the body rect share a common visual axis.
                // Without this, float coordinates fell on arbitrary sub-pixel
                // positions and Skia's anti-aliasing produced asymmetric
                // wicks (offset by fractions of a pixel from the body center)
                // on thin-body doji-style candles at typical zoom levels.
                float xRaw = (i * barWidth) + halfBar;
                float x = (float)Math.Floor(xRaw) + 0.5f;

                float yOpen = ChartMath.MapY((double)bar.Open, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yHigh = ChartMath.MapY((double)bar.High, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yLow = ChartMath.MapY((double)bar.Low, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yClose = ChartMath.MapY((double)bar.Close, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);

                // Pine barcolor: paints body, wick and border on bars where its _argb is not na.
                SKColor? pineBarColour = null;
                if (!hasPhaseOverride && barColourData is { Length: > 0 } && barAbs >= 0 && barAbs < barColourData.Length
                    && !double.IsNaN(barColourData[barAbs]))
                    pineBarColour = new SKColor((uint)barColourData[barAbs]);

                // Determine body color — phase override suppresses default bullish/bearish coloring.
                SKColor bodyColor;
                if (pineBarColour is { } pineColour)
                {
                    bodyColor = pineColour;
                }
                else if (hasPhaseOverride)
                {
                    int absIdx = ctx.ViewportStart + i;
                    if (absIdx < phaseData!.Length && !double.IsNaN(phaseData[absIdx]))
                        bodyColor = GetPhaseColor((int)Math.Round(phaseData[absIdx]));
                    else
                        bodyColor = bar.Close >= bar.Open ? bullish : bearish;
                }
                else if (hollowGreen != null && barAbs >= 0 && barAbs < hollowGreen.Length)
                {
                    bodyColor = hollowGreen[barAbs] >= 0.5 ? bullish : bearish;
                }
                else
                {
                    bodyColor = bar.Close >= bar.Open ? bullish : bearish;
                }

                // Wick — hidden when a phase override is active (wicks clutter the color view;
                // OHLC range is conveyed via sonification and speech).
                if (!hasPhaseOverride)
                {
                    using var wickLease = SKPaintPool.Rent();
                    var wickPaint = wickLease.Paint;
                    // On hollow candles the wick is the candle's colour, as TradingView draws it.
                    wickPaint.Color = pineBarColour ?? (hollowGreen != null ? bodyColor : bar.Close >= bar.Open ? wickUp : wickDown);
                    wickPaint.Style = SKPaintStyle.Stroke;
                    wickPaint.StrokeWidth = pineBarColour.HasValue ? Math.Max(wickThickness, 1f * ctx.Density) : wickThickness;
                    ctx.Canvas.DrawLine(x, yHigh, x, yLow, wickPaint);
                }

                // Body
                float top = Math.Min(yOpen, yClose);
                float bottom = Math.Max(yOpen, yClose);
                float bodyHeight = Math.Max(1, bottom - top);

                using var bodyLease = SKPaintPool.Rent();
                var bodyPaint = bodyLease.Paint;
                bodyPaint.Color = bodyColor;
                // Hollow-up-candles accessibility mode: up-bodies are outlined, down
                // filled — direction readable by shape alone, no color perception
                // needed. Phase-colored candles stay filled (phase IS the message).
                bool drawHollow = pineBarColour is null && (hollowUp || hollowGreen != null) && !hasPhaseOverride && bar.Close >= bar.Open;
                bodyPaint.Style = drawHollow ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
                if (drawHollow) bodyPaint.StrokeWidth = 1.5f;
                // Pixel-align body edges so the rect is symmetric around the
                // same center as the wick stroke. Without flooring, the body's
                // left edge and width both drifted on sub-pixel boundaries and
                // the visual center no longer matched the wick's x.
                float bodyHalfWidth = (float)Math.Floor(barWidth * 0.4f);
                if (volumePeak > 0 && barAbs >= 0 && barAbs < volumes!.Length && double.IsFinite(volumes[barAbs]))
                    bodyHalfWidth = Math.Max(0.5f, (float)Math.Floor(barWidth * 0.48f * Math.Max(1.0 / 6.0, volumes[barAbs] / volumePeak)));
                float bodyLeft = x - bodyHalfWidth;
                float bodyWidthPx = bodyHalfWidth * 2f;
                ctx.Canvas.DrawRect(bodyLeft, top, bodyWidthPx, bodyHeight, bodyPaint);
                if (pineBarColour is { } border)
                {
                    using var borderLease = SKPaintPool.Rent();
                    var borderPaint = borderLease.Paint;
                    borderPaint.Color = border;
                    borderPaint.Style = SKPaintStyle.Stroke;
                    borderPaint.StrokeWidth = Math.Max(1f, ctx.Density);
                    borderPaint.IsAntialias = false;
                    ctx.Canvas.DrawRect(bodyLeft, top, bodyWidthPx, bodyHeight, borderPaint);
                }
            }
        }

        /// <summary>Pine bgcolor: a full-height column per bar from the component's _argb companion.</summary>
        public static void RenderBackgroundColor(RenderContext ctx, ChartSeries series, ComponentConfig comp)
        {
            var argb = series.GetComponentData(comp.Name + ComponentCompanions.Argb);
            if (argb.Length == 0 || ctx.ViewportLength <= 0) return;
            float barWidth = ctx.Width / ctx.ViewportLength;
            using var paint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = false };
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= argb.Length) break;
                double packed = argb[dataIdx];
                if (double.IsNaN(packed)) continue;
                paint.Color = new SKColor((uint)packed);
                ctx.Canvas.DrawRect(i * barWidth, ctx.Top, barWidth + 0.5f, ctx.Bottom - ctx.Top, paint);
            }
        }

        /// <summary>Pine plotcandle: candles from the component's own values and _open/_high/_low companions.</summary>
        public static void RenderScriptCandles(RenderContext ctx, ChartSeries series, ComponentConfig comp)
        {
            var close = series.GetComponentData(comp.Name);
            var open = series.GetComponentData(comp.Name + ComponentCompanions.Open);
            var high = series.GetComponentData(comp.Name + ComponentCompanions.High);
            var low = series.GetComponentData(comp.Name + ComponentCompanions.Low);
            if (close.Length == 0 || ctx.ViewportLength <= 0) return;
            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2f;
            SKColor wick = SKColor.TryParse(comp.WickColorHex, out var wk) ? wk : SKColors.Gray;
            SKColor border = SKColor.TryParse(comp.BorderColorHex, out var bd) ? bd : SKColors.Black;
            SKColor own = StaticColor(comp);
            using var wickPaint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1f, ctx.Density) };
            using var bodyPaint = new SKPaint { Style = SKPaintStyle.Fill };
            using var borderPaint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1f, ctx.Density) };
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= close.Length) break;
                double c = close[dataIdx];
                double o = dataIdx < open.Length ? open[dataIdx] : double.NaN;
                double h = dataIdx < high.Length ? high[dataIdx] : double.NaN;
                double l = dataIdx < low.Length ? low[dataIdx] : double.NaN;
                if (double.IsNaN(c) || double.IsNaN(o) || double.IsNaN(h) || double.IsNaN(l)) continue;
                SKColor body = own;
                if (TryPineArgb(series, comp, dataIdx, out var pine))
                {
                    if (pine is null) continue;
                    body = pine.Value;
                }
                float x = (i * barWidth) + halfBar;
                float yo = ChartMath.MapY(o, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yc = ChartMath.MapY(c, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yh = ChartMath.MapY(h, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yl = ChartMath.MapY(l, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                wickPaint.Color = wick;
                ctx.Canvas.DrawLine(x, yh, x, yl, wickPaint);
                float top = Math.Min(yo, yc), bottom = Math.Max(yo, yc);
                float bodyHeight = Math.Max(1f, bottom - top);
                float bodyHalf = Math.Max(1f, (float)Math.Floor(barWidth * 0.35f));
                bodyPaint.Color = body;
                ctx.Canvas.DrawRect(x - bodyHalf, top, bodyHalf * 2f, bodyHeight, bodyPaint);
                borderPaint.Color = border;
                ctx.Canvas.DrawRect(x - bodyHalf, top, bodyHalf * 2f, bodyHeight, borderPaint);
            }
        }

        /// <summary>Pine plotbar: open-high-low-close bars from the same companions as script candles.</summary>
        public static void RenderScriptOhlcBars(RenderContext ctx, ChartSeries series, ComponentConfig comp)
        {
            var close = series.GetComponentData(comp.Name);
            var open = series.GetComponentData(comp.Name + ComponentCompanions.Open);
            var high = series.GetComponentData(comp.Name + ComponentCompanions.High);
            var low = series.GetComponentData(comp.Name + ComponentCompanions.Low);
            if (close.Length == 0 || ctx.ViewportLength <= 0) return;
            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2f;
            float tick = Math.Max(1f, (float)Math.Floor(barWidth * 0.35f));
            SKColor own = StaticColor(comp);
            SKColor border = SKColor.TryParse(comp.BorderColorHex, out var bd) ? bd : own;
            using var paint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = Math.Max(1f, 1.5f * ctx.Density) };
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= close.Length) break;
                double c = close[dataIdx];
                double o = dataIdx < open.Length ? open[dataIdx] : double.NaN;
                double h = dataIdx < high.Length ? high[dataIdx] : double.NaN;
                double l = dataIdx < low.Length ? low[dataIdx] : double.NaN;
                if (double.IsNaN(c) || double.IsNaN(o) || double.IsNaN(h) || double.IsNaN(l)) continue;
                SKColor colour = own;
                if (TryPineArgb(series, comp, dataIdx, out var pine))
                {
                    if (pine is null) continue;
                    colour = pine.Value;
                }
                paint.Color = colour;
                float x = (i * barWidth) + halfBar;
                float yo = ChartMath.MapY(o, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yc = ChartMath.MapY(c, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yh = ChartMath.MapY(h, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yl = ChartMath.MapY(l, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                ctx.Canvas.DrawLine(x, yh, x, yl, paint);
                ctx.Canvas.DrawLine(x - tick, yo, x, yo, paint);
                ctx.Canvas.DrawLine(x, yc, x + tick, yc, paint);
            }
        }

        /// <summary>
        /// Whether this component asked to be drawn in TWO colours, split at its
        /// <see cref="ComponentConfig.ColorBaseline"/>.
        ///
        /// <para>
        /// ── The defect (2026-09-12) ───────────────────────────────────────────────
        /// Cody, on MFI: <i>"I thought it was red below and green above the midline."</i> So did
        /// its provider. MFI declares four fields that say exactly that — teal primary, red
        /// secondary, <c>ColorSource.Value</c>, <c>ColorBaseline = 50</c> — and was drawn solid
        /// teal, because a component of display type Oscillator or Line comes through this method,
        /// which painted every point with <c>paint.Color</c> and never read the other three
        /// fields. Only Histogram/Bar (RenderDirectionalBars), ZeroArea and ZeroDot could ever
        /// show a second colour. So the declaration was accepted, stored, shown in Properties, and
        /// silently dropped at the one place it meant anything.
        /// </para>
        ///
        /// <para>
        /// <c>UsePolarityColoring</c> is the field that names this behaviour, and until now it had
        /// no renderer reading it at all — only the audio layer, choosing a patch. Reading it here
        /// gives the declaration its consumer. Components whose baseline is zero and whose values
        /// never go negative (RSI, Stochastic, the Ultimate Oscillator) are unchanged, because the
        /// split is at a value they never reach.
        /// </para>
        /// </summary>
        internal static bool WantsPolaritySplit(ComponentConfig comp) =>
            comp.UsePolarityColoring && !string.IsNullOrEmpty(comp.ColorHexSecondary);

        /// <summary>
        /// The opacity a fill or a bar is painted at: the one an 8-digit <c>#AARRGGBB</c> colour
        /// carries, or <paramref name="legacy"/> for a 6-digit one.
        ///
        /// <para>
        /// Bars were always painted at 180 and line fills at 60, whatever the colour said. That
        /// made Market Cipher B's look impossible to draw: its fast wave is an OPAQUE area, its
        /// slow wave a ~90% one, its VWAP ~73% and its money flow ~50% (solved from MCB
        /// screenshots, see CipherBProvider). The rule is the one zone bands already follow
        /// (<see cref="RenderZoneBand"/>): a colour written with an alpha means that alpha. No
        /// built-in bar, histogram or filled line carried an 8-digit colour before 2026-10-17, so
        /// nothing else changes.
        /// </para>
        /// </summary>
        internal static byte HexAlpha(string? hex, byte legacy) =>
            hex is { Length: 9 } && hex[0] == '#' && SKColor.TryParse(hex, out var c) ? c.Alpha : legacy;

        /// <summary>
        /// The colour an area under a line is filled with: <see cref="ComponentConfig.FillColorHex"/>
        /// when the component names one, else the line's colour; at the opacity that colour carries
        /// (<see cref="HexAlpha"/>), or the historical 60 for a 6-digit colour.
        /// </summary>
        internal static SKColor FillColor(ComponentConfig comp, SKColor lineColor)
        {
            if (!string.IsNullOrEmpty(comp.FillColorHex) && SKColor.TryParse(comp.FillColorHex, out var fill))
                return fill.WithAlpha(HexAlpha(comp.FillColorHex, 60));
            return lineColor.WithAlpha(HexAlpha(comp.ColorHex, 60));
        }

        /// <summary>
        /// The colour of a line coloured against a SIBLING component
        /// (<see cref="ComponentConfig.ColorAboveComponent"/>): the secondary colour where this value
        /// is above the sibling's at the same bar, the primary at or below it. Null when the
        /// component is not coloured that way or either value is missing.
        ///
        /// <para>Market Cipher B's slow stochastic line is red while it is above the fast one and
        /// green while below — 397 of 397 digitised bars of a "MarketCipher B (2.2.6, …)" chart.</para>
        /// </summary>
        /// <summary>
        /// For a line coloured against a sibling (<see cref="ComponentConfig.ColorAboveComponent"/>):
        /// true where it is drawn in its SECONDARY colour (its value above the sibling's), false in
        /// its own, null where it has no such rule or either value is missing. The one rule its
        /// colour (<see cref="ColorAgainstSibling"/>), its two tones and Ctrl+Left/Right's colour
        /// changes (IndicatorCrossingEngine) all read.
        /// </summary>
        internal static bool? InSiblingSecondary(ComponentConfig comp, ChartSeries series, int dataIdx)
        {
            if (string.IsNullOrEmpty(comp.ColorAboveComponent)) return null;
            var own = series.GetComponentData(comp.Name);
            var other = series.GetComponentData(comp.ColorAboveComponent);
            if (own == null || other == null || dataIdx < 0 || dataIdx >= own.Length || dataIdx >= other.Length
                || double.IsNaN(own[dataIdx]) || double.IsNaN(other[dataIdx])) return null;
            return own[dataIdx] > other[dataIdx];
        }

        internal static SKColor? ColorAgainstSibling(ComponentConfig comp, ChartSeries series, int dataIdx, double value)
        {
            if (string.IsNullOrEmpty(comp.ColorAboveComponent)) return null;
            var other = series.GetComponentData(comp.ColorAboveComponent);
            if (other == null || dataIdx < 0 || dataIdx >= other.Length || double.IsNaN(other[dataIdx]) || double.IsNaN(value)) return null;
            string hex = value > other[dataIdx] ? comp.ColorHexSecondary : comp.ColorHex;
            return SKColor.TryParse(hex, out var c) ? c : null;
        }

        /// <summary>The colour a polarity-split component takes at <paramref name="value"/>.</summary>
        internal static SKColor PolarityColor(ComponentConfig comp, double value, SKColor above)
        {
            if (value >= comp.ColorBaseline) return above;
            return SKColor.TryParse(comp.ColorHexSecondary, out var below) ? below : above;
        }

        /// <summary>
        /// Whether this component is drawn with a fill under its line.
        ///
        /// <para>
        /// <see cref="ComponentConfig.IsAreaFill"/> is the answer, and until 2026-09-12 nothing
        /// asked it. Every provider set it, <c>StylingService</c> resolved it to true for every
        /// Oscillator, the factory stored it, <c>Clone</c> copied it and the workspace saved it —
        /// and the renderer computed its own answer from the display type instead, so about
        /// twenty-five components carried <c>IsAreaFill = true</c> and have never drawn a fill.
        /// The Properties dialog did not show it either. A property with no reader anywhere.
        /// </para>
        ///
        /// <para>
        /// Cody's call, asked directly: opt-in. The property is real now and its default for an
        /// Oscillator is FALSE, so nothing changes on screen today and a component that wants a
        /// fill says <c>DefaultIsAreaFill = true</c>. The two display-type names are kept as a
        /// reading path for a workspace saved while they were declarable; nothing declares them.
        /// </para>
        ///
        /// <para>
        /// The user's own choice wins since 2026-10-22 (Properties → Appearance → "Fill under the
        /// line"; <see cref="ComponentConfig.IsAreaFillInEffect"/>).
        /// </para>
        /// </summary>
        internal static bool IsFilled(ComponentConfig comp) =>
            comp.IsAreaFillInEffect()
            || comp.DisplayType is ComponentDisplayType.Area or ComponentDisplayType.Gradient;

        /// <summary>
        /// Whether a line or area component is drawn with a fill under it, by the same routes
        /// <see cref="DataLayer"/> and <see cref="RenderLine"/> take: a ZeroArea always; a wave
        /// filled per side (<see cref="ComponentConfig.AreaBySign"/>, Cipher B's money flow and wave
        /// gap) when its fill is on; otherwise <see cref="IsFilled"/>, except that a line coloured
        /// by rules or by a sibling is drawn piece by piece and never filled. For speech
        /// (MarkerLook): Cody, 2026-11-17, "I want the speech description to match what is drawn
        /// and have it change based on whether there is or is not a fill under the line", so this
        /// decides "area" or "line".
        /// </summary>
        internal static bool DrawsFill(ComponentConfig comp) => comp.DisplayType switch
        {
            ComponentDisplayType.ZeroArea => true,
            ComponentDisplayType.Line or ComponentDisplayType.Area
                or ComponentDisplayType.Oscillator or ComponentDisplayType.Gradient =>
                (comp.AreaBySign && comp.IsAreaFillInEffect())
                || (comp.ColorRules is not { Count: > 0 } && string.IsNullOrEmpty(comp.ColorAboveComponent) && IsFilled(comp)),
            _ => false,
        };

        /// <summary>
        /// Whether the fill switch does something for this component, so the Properties dialog
        /// offers it only there: a plain or two-polarity line (<see cref="RenderLine"/>'s paths
        /// that fill) and a value-coloured histogram (<see cref="RenderDirectionalBars"/>' area).
        /// Not a zone line, not a line coloured by rules or by a sibling, not a candle-coloured
        /// bar — those are drawn piece by piece and have no single edge to fill under — and not an
        /// Area or Gradient, which always fill.
        /// </summary>
        public static bool CanHaveAreaFill(ComponentConfig comp)
        {
            bool rules = comp.ColorRules is { Count: > 0 };
            return comp.DisplayType switch
            {
                ComponentDisplayType.Line or ComponentDisplayType.Oscillator =>
                    !rules && !comp.IsZoneLine && string.IsNullOrEmpty(comp.ColorAboveComponent),
                ComponentDisplayType.Histogram or ComponentDisplayType.Bar =>
                    !rules && comp.ColorSource != ColorSource.PriceAction,
                _ => false,
            };
        }

        /// <summary>
        /// A component's picture (<see cref="ComponentCompanions.Path"/>): a plain line in the
        /// component's colour, thickness and dash, lifted over NaN. No fill, no polarity colours:
        /// it is a drawing that belongs to the component, not a reading of it.
        /// </summary>
        public static void RenderPath(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name + ComponentCompanions.Path);
            if (data.Length == 0 || ctx.ViewportLength <= 0) return;
            float barWidth = ctx.Width / ctx.ViewportLength, halfBar = barWidth / 2.0f;
            using var path = new SKPath();
            bool first = true;
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) { first = true; continue; }
                float x = (i * barWidth) + halfBar;
                float y = ChartMath.MapY(val, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                if (first) { path.MoveTo(x, y); first = false; }
                else path.LineTo(x, y);
            }
            paint.Style = SKPaintStyle.Stroke;
            ctx.Canvas.DrawPath(path, paint);
        }

        public static void RenderLine(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var lineData = series.GetComponentData(comp.Name);
            if (lineData == null || lineData.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2.0f;
            bool hasColorRules = comp.ColorRules != null && comp.ColorRules.Count > 0;
            bool isArea = IsFilled(comp);

            if (series.GetComponentData(comp.Name + ComponentCompanions.Argb).Length > 0)
            {
                RenderPineColouredLine(ctx, series, comp, paint, lineData, barWidth, halfBar, isArea);
                return;
            }

            // A two-colour component is drawn segment by segment so the colour can change at the
            // baseline. Explicit ColorRules already take that path below and win over this.
            if (!hasColorRules && !string.IsNullOrEmpty(comp.ColorAboveComponent))
            {
                RenderSiblingColouredLine(ctx, series, comp, paint, lineData, barWidth, halfBar);
                return;
            }

            if (!hasColorRules && WantsPolaritySplit(comp))
            {
                RenderPolarityLine(ctx, series, comp, paint, lineData, barWidth, halfBar);
                return;
            }

            // When ColorRules are present, draw each segment individually with the resolved color.
            if (hasColorRules)
            {
                float? prevX = null, prevY = null;
                for (int i = 0; i < ctx.ViewportLength; i++)
                {
                    int dataIdx = ctx.ViewportStart + i;
                    if (dataIdx >= lineData.Length) break;
                    double val = lineData[dataIdx];
                    if (double.IsNaN(val)) { prevX = null; prevY = null; continue; }

                    float x = (i * barWidth) + halfBar;
                    float y = ResolveMarkerY(ctx, comp, i, val);

                    if (prevX.HasValue)
                    {
                        var col = ResolveBarColor(comp, lineData, dataIdx) ?? paint.Color;
                        using var segLease = SKPaintPool.Rent();
                        var segPaint = segLease.Paint;
                        segPaint.Color = col;
                        segPaint.StrokeWidth = paint.StrokeWidth;
                        segPaint.Style = SKPaintStyle.Stroke;
                        segPaint.IsAntialias = true;
                        ctx.Canvas.DrawLine(prevX.Value, prevY!.Value, x, y, segPaint);
                    }
                    prevX = x; prevY = y;
                }
                return;
            }

            using var path = new SKPath();
            bool first = true;
            float lastY = 0;

            // A held level that is REPLACED by a new one is two levels, not a slope between them.
            // The provider says where ("{name}_replaced", non-NaN on the bar the new level took
            // over — Cipher SR's zone lines), and the pen lifts there. Cipher SR used to leave its
            // line EMPTY on that bar instead, which kept the picture right and made the narrator
            // announce every replaced level as broken.
            var replaced = series.GetComponentData(comp.Name + Indicators.CipherSrProvider.ReplacedSuffix);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= lineData.Length) break;

                double val = lineData[dataIdx];
                if (double.IsNaN(val)) { first = true; continue; }
                if (dataIdx < replaced.Length && !double.IsNaN(replaced[dataIdx])) first = true;

                float x = (i * barWidth) + halfBar;
                float y = ResolveMarkerY(ctx, comp, i, val);
                lastY = y;

                if (first) { path.MoveTo(x, y); first = false; }
                else path.LineTo(x, y);
            }

            if (isArea && !first)
            {
                // The fill is one polygon per RUN of values, each dropped to zero at its OWN first
                // and last bar. Cody's 2026-10-17 screenshot (BTCUSDT 1d at the live edge): Cipher
                // B's slow-wave area ran past the newest bar into the future space as a triangle
                // back up to zero at the pane's right edge. This closed the whole line at the last
                // SLOT ((ViewportLength - 1), which at the live edge is ten empty slots past the
                // newest bar) and at the first slot, whatever bar the data started on — so the
                // warm-up was bridged by a slanted edge too, and a NaN hole was bridged across. The
                // runs before the last were left unclosed, which Skia fills along the line's own
                // chord: nothing at all where the line is flat. AreaFillEdgeTests.
                float yBase = ChartMath.MapY(0, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                yBase = Math.Clamp(yBase, ctx.Top, ctx.Bottom);
                using var fillPath = new SKPath();
                float? runStartX = null, runLastX = null;
                void CloseRun()
                {
                    if (runStartX is null) return;
                    fillPath.LineTo(runLastX!.Value, yBase);
                    fillPath.Close();
                    runStartX = runLastX = null;
                }
                for (int i = 0; i < ctx.ViewportLength; i++)
                {
                    int dataIdx = ctx.ViewportStart + i;
                    if (dataIdx >= lineData.Length) break;
                    double val = lineData[dataIdx];
                    if (double.IsNaN(val)) { CloseRun(); continue; }
                    float x = (i * barWidth) + halfBar;
                    float y = ResolveMarkerY(ctx, comp, i, val);
                    if (runStartX is null) { fillPath.MoveTo(x, yBase); runStartX = x; }
                    fillPath.LineTo(x, y);
                    runLastX = x;
                }
                CloseRun();

                SKColor lineColor = paint.Color;
                using var fillPaint = new SKPaint { Color = FillColor(comp, lineColor), Style = SKPaintStyle.Fill, IsAntialias = true };
                ctx.Canvas.DrawPath(fillPath, fillPaint);

                // Re-draw the line on top of the fill
                using var linePaint = new SKPaint { Color = lineColor, StrokeWidth = paint.StrokeWidth, Style = SKPaintStyle.Stroke, IsAntialias = true };
                using var linePath = new SKPath();
                first = true;
                for (int i = 0; i < ctx.ViewportLength; i++)
                {
                    int dataIdx = ctx.ViewportStart + i;
                    if (dataIdx >= lineData.Length) break;
                    double val = lineData[dataIdx];
                    if (double.IsNaN(val)) { first = true; continue; }
                    float x = (i * barWidth) + halfBar;
                    float y = ResolveMarkerY(ctx, comp, i, val);
                    if (first) { linePath.MoveTo(x, y); first = false; } else linePath.LineTo(x, y);
                }
                ctx.Canvas.DrawPath(linePath, linePaint);
            }
            else
            {
                ctx.Canvas.DrawPath(path, paint);
            }
        }

        private static void RenderPineColouredLine(RenderContext ctx, ChartSeries series, ComponentConfig comp,
            SKPaint paint, double[] lineData, float barWidth, float halfBar, bool isArea)
        {
            float? prevX = null, prevY = null;
            SKColor? prevColour = null;
            float strokeWidth = paint.StrokeWidth <= 0 ? Math.Max(1f, comp.Thickness) * ctx.Density : paint.StrokeWidth;
            float yBase = ChartMath.MapY(0, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            yBase = Math.Clamp(yBase, ctx.Top, ctx.Bottom);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= lineData.Length) break;
                double val = lineData[dataIdx];
                TryPineArgb(series, comp, dataIdx, out var pine);
                if (double.IsNaN(val) || pine is null)
                {
                    prevX = null; prevY = null; prevColour = null;
                    continue;
                }
                SKColor colour = pine.Value;
                float x = (i * barWidth) + halfBar;
                float y = ResolveMarkerY(ctx, comp, i, val);
                if (prevX.HasValue && prevColour.HasValue)
                {
                    if (isArea)
                    {
                        using var fillPath = new SKPath();
                        fillPath.MoveTo(prevX.Value, prevY!.Value);
                        fillPath.LineTo(x, y);
                        fillPath.LineTo(x, yBase);
                        fillPath.LineTo(prevX.Value, yBase);
                        fillPath.Close();
                        using var fillPaint = new SKPaint { Color = colour, Style = SKPaintStyle.Fill, IsAntialias = true };
                        ctx.Canvas.DrawPath(fillPath, fillPaint);
                    }
                    using var segPaint = SKPaintPool.Rent();
                    segPaint.Paint.Color = colour;
                    segPaint.Paint.StrokeWidth = strokeWidth;
                    segPaint.Paint.Style = SKPaintStyle.Stroke;
                    segPaint.Paint.IsAntialias = true;
                    segPaint.Paint.StrokeCap = SKStrokeCap.Round;
                    ctx.Canvas.DrawLine(prevX.Value, prevY!.Value, x, y, segPaint.Paint);
                }
                prevX = x; prevY = y; prevColour = colour;
            }
        }

        /// <summary>
        /// A line in two colours chosen bar by bar against a sibling component
        /// (<see cref="ColorAgainstSibling"/>), split where the two lines cross so the colour
        /// changes at the crossing rather than at the next bar.
        /// </summary>
        private static void RenderSiblingColouredLine(RenderContext ctx, ChartSeries series, ComponentConfig comp,
            SKPaint paint, double[] lineData, float barWidth, float halfBar)
        {
            var other = series.GetComponentData(comp.ColorAboveComponent);
            SKColor below = paint.Color;
            SKColor above = SKColor.TryParse(comp.ColorHexSecondary, out var a) ? a : below;
            float width = paint.StrokeWidth <= 0 ? Math.Max(1f, comp.Thickness) * ctx.Density : paint.StrokeWidth;

            float? px = null, py = null; double pv = double.NaN, po = double.NaN;
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= lineData.Length) break;
                double v = lineData[dataIdx];
                double o = other != null && dataIdx < other.Length ? other[dataIdx] : double.NaN;
                if (double.IsNaN(v)) { px = null; py = null; pv = double.NaN; continue; }
                float x = (i * barWidth) + halfBar;
                float y = ResolveMarkerY(ctx, comp, i, v);
                if (px.HasValue)
                {
                    double d0 = pv - po, d1 = v - o;
                    if (!double.IsNaN(d0) && !double.IsNaN(d1) && (d0 > 0) != (d1 > 0) && d0 != d1)
                    {
                        double t = d0 / (d0 - d1);
                        float xc = px.Value + (float)((x - px.Value) * t), yc = py!.Value + (float)((y - py.Value) * t);
                        Seg(px.Value, py.Value, xc, yc, d0 > 0 ? above : below);
                        Seg(xc, yc, x, y, d1 > 0 ? above : below);
                    }
                    else Seg(px.Value, py!.Value, x, y, !double.IsNaN(d1) && d1 > 0 ? above : below);
                }
                px = x; py = y; pv = v; po = o;
            }

            void Seg(float x0, float y0, float x1, float y1, SKColor c)
            {
                using var stroke = new SKPaint { Color = c, Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeWidth = width, StrokeCap = SKStrokeCap.Round };
                ctx.Canvas.DrawLine(x0, y0, x1, y1, stroke);
            }
        }

        /// <summary>
        /// A line (or filled oscillator) drawn in two colours, split at
        /// <see cref="ComponentConfig.ColorBaseline"/>. See <see cref="WantsPolaritySplit"/>.
        ///
        /// <para>
        /// Drawn per segment rather than as one path, because the colour changes mid-line and a
        /// single <c>SKPath</c> carries one paint. A segment that straddles the baseline is split
        /// at the crossing point, so the colour changes exactly where the value does rather than
        /// at the next bar — on a daily chart that difference is a whole day of the wrong colour.
        /// </para>
        ///
        /// <para>
        /// The fill, when the component is an area, hangs from the value to the BASELINE, not to
        /// zero. Anchoring to zero is what the single-colour path does, and on a 0–100 pane it
        /// draws a solid block from the floor — which is the other half of what made MFI read as
        /// one colour.
        /// </para>
        /// </summary>
        private static void RenderPolarityLine(RenderContext ctx, ChartSeries series, ComponentConfig comp,
            SKPaint paint, double[] lineData, float barWidth, float halfBar)
        {
            SKColor above = paint.Color;
            double baseline = comp.ColorBaseline;
            bool isArea = IsFilled(comp);

            float yBase = ChartMath.MapY(baseline, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            yBase = Math.Clamp(yBase, ctx.Top, ctx.Bottom);

            float? prevX = null, prevY = null;
            double prevVal = double.NaN;

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= lineData.Length) break;

                double val = lineData[dataIdx];
                if (double.IsNaN(val)) { prevX = null; prevY = null; prevVal = double.NaN; continue; }

                float x = (i * barWidth) + halfBar;
                float y = ResolveMarkerY(ctx, comp, i, val);

                if (prevX.HasValue && !double.IsNaN(prevVal))
                {
                    bool prevAbove = prevVal >= baseline;
                    bool nowAbove  = val >= baseline;

                    if (prevAbove == nowAbove)
                    {
                        DrawSegment(prevX.Value, prevY!.Value, x, y, PolarityColor(comp, val, above));
                    }
                    else
                    {
                        // Split at the crossing: linear interpolation in value space, which is
                        // where the baseline is defined, then mapped like any other point.
                        double t = (baseline - prevVal) / (val - prevVal);
                        float xc = prevX.Value + (float)((x - prevX.Value) * t);
                        DrawSegment(prevX.Value, prevY!.Value, xc, yBase, PolarityColor(comp, prevVal, above));
                        DrawSegment(xc, yBase, x, y, PolarityColor(comp, val, above));
                    }
                }

                prevX = x; prevY = y; prevVal = val;
            }

            void DrawSegment(float x0, float y0, float x1, float y1, SKColor color)
            {
                if (isArea)
                {
                    using var fillPath = new SKPath();
                    fillPath.MoveTo(x0, y0);
                    fillPath.LineTo(x1, y1);
                    fillPath.LineTo(x1, yBase);
                    fillPath.LineTo(x0, yBase);
                    fillPath.Close();
                    using var fill = new SKPaint { Color = color.WithAlpha(60), Style = SKPaintStyle.Fill, IsAntialias = true };
                    ctx.Canvas.DrawPath(fillPath, fill);
                }

                using var stroke = new SKPaint
                {
                    Color = color, Style = SKPaintStyle.Stroke, IsAntialias = true,
                    StrokeWidth = paint.StrokeWidth <= 0 ? Math.Max(1f, comp.Thickness) * ctx.Density : paint.StrokeWidth,
                };
                ctx.Canvas.DrawLine(x0, y0, x1, y1, stroke);
            }
        }

        // Deleted 2026-08-24: RenderBars. Zero callers — DataLayer routes BOTH Bar and
        // Histogram to RenderDirectionalBars below, which is the one that colours by
        // direction and clamps its marker extents. RenderBars drew flat single-colour bars
        // and had none of that, so reviving it would have been a silent visual regression.

        /// <summary>
        /// Renders any bar or histogram component with directional coloring (green = up/positive,
        /// red = down/negative). Applies the same principle as candle bodies — the color conveys
        /// direction, not a fixed style.
        ///
        /// Direction source is determined by <see cref="ComponentConfig.ColorSource"/>:
        ///   <see cref="ColorSource.PriceAction"/> — green when the OHLCV candle closed up (Close &gt;= Open).
        ///                                            Used for volume and any bar that tracks candle direction.
        ///   <see cref="ColorSource.Value"/>        — green when the bar value &gt;= 0, red when negative.
        ///                                            Used for MACD histogram and any oscillator-style bar.
        /// </summary>
        /// <summary>
        /// The up and down colours a directional bar or histogram is painted in — the ONE place
        /// that decides them, shared by the bars, the pane legend and the crosshair badge.
        ///
        /// <para>
        /// The legend used to make its own guess: every non-volume bar got the same fixed green,
        /// so on Cipher B "WT Histogram" and "Money Flow" carried identical keys and neither showed
        /// that half its bars are red (Cody's 2026-10-15 screenshots). A key that is computed
        /// somewhere other than where the bars are painted drifts from them; this is that rule,
        /// lifted out of <see cref="RenderDirectionalBars"/> unchanged.
        /// </para>
        ///
        /// <para>
        /// VOLUME takes the theme's candle colours, so the two panes agree about what "up" looks
        /// like. Other directional bars — a MACD histogram, a money-flow bar — keep their own
        /// palette: they are not price direction and colouring them like candles would say they
        /// were.
        /// </para>
        /// </summary>
        /// <param name="theme">Null only for callers with no theme to hand (the legend's pure row
        /// builder under test): volume then falls back to the plain green/red pair and the
        /// colour-vision override, a theme setting, is not applied.</param>
        internal static (SKColor Up, SKColor Down) DirectionalBarColors(ChartTheme? theme, ComponentConfig comp)
        {
            bool followsPrice = comp.Role is ComponentRole.Volume or ComponentRole.PriceAction;

            var upColor   = followsPrice ? theme?.CandleBullishBody ?? SKColors.Green : SKColors.Green;
            var downColor = followsPrice ? theme?.CandleBearishBody ?? new SKColor(204, 0, 0) : new SKColor(204, 0, 0);
            if (!followsPrice || comp.IsUserStyled)
            {
                if (!string.IsNullOrEmpty(comp.ColorHex) && SKColor.TryParse(comp.ColorHex, out var parsedUp))
                    upColor = parsedUp;
                if (!string.IsNullOrEmpty(comp.ColorHexSecondary) && SKColor.TryParse(comp.ColorHexSecondary, out var parsedDown))
                    downColor = parsedDown;
            }
            return theme is null ? (upColor, downColor) : ApplyColorVision(theme, upColor, downColor);
        }

        public static void RenderDirectionalBars(RenderContext ctx, ChartSeries series, ComponentConfig comp)
        {
            var barData = series.GetComponentData(comp.Name);
            if (barData == null || barData.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float spacing  = barWidth * 0.1f;

            if (series.GetComponentData(comp.Name + ComponentCompanions.Argb).Length > 0)
            {
                float baseY = ChartMath.MapY(comp.ReferenceLevel ?? 0.0, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                using var pineBar = new SKPaint { Style = SKPaintStyle.Fill };
                for (int i = 0; i < ctx.ViewportLength; i++)
                {
                    int dataIdx = ctx.ViewportStart + i;
                    if (dataIdx >= barData.Length) break;
                    double val = barData[dataIdx];
                    TryPineArgb(series, comp, dataIdx, out var pine);
                    if (double.IsNaN(val) || pine is null) continue;
                    float x = i * barWidth;
                    float yVal = ChartMath.MapY(val, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                    pineBar.Color = pine.Value;
                    ctx.Canvas.DrawRect(x + spacing, Math.Min(yVal, baseY), barWidth - (2 * spacing), Math.Abs(yVal - baseY), pineBar);
                }
                return;
            }

            // Shared with the legend, the crosshair badge and speech — see BarColorAt.
            var fills = BarFillColors(ctx.Theme, comp);

            bool useCandleDirection = comp.ColorSource == ColorSource.PriceAction;
            bool hasColorRules = comp.ColorRules != null && comp.ColorRules.Count > 0;

            // A histogram that asks for a fill (IsAreaFill) is drawn as an AREA from its baseline:
            // the shape Market Cipher B gives its VWAP and money flow. Only value-coloured bars
            // without colour rules — a candle-direction or rule colour changes per bar and has no
            // edge to fill between. The display type, and with it the sonification profile, stays
            // Histogram.
            if (comp.IsAreaFillInEffect() && !useCandleDirection && !hasColorRules)
            {
                RenderHistogramArea(ctx, comp, barData, fills.Up, fills.Down);
                return;
            }

            using var barPaint = new SKPaint { Style = SKPaintStyle.Fill };
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= barData.Length) break;

                double val = barData[dataIdx];
                if (double.IsNaN(val)) continue;

                float x      = i * barWidth;
                float yVal   = ChartMath.MapY(val, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                // Use ReferenceLevel as bar baseline so offset components (e.g. Cipher B MF Wave
                // anchored at −80) draw compact bars relative to their reference, not the WT zero line.
                double barBase = comp.ReferenceLevel ?? 0.0;
                float yZero  = ChartMath.MapY(barBase, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);

                // ctx.Data is the viewport slice (length = ViewportLength), so index with i, not dataIdx.
                barPaint.Color = BarColorAt(comp, barData, dataIdx,
                    i < ctx.Data.Count ? ctx.Data[i] : null, fills);

                ctx.Canvas.DrawRect(x + spacing, Math.Min(yVal, yZero), barWidth - (2 * spacing), Math.Abs(yVal - yZero), barPaint);
            }
        }

        /// <summary>The up and down fills a directional bar is painted with, alpha included.
        /// <see cref="DirectionalBarColors"/> chooses the hue; the alpha is the colour's own
        /// (8-digit #AARRGGBB) or the historical 180. Shared with speech so "green bar" names the
        /// fill actually drawn.</summary>
        internal static (SKColor Up, SKColor Down) BarFillColors(ChartTheme? theme, ComponentConfig comp)
        {
            var (up, down) = DirectionalBarColors(theme, comp);
            return (up.WithAlpha(HexAlpha(comp.ColorHex, 180)),
                    down.WithAlpha(HexAlpha(comp.ColorHexSecondary, 180)));
        }

        /// <summary>
        /// The colour a bar component is painted at <paramref name="dataIdx"/>, the one
        /// <see cref="RenderDirectionalBars"/> draws: the first matching colour rule, otherwise
        /// the up or down fill chosen by the candle's direction (<see cref="ColorSource.PriceAction"/>)
        /// or the value against <see cref="ComponentConfig.ColorBaseline"/>. For speech
        /// (MarkerLook), so "green bar" is the colour on the chart, recolourings included.
        /// </summary>
        internal static SKColor BarColorAt(ChartTheme? theme, ComponentConfig comp, double[] data, int dataIdx, Ohlcv? bar)
            => BarColorAt(comp, data, dataIdx, bar, BarFillColors(theme, comp));

        /// <summary>The same with a Pine per-bar _argb override, when the series carries one.</summary>
        internal static SKColor BarColorAt(ChartSeries series, ComponentConfig comp, double[] data, int dataIdx, Ohlcv? bar)
        {
            if (TryPineArgb(series, comp, dataIdx, out var pine))
                return pine ?? SKColors.Transparent;
            return BarColorAt((ChartTheme?)null, comp, data, dataIdx, bar);
        }

        internal static SKColor BarColorAt(ComponentConfig comp, double[] data, int dataIdx, Ohlcv? bar,
            (SKColor Up, SKColor Down) fills)
        {
            if (ResolveBarColor(comp, data, dataIdx) is { } ruled) return ruled;
            bool isUp = comp.ColorSource == ColorSource.PriceAction
                ? bar is { } b && b.Close >= b.Open
                : data[dataIdx] >= comp.ColorBaseline;
            return isUp ? fills.Up : fills.Down;
        }

        /// <summary>
        /// A value-coloured histogram drawn as a filled area from its baseline (the component's
        /// <see cref="ComponentConfig.ReferenceLevel"/>, else 0): one polygon per run on one side of
        /// <see cref="ComponentConfig.ColorBaseline"/>, split where the value crosses it, so the
        /// colour changes exactly at the crossing. With <see cref="ComponentConfig.AreaEdge"/> each
        /// run's value edge is stroked again in the run's colour (Market Cipher B's money flow: a
        /// 50% area whose rim composites to about 75%).
        /// </summary>
        private static void RenderHistogramArea(RenderContext ctx, ComponentConfig comp, double[] data, SKColor up, SKColor down)
        {
            float barWidth = ctx.Width / ctx.ViewportLength, halfBar = barWidth / 2f;
            double baseValue = comp.ReferenceLevel ?? 0.0, split = comp.ColorBaseline;
            float yBase = Math.Clamp(ChartMath.MapY(baseValue, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted), ctx.Top, ctx.Bottom);
            using var upPaint = new SKPaint { Color = up, Style = SKPaintStyle.Fill, IsAntialias = true };
            using var downPaint = new SKPaint { Color = down, Style = SKPaintStyle.Fill, IsAntialias = true };
            float edgeWidth = Math.Max(1f, comp.Thickness) * ctx.Density;
            using var upEdge = new SKPaint { Color = up, Style = SKPaintStyle.Stroke, StrokeWidth = edgeWidth, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round };
            using var downEdge = new SKPaint { Color = down, Style = SKPaintStyle.Stroke, StrokeWidth = edgeWidth, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round };

            SKPath? path = null, edge = null; bool runUp = false;
            void Close(float x)
            {
                if (path == null) return;
                path.LineTo(x, yBase); path.Close();
                ctx.Canvas.DrawPath(path, runUp ? upPaint : downPaint);
                path.Dispose(); path = null;
                if (edge != null) { ctx.Canvas.DrawPath(edge, runUp ? upEdge : downEdge); edge.Dispose(); edge = null; }
            }
            void Open(float x, float y, bool isUp)
            {
                path = new SKPath(); path.MoveTo(x, yBase); path.LineTo(x, y); runUp = isUp;
                if (comp.AreaEdge) { edge = new SKPath(); edge.MoveTo(x, y); }
            }
            void To(float x, float y) { path!.LineTo(x, y); edge?.LineTo(x, y); }

            float? px = null; double pv = double.NaN;
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double v = data[dataIdx];
                if (double.IsNaN(v)) { if (px.HasValue) Close(px.Value); px = null; pv = double.NaN; continue; }
                float x = (i * barWidth) + halfBar;
                float y = ChartMath.MapY(v, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                bool isUp = v >= split;
                if (!px.HasValue) Open(x, y, isUp);
                else if (isUp != runUp && pv != v)
                {
                    double t = (split - pv) / (v - pv);
                    float xc = px.Value + (float)((x - px.Value) * t);
                    float yc = ChartMath.MapY(split, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                    To(xc, yc); Close(xc);
                    Open(xc, yc, isUp); To(x, y);
                }
                else To(x, y);
                px = x; pv = v;
            }
            if (px.HasValue) Close(px.Value);
        }

        // ── New display type renderers (Phase 10-A) ───────────────────────────

        /// <summary>
        /// Renders a continuous wave line with zero-crossing area fills: green semi-transparent fill
        /// above zero, red below zero. Each zero-crossing starts a new fill segment.
        /// Used for the Money Flow Wave component in Cipher B.
        /// </summary>
        public static void RenderZeroArea(RenderContext ctx, ChartSeries series, ComponentConfig comp)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth  = ctx.Width / ctx.ViewportLength;
            float halfBar   = barWidth / 2.0f;
            // Use ReferenceLevel as the fill baseline (default 0). Cipher B MF Wave sets -80
            // so the fill anchors to the bottom of the WT pane rather than the WT zero line.
            double refLevel = comp.ReferenceLevel ?? 0.0;
            float yZero     = ChartMath.MapY(refLevel, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            yZero = Math.Clamp(yZero, ctx.Top, ctx.Bottom);

            SKColor.TryParse(comp.ColorHex,          out var posColor);
            SKColor.TryParse(comp.ColorHexSecondary, out var negColor);

            using var posFill = new SKPaint { Color = posColor.WithAlpha(120), Style = SKPaintStyle.Fill };
            using var negFill = new SKPaint { Color = negColor.WithAlpha(120), Style = SKPaintStyle.Fill };
            using var linePaint = new SKPaint
            {
                Color = posColor.WithAlpha(200), Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(1f, comp.Thickness) * ctx.Density, IsAntialias = true
            };

            // Build runs of same-sign segments, flush each as a filled polygon.
            int runStart = -1;
            bool runPositive = false;

            void FlushRun(int from, int to, bool positive)
            {
                using var path = new SKPath();
                bool first = true;
                for (int i = from; i <= to; i++)
                {
                    int di = ctx.ViewportStart + i;
                    if (di >= data.Length) break;
                    float x = (i * barWidth) + halfBar;
                    float y = ChartMath.MapY(data[di], ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                    if (first) { path.MoveTo(x, yZero); path.LineTo(x, y); first = false; }
                    else path.LineTo(x, y);
                }
                // Close back to zero at the run's own last BAR. `to` is the last SLOT for the final
                // run, ten empty slots past the newest bar at the live edge, and closing there drew
                // the same triangle into the future space as the line area (Cody's 2026-10-17
                // screenshot; AreaFillEdgeTests).
                float endX = (Math.Min(to, data.Length - 1 - ctx.ViewportStart) * barWidth) + halfBar;
                float startX = (from * barWidth) + halfBar;
                path.LineTo(endX, yZero);
                path.LineTo(startX, yZero);
                path.Close();
                ctx.Canvas.DrawPath(path, positive ? posFill : negFill);
            }

            // Draw fills first, then line on top.
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val))
                {
                    if (runStart >= 0) { FlushRun(runStart, i - 1, runPositive); runStart = -1; }
                    continue;
                }
                bool positive = val >= refLevel;
                if (runStart < 0) { runStart = i; runPositive = positive; }
                else if (positive != runPositive)
                {
                    FlushRun(runStart, i - 1, runPositive);
                    runStart = i; runPositive = positive;
                }
            }
            if (runStart >= 0) FlushRun(runStart, ctx.ViewportLength - 1, runPositive);

            // Draw the wave line on top of fills
            using var linePath = new SKPath();
            bool lineFirst = true;
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) { lineFirst = true; continue; }
                float x = (i * barWidth) + halfBar;
                float y = ResolveMarkerY(ctx, comp, i, val);
                if (lineFirst) { linePath.MoveTo(x, y); lineFirst = false; } else linePath.LineTo(x, y);
            }
            ctx.Canvas.DrawPath(linePath, linePaint);
        }

        /// <summary>
        /// Renders each non-NaN bar value as a small filled circle anchored at the zero-line Y position.
        /// Color: green-teal when value &gt;= 0, red when value &lt; 0.
        /// Used for Money Flow in Cipher B — keeps the MFI compact at zero without competing with the WT waves.
        /// </summary>
        public static void RenderZeroDot(RenderContext ctx, ChartSeries series, ComponentConfig comp)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar  = barWidth / 2.0f;
            float radius   = ClampMarkerHalfExtent(Math.Max(comp.Thickness, 2f) * ctx.Density, ctx);
            float yZero    = ChartMath.MapY(0, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            yZero = Math.Clamp(yZero, ctx.Top, ctx.Bottom);

            using var posPaint = new SKPaint { Color = ZeroDotUp,   Style = SKPaintStyle.Fill, IsAntialias = true };
            using var negPaint = new SKPaint { Color = ZeroDotDown, Style = SKPaintStyle.Fill, IsAntialias = true };

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) continue;

                float x = (i * barWidth) + halfBar;
                ctx.Canvas.DrawCircle(x, yZero, radius, val >= 0 ? posPaint : negPaint);
            }
        }

        /// <summary>
        /// Renders each bar value as a small filled dot/circle. Size = comp.Thickness * 2 (diameter).
        /// If a companion array named ComponentName + "_color" exists in the series data, its values
        /// are used to interpolate a teal ↔ gray ↔ red gradient color instead of the component's
        /// fixed color. This supports the WT Momentum ribbon (Cipher A) without needing a separate
        /// display type — the component stays a plain Dot for accessibility and sonification purposes.
        /// </summary>
        public static void RenderDot(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data      = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            var colorData = series.GetComponentData(comp.Name + "_color"); // optional gradient source
            bool hasGradient = colorData != null && colorData.Length > 0;

            // (Cipher B's divergences drew a slanted pivot-to-pivot line here from companion arrays
            // "{name}_anchorIdx" / "{name}_anchorY"; nothing else wrote them, and they went with the
            // divergences on 2026-10-31.)

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar  = barWidth / 2.0f;
            float radius   = ClampMarkerHalfExtent(ctx, series, comp);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) continue;

                float x = (i * barWidth) + halfBar;
                float y = MarkerY(ctx, series, comp, i, val);

                if (!MarkerPaint(series, comp, data, dataIdx, paint, out var col)) continue;
                if (hasGradient && !TryPineArgb(series, comp, dataIdx, out _)
                    && dataIdx < colorData!.Length && !double.IsNaN(colorData[dataIdx]))
                    col = DotGradientColor(colorData[dataIdx]);

                if (!string.IsNullOrEmpty(comp.MarkerText))
                {
                    using var font = new SKFont(MarkerTextTypeface, Math.Max(8f * ctx.Density, radius * 2.2f));
                    using var textPaint = new SKPaint { Color = col, IsAntialias = true };
                    float baseline = y - (font.Metrics.Ascent + font.Metrics.Descent) / 2f;
                    foreach (var (run, face) in OverlayLayer.GlyphRuns(comp.MarkerText!))
                    {
                        using var runFont = new SKFont(face, Math.Max(8f * ctx.Density, radius * 2.2f));
                        ctx.Canvas.DrawText(run, x, baseline, SKTextAlign.Center, runFont, textPaint);
                    }
                    continue;
                }

                using var dotLease = SKPaintPool.Rent();
                var dotPaint = dotLease.Paint;
                dotPaint.Color = col;
                dotPaint.Style = SKPaintStyle.Fill;
                dotPaint.IsAntialias = true;
                ctx.Canvas.DrawCircle(x, y, radius, dotPaint);
            }
        }

        /// <summary>
        /// Renders each bar value as an up or down triangle arrow. Positive = up arrow, negative/NaN-relative = down arrow.
        /// The arrow is anchored at the value Y and points away from the zero line.
        /// </summary>
        public static void RenderArrow(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2.0f;
            float arrowSize = ClampMarkerExtent(Math.Max(comp.Thickness * 3f, 6f) * ctx.Density, ctx);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) continue;

                float x = (i * barWidth) + halfBar;
                float y = MarkerY(ctx, series, comp, i, val);
                bool isUp = val >= 0;

                using var path = new SKPath();
                if (isUp)
                {
                    path.MoveTo(x, y - arrowSize);
                    path.LineTo(x - arrowSize / 2f, y);
                    path.LineTo(x + arrowSize / 2f, y);
                }
                else
                {
                    path.MoveTo(x, y + arrowSize);
                    path.LineTo(x - arrowSize / 2f, y);
                    path.LineTo(x + arrowSize / 2f, y);
                }
                path.Close();

                SKColor col;
                if (TryPineArgb(series, comp, dataIdx, out var pine))
                {
                    if (pine is null) continue;
                    col = pine.Value;
                }
                else col = ResolveBarColor(comp, data, dataIdx) ?? paint.Color;
                using var arrowLease = SKPaintPool.Rent();
                var arrowPaint = arrowLease.Paint;
                arrowPaint.Color = col;
                arrowPaint.Style = SKPaintStyle.Fill;
                arrowPaint.IsAntialias = true;
                ctx.Canvas.DrawPath(path, arrowPaint);
            }
        }

        /// <summary>
        /// Renders a step line: horizontal segment at the current value, then a vertical drop to the
        /// next value (staircase pattern). Used by ADX-style step indicators.
        /// </summary>
        public static void RenderStepLine(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2.0f;

            if (series.GetComponentData(comp.Name + ComponentCompanions.Argb).Length > 0)
            {
                float? pinePrevX = null, pinePrevY = null;
                float strokeWidth = paint.StrokeWidth <= 0 ? Math.Max(1f, comp.Thickness) * ctx.Density : paint.StrokeWidth;
                for (int i = 0; i < ctx.ViewportLength; i++)
                {
                    int dataIdx = ctx.ViewportStart + i;
                    if (dataIdx >= data.Length) break;
                    double val = data[dataIdx];
                    TryPineArgb(series, comp, dataIdx, out var pine);
                    if (double.IsNaN(val) || pine is null) { pinePrevX = null; pinePrevY = null; continue; }
                    float x = (i * barWidth) + halfBar;
                    float y = ResolveMarkerY(ctx, comp, i, val);
                    if (pinePrevX.HasValue && pinePrevY.HasValue)
                    {
                        using var seg = SKPaintPool.Rent();
                        seg.Paint.Color = pine.Value;
                        seg.Paint.StrokeWidth = strokeWidth;
                        seg.Paint.Style = SKPaintStyle.Stroke;
                        seg.Paint.IsAntialias = true;
                        ctx.Canvas.DrawLine(pinePrevX.Value, pinePrevY.Value, x, pinePrevY.Value, seg.Paint);
                        ctx.Canvas.DrawLine(x, pinePrevY.Value, x, y, seg.Paint);
                    }
                    pinePrevX = x; pinePrevY = y;
                }
                return;
            }

            using var path = new SKPath();
            bool first = true;
            // prevY only: a step line's horizontal leg is drawn at the NEW x and the OLD y,
            // so the previous x is never needed. It used to be tracked alongside and never
            // read, which reads like a half-finished edge case rather than the shape of the
            // algorithm.
            float prevY = 0;

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) { first = true; continue; }

                float x = (i * barWidth) + halfBar;
                float y = ResolveMarkerY(ctx, comp, i, val);

                if (first) { path.MoveTo(x, y); first = false; }
                else
                {
                    // Horizontal to x at previous y, then vertical to new y
                    path.LineTo(x, prevY);
                    path.LineTo(x, y);
                }
                prevY = y;
            }
            ctx.Canvas.DrawPath(path, paint);
        }

        /// <summary>
        /// Caps a marker's drawn size against the width of a bar, in FULL extent — the total
        /// width the glyph occupies, corner to corner.
        ///
        /// <para>
        /// Thickness is authored for a normal zoom. Zoom out to a few hundred bars and the bars
        /// shrink while the glyphs do not, so on a 330-bar weekly the swing squares came out about
        /// four times a candle wide and buried the price action they were describing.
        /// </para>
        ///
        /// <para>
        /// FULL extent matters because the renderers disagree about what their size variable
        /// means: a triangle's <c>arrowSize</c> is the whole height, while a square's
        /// <c>half</c>, a diamond's <c>half</c>, a cross's <c>arm</c> and a dot's <c>radius</c>
        /// are all half of it. Clamping those five against the same ceiling as the triangles made
        /// them exactly twice as large — which is why the squares and crosses still looked heavy
        /// after the first attempt at this. Half-extent callers use
        /// <see cref="ClampMarkerHalfExtent"/> so the conversion happens in one place.
        /// </para>
        ///
        /// <para>
        /// The configured thickness stays an upper bound — this only ever makes a marker smaller —
        /// and a floor keeps it from vanishing at extreme zoom, where a mark you cannot see is
        /// worse than no mark, because the chart still claims to be showing you something.
        /// </para>
        /// </summary>
        internal static float ClampMarkerExtent(float requestedFullExtent, RenderContext ctx)
        {
            float barWidth = ctx.Width / Math.Max(1, ctx.ViewportLength);
            float floor    = 6f * ctx.Density;
            float ceiling  = Math.Max(floor, barWidth * 1.8f);
            return Math.Clamp(requestedFullExtent, floor, ceiling);
        }

        /// <summary>
        /// <see cref="ClampMarkerExtent"/> for renderers whose size variable is a radius, an arm,
        /// or a half-side rather than the whole glyph.
        /// </summary>
        internal static float ClampMarkerHalfExtent(float requestedHalfExtent, RenderContext ctx) =>
            ClampMarkerExtent(requestedHalfExtent * 2f, ctx) / 2f;

        /// <summary>
        /// <see cref="ClampMarkerHalfExtent(float, RenderContext)"/> for a dot, diamond, square or
        /// cross, keeping its size against the same shape's other marks in the indicator (Cody,
        /// 2026-11-16, taking the recommendation). Clamping each mark alone drew Cipher A's Blood
        /// Diamond (12) and red diamond (8) the same size once the bars were narrower than about
        /// nine pixels, so only their shade told them apart. Here the indicator's same-shape marks
        /// shrink by one factor: the largest stops at the cap, and the smallest at the floor, so a
        /// larger mark is drawn larger at every zoom (the largest may pass the cap at extreme zoom
        /// by its ratio to the smallest). A shape with one size draws exactly as before.
        /// </summary>
        internal static float ClampMarkerHalfExtent(RenderContext ctx, ChartSeries series, ComponentConfig comp)
        {
            float Half(ComponentConfig c) => Math.Max(c.Thickness, 2f) * ctx.Density;
            float own = Half(comp), smallest = own, largest = own;
            foreach (var c in series.Components)
            {
                if (c.DisplayType != comp.DisplayType || !c.IsVisible || c.IsEnabled == false || !c.IsDrawn) continue;
                smallest = Math.Min(smallest, Half(c));
                largest  = Math.Max(largest, Half(c));
            }
            if (smallest == largest) return ClampMarkerHalfExtent(own, ctx);

            float barWidth = ctx.Width / Math.Max(1, ctx.ViewportLength);
            float floor    = 3f * ctx.Density;                        // half of ClampMarkerExtent's
            float ceiling  = Math.Max(floor, barWidth * 0.9f);
            float factor   = Math.Max(Math.Min(1f, ceiling / largest), Math.Min(1f, floor / smallest));
            return Math.Max(floor, own * factor);
        }

        /// <summary>
        /// Y position for a marker at visible index <paramref name="i"/>.
        ///
        /// <para>
        /// With <see cref="MarkerAnchor.Value"/> the component's own value is mapped through the
        /// price axis, which is right for anything whose value IS a price. With BelowBar/AboveBar
        /// the marker is pinned to the DISPLAYED bar instead. That distinction matters because
        /// indicators compute on raw OHLCV while the main pane may be drawing Heikin-Ashi candles
        /// with different highs and lows — a price-anchored marker then floats away from the very
        /// candle it describes, and disagrees with the speech and audio layers, which already
        /// follow the transform.
        /// </para>
        /// <para>
        /// With <see cref="ComponentConfig.MarkerTouchesBar"/> a bar-anchored marker points at the
        /// bar's low or high a couple of pixels clear of it, whatever the bar's range:
        /// <paramref name="reach"/> is how far the marker reaches from the returned y toward the
        /// bar (a triangle's height, its tip toward the bar), so its tip is what touches.
        /// </para>
        /// </summary>
        internal static float ResolveMarkerY(RenderContext ctx, ComponentConfig comp, int i, double val, float reach = 0f)
        {
            // Pine location.top and location.bottom: the pane's edge, whatever the bar or value.
            if (comp.MarkerAnchor == MarkerAnchor.TopOfPane) return ctx.Top + 8f * ctx.Density + reach;
            if (comp.MarkerAnchor == MarkerAnchor.BottomOfPane) return ctx.Bottom - 8f * ctx.Density - reach;
            if (comp.MarkerAnchor == MarkerAnchor.Value || i < 0 || i >= ctx.Data.Count)
                return ChartMath.MapY(val, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);

            var bar = ctx.Data[i];
            bool below = comp.MarkerAnchor == MarkerAnchor.BelowBar;
            if (comp.MarkerTouchesBar)
            {
                // A label pointing at the price: the bar's low or high, a fixed couple of pixels clear.
                // Screen edges, not prices: upside down the candle's foot is its high.
                float edge = ChartMath.MapY(below ? ctx.FootPrice(bar) : ctx.HeadPrice(bar), ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float gap = 2f * ctx.Density + reach;
                return below ? edge + gap : edge - gap;
            }

            double range = bar.High - bar.Low;
            // Pad by a share of the bar's own range so the gap looks consistent at any zoom, with
            // a floor for doji bars whose range is ~0.
            double pad = range > 0 ? range * 0.35 : Math.Abs(bar.Close) * 0.002;

            // The pad goes away from the candle on screen, which upside down is the other way in price.
            if (ctx.IsInverted) pad = -pad;
            double anchor = below ? ctx.FootPrice(bar) - pad : ctx.HeadPrice(bar) + pad;
            return ChartMath.MapY(anchor, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
        }

        /// <summary>
        /// <see cref="ResolveMarkerY"/> for a marker shape, stacked: a below-bar or above-bar
        /// marker with a <see cref="ComponentConfig.MarkerStackSlot"/> sits beyond its indicator's
        /// lower-slot marks on the same bar, each taking its drawn height and a small gap, so
        /// several on one candle stand one above another instead of on top of each other (Cipher
        /// A's symbols, which Market Cipher A stacks above the candle). Only marks actually on
        /// the bar take room, so a lone mark sits at the bar; marks sharing a slot are centred on
        /// one place (Cipher A's Blood Diamond over its red diamond). Unstacked, or anchored at
        /// its value, it is <see cref="ResolveMarkerY"/>.
        /// </summary>
        internal static float MarkerY(RenderContext ctx, ChartSeries series, ComponentConfig comp, int i, double val, float reach = 0f)
        {
            float own = ResolveMarkerY(ctx, comp, i, val, reach);
            if (comp.MarkerStackSlot <= 0 || comp.MarkerAnchor == MarkerAnchor.Value) return own;
            int k = ctx.ViewportStart + i;
            float gap = 2f * ctx.Density;
            // The height of each slot on this bar: the tallest mark in it that is drawn and on the bar.
            var slots = new SortedDictionary<int, float>();
            foreach (var c in series.Components)
            {
                if (c.MarkerStackSlot <= 0 || c.MarkerStackSlot > comp.MarkerStackSlot || c.MarkerAnchor != comp.MarkerAnchor) continue;
                if (!ReferenceEquals(c, comp))
                {
                    if (!c.IsVisible || c.IsEnabled == false || !c.IsDrawn) continue;
                    var d = series.GetComponentData(c.Name);
                    if (d == null || k < 0 || k >= d.Length || double.IsNaN(d[k])) continue;
                }
                var (u, dn) = MarkerReach(ctx, series, c);
                slots[c.MarkerStackSlot] = Math.Max(slots.GetValueOrDefault(c.MarkerStackSlot), u + dn);
            }
            float before = 0f;
            foreach (var (slot, height) in slots)
                if (slot < comp.MarkerStackSlot) before += height + gap;
            // The near edge of the stack is the bar's anchored place; this mark is centred in its slot.
            float centreFromFloor = before + slots[comp.MarkerStackSlot] / 2f;
            var (up, down) = MarkerReach(ctx, series, comp);
            float offset = (up - down) / 2f;   // from the mark's centre to its y
            float floor = ResolveMarkerY(ctx, comp, i, val);
            return comp.MarkerAnchor == MarkerAnchor.AboveBar
                ? floor - centreFromFloor + offset
                : floor + centreFromFloor + offset;
        }

        /// <summary>
        /// How many pixels the highest above-the-bar mark on screen reaches over the top of the
        /// plot (<paramref name="ctx"/>'s pane), placed exactly as it is drawn (<see cref="MarkerY"/>,
        /// stacking included); 0 when none does. The renderer keeps that much room under the price
        /// pane's status band, since the plot is clipped there (Cipher A's stacked diamonds, cut in
        /// half under the legend, 2026-11-22).
        /// </summary>
        internal static float AboveBarOverhang(RenderContext ctx, IEnumerable<ChartSeries> series)
        {
            float worst = 0f;
            foreach (var s in series)
            {
                if (!s.IsVisible || s.IsDrawing) continue;
                foreach (var c in s.Components)
                {
                    if (c.MarkerAnchor != MarkerAnchor.AboveBar || !c.IsVisible || c.IsEnabled == false || !c.IsDrawn) continue;
                    var d = s.GetComponentData(c.Name);
                    if (d == null) continue;
                    var (up, _) = MarkerReach(ctx, s, c);
                    for (int i = 0; i < ctx.Data.Count; i++)
                    {
                        int k = ctx.ViewportStart + i;
                        if (k >= d.Length) break;
                        if (k < 0 || double.IsNaN(d[k])) continue;
                        worst = Math.Max(worst, ctx.Top - (MarkerY(ctx, s, c, i, d[k]) - up));
                    }
                }
            }
            return worst;
        }

        /// <summary>How far a marker shape is drawn above and below its y, in pixels: a triangle
        /// stands on its y or hangs from it, the other shapes are centred on it.</summary>
        private static (float Up, float Down) MarkerReach(RenderContext ctx, ChartSeries series, ComponentConfig c)
        {
            switch (c.DisplayType)
            {
                case ComponentDisplayType.TriangleUp:
                    return (ClampMarkerExtent(Math.Max(c.Thickness * 3f, 6f) * ctx.Density, ctx), 0f);
                case ComponentDisplayType.TriangleDown:
                    return (0f, ClampMarkerExtent(Math.Max(c.Thickness * 3f, 6f) * ctx.Density, ctx));
                default:
                    float half = ClampMarkerHalfExtent(ctx, series, c);
                    return (half, half);
            }
        }

        /// <summary>
        /// Renders a fixed upward-pointing triangle at each bar's value Y. Direction is always up,
        /// regardless of value sign — use when the indicator pre-determines bullish direction.
        /// Size = comp.Thickness * 3 (same as Arrow).
        /// </summary>
        public static void RenderTriangleUp(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth  = ctx.Width / ctx.ViewportLength;
            float halfBar   = barWidth / 2.0f;
            float arrowSize = ClampMarkerExtent(Math.Max(comp.Thickness * 3f, 6f) * ctx.Density, ctx);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) continue;

                float x = (i * barWidth) + halfBar;
                float y = MarkerY(ctx, series, comp, i, val);

                using var path = new SKPath();
                path.MoveTo(x,                    y - arrowSize);
                path.LineTo(x - arrowSize / 2f,   y);
                path.LineTo(x + arrowSize / 2f,   y);
                path.Close();

                if (!MarkerPaint(series, comp, data, dataIdx, paint, out var col)) continue;
                using var lease = SKPaintPool.Rent();
                var p = lease.Paint;
                p.Color = col; p.Style = SKPaintStyle.Fill; p.IsAntialias = true;
                ctx.Canvas.DrawPath(path, p);
            }
        }

        private static readonly SKTypeface MarkerTextTypeface =
            SKTypeface.FromFamilyName("Arial", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)
            ?? SKTypeface.Default;

        /// <summary>
        /// Renders the upward triangle and a lettered disc one triangle-height beyond it, away
        /// from the bar: a filled disc in the marker's colour with its
        /// <see cref="ComponentConfig.MarkerText"/> cut out in the chart's background (the
        /// original's 🅓), or a plain ring when there is no letter. Under the disc, the bar's
        /// <see cref="ComponentCompanions.Badge"/> signs and <see cref="ComponentCompanions.BadgeWord"/>
        /// (<see cref="ComponentPictures.DrawBadges"/>). A marker that stacks under a sibling
        /// (<see cref="ComponentConfig.MarkerStacksUnder"/>) starts beyond the sibling's far edge
        /// on a bar both mark. A bar with no value but a <see cref="ComponentCompanions.Mark"/> is
        /// drawn the same way; one with neither but a word has the word alone, at the bar.
        /// </summary>
        public static void RenderTriangleUpRing(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name) ?? Array.Empty<double>();
            var marks = series.GetComponentData(comp.Name + ComponentCompanions.Mark) ?? Array.Empty<double>();
            if (data.Length == 0 && marks.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2f;
            float triangleHeight = ComponentPictures.TriangleHeight(ctx, comp);
            float ringRadius = triangleHeight * 0.45f;
            var badges = series.GetComponentData(comp.Name + ComponentCompanions.Badge);
            var words = series.GetComponentData(comp.Name + ComponentCompanions.BadgeWord);
            var hide = series.GetComponentData(comp.Name + ComponentCompanions.Hide);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length && dataIdx >= marks.Length) break;
                // A bar with no value can still carry a mark (ComponentCompanions.Mark); either
                // can be hidden (ComponentCompanions.Hide), which MarkedValue answers as NaN.
                double val = ComponentPictures.MarkedValue(series, comp, dataIdx);
                int hidden = ComponentCompanions.Hidden(hide, dataIdx);
                float x = i * barWidth + halfBar;
                if (double.IsNaN(val))
                {
                    // Nor a mark, but a word: the word alone, at the marker's place (the original's
                    // Start under the bar its count starts from).
                    double alone = dataIdx < words.Length && (hidden & (ComponentCompanions.HideMarker | ComponentCompanions.HideWord)) == 0 ? words[dataIdx] : double.NaN;
                    string? only = ComponentPictures.BadgeWord(comp, alone);
                    if (only != null && comp.MarkerAnchor != MarkerAnchor.Value)
                    {
                        bool above = comp.MarkerAnchor == MarkerAnchor.AboveBar;
                        ComponentPictures.DrawBadges(ctx, comp, x, ResolveMarkerY(ctx, comp, i, double.NaN), !above, triangleHeight, double.NaN, only,
                            paint.Color, ComponentPictures.BadgePlate(comp, alone));
                    }
                    continue;
                }

                float y = ComponentPictures.BaseY(ctx, series, comp, i) ?? ResolveMarkerY(ctx, comp, i, val, triangleHeight);
                if (!MarkerPaint(series, comp, data, dataIdx, paint, out var color)) continue;

                using (var triangle = new SKPath())
                {
                    triangle.MoveTo(x, y - triangleHeight);
                    triangle.LineTo(x - triangleHeight / 2f, y);
                    triangle.LineTo(x + triangleHeight / 2f, y);
                    triangle.Close();
                    using var triangleLease = SKPaintPool.Rent();
                    var trianglePaint = triangleLease.Paint;
                    trianglePaint.Color = color;
                    trianglePaint.Style = SKPaintStyle.Fill;
                    trianglePaint.IsAntialias = true;
                    ctx.Canvas.DrawPath(triangle, trianglePaint);
                }

                // The disc's centre is one full triangle-height beyond the triangle's far edge.
                // BelowBar goes down the screen; AboveBar goes up it. Value-anchored markers use
                // the triangle's natural far side (below) because there is no bar to point away from.
                bool up = comp.MarkerAnchor == MarkerAnchor.AboveBar;
                float ringY = up ? y - 2f * triangleHeight : y + triangleHeight;
                LetterDisc(ctx, x, ringY, ringRadius, triangleHeight, comp.MarkerText, color);

                double bits = ComponentCompanions.ShownBadges(dataIdx < badges.Length ? badges[dataIdx] : double.NaN, hidden);
                double wordIndex = dataIdx < words.Length && (hidden & ComponentCompanions.HideWord) == 0 ? words[dataIdx] : double.NaN;
                string? word = ComponentPictures.BadgeWord(comp, wordIndex);
                if (ComponentPictures.BadgeRows(bits) > 0 || word != null)
                    ComponentPictures.DrawBadges(ctx, comp, x, up ? ringY - ringRadius : ringY + ringRadius, !up, triangleHeight, bits, word, color,
                        ComponentPictures.BadgePlate(comp, wordIndex));
            }
        }

        /// <summary>
        /// A marker's letter disc: filled in <paramref name="color"/> with the letter cut out in
        /// the chart's background; with no letter, a plain ring.
        /// </summary>
        private static void LetterDisc(RenderContext ctx, float x, float y, float radius, float triangleHeight, string? letter, SKColor color)
        {
            using var discLease = SKPaintPool.Rent();
            var disc = discLease.Paint;
            disc.Color = color;
            disc.IsAntialias = true;
            if (string.IsNullOrEmpty(letter))
            {
                disc.Style = SKPaintStyle.Stroke;
                disc.StrokeWidth = Math.Max(ctx.Density, triangleHeight * 0.065f);
                disc.StrokeCap = SKStrokeCap.Round;
                ctx.Canvas.DrawCircle(x, y, radius, disc);
                return;
            }
            disc.Style = SKPaintStyle.Fill;
            ctx.Canvas.DrawCircle(x, y, radius, disc);
            using var font = new SKFont(MarkerTextTypeface, Math.Max(3f * ctx.Density, radius * 1.4f));
            var metrics = font.Metrics;
            float baseline = y - (metrics.Ascent + metrics.Descent) / 2f;
            using var textLease = SKPaintPool.Rent();
            var textPaint = textLease.Paint;
            textPaint.Color = ctx.Theme.Background.WithAlpha(255);
            textPaint.Style = SKPaintStyle.Fill;
            textPaint.IsAntialias = true;
            ctx.Canvas.DrawText(letter, x, baseline, SKTextAlign.Center, font, textPaint);
        }

        /// <summary>
        /// Renders a fixed downward-pointing triangle at each bar's value Y. Direction is always down,
        /// regardless of value sign — use when the indicator pre-determines bearish direction.
        /// Size = comp.Thickness * 3 (same as Arrow). With a <see cref="ComponentConfig.MarkerText"/>
        /// a letter disc sits over it (the original's 🅡 over a right translated top's ▼), and a
        /// bar's <see cref="ComponentCompanions.Badge"/> signs sit over that (its ✅ over a
        /// confirmation's ▼). Not on a bar whose <see cref="ComponentCompanions.Hide"/> hides the marker.
        /// </summary>
        public static void RenderTriangleDown(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth  = ctx.Width / ctx.ViewportLength;
            float halfBar   = barWidth / 2.0f;
            float arrowSize = ClampMarkerExtent(Math.Max(comp.Thickness * 3f, 6f) * ctx.Density, ctx);
            var badges = series.GetComponentData(comp.Name + ComponentCompanions.Badge);
            var hide = series.GetComponentData(comp.Name + ComponentCompanions.Hide);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                int hidden = ComponentCompanions.Hidden(hide, dataIdx);
                if (double.IsNaN(val) || (hidden & ComponentCompanions.HideMarker) != 0) continue;

                float x = (i * barWidth) + halfBar;
                float y = MarkerY(ctx, series, comp, i, val, arrowSize);

                using var path = new SKPath();
                path.MoveTo(x,                    y + arrowSize);
                path.LineTo(x - arrowSize / 2f,   y);
                path.LineTo(x + arrowSize / 2f,   y);
                path.Close();

                if (!MarkerPaint(series, comp, data, dataIdx, paint, out var col)) continue;
                using var lease = SKPaintPool.Rent();
                var p = lease.Paint;
                p.Color = col; p.Style = SKPaintStyle.Fill; p.IsAntialias = true;
                ctx.Canvas.DrawPath(path, p);

                float edge = y;
                if (!string.IsNullOrEmpty(comp.MarkerText))
                {
                    float radius = arrowSize * 0.45f;
                    LetterDisc(ctx, x, y - arrowSize, radius, arrowSize, comp.MarkerText, col);
                    edge = y - arrowSize - radius;
                }
                double bits = ComponentCompanions.ShownBadges(dataIdx < badges.Length ? badges[dataIdx] : double.NaN, hidden);
                if (ComponentPictures.BadgeRows(bits) > 0)
                    ComponentPictures.DrawBadges(ctx, comp, x, edge, down: false, arrowSize, bits, null, col);
            }
        }

        /// <summary>
        /// Renders a rotated 45° square (diamond) at each bar's value Y. Visually distinct from Dot.
        /// Ideal for divergence markers. Half-size = comp.Thickness * density.
        /// </summary>
        public static void RenderDiamond(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar  = barWidth / 2.0f;
            float half     = ClampMarkerHalfExtent(ctx, series, comp);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) continue;

                float x = (i * barWidth) + halfBar;
                float y = MarkerY(ctx, series, comp, i, val);

                using var path = new SKPath();
                path.MoveTo(x,        y - half);   // top
                path.LineTo(x + half, y);           // right
                path.LineTo(x,        y + half);   // bottom
                path.LineTo(x - half, y);           // left
                path.Close();

                if (!MarkerPaint(series, comp, data, dataIdx, paint, out var col)) continue;
                using var lease = SKPaintPool.Rent();
                var p = lease.Paint;
                p.Color = col; p.Style = SKPaintStyle.Fill; p.IsAntialias = true;
                ctx.Canvas.DrawPath(path, p);
            }
        }

        /// <summary>
        /// Renders an axis-aligned filled square at each bar's value Y.
        /// Half-size = comp.Thickness * density. Useful for POC/profile markers.
        /// </summary>
        public static void RenderSquare(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar  = barWidth / 2.0f;
            float half     = ClampMarkerHalfExtent(ctx, series, comp);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) continue;

                float x = (i * barWidth) + halfBar;
                float y = MarkerY(ctx, series, comp, i, val);

                if (!MarkerPaint(series, comp, data, dataIdx, paint, out var col)) continue;
                using var lease = SKPaintPool.Rent();
                var p = lease.Paint;
                p.Color = col; p.Style = SKPaintStyle.Fill; p.IsAntialias = true;
                ctx.Canvas.DrawRect(x - half, y - half, half * 2f, half * 2f, p);
            }
        }

        /// <summary>Renders a component-coloured rounded square with a white check mark.</summary>
        public static void RenderCheckBox(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2f;
            float half = ClampMarkerHalfExtent(Math.Max(comp.Thickness, 2f) * ctx.Density, ctx);
            float cornerRadius = Math.Min(half * 0.32f, 4f * ctx.Density);
            float checkWidth = Math.Max(ctx.Density, half * 0.22f);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) continue;

                float x = i * barWidth + halfBar;
                float y = MarkerY(ctx, series, comp, i, val);
                if (!MarkerPaint(series, comp, data, dataIdx, paint, out var color)) continue;
                var box = new SKRect(x - half, y - half, x + half, y + half);

                using (var fillLease = SKPaintPool.Rent())
                {
                    var fillPaint = fillLease.Paint;
                    fillPaint.Color = color;
                    fillPaint.Style = SKPaintStyle.Fill;
                    fillPaint.IsAntialias = true;
                    ctx.Canvas.DrawRoundRect(box, cornerRadius, cornerRadius, fillPaint);
                }

                using var check = new SKPath();
                check.MoveTo(x - half * 0.40f, y - half * 0.02f);
                check.LineTo(x - half * 0.10f, y + half * 0.28f);
                check.LineTo(x + half * 0.43f, y - half * 0.34f);
                using var checkLease = SKPaintPool.Rent();
                var checkPaint = checkLease.Paint;
                checkPaint.Color = SKColors.White;
                checkPaint.Style = SKPaintStyle.Stroke;
                checkPaint.StrokeWidth = checkWidth;
                checkPaint.StrokeCap = SKStrokeCap.Round;
                checkPaint.StrokeJoin = SKStrokeJoin.Round;
                checkPaint.IsAntialias = true;
                ctx.Canvas.DrawPath(check, checkPaint);
            }
        }

        /// <summary>Renders a component-coloured rounded square with two white circular arrows.</summary>
        public static void RenderRefreshBox(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar = barWidth / 2f;
            float half = ClampMarkerHalfExtent(Math.Max(comp.Thickness, 2f) * ctx.Density, ctx);
            float cornerRadius = Math.Min(half * 0.32f, 4f * ctx.Density);
            float orbitRadius = half * 0.50f;
            float arrowWidth = Math.Max(ctx.Density, half * 0.20f);
            float arrowHeadLength = half * 0.42f;
            float arrowHeadHalfWidth = half * 0.22f;

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) continue;

                float x = i * barWidth + halfBar;
                float y = MarkerY(ctx, series, comp, i, val);
                if (!MarkerPaint(series, comp, data, dataIdx, paint, out var color)) continue;
                var box = new SKRect(x - half, y - half, x + half, y + half);
                using (var fillLease = SKPaintPool.Rent())
                {
                    var fillPaint = fillLease.Paint;
                    fillPaint.Color = color;
                    fillPaint.Style = SKPaintStyle.Fill;
                    fillPaint.IsAntialias = true;
                    ctx.Canvas.DrawRoundRect(box, cornerRadius, cornerRadius, fillPaint);
                }

                using var arrowLease = SKPaintPool.Rent();
                var arrowPaint = arrowLease.Paint;
                arrowPaint.Color = SKColors.White;
                arrowPaint.Style = SKPaintStyle.Stroke;
                arrowPaint.StrokeWidth = arrowWidth;
                arrowPaint.StrokeCap = SKStrokeCap.Round;
                arrowPaint.StrokeJoin = SKStrokeJoin.Round;
                arrowPaint.IsAntialias = true;

                DrawCircularArrow(200f, 140f);
                DrawCircularArrow(20f, 140f);

                void DrawCircularArrow(float startDegrees, float sweepDegrees)
                {
                    var oval = new SKRect(x - orbitRadius, y - orbitRadius, x + orbitRadius, y + orbitRadius);
                    using var arc = new SKPath();
                    arc.ArcTo(oval, startDegrees, sweepDegrees, true);
                    ctx.Canvas.DrawPath(arc, arrowPaint);

                    float endAngle = (startDegrees + sweepDegrees) * MathF.PI / 180f;
                    float endX = x + MathF.Cos(endAngle) * orbitRadius;
                    float endY = y + MathF.Sin(endAngle) * orbitRadius;
                    // Positive Skia arc angles travel clockwise on screen; this is the tangent at
                    // the arc's end and therefore the direction the arrowhead points.
                    float tangentX = -MathF.Sin(endAngle), tangentY = MathF.Cos(endAngle);
                    float normalX = -tangentY, normalY = tangentX;
                    float baseX = endX - tangentX * arrowHeadLength;
                    float baseY = endY - tangentY * arrowHeadLength;
                    using var head = new SKPath();
                    head.MoveTo(baseX + normalX * arrowHeadHalfWidth, baseY + normalY * arrowHeadHalfWidth);
                    head.LineTo(endX, endY);
                    head.LineTo(baseX - normalX * arrowHeadHalfWidth, baseY - normalY * arrowHeadHalfWidth);
                    ctx.Canvas.DrawPath(head, arrowPaint);
                }
            }
        }

        /// <summary>
        /// Renders an X-shaped cross marker at each bar's value Y.
        /// Arm length = comp.Thickness * density. Useful for invalidation/alert flags.
        /// </summary>
        public static void RenderCross(RenderContext ctx, ChartSeries series, ComponentConfig comp, SKPaint paint)
        {
            var data = series.GetComponentData(comp.Name);
            if (data == null || data.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar  = barWidth / 2.0f;
            float arm      = ClampMarkerHalfExtent(ctx, series, comp);

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;
                double val = data[dataIdx];
                if (double.IsNaN(val)) continue;

                float x = (i * barWidth) + halfBar;
                float y = MarkerY(ctx, series, comp, i, val);

                if (!MarkerPaint(series, comp, data, dataIdx, paint, out var col)) continue;
                using var crossLease = SKPaintPool.Rent();
                var crossPaint = crossLease.Paint;
                crossPaint.Color = col;
                crossPaint.Style = SKPaintStyle.Stroke;
                crossPaint.StrokeWidth = Math.Max(comp.Thickness * 0.5f, 1.5f) * ctx.Density;
                crossPaint.IsAntialias = true;
                crossPaint.StrokeCap = SKStrokeCap.Round;
                ctx.Canvas.DrawLine(x - arm, y - arm, x + arm, y + arm, crossPaint);
                ctx.Canvas.DrawLine(x + arm, y - arm, x - arm, y + arm, crossPaint);
            }
        }

        /// <summary>
        /// Renders a cloud fill between two data arrays driven by a <see cref="CloudFillConfig"/>.
        /// Called by <see cref="DataLayer"/> for fills declared at the series level.
        /// </summary>
        public static void RenderCloudFill(RenderContext ctx, ChartSeries series, CloudFillConfig fill)
        {
            var upperData = series.GetComponentData(fill.UpperComponentName);
            var lowerData = series.GetComponentData(fill.LowerComponentName);
            if (upperData == null || upperData.Length == 0 || lowerData == null || lowerData.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar  = barWidth / 2.0f;

            if (!string.IsNullOrEmpty(fill.ColorComponentName)
                && series.GetComponentData(fill.ColorComponentName + ComponentCompanions.Argb).Length > 0)
            {
                if (fill.IsGradient) RenderPineGradientFill(ctx, series, fill, upperData, lowerData, barWidth, halfBar);
                else RenderPineColourFill(ctx, series, fill, upperData, lowerData, barWidth, halfBar);
                return;
            }

            SKColor.TryParse(fill.BullishColorHex, out var bullishColor);
            SKColor.TryParse(fill.BearishColorHex, out var bearishColor);

            // Alpha resolution: if the color string is 9 chars (#AARRGGBB — SkiaSharp's native
            // 8-hex format with alpha first), respect the encoded alpha so callers can control
            // opacity precisely via metadata. For the legacy 6-char (#RRGGBB) case, fall back to
            // the historical default of 90 (~35%) so existing fills keep their appearance.
            byte bullAlpha = fill.BullishColorHex.Length == 9 ? bullishColor.Alpha : (byte)90;
            byte bearAlpha = fill.BearishColorHex.Length == 9 ? bearishColor.Alpha : (byte)90;

            using var bullPaint = new SKPaint { Color = bullishColor.WithAlpha(bullAlpha), Style = SKPaintStyle.Fill };
            using var bearPaint = new SKPaint { Color = bearishColor.WithAlpha(bearAlpha), Style = SKPaintStyle.Fill };

            int  runStart = -1;
            bool lastBull = false;
            SKPoint? startCross = null; // shared apex where the previous run crossed into this one

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= upperData.Length || dataIdx >= lowerData.Length) break;
                double u = upperData[dataIdx], l = lowerData[dataIdx];
                if (double.IsNaN(u) || double.IsNaN(l))
                {
                    if (runStart >= 0) FlushCloudRun(ctx, upperData, lowerData, runStart, i - 1, lastBull, barWidth, halfBar, bullPaint, bearPaint, startCross, null);
                    runStart = -1; startCross = null; continue;
                }
                bool bull = u >= l;
                if (runStart < 0) { runStart = i; lastBull = bull; startCross = null; }
                else if (bull != lastBull)
                {
                    // The two lines cross between bar i-1 and i. Both the run that ends
                    // here and the run that starts here share that exact crossover point
                    // as an apex, so the fill is continuous instead of leaving a gap.
                    var cross = CloudCrossoverPoint(ctx, upperData, lowerData, i - 1, i, barWidth, halfBar);
                    FlushCloudRun(ctx, upperData, lowerData, runStart, i - 1, lastBull, barWidth, halfBar, bullPaint, bearPaint, startCross, cross);
                    runStart = i; lastBull = bull; startCross = cross;
                }
            }
            if (runStart >= 0)
                FlushCloudRun(ctx, upperData, lowerData, runStart, ctx.ViewportLength - 1, lastBull, barWidth, halfBar, bullPaint, bearPaint, startCross, null);
        }

        private static void RenderPineColourFill(RenderContext ctx, ChartSeries series, CloudFillConfig fill,
            double[] upperData, double[] lowerData, float barWidth, float halfBar)
        {
            var argb = series.GetComponentData(fill.ColorComponentName + ComponentCompanions.Argb);
            using var paint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = false };
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= upperData.Length || dataIdx >= lowerData.Length || dataIdx >= argb.Length) break;
                double u = upperData[dataIdx], l = lowerData[dataIdx], packed = argb[dataIdx];
                if (double.IsNaN(u) || double.IsNaN(l) || double.IsNaN(packed)) continue;
                float yu = ChartMath.MapY(u, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yl = ChartMath.MapY(l, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float top = Math.Min(yu, yl), bottom = Math.Max(yu, yl);
                if (bottom - top < 0.01f) continue;
                paint.Color = new SKColor((uint)packed);
                float x = (i * barWidth) + halfBar;
                ctx.Canvas.DrawRect(x - halfBar, top, barWidth + 0.5f, bottom - top, paint);
            }
        }

        private static void RenderPineGradientFill(RenderContext ctx, ChartSeries series, CloudFillConfig fill,
            double[] upperData, double[] lowerData, float barWidth, float halfBar)
        {
            string name = fill.ColorComponentName!;
            var topArgb = series.GetComponentData(name + ComponentCompanions.Argb);
            var bottomArgb = series.GetComponentData(name + ComponentCompanions.Argb2);
            var topValues = series.GetComponentData(name + "_top");
            var bottomValues = series.GetComponentData(name + "_bottom");
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= upperData.Length || dataIdx >= lowerData.Length || dataIdx >= topArgb.Length
                    || dataIdx >= bottomArgb.Length) break;
                double u = upperData[dataIdx], l = lowerData[dataIdx];
                double topPacked = topArgb[dataIdx], bottomPacked = bottomArgb[dataIdx];
                if (double.IsNaN(u) || double.IsNaN(l) || double.IsNaN(topPacked) || double.IsNaN(bottomPacked)) continue;
                double tv = dataIdx < topValues.Length ? topValues[dataIdx] : double.NaN;
                double bv = dataIdx < bottomValues.Length ? bottomValues[dataIdx] : double.NaN;
                if (double.IsNaN(tv)) tv = Math.Max(u, l);
                if (double.IsNaN(bv)) bv = Math.Min(u, l);
                float yu = ChartMath.MapY(u, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yl = ChartMath.MapY(l, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yTopValue = ChartMath.MapY(tv, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yBottomValue = ChartMath.MapY(bv, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float bandTop = Math.Min(yu, yl), bandBottom = Math.Max(yu, yl);
                if (bandBottom - bandTop < 0.01f) continue;
                float x = (i * barWidth) + halfBar;
                if (Math.Abs(yTopValue - yBottomValue) < 0.01f) continue;
                using var shader = SKShader.CreateLinearGradient(
                    new SKPoint(x, yTopValue), new SKPoint(x, yBottomValue),
                    new[] { new SKColor((uint)topPacked), new SKColor((uint)bottomPacked) },
                    null, SKShaderTileMode.Clamp);
                using var paint = new SKPaint { Shader = shader, Style = SKPaintStyle.Fill, IsAntialias = false };
                ctx.Canvas.DrawRect(x - halfBar, bandTop, barWidth + 0.5f, bandBottom - bandTop, paint);
            }
        }

        /// <summary>Fraction along [left,right] where the upper and lower lines cross
        /// (upper==lower). Pure so it's unit-testable. Clamped to [0,1].</summary>
        internal static double CloudCrossoverT(double u1, double l1, double u2, double l2)
        {
            double d1 = u1 - l1, d2 = u2 - l2, denom = d1 - d2;
            double t = Math.Abs(denom) < 1e-12 ? 0.5 : d1 / denom;
            return Math.Clamp(t, 0.0, 1.0);
        }

        private static SKPoint CloudCrossoverPoint(RenderContext ctx, double[] upper, double[] lower,
            int iLeft, int iRight, float barWidth, float halfBar)
        {
            int dL = ctx.ViewportStart + iLeft, dR = ctx.ViewportStart + iRight;
            double u1 = upper[dL], l1 = lower[dL], u2 = upper[dR], l2 = lower[dR];
            double t = CloudCrossoverT(u1, l1, u2, l2);
            double val = u1 + t * (u2 - u1); // == l at the crossover
            float x = ((iLeft + (float)t) * barWidth) + halfBar;
            float y = ChartMath.MapY(val, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            return new SKPoint(x, y);
        }

        private static void FlushCloudRun(RenderContext ctx,
            double[] upperData, double[] lowerData, int from, int to, bool bull,
            float barWidth, float halfBar, SKPaint bullFill, SKPaint bearFill,
            SKPoint? startCross, SKPoint? endCross)
        {
            using var path = new SKPath();
            bool started = false;
            if (startCross is { } sc) { path.MoveTo(sc.X, sc.Y); started = true; }
            for (int i = from; i <= to; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= upperData.Length) break;
                float x = (i * barWidth) + halfBar;
                float y = ChartMath.MapY(upperData[dataIdx], ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                if (!started) { path.MoveTo(x, y); started = true; } else path.LineTo(x, y);
            }
            if (endCross is { } ec) path.LineTo(ec.X, ec.Y);
            for (int i = to; i >= from; i--)
            {
                int dataIdx = ctx.ViewportStart + i;
                // Skip the slots past the data, do not stop at them. The final run is flushed
                // with `to` = the last SLOT, so at the live edge the first index this loop met was
                // already past the data and `break` dropped the WHOLE lower edge: the latest cloud
                // run — everything since the last crossover — filled only the sliver between the
                // upper line and its own chord, nothing where it was flat. Found checking every
                // area for the overrun in Cody's 2026-10-17 screenshot; AreaFillEdgeTests.
                if (dataIdx >= lowerData.Length) continue;
                float x = (i * barWidth) + halfBar;
                float y = ChartMath.MapY(lowerData[dataIdx], ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                path.LineTo(x, y);
            }
            path.Close();
            ctx.Canvas.DrawPath(path, bull ? bullFill : bearFill);
        }

        /// <summary>
        /// Renders a horizontal zone band. Two modes:
        /// - Component-centred: band follows a component's carry-forward level value with
        ///   half-width = <see cref="ZoneBandConfig.BandWidthPct"/>% of that level (S/R zones).
        /// - Fixed: band spans the full viewport between <see cref="ZoneBandConfig.FixedTop"/>
        ///   and <see cref="ZoneBandConfig.FixedBottom"/> in pane coordinates (OB/OS zones).
        /// </summary>
        /// <summary>
        /// A fixed band coloured bar by bar by the SIGN of a component
        /// (<see cref="ZoneBandConfig.SignComponentName"/>): Market Cipher B's money-flow bar, a
        /// strip along the bottom of the pane that is green while money flow is positive and
        /// maroon while it is negative. Adjacent bars of one colour are merged into one rectangle
        /// so there are no hairline seams.
        /// </summary>
        private static void RenderSignBand(RenderContext ctx, ChartSeries series, ZoneBandConfig band, float yTop, float yBottom, SKPaint positive)
        {
            var data = series.GetComponentData(band.SignComponentName);
            if (data == null || data.Length == 0) return;
            SKColor.TryParse(band.NegativeColorHex, out var neg);
            using var negative = new SKPaint { Color = neg.WithAlpha(HexAlpha(band.NegativeColorHex, 50)), Style = SKPaintStyle.Fill };
            float barWidth = ctx.Width / ctx.ViewportLength;
            int runStart = -1, runSign = 0;
            void Flush(int end)
            {
                if (runStart < 0 || runSign == 0 || end < runStart) return;
                ctx.Canvas.DrawRect(SKRect.Create(runStart * barWidth, yTop, (end - runStart + 1) * barWidth, yBottom - yTop),
                    runSign > 0 ? positive : negative);
            }
            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                double v = dataIdx < data.Length ? data[dataIdx] : double.NaN;
                int sign = double.IsNaN(v) ? 0 : (v >= 0 ? 1 : -1);
                if (sign != runSign) { Flush(i - 1); runStart = i; runSign = sign; }
            }
            Flush(ctx.ViewportLength - 1);
        }

        public static void RenderZoneBand(RenderContext ctx, ChartSeries series, ZoneBandConfig band)
        {
            SKColor.TryParse(band.ColorHex, out var color);
            byte alpha = band.ColorHex.Length == 9 ? color.Alpha : (byte)50;
            using var paint = new SKPaint { Color = color.WithAlpha(alpha), Style = SKPaintStyle.Fill };

            if (band.IsFixedMode)
            {
                float yTop    = ChartMath.MapY(band.FixedTop,    ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                float yBottom = ChartMath.MapY(band.FixedBottom, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
                if (yTop > yBottom) (yTop, yBottom) = (yBottom, yTop);
                if (!string.IsNullOrEmpty(band.SignComponentName))
                {
                    RenderSignBand(ctx, series, band, yTop, yBottom, paint);
                    return;
                }
                if (!string.IsNullOrEmpty(band.ColorComponentName))
                {
                    var colours = series.GetComponentData(band.ColorComponentName + ComponentCompanions.Argb);
                    if (colours.Length > 0)
                    {
                        float perBarWidth = ctx.Width / ctx.ViewportLength;
                        using var perBar = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = false };
                        for (int i = 0; i < ctx.ViewportLength; i++)
                        {
                            int dataIdx = ctx.ViewportStart + i;
                            if (dataIdx >= colours.Length) break;
                            double packed = colours[dataIdx];
                            if (double.IsNaN(packed)) continue;
                            perBar.Color = new SKColor((uint)packed);
                            ctx.Canvas.DrawRect(i * perBarWidth, yTop, perBarWidth + 0.5f, yBottom - yTop, perBar);
                        }
                        return;
                    }
                }
                ctx.Canvas.DrawRect(SKRect.Create(0f, yTop, ctx.Width, yBottom - yTop), paint);
                return;
            }

            var data = series.GetComponentData(band.ComponentName);
            if (data == null || data.Length == 0) return;

            float barWidth    = ctx.Width / ctx.ViewportLength;
            double halfWidthRatio = band.BandWidthPct / 100.0;

            int    runStart = -1;
            double runLevel = double.NaN;

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= data.Length) break;

                double v        = data[dataIdx];
                bool   isNaN    = double.IsNaN(v);
                // Treat a change of level as a new run so each distinct S/R level gets its own band.
                bool   newLevel = !isNaN && !double.IsNaN(runLevel) && Math.Abs(v - runLevel) > runLevel * 0.0001;

                if (isNaN || newLevel)
                {
                    if (runStart >= 0)
                        FlushZoneBand(ctx, runLevel, runStart, i - 1, barWidth, halfWidthRatio, paint);
                    runStart = isNaN ? -1 : i;
                    runLevel = isNaN ? double.NaN : v;
                }
                else if (runStart < 0)
                {
                    runStart = i;
                    runLevel = v;
                }
            }
            // Flushed at the last BAR with data, not the last slot: a band around a level the
            // indicator has stopped reporting is not drawn into the future space, the rule every
            // other area follows since Cody's 2026-10-17 screenshot (AreaFillEdgeTests). Until
            // then the last S/R zone ran on to the pane's right edge.
            if (runStart >= 0)
                FlushZoneBand(ctx, runLevel, runStart, Math.Min(ctx.ViewportLength, data.Length - ctx.ViewportStart) - 1,
                    barWidth, halfWidthRatio, paint);
        }

        /// <summary>
        /// Renders a continuous ribbon of small colored dots at each bar's Y position (stored in the
        /// component array — typically the close price). The dot color is interpolated along a
        /// teal ↔ gray ↔ red gradient driven by a companion "_color" array holding the raw oscillator
        /// value (expected range ≈ −100 … +100, as produced by the Wave Trend oscillator).
        ///
        /// teal  (#00FF9F) = WT deeply negative (oversold momentum)
        /// gray  (#90A4AE) = WT near zero       (neutral momentum)
        /// red   (#FF3D00) = WT deeply positive  (overbought momentum)
        /// </summary>
        public static void RenderGradientDot(RenderContext ctx, ChartSeries series, ComponentConfig comp)
        {
            var posData   = series.GetComponentData(comp.Name);                // Y positions (e.g. close price)
            var colorData = series.GetComponentData(comp.Name + "_color");     // oscillator values for color

            if (posData == null || posData.Length == 0) return;

            float barWidth = ctx.Width / ctx.ViewportLength;
            float halfBar  = barWidth / 2.0f;
            float radius   = ClampMarkerHalfExtent(Math.Max(comp.Thickness, 1.5f) * ctx.Density, ctx);

            // Gradient anchor colours — must match RenderDot's palette exactly.
            // Power curve (0.6) applied below so moderate WT readings saturate vividly.
            var teal = new SKColor(0,   255, 159);  // #00FF9F oversold
            var gray = new SKColor(144, 164, 174);  // #90A4AE neutral
            var red  = new SKColor(255,  61,   0);  // #FF3D00 overbought
            byte alpha = 230;

            for (int i = 0; i < ctx.ViewportLength; i++)
            {
                int dataIdx = ctx.ViewportStart + i;
                if (dataIdx >= posData.Length) break;

                double yVal = posData[dataIdx];
                if (double.IsNaN(yVal)) continue;

                float x = (i * barWidth) + halfBar;
                float y = ChartMath.MapY(yVal, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);

                // Determine dot color from the oscillator value (clamped to ±100).
                SKColor dotColor;
                if (colorData != null && dataIdx < colorData.Length && !double.IsNaN(colorData[dataIdx]))
                {
                    double wt = Math.Clamp(colorData[dataIdx], -100.0, 100.0);
                    // Power curve (exponent 0.6): saturates color faster at moderate WT values.
                    float t = (float)Math.Pow(Math.Abs(wt) / 100.0, 0.6);
                    SKColor from = gray;          // neutral center — always gray
                    SKColor to   = wt < 0 ? teal : red;
                    dotColor = new SKColor(
                        (byte)(from.Red   + (to.Red   - from.Red)   * t),
                        (byte)(from.Green + (to.Green - from.Green) * t),
                        (byte)(from.Blue  + (to.Blue  - from.Blue)  * t),
                        alpha);
                }
                else
                {
                    dotColor = gray.WithAlpha(alpha);
                }

                using var dotPaint = new SKPaint { Color = dotColor, Style = SKPaintStyle.Fill, IsAntialias = true };
                ctx.Canvas.DrawCircle(x, y, radius, dotPaint);
            }
        }

        private static void FlushZoneBand(RenderContext ctx, double level, int from, int to,
            float barWidth, double halfWidthRatio, SKPaint paint)
        {
            double topPrice    = level * (1.0 + halfWidthRatio);
            double bottomPrice = level * (1.0 - halfWidthRatio);

            float yTop    = ChartMath.MapY(topPrice,    ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            float yBottom = ChartMath.MapY(bottomPrice, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);
            float xLeft   = from * barWidth;
            float xRight  = (to + 1) * barWidth;

            // Ensure yTop < yBottom (MapY inverts Y axis — higher price = smaller Y)
            if (yTop > yBottom) (yTop, yBottom) = (yBottom, yTop);

            ctx.Canvas.DrawRect(SKRect.Create(xLeft, yTop, xRight - xLeft, yBottom - yTop), paint);
        }
    }
}
