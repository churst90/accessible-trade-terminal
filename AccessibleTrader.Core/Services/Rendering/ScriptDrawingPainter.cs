using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Sdk.Models;
using SkiaSharp;

namespace AccessibleTrader.Core.Services.Rendering
{
    /// <summary>
    /// Paints a Pine script's lines, boxes, fills, polylines and labels in its pane, over the data, in the script's own
    /// colours (a colour of <c>na</c> is not drawn). What is painted is the script's current drawings, the forming
    /// bar's included; speech reads the ones that stood at the last close (<see cref="ScriptDrawingStamp"/>). Tables
    /// are not painted here: the chart shows them as page overlays (ChartArea).
    ///
    /// <para>
    /// Simplified next to TradingView: a curved polyline is drawn straight, label shapes are plain geometric marks,
    /// and text uses the chart's font at the script's size word.
    /// </para>
    /// </summary>
    public static class ScriptDrawingPainter
    {
        /// <summary>Paints every visible Pine series' drawings in this pane.</summary>
        public static void Paint(RenderContext ctx, IReadOnlyList<ChartSeries> paneSeries)
        {
            if (ctx.ViewportLength <= 0) return;
            foreach (var series in paneSeries)
            {
                if (!series.IsVisible || !PineSpeech.IsPine(series)) continue;
                var drawings = ScriptDrawingStamp.Current(series.Data);
                if (drawings.IsEmpty) continue;
                Paint(ctx, drawings);
            }
        }

        internal static void Paint(RenderContext ctx, ScriptDrawings drawings)
        {
            var linesByNumber = drawings.Lines.ToDictionary(l => l.Number);
            foreach (var fill in drawings.Linefills)
                if (linesByNumber.TryGetValue(fill.Line1, out var a) && linesByNumber.TryGetValue(fill.Line2, out var b))
                    PaintLinefill(ctx, fill, a, b);
            foreach (var box in drawings.Boxes) PaintBox(ctx, box);
            foreach (var polyline in drawings.Polylines) PaintPolyline(ctx, polyline);
            foreach (var line in drawings.Lines) PaintLine(ctx, line);
            foreach (var label in drawings.Labels) PaintLabel(ctx, label);
        }

        /// <summary>The x of a (fractional) bar, on the candle renderer's bar centres (HeadlineMarkerPainter.BarCentreX).</summary>
        internal static float X(RenderContext ctx, double bar)
        {
            float barWidth = ctx.Width / ctx.ViewportLength;
            return (float)((bar - ctx.ViewportStart) * barWidth + barWidth / 2f);
        }

        internal static float Y(RenderContext ctx, double price) =>
            ChartMath.MapY(price, ctx.Top, ctx.Bottom, ctx.Min, ctx.Max, ctx.IsLogScale, ctx.IsInverted);

        // The two ends of a line in pixels, carried to the pane's edge on an extended side. Null when it has no length
        // to draw or its points are not numbers.
        internal static (SKPoint From, SKPoint To)? Ends(RenderContext ctx, ScriptPoint from, ScriptPoint to, string extend)
        {
            if (double.IsNaN(from.Bar) || double.IsNaN(to.Bar) || double.IsNaN(from.Price) || double.IsNaN(to.Price))
                return null;
            var p1 = new SKPoint(X(ctx, from.Bar), Y(ctx, from.Price));
            var p2 = new SKPoint(X(ctx, to.Bar), Y(ctx, to.Price));
            if (extend is "n" || (p1.X == p2.X && p1.Y == p2.Y)) return (p1, p2);
            // Carry along the line's direction to well past the pane; the clip trims it.
            float dx = p2.X - p1.X, dy = p2.Y - p1.Y;
            float length = MathF.Sqrt(dx * dx + dy * dy);
            float reach = (ctx.Width + ctx.Height) * 2f / length;
            var left = p1.X <= p2.X ? p1 : p2;
            var right = p1.X <= p2.X ? p2 : p1;
            float ux = (right.X - left.X), uy = (right.Y - left.Y);
            if (ux == 0)
            {
                // Vertical: "left" and "right" read as the two ends.
                ux = p2.X - p1.X; uy = p2.Y - p1.Y; left = p1; right = p2;
            }
            if (extend is "l" or "b") left = new SKPoint(left.X - ux * reach, left.Y - uy * reach);
            if (extend is "r" or "b") right = new SKPoint(right.X + ux * reach, right.Y + uy * reach);
            return (left, right);
        }

