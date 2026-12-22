using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Rendering;
using AccessibleTrader.Core.Services.Theming;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Theming;
using NSubstitute;
using SkiaSharp;

namespace AccessibleTrader.Tests.PineScript.Host;

public class PineProviderVisualTests
{
    private const int W = 200, H = 100;
    private static readonly SKColor Red = new(0xFFFF0000);
    private static readonly SKColor Green = new(0xFF00FF00);
    private static readonly SKColor Blue = new(0xFF0000FF);

    private static uint Packed(SKColor c) => (uint)c;

    private static ChartTheme Theme()
    {
        var settings = Substitute.For<ISettingsManager>();
        settings.GetSetting(Arg.Any<string>(), Arg.Any<Newtonsoft.Json.Linq.JToken?>()).Returns((Newtonsoft.Json.Linq.JToken?)null);
        return new ThemeService(settings).Current;
    }

    private static List<Ohlcv> Bars(int n = 4)
    {
        var list = new List<Ohlcv>();
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < n; i++)
            list.Add(new Ohlcv(start.AddHours(i), 40 + i, 70 + i, 20 + i, 50 + i, 100));
        return list;
    }

    private static RenderContext Ctx(SKCanvas canvas, List<Ohlcv>? bars = null, string pane = "Main",
        double min = 0, double max = 100)
    {
        bars ??= Bars();
        return new RenderContext(
            Canvas: canvas, PaneRect: SKRect.Create(0, 0, W, H), Data: bars,
            ViewportStart: 0, ViewportLength: bars.Count, Min: min, Max: max,
            IsLogScale: false, ItemWidth: (float)W / bars.Count, Density: 1f,
            PaneName: pane, LocalCursorIndex: 0, Theme: Theme());
    }

    private static ChartSeries Series(string id, string pane, params ComponentConfig[] comps)
    {
        var cfg = new SeriesConfig { Id = id, Name = id, Pane = pane, IsVisible = true };
        foreach (var c in comps) cfg.Components.Add(c);
        return new ChartSeries(cfg, new SeriesDataBuffer { SeriesId = id });
    }

    private static ComponentConfig Comp(string name, ComponentDisplayType type) => new()
    {
        Name = name, DisplayName = name, DisplayType = type, ColorHex = "#FFFFFFFF",
        IsVisible = true, IsEnabled = true, Thickness = 10f,
    };

    private static SKBitmap Render(Action<SKCanvas> draw)
    {
        var bmp = new SKBitmap(W, H);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Black);
            draw(canvas);
        }
        return bmp;
    }

    private static int CountExact(SKBitmap bmp, SKColor colour)
    {
        int n = 0;
        for (int y = 0; y < bmp.Height; y++)
            for (int x = 0; x < bmp.Width; x++)
                if (bmp.GetPixel(x, y) == colour) n++;
        return n;
    }

    [Fact]
    public void LineUsesPerBarColourAndNaLeavesGap()
    {
        var comp = Comp("v", ComponentDisplayType.Line);
        comp.ColorHex = "#FF4CAF50";
        var series = Series("s", "Main", comp);
        series.Data.ComponentData["v"] = new[] { 70.0, 70.0, 70.0, 70.0, 70.0 };
        series.Data.ComponentData["v" + ComponentCompanions.Argb] = new[]
        {
            (double)Packed(Red), (double)Packed(Red), double.NaN, (double)Packed(Green), (double)Packed(Green),
        };
        using var paint = new SKPaint { Color = SKColors.White, StrokeWidth = 3f };
        using var bmp = Render(c => StandardRenderers.RenderLine(Ctx(c, Bars(5)), series, comp, paint));
        Assert.True(CountExact(bmp, Red) > 5);
        Assert.True(CountExact(bmp, Green) > 5);
        int xNa = (int)(W / 5.0 * 2.5);
        bool any = false;
        for (int y = 0; y < H; y++)
            if (bmp.GetPixel(xNa, y) != SKColors.Black) any = true;
        Assert.False(any, "the na-coloured bar should leave the background showing");
    }

    [Fact]
    public void DirectionalBarsUsePerBarColourAndNaLeavesGap()
    {
        var comp = Comp("v", ComponentDisplayType.Bar);
        comp.Thickness = 2; comp.ReferenceLevel = 0;
        var series = Series("s", "Main", comp);
        series.Data.ComponentData["v"] = new[] { 50.0, 60.0, 70.0 };
        series.Data.ComponentData["v" + ComponentCompanions.Argb] = new[]
        {
            (double)Packed(Red), double.NaN, (double)Packed(Green),
        };
        var bars = Bars(3);
        using var bmp = Render(c => StandardRenderers.RenderDirectionalBars(Ctx(c, bars), series, comp));
        int y = (int)ChartMath.MapY(10, 0, H, 0, 100, false, false);
        Assert.Equal(Red, bmp.GetPixel(33, y));
        Assert.Equal(SKColors.Black, bmp.GetPixel(100, y));
        Assert.Equal(Green, bmp.GetPixel(167, y));
    }

    [Fact]
    public void DotUsesPerBarColourAndNaLeavesGap()
    {
        var comp = Comp("v", ComponentDisplayType.Dot);
        var series = Series("s", "Main", comp);
        series.Data.ComponentData["v"] = new[] { 50.0, 50.0, 50.0 };
        series.Data.ComponentData["v" + ComponentCompanions.Argb] = new[]
        {
            (double)Packed(Red), double.NaN, (double)Packed(Green),
        };
        var bars = Bars(3);
        using var bmp = Render(c => StandardRenderers.RenderDot(Ctx(c, bars), series, comp, new SKPaint()));
        Assert.Equal(Red, bmp.GetPixel(33, 50));
        Assert.Equal(SKColors.Black, bmp.GetPixel(100, 50));
        Assert.Equal(Green, bmp.GetPixel(167, 50));
    }

    [Fact]
    public void MarkerColorAtHonoursArgbAndNa()
    {
        var comp = Comp("v", ComponentDisplayType.Dot);
        var series = Series("s", "Main", comp);
        series.Data.ComponentData["v"] = new[] { 1.0, 1.0, 1.0 };
        series.Data.ComponentData["v" + ComponentCompanions.Argb] = new[]
        {
            (double)Packed(Red), double.NaN, (double)Packed(Green),
        };
        Assert.Equal(Red, StandardRenderers.MarkerColorAt(series, comp, 0));
        Assert.Equal(SKColors.Transparent, StandardRenderers.MarkerColorAt(series, comp, 1));
        Assert.Equal(Green, StandardRenderers.MarkerColorAt(series, comp, 2));
        Assert.Equal(Red, StandardRenderers.LineColorAt(series, comp, 0));
        Assert.Equal(SKColors.Transparent, StandardRenderers.LineColorAt(series, comp, 1));
    }

    [Fact]
    public void CloudFillUsesPerBarColourAndNaLeavesGap()
    {
        var series = Series("s", "Main");
        series.Data.ComponentData["u"] = new[] { 80.0, 80.0, 80.0, 80.0 };
        series.Data.ComponentData["l"] = new[] { 20.0, 20.0, 20.0, 20.0 };
        series.Data.ComponentData["f" + ComponentCompanions.Argb] = new[]
        {
            (double)Packed(Red), (double)Packed(Green), double.NaN, (double)Packed(Blue),
        };
        var fill = new CloudFillConfig
        {
            UpperComponentName = "u", LowerComponentName = "l", ColorComponentName = "f",
            BullishColorHex = "#FFFF0000", BearishColorHex = "#FFFF0000",
        };
        using var bmp = Render(c => StandardRenderers.RenderCloudFill(Ctx(c), series, fill));
        Assert.Equal(Red, bmp.GetPixel(25, 50));
        Assert.Equal(Green, bmp.GetPixel(75, 50));
        Assert.Equal(SKColors.Black, bmp.GetPixel(125, 50));
        Assert.Equal(Blue, bmp.GetPixel(175, 50));
    }

    [Fact]
    public void GradientFillRunsTopColourToBottomColourInsideBand()
    {
        var series = Series("s", "Main");
        series.Data.ComponentData["u"] = new[] { 80.0, 80.0 };
        series.Data.ComponentData["l"] = new[] { 20.0, 20.0 };
        series.Data.ComponentData["f" + ComponentCompanions.Argb] = new[] { (double)Packed(Red), (double)Packed(Red) };
        series.Data.ComponentData["f" + ComponentCompanions.Argb2] = new[] { (double)Packed(Blue), (double)Packed(Blue) };
        series.Data.ComponentData["f_top"] = new[] { 80.0, 80.0 };
        series.Data.ComponentData["f_bottom"] = new[] { 20.0, 20.0 };
        var fill = new CloudFillConfig
        {
            UpperComponentName = "u", LowerComponentName = "l", ColorComponentName = "f",
            IsGradient = true, BullishColorHex = "#FFFF0000", BearishColorHex = "#FFFF0000",
        };
        using var bmp = Render(c => StandardRenderers.RenderCloudFill(Ctx(c), series, fill));
        var top = bmp.GetPixel(50, 25);
        var bottom = bmp.GetPixel(50, 75);
        Assert.True(top.Red > 180 && top.Blue < 80, top.ToString());
        Assert.True(bottom.Blue > 180 && bottom.Red < 80, bottom.ToString());
        Assert.Equal(SKColors.Black, bmp.GetPixel(50, 5));
        Assert.Equal(SKColors.Black, bmp.GetPixel(50, 95));
    }

    [Fact]
    public void ZoneBandFixedUsesPerBarColour()
    {
        var series = Series("s", "Main");
        series.Data.ComponentData["f" + ComponentCompanions.Argb] = new[]
        {
            (double)Packed(Red), double.NaN, (double)Packed(Green),
        };
        var band = new ZoneBandConfig
        {
            FixedTop = 80, FixedBottom = 20, ColorComponentName = "f", ColorHex = "#FFFF0000",
        };
        using var bmp = Render(c => StandardRenderers.RenderZoneBand(Ctx(c, Bars(3)), series, band));
        Assert.Equal(Red, bmp.GetPixel(33, 50));
        Assert.Equal(SKColors.Black, bmp.GetPixel(100, 50));
        Assert.Equal(Green, bmp.GetPixel(167, 50));
    }

    [Fact]
    public void BackgroundColorDrawsFullHeightColumnsBehindEverything()
    {
        var bg = Comp("p0", ComponentDisplayType.BackgroundColor);
        bg.Thickness = 1;
        var series = Series("s", "Main", bg);
        series.Data.ComponentData["p0"] = new[] { double.NaN, double.NaN, double.NaN };
        series.Data.ComponentData["p0" + ComponentCompanions.Argb] = new[]
        {
            (double)Packed(Red), double.NaN, (double)Packed(Green),
        };
        var bars = Bars(3);
        var layer = new DataLayer(new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()));
        using var bmp = Render(c => layer.Render(Ctx(c, bars), new[] { series }));
        Assert.Equal(Red, bmp.GetPixel(33, 5));
        Assert.Equal(Red, bmp.GetPixel(33, 95));
        Assert.Equal(SKColors.Black, bmp.GetPixel(100, 50));
        Assert.Equal(Green, bmp.GetPixel(167, 50));
    }

    [Fact]
    public void BarColorPaintsCandlesWhereNotNaAndLeavesOwnColoursElsewhere()
    {
        var body = Comp("body", ComponentDisplayType.Candle);
        body.ColorHex = "#FF4CAF50"; body.ColorHexSecondary = "#FFF23645"; body.Thickness = 1;
        var barCol = Comp("bc", ComponentDisplayType.BarColor);
        barCol.Thickness = 1;
        var series = Series("candles", "Main", body, barCol);
        series.Data.ComponentData["bc" + ComponentCompanions.Argb] = new[]
        {
            (double)Packed(Red), double.NaN, (double)Packed(Green),
        };
        var bars = Bars(3);
        bars[0] = new Ohlcv(bars[0].Date, 40, 90, 10, 60, 100);
        bars[1] = new Ohlcv(bars[1].Date, 40, 90, 10, 60, 100);
        bars[2] = new Ohlcv(bars[2].Date, 40, 90, 10, 60, 100);
        var layer = new DataLayer(new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()));
        using var bmp = Render(c => layer.Render(Ctx(c, bars), new[] { series }));
        int y = (int)ChartMath.MapY(60, 0, H, 0, 100, false, false);
        Assert.Equal(Red, bmp.GetPixel((int)(W / 3.0 * 0.5), y));
        var middle = bmp.GetPixel((int)(W / 3.0 * 1.5), y);
        Assert.NotEqual(Red, middle);
        Assert.NotEqual(Green, middle);
        Assert.NotEqual(SKColors.Black, middle);
        Assert.Equal(Green, bmp.GetPixel((int)(W / 3.0 * 2.5), y));
    }

    [Fact]
    public void ScriptCandlesDrawFromOwnSeriesAndColourAndNaDrawsNothing()
    {
        var comp = Comp("p0", ComponentDisplayType.Candle);
        comp.WickColorHex = "#FF888888"; comp.BorderColorHex = "#FF000000"; comp.Thickness = 1;
        var series = Series("script", "Main", comp);
        series.Data.ComponentData["p0"] = new[] { 60.0, 60.0, 60.0 };
        series.Data.ComponentData["p0" + ComponentCompanions.Open] = new[] { 40.0, 40.0, 40.0 };
        series.Data.ComponentData["p0" + ComponentCompanions.High] = new[] { 90.0, 90.0, 90.0 };
        series.Data.ComponentData["p0" + ComponentCompanions.Low] = new[] { 10.0, 10.0, 10.0 };
        series.Data.ComponentData["p0" + ComponentCompanions.Argb] = new[]
        {
            (double)Packed(Red), double.NaN, (double)Packed(Green),
        };
        var bars = Bars(3);
        var layer = new DataLayer(new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()));
        using var bmp = Render(c => layer.Render(Ctx(c, bars), new[] { series }));
        int y = (int)ChartMath.MapY(50, 0, H, 0, 100, false, false);
        Assert.Equal(Red, bmp.GetPixel(33, y));
        Assert.Equal(SKColors.Black, bmp.GetPixel(100, y));
        Assert.Equal(Green, bmp.GetPixel(167, y));
    }

    [Fact]
    public void ScriptOhlcBarsDrawColouredBarsAndNaDrawsNothing()
    {
        var comp = Comp("p0", ComponentDisplayType.OhlcBar);
        comp.ColorHex = "#FF4CAF50"; comp.Thickness = 1;
        var series = Series("script", "Main", comp);
        series.Data.ComponentData["p0"] = new[] { 60.0, 60.0 };
        series.Data.ComponentData["p0" + ComponentCompanions.Open] = new[] { 40.0, 40.0 };
        series.Data.ComponentData["p0" + ComponentCompanions.High] = new[] { 90.0, 90.0 };
        series.Data.ComponentData["p0" + ComponentCompanions.Low] = new[] { 10.0, 10.0 };
        series.Data.ComponentData["p0" + ComponentCompanions.Argb] = new[] { (double)Packed(Red), double.NaN };
        var layer = new DataLayer(new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()));
        using var bmp = Render(c => layer.Render(Ctx(c, Bars(2)), new[] { series }));
        int x0 = (int)(W / 2.0 * 0.5);
        int x1 = (int)(W / 2.0 * 1.5);
        bool red = false, blackSecond = true;
        for (int y = 0; y < H; y++)
        {
            if (bmp.GetPixel(x0, y) == Red || bmp.GetPixel(x0 + 1, y) == Red || bmp.GetPixel(x0 - 1, y) == Red) red = true;
            for (int dx = -2; dx <= 2; dx++)
                if (bmp.GetPixel(x1 + dx, y) != SKColors.Black) blackSecond = false;
        }
        Assert.True(red);
        Assert.True(blackSecond);
    }

    [Fact]
    public void LevelPaintsColourWidthAndDash()
    {
        var series = Series("s", "Main");
        series.Levels.Add(new LevelConfig
        {
            Name = "OB", Value = 50, ColorHex = "#FFFF0000", Thickness = 3, DashStyle = DashStyle.Solid,
            IsVisible = true, IsDrawn = true,
        });
        var layer = new DataLayer(new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()));
        using var bmp = Render(c => layer.Render(Ctx(c), new[] { series }));
        int y = (int)ChartMath.MapY(50, 0, H, 0, 100, false, false);
        Assert.Equal(Red, bmp.GetPixel(10, y));
        Assert.Equal(Red, bmp.GetPixel(10, y + 1));
    }
}
