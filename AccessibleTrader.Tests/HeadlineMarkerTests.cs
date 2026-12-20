using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Headlines;
using AccessibleTrader.Core.Services.MarketEvents;
using AccessibleTrader.Core.Services.Rendering;
using AccessibleTrader.Core.Services.Theming;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Logging;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Theming;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using NSubstitute;
using SkiaSharp;

namespace AccessibleTrader.Tests;

/// <summary>
/// Headline markers (2026-12-19): a triangle under each bar with a headline, solid for an
/// important headline and hollow otherwise. Settings > Appearance > Draw headline markers,
/// on by default.
/// </summary>
public class HeadlineMarkerTests
{
    private static readonly DateTime T0 = new(2026, 1, 5, 14, 0, 0, DateTimeKind.Utc);
    private static readonly ChartIdentity Aapl = new("Stock|Spot", "Alpaca", "AAPL", "1h");

    private static HeadlineRecord Rec(string key, string symbol = "AAPL", MarketEventImportance importance = MarketEventImportance.High)
        => new(key, symbol, T0.AddMinutes(5), "Apple Reports Q4 Results.", "Yahoo", importance);

    private static List<Ohlcv> Bars(int n) => Enumerable.Range(0, n)
        .Select(i => new Ohlcv(T0.AddHours(i), 105, 105.5, 104.5, 105.2, 10)).ToList();

    private static WorkspaceState State(List<Ohlcv> bars, PriceChartStyle style = PriceChartStyle.Candles,
        int viewportStart = 0, int? viewportLength = null)
        => WorkspaceState.Initial with
        {
            Identity = Aapl,
            Data = new TimeSeriesBuffer<Ohlcv>(bars.ToArray()),
            CurrentDataIndex = -1,
            SelectedMarketType = MarketType.Stock,
            ViewportStartIndex = viewportStart,
            ViewportLength = viewportLength ?? bars.Count,
            RightMarginBars = 0,
            ViewportRange = (90, 110),
            PaneRanges = System.Collections.Immutable.ImmutableDictionary<string, (double Min, double Max)>.Empty,
            ChartStyle = style,
        };