        private static SKPathEffect? Dash(RenderContext ctx, string style, float width) => style switch
        {
            "dot" => SKPathEffect.CreateDash(new[] { width, 2f * width + 2f * ctx.Density }, 0),
            "dsh" => SKPathEffect.CreateDash(new[] { 6f * ctx.Density + 2f * width, 4f * ctx.Density + width }, 0),
            _ => null,
        };

        private static void PaintLine(RenderContext ctx, ScriptLine line)
        {
            if (line.Color is not { } colour) return;
            if (Ends(ctx, line.From, line.To, line.Extend) is not var (from, to)) return;
            float width = Math.Max(1, line.Width) * ctx.Density;
            using var effect = Dash(ctx, line.Style, width);
            using var paint = new SKPaint
            {
                Color = new SKColor(colour), Style = SKPaintStyle.Stroke, StrokeWidth = width, IsAntialias = true,
                StrokeCap = SKStrokeCap.Butt, PathEffect = effect,
            };
            ctx.Canvas.DrawLine(from, to, paint);
            // Arrow styles put a head on the line's own ends, not on its extension.
            var a = new SKPoint(X(ctx, line.From.Bar), Y(ctx, line.From.Price));
            var b = new SKPoint(X(ctx, line.To.Bar), Y(ctx, line.To.Price));
            paint.PathEffect = null;
            if (line.Style is "ar" or "ab") ArrowHead(ctx, a, b, width, paint);
            if (line.Style is "al" or "ab") ArrowHead(ctx, b, a, width, paint);
        }

        private static void ArrowHead(RenderContext ctx, SKPoint from, SKPoint tip, float width, SKPaint paint)
        {
            float dx = tip.X - from.X, dy = tip.Y - from.Y, length = MathF.Sqrt(dx * dx + dy * dy);
            if (length < 1f) return;
            float size = 4f * ctx.Density + 2f * width;
            float ux = dx / length, uy = dy / length;
            using var path = new SKPath();
            path.MoveTo(tip);
            path.LineTo(tip.X - ux * size - uy * size / 2f, tip.Y - uy * size + ux * size / 2f);
            path.LineTo(tip.X - ux * size + uy * size / 2f, tip.Y - uy * size - ux * size / 2f);
            path.Close();
            var style = paint.Style;
            paint.Style = SKPaintStyle.Fill;
            ctx.Canvas.DrawPath(path, paint);
            paint.Style = style;
        }

        private static void PaintLinefill(RenderContext ctx, ScriptLinefill fill, ScriptLine a, ScriptLine b)
        {
            if (fill.Color is not { } colour) return;
            if (Ends(ctx, a.From, a.To, a.Extend) is not var (a1, a2)) return;
            if (Ends(ctx, b.From, b.To, b.Extend) is not var (b1, b2)) return;
            using var path = new SKPath();
            path.MoveTo(a1);
            path.LineTo(a2);
            path.LineTo(b2);
            path.LineTo(b1);
            path.Close();
            using var paint = new SKPaint { Color = new SKColor(colour), Style = SKPaintStyle.Fill, IsAntialias = true };
            ctx.Canvas.DrawPath(path, paint);
        }

        private static void PaintBox(RenderContext ctx, ScriptBox box)
        {
            if (double.IsNaN(box.TopLeft.Bar) || double.IsNaN(box.BottomRight.Bar)) return;
            float left = X(ctx, Math.Min(box.TopLeft.Bar, box.BottomRight.Bar));
            float right = X(ctx, Math.Max(box.TopLeft.Bar, box.BottomRight.Bar));
            if (box.Extend is "l" or "b") left = ctx.PaneRect.Left - 1f;
            if (box.Extend is "r" or "b") right = ctx.PaneRect.Right + 1f;
            float top = Y(ctx, box.Top), bottom = Y(ctx, box.Bottom);
            var rect = new SKRect(left, Math.Min(top, bottom), right, Math.Max(top, bottom));
            if (box.BackgroundColor is { } fill)
            {
                using var paint = new SKPaint { Color = new SKColor(fill), Style = SKPaintStyle.Fill };
                ctx.Canvas.DrawRect(rect, paint);
            }
            if (box.BorderColor is { } border && box.BorderWidth > 0)
            {
                float width = box.BorderWidth * ctx.Density;
                using var effect = Dash(ctx, box.BorderStyle, width);
                using var paint = new SKPaint
                {
                    Color = new SKColor(border), Style = SKPaintStyle.Stroke, StrokeWidth = width, IsAntialias = true,
                    PathEffect = effect,
                };
                ctx.Canvas.DrawRect(rect, paint);
            }
            string text = box.Text ?? string.Empty;
            if (text.Length > 0 && box.TextColor is { } ink)
            {
                using var font = new SKFont(SKTypeface.Default, FontSize(ctx, box.TextSize));
                using var paint = new SKPaint { Color = new SKColor(ink), IsAntialias = true };
                DrawLines(ctx, text, rect.MidX, rect.MidY, font, paint, SKTextAlign.Center, centred: true);
            }
        }

