using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Rendering;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Theming;
using Newtonsoft.Json.Linq;
using NSubstitute;
using SkiaSharp;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 10 part 2: a script's drawings painted in its own colours, read off the pixels. What is painted is the
// current set, the forming bar's included; na is not drawn; an extended line reaches the pane's edge.
public class ScriptDrawingPainterTests
{
    private const int W = 400, H = 300, N = 20;
    private const uint Red = 0xFFFF0000, Blue = 0xFF0000FF;

    private static ChartTheme Theme()
    {
        var settings = Substitute.For<ISettingsManager>();
        settings.GetSetting(Arg.Any<string>(), Arg.Any<JToken?>()).Returns((JToken?)null);
        return new ThemeService(settings).Current;
    }

    private static List<Ohlcv> Bars() => Enumerable.Range(0, N)
        .Select(i => new Ohlcv(new DateTime(2026, 1, 1).AddHours(i), 100, 101, 99, 100, 1)).ToList();

    private static ScriptPoint P(double bar, double price) => new(bar, DateTime.MinValue, price);

    private static ScriptLine Line(int n, ScriptPoint from, ScriptPoint to, uint? color, string extend = "n") =>
        new(n, 0, from, to, extend, color, "sol", 3);

    private static ScriptDrawings Drawings(IReadOnlyList<ScriptLine>? lines = null, IReadOnlyList<ScriptBox>? boxes = null) =>
        new(lines ?? Array.Empty<ScriptLine>(), Array.Empty<ScriptLabel>(), boxes ?? Array.Empty<ScriptBox>(),
            Array.Empty<ScriptLinefill>(), Array.Empty<ScriptPolyline>(), Array.Empty<ScriptTable>());

    private static (SKBitmap Bmp, RenderContext Ctx, SKCanvas Canvas) Canvas()
    {
        var theme = Theme();
        var bmp = new SKBitmap(W, H);
        var canvas = new SKCanvas(bmp);
        canvas.Clear(theme.Background);
        var ctx = new RenderContext(canvas, new SKRect(0, 0, W, H), Bars(), 0, N, 90, 110, false, W / (float)N, 1f,
            "Main", -1, theme);
        return (bmp, ctx, canvas);
    }

    private static bool Inked(SKBitmap bmp, float x, float y, SKColor ink, int radius = 2)
    {
        for (int dy = -radius; dy <= radius; dy++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            int px = (int)x + dx, py = (int)y + dy;
            if (px < 0 || py < 0 || px >= bmp.Width || py >= bmp.Height) continue;
            var c = bmp.GetPixel(px, py);
            if (Math.Abs(c.Red - ink.Red) < 40 && Math.Abs(c.Green - ink.Green) < 40 && Math.Abs(c.Blue - ink.Blue) < 40)
                return true;
        }
        return false;
    }

    [Fact]
    public void A_line_is_painted_in_its_colour_between_its_ends_and_an_na_line_is_not()
    {
        var (bmp, ctx, canvas) = Canvas();
        using (bmp) using (canvas)
        {
            ScriptDrawingPainter.Paint(ctx, Drawings(new[]
            {
                Line(1, P(2, 95), P(8, 105), Red),
                Line(2, P(2, 105), P(8, 95), null),
            }));
            canvas.Flush();
            float midX = ScriptDrawingPainter.X(ctx, 5), midY = ScriptDrawingPainter.Y(ctx, 100);
            Assert.True(Inked(bmp, midX, midY, SKColors.Red), "the red line crosses its middle");
            // The na line would cross the red one's middle too; off the crossing, at bar 3, nothing is drawn.
            Assert.False(Inked(bmp, ScriptDrawingPainter.X(ctx, 3), ScriptDrawingPainter.Y(ctx, 105 - 10 / 6.0), SKColors.Red));
            Assert.False(Inked(bmp, ScriptDrawingPainter.X(ctx, 12), ScriptDrawingPainter.Y(ctx, 108), SKColors.Red),
                "a line that does not extend stops at its end");
        }
    }

    [Fact]
    public void An_extended_line_reaches_the_pane_edge_and_a_box_fills_with_its_background()
    {
        var (bmp, ctx, canvas) = Canvas();
        using (bmp) using (canvas)
        {
            var box = new ScriptBox(1, 0, P(12, 108), P(16, 104), "n", null, "sol", 1, Blue, "", null, "normal");
            ScriptDrawingPainter.Paint(ctx, Drawings(new[] { Line(1, P(2, 95), P(4, 95), Red, extend: "r") }, new[] { box }));
            canvas.Flush();
            Assert.True(Inked(bmp, W - 3, ScriptDrawingPainter.Y(ctx, 95), SKColors.Red), "extend.right runs to the right edge");
            Assert.True(Inked(bmp, ScriptDrawingPainter.X(ctx, 14), ScriptDrawingPainter.Y(ctx, 106), SKColors.Blue));
            Assert.False(Inked(bmp, ScriptDrawingPainter.X(ctx, 14), ScriptDrawingPainter.Y(ctx, 100), SKColors.Blue));
        }
    }

    [Fact]
    public void The_series_path_paints_the_forming_bars_drawings_too()
    {
        // Speech reads the closed set; the chart shows what the script shows now, the forming bar's included.
        var (bmp, ctx, canvas) = Canvas();
        using (bmp) using (canvas)
        {
            var (provider, meta) = PineSpeechTestKit.Load("""
                indicator("Paint", overlay = true)
                plot(close)
                """);
            var series = PineSpeechTestKit.Series(provider, meta, Bars());
            var forming = Drawings(new[] { Line(1, P(2, 95), P(8, 105), Red) });
            ScriptDrawingStamp.Set(series.Data, ScriptDrawings.Empty, forming);
            ScriptDrawingPainter.Paint(ctx, new[] { series });
            canvas.Flush();
            Assert.True(Inked(bmp, ScriptDrawingPainter.X(ctx, 5), ScriptDrawingPainter.Y(ctx, 100), SKColors.Red));
        }
    }
}