    private static ChartRenderer Renderer()
    {
        var settings = Substitute.For<ISettingsManager>();
        settings.GetSetting(Arg.Any<string>(), Arg.Any<JToken?>()).Returns((JToken?)null);
        return new ChartRenderer(new ThemeService(settings),
            new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()),
            new PaneLayoutService(), NullLogger<ChartRenderer>.Instance, Substitute.For<IAppLogger>());
    }

    private static ChartTheme Theme(ThemeType? type = null)
    {
        var settings = Substitute.For<ISettingsManager>();
        settings.GetSetting(Arg.Any<string>(), Arg.Any<JToken?>()).Returns((JToken?)null);
        var service = new ThemeService(settings);
        if (type is { } t) service.SetTheme(t);
        return service.Current;
    }

    private const int W = 900, H = 600, N = 60;

    private static SKBitmap Frame(WorkspaceState state, IReadOnlyList<HeadlineBarPlacement> placements,
        bool setting = true, float density = 1f, IHeadlineBarMap? map = null,
        int width = W, int height = H)
    {
        var app = Substitute.For<IAppSettings>();
        app.ShowHeadlineMarkers.Returns(setting);
        app.ShowDaySeparators.Returns(false);
        app.UiScale.Returns(100);
        map ??= FakeMap(placements);
        var bmp = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bmp);
        new ChartFrameRenderer(Renderer(), settings: app, headlineMap: map)
            .Render(canvas, width, height, state, density);
        return bmp;
    }

    private static IHeadlineBarMap FakeMap(IReadOnlyList<HeadlineBarPlacement> placements)
    {
        var map = Substitute.For<IHeadlineBarMap>();
        map.For(Arg.Any<WorkspaceState>()).Returns(placements);
        return map;
    }

    private static HeadlineBarPlacement On(int bar,
        MarketEventImportance importance = MarketEventImportance.High, string key = "k")
        => new(bar, Rec(key, importance: importance));

    private static bool IsInk(SKColor p, SKColor ink) =>
        Math.Abs(p.Red - ink.Red) <= 40 && Math.Abs(p.Green - ink.Green) <= 40
        && Math.Abs(p.Blue - ink.Blue) <= 40 && p.Alpha > 200;

    private static bool InkNear(SKBitmap bmp, float x, float y, SKColor ink, int radius = 2)
    {
        int cx = (int)Math.Floor(x), cy = (int)Math.Floor(y);
        for (int dx = -radius; dx <= radius; dx++)
            for (int dy = -radius; dy <= radius; dy++)
            {
                int px = cx + dx, py = cy + dy;
                if (px < 0 || py < 0 || px >= bmp.Width || py >= bmp.Height) continue;
                if (IsInk(bmp.GetPixel(px, py), ink)) return true;
            }
        return false;
    }

    private static bool InkInRegion(SKBitmap bmp, int left, int top, int right, int bottom, SKColor ink)
    {
        left = Math.Max(0, left); top = Math.Max(0, top);
        right = Math.Min(bmp.Width - 1, right); bottom = Math.Min(bmp.Height - 1, bottom);
        for (int x = left; x <= right; x++)
            for (int y = top; y <= bottom; y++)
                if (IsInk(bmp.GetPixel(x, y), ink)) return true;
        return false;
    }

    private static float Slot(float density = 1f)
        => (W - Theme().AxisWidth * density) / (float)N;

    private static float BarX(int local, float density = 1f)
        => (float)Math.Floor(local * Slot(density) + Slot(density) / 2f) + 0.5f;

    private static float PaneBottom(float density = 1f) => H - Theme().AxisHeight * density;

    private static bool PixelsEqualInBand(SKBitmap a, SKBitmap b, int top, int bottom)
    {
        for (int x = 0; x < a.Width; x++)
            for (int y = Math.Max(0, top); y < Math.Min(a.Height, bottom); y++)
                if (a.GetPixel(x, y) != b.GetPixel(x, y)) return false;
        return true;
    }

    // ── Pure mapping ────────────────────────────────────────────────────────

    [Fact]
    public void Markers_convert_global_indices_to_local_and_skip_outside_the_viewport()
    {
        var placements = new[]
        {
            On(12), On(14), On(10), On(15), On(9, key: "before"), On(20, key: "after"),
        };
        var markers = HeadlineMarkerPainter.Markers(placements, viewportStart: 10, visibleCount: 5);
        Assert.Equal(new[] { (0, true), (2, true), (4, true) },
            markers.Select(m => (m.LocalIndex, m.Important)).ToArray());
    }

    [Fact]
    public void Markers_give_one_entry_per_bar_and_important_if_any_headline_is_high()
    {
        var placements = new[]
        {
            On(1, MarketEventImportance.Medium, "a"),
            On(1, MarketEventImportance.High, "b"),
            On(2, MarketEventImportance.Low, "c"),
            On(2, MarketEventImportance.Medium, "d"),
        };
        var markers = HeadlineMarkerPainter.Markers(placements, 0, 10);
        Assert.Equal(new[] { (1, true), (2, false) },
            markers.Select(m => (m.LocalIndex, m.Important)).ToArray());
    }

    [Fact]
    public void Overlapping_markers_thin_out_but_an_important_one_replaces_a_plain_one()
    {
        // 300 slots across the plot width: three slots are under 9 px, so a plain marker at 10
        // and an important one at 13 overlap (the important one's width is 10 px).
        var state = State(Bars(N)) with { ViewportLength = 300 };
        var ink = FormationInk.For(Theme()).Text;
        float slot = (W - Theme().AxisWidth) / 300f;
        float X(int local) => (float)Math.Floor(local * slot + slot / 2f) + 0.5f;

        using var alone = Frame(state, new[] { On(10, MarketEventImportance.Medium, "p1") });
        Assert.True(InkNear(alone, X(10), PaneBottom() - 7, ink), "the plain marker alone was not drawn");

        using var bmp = Frame(state, new[]
        {
            On(10, MarketEventImportance.Medium, "p1"),
            On(13, MarketEventImportance.High, "h"),
        });
        using var highOnly = Frame(state, new[] { On(13, MarketEventImportance.High, "h") });
        Assert.True(InkNear(bmp, X(13), PaneBottom() - 7, ink), "the important marker was not drawn");
        Assert.True(PixelsEqualInBand(bmp, highOnly, (int)(PaneBottom() - 24), H),
            "the plain marker the important one overlaps was not removed");
    }

    // ── Pixels through ChartFrameRenderer ──────────────────────────────────

    [Fact]
    public void A_marker_is_drawn_at_the_bars_x_near_the_pane_bottom()
    {
        var state = State(Bars(N));
        var theme = Theme();
        var ink = FormationInk.For(theme).Text;
        using var bmp = Frame(state, new[] { On(5) });
        float x = BarX(5);
        float baseY = PaneBottom() - 2f;
        Assert.True(InkNear(bmp, x, baseY - 2f, ink), $"no marker ink at x={x}, y={baseY - 2f}");
    }

    [Fact]
    public void A_high_marker_is_filled_and_a_plain_marker_is_hollow_at_its_centre()
    {
        var state = State(Bars(N));
        var theme = Theme();
        var ink = FormationInk.For(theme).Text;
        using var bmp = Frame(state, new[]
        {
            On(5, MarketEventImportance.High, "h"),
            On(20, MarketEventImportance.Medium, "p"),
        });

        float highX = BarX(5), highCentreY = PaneBottom() - 2f - 5f;
        float plainX = BarX(20), plainCentreY = PaneBottom() - 2f - 4f;

        Assert.True(IsInk(bmp.GetPixel((int)Math.Floor(highX), (int)Math.Floor(highCentreY)), ink),
            "the High marker's centre pixel is not ink");
        Assert.False(IsInk(bmp.GetPixel((int)Math.Floor(plainX), (int)Math.Floor(plainCentreY)), ink),
            "the plain marker's centre pixel is ink, so it is not hollow");
        Assert.True(InkNear(bmp, plainX - 3f, plainCentreY, ink, radius: 2)
                    || InkNear(bmp, plainX + 3f, plainCentreY, ink, radius: 2),
            "the plain marker has no outline ink at all — the probe is blind");
    }

    [Fact]
    public void A_bar_with_no_headline_has_no_ink_there()
    {
        var state = State(Bars(N));
        var ink = FormationInk.For(Theme()).Text;
        using var bmp = Frame(state, new[] { On(5) });
        float x = BarX(22);
        Assert.True(InkNear(bmp, BarX(5), PaneBottom() - 4f, ink), "the marker at bar 5 is missing");
        Assert.False(InkInRegion(bmp, (int)(x - 8), (int)(PaneBottom() - 16), (int)(x + 8), (int)PaneBottom(), ink),
            "ink appeared under a bar with no headline");
    }

    [Fact]
    public void Setting_off_draws_nothing()
    {
        var state = State(Bars(N));
        var ink = FormationInk.For(Theme()).Text;
        using var off = Frame(state, new[] { On(5) }, setting: false);
        using var on = Frame(state, new[] { On(5) }, setting: true);
        float x = BarX(5);
        Assert.True(InkInRegion(on, (int)(x - 8), (int)(PaneBottom() - 16), (int)(x + 8), (int)PaneBottom(), ink),
            "the setting-on frame did not draw the marker");
        Assert.False(InkInRegion(off, (int)(x - 8), (int)(PaneBottom() - 16), (int)(x + 8), (int)PaneBottom(), ink),
            "a marker was drawn with the setting off");
    }

    [Fact]
    public void With_no_headlines_the_frame_is_unchanged()
    {
        var state = State(Bars(N));
        using var on = Frame(state, Array.Empty<HeadlineBarPlacement>(), setting: true);
        using var off = Frame(state, Array.Empty<HeadlineBarPlacement>(), setting: false);
        Assert.True(PixelsEqualInBand(on, off, 0, H), "with no headlines the setting changed the frame");
    }

    public static IEnumerable<object[]> BrickStyles() =>
        Enum.GetValues<PriceChartStyle>().Where(s => s.IsBrickStyle()).Select(s => new object[] { s });

    [Theory]
    [MemberData(nameof(BrickStyles))]
    public void Every_brick_chart_style_draws_nothing(PriceChartStyle style)
    {
        var history = new HeadlineHistory();
        history.Add(Rec("brick"));
        var map = new HeadlineBarMap(history);
        var bars = Bars(N);
        var state = State(bars, style);
        using var withRealMap = Frame(state, Array.Empty<HeadlineBarPlacement>(), map: map);
        using var withEmptyMap = Frame(state, Array.Empty<HeadlineBarPlacement>());
        float d = 1f;
        int top = (int)(PaneBottom(d) - 24);
        Assert.True(PixelsEqualInBand(withRealMap, withEmptyMap, top, H),
            $"{style} drew a headline marker though a brick chart has no bar for a headline");
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(3f)]
    public void At_density_1_and_the_largest_density_the_marker_stays_inside_the_price_pane(float density)
    {
        var state = State(Bars(N));
        var theme = Theme();
        var ink = FormationInk.For(theme).Text;
        using var bmp = Frame(state, new[]
        {
            On(10, MarketEventImportance.High, "h"),
            On(30, MarketEventImportance.Medium, "p"),
        }, density: density);

        int bottom = (int)Math.Floor(PaneBottom(density));
        float x = BarX(10, density);
        int left = (int)Math.Floor(x - 8 * density), right = (int)Math.Ceiling(x + 8 * density);
        int top = (int)Math.Floor(PaneBottom(density) - 2 * density - 12 * density);
        bool found = false;
        for (int px = left; px <= right; px++)
            for (int py = top; py <= bottom; py++)
                if (px >= 0 && py >= 0 && px < bmp.Width && py < bmp.Height && IsInk(bmp.GetPixel(px, py), ink))
                {
                    found = true;
                    Assert.True(py < bottom, $"marker ink at y={py} reaches the pane bottom {bottom}");
                    Assert.True(py >= 0 && px >= 0 && px < W - theme.AxisWidth * density,
                        $"marker ink at ({px},{py}) is outside the price pane");
                }
        Assert.True(found, $"no marker ink found at density {density}");
    }

    // ── Contrast sweep ──────────────────────────────────────────────────────

    public static IEnumerable<object[]> AllThemes() =>
        Enum.GetValues<ThemeType>().Select(t => new object[] { t });

    [Theory]
    [MemberData(nameof(AllThemes))]
    public void Every_theme_keeps_the_marker_colour_at_least_3_to_1_on_the_chart(ThemeType type)
    {
        var theme = Theme(type);
        // Read the colour the painter actually puts on screen, not the palette alone.
        const float d = 2f;
        using var bmp = new SKBitmap(400, 300);
        using var canvas = new SKCanvas(bmp);
        canvas.Clear(theme.Background);
        var ctx = new RenderContext(canvas, new SKRect(0, 0, 400, 300), Bars(20),
            0, 20, 90, 110, false, 20f, d, "Main", -1, theme);
        HeadlineMarkerPainter.Paint(ctx, new[] { (5, true) });
        var painted = bmp.GetPixel(110, 286);
        double ratio = WcagContrast.Ratio(painted, theme.Background);
        double floor = type is ThemeType.HighContrastDark or ThemeType.HighContrastLight ? 4.5 : 3.0;
        Assert.True(ratio >= floor - 0.005,
            $"{type}: marker ink {painted} is {WcagContrast.Format(ratio)} against {theme.Background}, needs {floor}:1");
    }

    // ── Redraw when a headline arrives ─────────────────────────────────────

    [Fact]
    public void Adding_a_headline_for_the_focused_symbol_publishes_a_redraw()
    {
        var store = new MockWorkspaceStore();
        store.EmitState(State(Bars(N)));
        var bus = new SpyEventBus();
        var history = new HeadlineHistory(bus, store);

        history.Add(Rec("a", symbol: "AAPL"));

        Assert.Contains(bus.Log, e => e is ChartRepaintEvent);
        // Not RedrawEvent: AutoNarrationService speaks a held bar close on that one.
        Assert.DoesNotContain(bus.Log, e => e is RedrawEvent);
    }

    [Fact]
    public void Adding_a_headline_for_another_symbol_does_not_redraw_the_focused_chart()
    {
        var store = new MockWorkspaceStore();
        store.EmitState(State(Bars(N)));
        var bus = new SpyEventBus();
        var history = new HeadlineHistory(bus, store);

        history.Add(Rec("a", symbol: "MSFT"));

        Assert.DoesNotContain(bus.Log, e => e is RedrawEvent || e is ChartRepaintEvent);
    }

    [Fact]
    public void A_duplicate_headline_does_not_redraw()
    {
        var store = new MockWorkspaceStore();
        store.EmitState(State(Bars(N)));
        var bus = new SpyEventBus();
        var history = new HeadlineHistory(bus, store);
        history.Add(Rec("a"));
        bus.Log.Clear();

        history.Add(Rec("a"));

        Assert.DoesNotContain(bus.Log, e => e is RedrawEvent || e is ChartRepaintEvent);
    }

    // ── The setting ─────────────────────────────────────────────────────────

    [Fact]
    public void The_setting_is_on_by_default()
    {
        var store = Substitute.For<ISettingsManager>();
        store.GetSetting(Arg.Any<string>(), Arg.Any<JToken?>()).Returns((JToken?)null);
        Assert.True(new AppSettings(store).ShowHeadlineMarkers);
        Assert.Equal("appearance.showHeadlineMarkers", SettingsKeys.ShowHeadlineMarkers);
    }
}