        private static void PaintPolyline(RenderContext ctx, ScriptPolyline polyline)
        {
            if (polyline.Points.Count < 2) return;
            using var path = new SKPath();
            path.MoveTo(X(ctx, polyline.Points[0].Bar), Y(ctx, polyline.Points[0].Price));
            for (int i = 1; i < polyline.Points.Count; i++)
                path.LineTo(X(ctx, polyline.Points[i].Bar), Y(ctx, polyline.Points[i].Price));
            if (polyline.Closed) path.Close();
            if (polyline.FillColor is { } fill)
            {
                using var paint = new SKPaint { Color = new SKColor(fill), Style = SKPaintStyle.Fill, IsAntialias = true };
                ctx.Canvas.DrawPath(path, paint);
            }
            if (polyline.LineColor is { } colour && polyline.LineWidth > 0)
            {
                float width = polyline.LineWidth * ctx.Density;
                using var effect = Dash(ctx, polyline.LineStyle, width);
                using var paint = new SKPaint
                {
                    Color = new SKColor(colour), Style = SKPaintStyle.Stroke, StrokeWidth = width, IsAntialias = true,
                    StrokeJoin = SKStrokeJoin.Round, PathEffect = effect,
                };
                ctx.Canvas.DrawPath(path, paint);
            }
        }

        /// <summary>TradingView's size words in chart pixels.</summary>
        internal static float FontSize(RenderContext ctx, string size) => ctx.Density * size switch
        {
            "tiny" => 8f,
            "small" => 10f,
            "large" => 16f,
            "huge" => 22f,
            _ => 12f,
        };

        private static void PaintLabel(RenderContext ctx, ScriptLabel label)
        {
            if (double.IsNaN(label.At.Bar) || double.IsNaN(label.At.Price)) return;
            float x = X(ctx, label.At.Bar), y = Y(ctx, label.At.Price);
            float d = ctx.Density;
            string text = label.Text ?? string.Empty;
            float size = FontSize(ctx, label.Size);
            SKColor? back = label.Color is { } c ? new SKColor(c) : null;
            SKColor? ink = label.TextColor is { } t ? new SKColor(t) : null;

            // A shape style: the mark at the point, any text beside it.
            if (ShapeStyle(label.Style))
            {
                float r = size * 0.5f;
                if (back is { } shapeColour) PaintShape(ctx, label.Style, x, y, r, shapeColour);
                if (text.Length > 0 && (ink ?? back) is { } shapeInk)
                {
                    using var font = new SKFont(SKTypeface.Default, size);
                    using var paint = new SKPaint { Color = shapeInk, IsAntialias = true };
                    bool below = label.Style is "tup" or "aup";
                    DrawLines(ctx, text, x, below ? y + r + 2f * d + size : y - r - 2f * d - LinesHeight(text, size) + size,
                        font, paint, SKTextAlign.Center, centred: false);
                }
                return;
            }

            if (text.Length == 0 && back is null) return;
            using var bubbleFont = new SKFont(SKTypeface.Default, size);
            float pad = 4f * d, pointer = 5f * d;
            var lines = text.Split('\n');
            float textWidth = lines.Length == 0 ? 0 : lines.Max(l => bubbleFont.MeasureText(l));
            float width = Math.Max(textWidth + 2f * pad, 2f * pointer);
            float height = LinesHeight(text, size) + 2f * pad;
            // "ldn" (the default) sits above the point and points down to it; "lup" sits below; left and right sit
            // beside it; "lc" and the plain text style sit on it.
            var (left, top) = label.Style switch
            {
                "lup" or "lul" or "lur" => (x - width / 2f, y + pointer),
                "ll" => (x + pointer, y - height / 2f),
                "lr" => (x - pointer - width, y - height / 2f),
                "lc" or "txt" or "n" => (x - width / 2f, y - height / 2f),
                _ => (x - width / 2f, y - pointer - height),
            };
            var rect = new SKRect(left, top, left + width, top + height);
            if (back is { } bubble && label.Style != "txt")
            {
                using var paint = new SKPaint { Color = bubble, Style = SKPaintStyle.Fill, IsAntialias = true };
                ctx.Canvas.DrawRoundRect(rect, 3f * d, 3f * d, paint);
                using var path = new SKPath();
                switch (label.Style)
                {
                    case "lup" or "lul" or "lur":
                        path.MoveTo(x, y); path.LineTo(x - pointer, rect.Top + 1); path.LineTo(x + pointer, rect.Top + 1);
                        break;
                    case "ll":
                        path.MoveTo(x, y); path.LineTo(rect.Left + 1, y - pointer); path.LineTo(rect.Left + 1, y + pointer);
                        break;
                    case "lr":
                        path.MoveTo(x, y); path.LineTo(rect.Right - 1, y - pointer); path.LineTo(rect.Right - 1, y + pointer);
                        break;
                    case "lc" or "n":
                        break;
                    default:
                        path.MoveTo(x, y); path.LineTo(x - pointer, rect.Bottom - 1); path.LineTo(x + pointer, rect.Bottom - 1);
                        break;
                }
                path.Close();
                ctx.Canvas.DrawPath(path, paint);
            }
            if (text.Length > 0 && (ink ?? (label.Style == "txt" ? back : null)) is { } textInk)
            {
                using var paint = new SKPaint { Color = textInk, IsAntialias = true };
                DrawLines(ctx, text, rect.MidX, rect.Top + pad + size, bubbleFont, paint, SKTextAlign.Center, centred: false);
            }
        }

        internal static bool ShapeStyle(string style) =>
            style is "tup" or "tdn" or "aup" or "adn" or "xcr" or "cr" or "flg" or "cir" or "sq" or "dia";

        private static void PaintShape(RenderContext ctx, string style, float x, float y, float r, SKColor colour)
        {
            using var paint = new SKPaint { Color = colour, Style = SKPaintStyle.Fill, IsAntialias = true, StrokeWidth = 2f * ctx.Density };
            using var path = new SKPath();
            switch (style)
            {
                case "tup" or "aup":
                    path.MoveTo(x, y - r); path.LineTo(x + r, y + r); path.LineTo(x - r, y + r); path.Close();
                    ctx.Canvas.DrawPath(path, paint);
                    break;
                case "tdn" or "adn":
                    path.MoveTo(x, y + r); path.LineTo(x + r, y - r); path.LineTo(x - r, y - r); path.Close();
                    ctx.Canvas.DrawPath(path, paint);
                    break;
                case "cir":
                    ctx.Canvas.DrawCircle(x, y, r, paint);
                    break;
                case "sq":
                    ctx.Canvas.DrawRect(x - r, y - r, 2f * r, 2f * r, paint);
                    break;
                case "dia":
                    path.MoveTo(x, y - r); path.LineTo(x + r, y); path.LineTo(x, y + r); path.LineTo(x - r, y); path.Close();
                    ctx.Canvas.DrawPath(path, paint);
                    break;
                case "flg":
                    paint.Style = SKPaintStyle.Stroke;
                    ctx.Canvas.DrawLine(x - r / 2f, y + r, x - r / 2f, y - r, paint);
                    paint.Style = SKPaintStyle.Fill;
                    path.MoveTo(x - r / 2f, y - r); path.LineTo(x + r, y - r / 2f); path.LineTo(x - r / 2f, y); path.Close();
                    ctx.Canvas.DrawPath(path, paint);
                    break;
                case "xcr":
                    paint.Style = SKPaintStyle.Stroke;
                    ctx.Canvas.DrawLine(x - r, y - r, x + r, y + r, paint);
                    ctx.Canvas.DrawLine(x - r, y + r, x + r, y - r, paint);
                    break;
                default:
                    paint.Style = SKPaintStyle.Stroke;
                    ctx.Canvas.DrawLine(x - r, y, x + r, y, paint);
                    ctx.Canvas.DrawLine(x, y - r, x, y + r, paint);
                    break;
            }
        }

        private static float LinesHeight(string text, float size) =>
            Math.Max(1, text.Split('\n').Length) * size * 1.2f;

        // Draws text a line at a time, the first baseline at y (or the block centred on y).
        private static void DrawLines(RenderContext ctx, string text, float x, float y, SKFont font, SKPaint paint,
            SKTextAlign align, bool centred)
        {
            var lines = text.Split('\n');
            float step = font.Size * 1.2f;
            float first = centred ? y - (lines.Length * step) / 2f + font.Size * 0.85f : y;
            for (int i = 0; i < lines.Length; i++)
                ctx.Canvas.DrawText(lines[i], x, first + i * step, align, font, paint);
        }
    }
}
