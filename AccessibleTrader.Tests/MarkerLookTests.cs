using System.Collections.Immutable;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Rendering;
using AccessibleTrader.Core.Services.Theming;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Theming;
using Newtonsoft.Json.Linq;
using NSubstitute;
using SkiaSharp;
using Xunit.Abstractions;

namespace AccessibleTrader.Tests;

/// <summary>
/// <b>"Say what signals look like"</b>: a signal is said with what it looks like on the chart,
/// "Buy. Large green dot.", so it can be matched to what a sighted trader calls it.
///
/// <para>
/// Cody, 2026-10-22: <i>"then have the descriptors been added, if not, let's work on this"</i>.
/// The oracle for the colour is the PIXEL the chart paints: every marker shape is drawn through
/// the real <see cref="DataLayer"/> and the colour named must be the name of the colour that
/// covers the most of the marker. A colour rule, a Money Flow dot's sign and a gradient dot each
/// repaint the marker per bar, and a description read from the declared colour would get those
/// wrong.
/// </para>
/// </summary>
public class MarkerLookTests
{
    private readonly ITestOutputHelper _out;
    public MarkerLookTests(ITestOutputHelper output) => _out = output;

    // ── Colour names ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("#00E676", "green")]
    [InlineData("#3FFF00", "green")]
    [InlineData("#FF1744", "red")]
    [InlineData("#26C6DA", "cyan")]
    [InlineData("#FF9800", "orange")]
    [InlineData("#FFD700", "yellow")]
    [InlineData("#2196F3", "blue")]
    [InlineData("#FFFFFF", "white")]
    [InlineData("#000000", "black")]
    [InlineData("#808080", "gray")]
    [InlineData("#8B0000", "dark red")]
    [InlineData("#9C27B0", "purple")]
    [InlineData("#E91E63", "pink")]
    [InlineData("#FF00FF", "magenta")]
    [InlineData("#8B4513", "brown")]
    [InlineData("#78909C", "gray")]        // Cipher C's pending box: a blue gray, gray to the eye
    [InlineData("#CCCCCC", "light gray")]
    [InlineData("#EF9A9A", "light red")]
    [InlineData("#FF3D00", "red")]         // the gradient dot's overbought end
    [InlineData("#FF6D00", "orange")]      // Cipher C's Cycle Failed X
    // Transparency (2026-11-15): under 60% opacity a colour is drawn see-through, dim on the chart.
    [InlineData("#8CF23645", "faint red")]     // Cipher A's Momentum Turned Down, 55%
    [InlineData("#4DFDD835", "faint yellow")]  // Cipher A's Bullish Conditions, 30%
    [InlineData("#99F23645", "red")]           // 60%: solid enough
    [InlineData("#A6F23645", "red")]           // Cipher B's cross down, 65%
    [InlineData("#CCFF0000", "red")]           // Cipher B's Sell dot, 80%
    public void Colours_are_named_as_people_name_them(string hex, string expected)
    {
        Assert.Equal(expected, MarkerLook.ColorName(SKColor.Parse(hex)));
    }

    /// <summary>Cody, 2026-11-15: "the signal description for the red diamond and blood diamond are
    /// both 'red diamond' ... Are these 2 diamonds truly different shades of red?" They are the
    /// SAME red, #F23645; the Momentum Turned Down diamond is drawn at 55% opacity, so it is dimmer
    /// on the chart, and that is what is now said.</summary>
    [Fact]
    public void Cipher_As_two_red_diamonds_are_told_apart()
    {
        var meta = new AccessibleTrader.Core.Services.Indicators.CipherAProvider().GetIndicators()[0].Components;
        string Said(string name)
        {
            var m = meta.Single(c => c.Name == name);
            var comp = Marker(m.DisplayType, m.DefaultColorHex!, m.DefaultThickness ?? 1f, m.Name);
            return MarkerLook.Describe(One(comp, new[] { 50.0 }), comp, 0);
        }
        string red = Said(AccessibleTrader.Core.Services.Indicators.CipherAProvider.CompRedDiamond);
        string blood = Said(AccessibleTrader.Core.Services.Indicators.CipherAProvider.CompBloodDiamond);
        _out.WriteLine($"{red} / {blood}");
        Assert.NotEqual(red, blood);
        Assert.Contains("faint red diamond", red);
        Assert.EndsWith(" red diamond", blood);
        Assert.DoesNotContain("faint", blood);
    }

    // ── What is described ─────────────────────────────────────────────────────────

    private static ChartSeries One(ComponentConfig comp, double[] data, string pane = "Main", string id = "sig")
    {
        var cfg = new SeriesConfig
        {
            Id = id, Name = id, FriendlyName = id, IndicatorCode = id.ToUpperInvariant(), Pane = pane,
            IsVisible = true, IsAutoNarrated = true,
        };
        cfg.Components.Add(comp);
        var buf = new SeriesDataBuffer { SeriesId = id };
        buf.ComponentData[comp.Name] = data;
        return new ChartSeries(cfg, buf);
    }

    private static ComponentConfig Marker(ComponentDisplayType type, string hex = "#00E676", float thickness = 3f,
        string name = "Buy", string? template = "Buy.") => new()
    {
        Name = name, DisplayName = name, DisplayType = type, Role = ComponentRole.Signal,
        IsVisible = true, ColorHex = hex, Thickness = thickness, SignalSpeechTemplate = template,
    };

    [Fact]
    public void A_big_green_dot_is_a_large_green_dot()
    {
        var comp = Marker(ComponentDisplayType.Dot, thickness: 5f);
        Assert.Equal("Large green dot.", MarkerLook.Sentence(One(comp, new[] { 50.0 }), comp, 0));
    }

    [Theory]
    [InlineData(1.5f, "small green dot")]
    [InlineData(3f, "green dot")]
    [InlineData(3.5f, "green dot")]
    [InlineData(5f, "large green dot")]
    public void Size_follows_the_thickness(float thickness, string expected)
    {
        var comp = Marker(ComponentDisplayType.Dot, thickness: thickness);
        Assert.Equal(expected, MarkerLook.Describe(One(comp, new[] { 50.0 }), comp, 0));
    }

    [Fact]
    public void A_colour_rule_is_what_is_said_not_the_declared_colour()
    {
        var comp = Marker(ComponentDisplayType.Dot, hex: "#FFFFFF");
        comp.ColorRules.Add(new ColorRule { Condition = ColorCondition.BelowZero, ColorHex = "#FF1744" });
        var s = One(comp, new[] { 3.0, -3.0 });
        Assert.Equal("white dot", MarkerLook.Describe(s, comp, 0));
        Assert.Equal("red dot", MarkerLook.Describe(s, comp, 1));
    }

    [Fact]
    public void A_zero_dot_is_coloured_by_its_sign()
    {
        var comp = Marker(ComponentDisplayType.ZeroDot, hex: "#FFFFFF");
        var s = One(comp, new[] { 2.0, -2.0 });
        Assert.Equal("green dot", MarkerLook.Describe(s, comp, 0));
        Assert.Equal("red dot", MarkerLook.Describe(s, comp, 1));
    }

    [Fact]
    public void An_arrow_points_the_way_its_sign_does()
    {
        var comp = Marker(ComponentDisplayType.Arrow, hex: "#FF9800");
        var s = One(comp, new[] { 1.0, -1.0 });
        Assert.Equal("Orange up arrow.", MarkerLook.Sentence(s, comp, 0));
        Assert.Equal("orange down arrow", MarkerLook.Describe(s, comp, 1));
    }

    [Theory]
    [InlineData(MarkerAnchor.BelowBar, "green up triangle below the candle")]
    [InlineData(MarkerAnchor.AboveBar, "green up triangle above the candle")]
    [InlineData(MarkerAnchor.Value, "green up triangle")]
    public void A_marker_pinned_to_the_candle_says_where(MarkerAnchor anchor, string expected)
    {
        var comp = Marker(ComponentDisplayType.TriangleUp);
        comp.MarkerAnchor = anchor;
        Assert.Equal(expected, MarkerLook.Describe(One(comp, new[] { 50.0 }), comp, 0));
    }

    [Fact]
    public void A_ring_says_its_letter()
    {
        var comp = Marker(ComponentDisplayType.TriangleUpRing, hex: "#FFD700");
        comp.MarkerText = "B";
        Assert.Equal("yellow up triangle with a ring marked B", MarkerLook.Describe(One(comp, new[] { 50.0 }), comp, 0));
    }

    [Fact]
    public void Nothing_drawn_nothing_said()
    {
        var dot = Marker(ComponentDisplayType.Dot);
        Assert.Equal("", MarkerLook.Sentence(One(dot, new[] { double.NaN }), dot, 0));
        Assert.Equal("", MarkerLook.Sentence(One(dot, new[] { 50.0 }), dot, 5));

        var hidden = Marker(ComponentDisplayType.Dot);
        hidden.IsVisible = false;
        Assert.Equal("", MarkerLook.Sentence(One(hidden, new[] { 50.0 }), hidden, 0));

        // A line is not a marker: it has no "look" on one bar.
        var line = Marker(ComponentDisplayType.Line);
        Assert.Equal("", MarkerLook.Sentence(One(line, new[] { 50.0 }), line, 0));
    }

    // ── The colour said is the colour painted ─────────────────────────────────────

    private const int W = 120, H = 120;

    private static ChartTheme Theme()
    {
        var settings = Substitute.For<ISettingsManager>();
        settings.GetSetting(Arg.Any<string>(), Arg.Any<JToken?>()).Returns((JToken?)null);
        return new ThemeService(settings).Current;
    }

    /// <summary>The colour covering the most pixels that are not the black background.</summary>
    private static (SKColor Colour, int Pixels) Painted(ChartSeries series, int bar)
    {
        var bars = Enumerable.Range(0, series.GetComponentData(series.Components[0].Name)!.Length)
            .Select(i => new Ohlcv(new DateTime(2026, 1, 1).AddDays(i), 0, 10, -10, 0, 1000)).ToList();
        using var bmp = new SKBitmap(W, H);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Black);
            var r = SKRect.Create(0, 0, W, H);
            var ctx = new RenderContext(canvas, r, bars, bar, 1, -100, 100, false, r.Width, 1f, "Main", 0, Theme());
            var styling = new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService());
            new DataLayer(styling).Render(ctx, new[] { series });
        }
        var counts = new Dictionary<SKColor, int>();
        for (int y = 0; y < H; y++)
        for (int x = 0; x < W; x++)
        {
            var p = bmp.GetPixel(x, y);
            if (p.Red < 6 && p.Green < 6 && p.Blue < 6) continue;
            counts[p] = counts.GetValueOrDefault(p) + 1;
        }
        if (counts.Count == 0) return (SKColors.Black, 0);
        var top = counts.MaxBy(kv => kv.Value);
        return (top.Key, top.Value);
    }

    public static IEnumerable<object[]> EveryMarker() => new[]
    {
        new object[] { ComponentDisplayType.Dot, "#00E676", 50.0 },
        new object[] { ComponentDisplayType.ZeroDot, "#FFFFFF", 5.0 },
        new object[] { ComponentDisplayType.ZeroDot, "#FFFFFF", -5.0 },
        new object[] { ComponentDisplayType.Arrow, "#FF9800", -5.0 },
        new object[] { ComponentDisplayType.Diamond, "#26C6DA", 50.0 },
        new object[] { ComponentDisplayType.TriangleUp, "#3FFF00", 50.0 },
        new object[] { ComponentDisplayType.TriangleUpRing, "#FFD700", 50.0 },
        new object[] { ComponentDisplayType.TriangleDown, "#FF1744", 50.0 },
        new object[] { ComponentDisplayType.Square, "#9C27B0", 50.0 },
        new object[] { ComponentDisplayType.CheckBox, "#2196F3", 50.0 },
        new object[] { ComponentDisplayType.RefreshBox, "#E91E63", 50.0 },
        new object[] { ComponentDisplayType.Cross, "#FF9800", 50.0 },
    };

    [Theory]
    [MemberData(nameof(EveryMarker))]
    public void The_colour_said_is_the_colour_painted(ComponentDisplayType type, string hex, double value)
    {
        var comp = Marker(type, hex: hex, thickness: 8f);
        var s = One(comp, new[] { value });
        AssertSaidMatchesPainted(s, comp, 0);
    }

    [Fact]
    public void Every_marker_shape_is_in_the_pixel_sweep()
    {
        // A shape added to MarkerDisplayTypes without a row above would be described from a
        // colour nobody checked against the picture.
        var swept = EveryMarker().Select(r => (ComponentDisplayType)r[0]).ToHashSet();
        Assert.Empty(AudioConstants.MarkerDisplayTypes.Except(swept));
    }

    [Fact]
    public void A_colour_rule_is_painted_and_said_alike()
    {
        var comp = Marker(ComponentDisplayType.Dot, hex: "#FFFFFF", thickness: 8f);
        comp.ColorRules.Add(new ColorRule { Condition = ColorCondition.BelowZero, ColorHex = "#FF1744" });
        var s = One(comp, new[] { 30.0, -30.0 });
        AssertSaidMatchesPainted(s, comp, 0);
        AssertSaidMatchesPainted(s, comp, 1);
        Assert.Contains("red", MarkerLook.Describe(s, comp, 1));
    }

    [Theory]
    [InlineData(80.0, "red")]
    [InlineData(0.0, "gray")]
    [InlineData(-80.0, "green")]   // #00E676 at full strength
    public void A_gradient_dot_is_painted_and_said_alike(double companion, string expected)
    {
        var comp = Marker(ComponentDisplayType.Dot, hex: "#FFFFFF", thickness: 8f);
        var s = One(comp, new[] { 30.0 });
        s.Data.ComponentData["Buy_color"] = new[] { companion };
        AssertSaidMatchesPainted(s, comp, 0);
        _out.WriteLine(MarkerLook.Describe(s, comp, 0));
        Assert.Contains(expected, MarkerLook.Describe(s, comp, 0));
    }

    private void AssertSaidMatchesPainted(ChartSeries s, ComponentConfig comp, int bar)
    {
        var (colour, pixels) = Painted(s, bar);
        Assert.True(pixels > 20, $"{comp.DisplayType}: almost nothing was painted ({pixels} px); the sweep is not drawing");
        string said = MarkerLook.Describe(s, comp, bar);
        _out.WriteLine($"{comp.DisplayType} bar {bar}: painted {colour} = {MarkerLook.ColorName(colour)}; said '{said}'");
        Assert.StartsWith($"large {MarkerLook.ColorName(colour)} ", said);
    }

    // ── Each place a signal is said ───────────────────────────────────────────────

    private static TimeSeriesBuffer<Ohlcv> Bars(int n) => new(Enumerable.Range(0, n)
        .Select(i => new Ohlcv(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(i), 100, 101, 99, 100, 1000)));

    private static WorkspaceState NavState(int index, bool describe, string focusedId, params ChartSeries[] series) =>
        WorkspaceState.Initial with
        {
            Data = Bars(3),
            ActiveSeries = series.ToImmutableList(),
            FocusedSeriesId = focusedId,
            FocusedComponentIndex = 0,
            CurrentDataIndex = index,
            InitStatus = InitializationStatus.Ready,
            LastInteractionContext = InteractionContext.Component,
            SpeakTimestamps = false,
            TimestampReadLocation = "None",
            ReadColumnHeaders = false,
            SpeechOrder = "ValueOnly",
            DescribeSignalLooks = describe,
        };

    private static string Navigate(WorkspaceState state, bool speakOtherSignals = true)
    {
        var spy = new SpySpeechRouter();
        new NavigationFeedbackManager(spy, new SpeechFormatter(), TestAppSettings.SpeakingOtherSignals(speakOtherSignals)) { IsSpeechEnabled = true }
            .HandleNavigationFeedback(state, isXMove: true, isYMove: false, prefixMessage: "");
        return string.Join(" | ", spy.SpokenTexts);
    }

    private static ChartSeries BigBuy() =>
        One(Marker(ComponentDisplayType.Dot, thickness: 5f), new[] { double.NaN, 99.0, double.NaN });

    [Fact]
    public void Arrowing_onto_a_focused_signal_says_its_look_when_asked()
    {
        var s = BigBuy();
        string on = Navigate(NavState(1, describe: true, s.Id, s));
        _out.WriteLine(on);
        Assert.Contains("Large green dot.", on);
        Assert.Contains("Buy", on);
        Assert.True(on.IndexOf("Buy", StringComparison.Ordinal) < on.IndexOf("Large green dot", StringComparison.Ordinal),
            $"the look came before the signal: '{on}'");

        string off = Navigate(NavState(1, describe: false, s.Id, s));
        Assert.DoesNotContain("green dot", off);
        Assert.Contains("Buy", off);
    }

    [Fact]
    public void A_series_summary_says_each_signal_with_its_look()
    {
        // Series context reads every component of the indicator in one sentence each; the
        // look rides with the signal and the join does not double the full stop.
        var s = BigBuy();
        var state = NavState(1, describe: true, s.Id, s) with { LastInteractionContext = InteractionContext.Series };
        string on = Navigate(state);
        _out.WriteLine(on);
        Assert.Contains("Buy. Large green dot. ", on);
        Assert.DoesNotContain("..", on);

        Assert.DoesNotContain("green dot", Navigate(state with { DescribeSignalLooks = false }));
    }

    [Fact]
    public void A_bar_with_no_signal_has_no_look()
    {
        var s = BigBuy();
        Assert.DoesNotContain("green dot", Navigate(NavState(0, describe: true, s.Id, s)));
    }

    [Fact]
    public void Another_series_signal_on_the_bar_says_its_look()
    {
        var focus = One(Marker(ComponentDisplayType.Line, name: "Line", template: null), new[] { 1.0, 2.0, 3.0 }, id: "line");
        var sell = Marker(ComponentDisplayType.TriangleDown, hex: "#FF1744", name: "Sell", template: "Sell.");
        sell.MarkerAnchor = MarkerAnchor.AboveBar;
        var other = One(sell, new[] { double.NaN, 101.0, double.NaN }, id: "sells");

        string on = Navigate(NavState(1, describe: true, focus.Id, focus, other));
        _out.WriteLine(on);
        Assert.Contains("Sell. Red down triangle above the candle", on);

        string off = Navigate(NavState(1, describe: false, focus.Id, focus, other));
        Assert.Contains("Sell", off);
        Assert.DoesNotContain("triangle", off);
    }

    [Fact]
    public void Playback_says_the_look_with_the_signal()
    {
        var s = One(Marker(ComponentDisplayType.Diamond, hex: "#26C6DA"), new[] { double.NaN, 99.0, double.NaN });
        var state = WorkspaceState.Initial with
        {
            Data = Bars(3),
            ActiveSeries = ImmutableList.Create(s),
            PrimarySeriesId = s.Id,
            FocusedSeriesId = s.Id,
            CurrentDataIndex = 1,
            ViewportStartIndex = 0,
            ViewportLength = 3,
            NarrateDuringPlayback = true,
            IsPlaying = true,
            DescribeSignalLooks = true,
        };
        string? on = PlaybackNarration.SignalsForStep(state, 1, null);
        _out.WriteLine(on);
        Assert.Contains("Buy. Cyan diamond.", on);

        string? off = PlaybackNarration.SignalsForStep(state with { DescribeSignalLooks = false }, 1, null);
        Assert.Contains("Buy", off);
        Assert.DoesNotContain("diamond", off);
    }

    [Fact]
    public void A_signal_narrated_at_the_close_says_its_look_after_its_date()
    {
        string? Scan(bool describe)
        {
            var low = Marker(ComponentDisplayType.TriangleUp, name: "Low", template: "Cycle low.");
            low.IsHindsight = true;
            low.MarkerAnchor = MarkerAnchor.BelowBar;
            var data = Enumerable.Repeat(double.NaN, 50).ToArray();
            var s = One(low, data, id: "cyc");
            WorkspaceState State(int n) => WorkspaceState.Initial with
            {
                Data = Bars(n),
                Identity = WorkspaceState.Initial.Identity with { Timeframe = "1d" },
                ActiveSeries = ImmutableList.Create(s),
                CurrentDataIndex = n - 1,
                InitStatus = InitializationStatus.Ready,
                DataStatus = DataStatus.Ready,
                IsSpeechEnabled = true,
                DescribeSignalLooks = describe,
            };
            var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
            scanner.Seed(s, State(40));
            data[35] = 99;
            return scanner.ScanAll(new[] { s }, State(46), 44, isBarClose: true);
        }

        string? on = Scan(true);
        _out.WriteLine(on);
        string date = PlaybackNarration.DateText(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(35), 86400);
        Assert.Contains($"Cycle low, 9 bars ago on {date}. Green up triangle below the candle.", on);

        string? off = Scan(false);
        Assert.Contains($"Cycle low, 9 bars ago on {date}", off);
        Assert.DoesNotContain("triangle", off);
    }

    // ── Only the component you are on (Cody, 2026-10-23) ──────────────────────────

    /// <summary>Two markers of ONE indicator on the same bar, the first focused: Cipher A's Green
    /// Dot and Yellow Diamond.</summary>
    private static ChartSeries GreenDotAndYellowDiamond()
    {
        var green = Marker(ComponentDisplayType.Dot, name: "Green", template: "Green dot.");
        var yellow = Marker(ComponentDisplayType.Diamond, hex: "#FFD600", name: "Yellow", template: "Yellow diamond.");
        var s = One(green, new[] { double.NaN, 99.0, double.NaN }, id: "ciphera");
        s.Components.Add(yellow);
        s.Data.ComponentData[yellow.Name] = new[] { double.NaN, 99.5, double.NaN };
        return s;
    }

    [Fact]
    public void Arrowing_says_only_the_focused_component_unless_asked_for_the_others()
    {
        var a = GreenDotAndYellowDiamond();
        var sell = Marker(ComponentDisplayType.TriangleDown, hex: "#FF1744", name: "Sell", template: "Sell.");
        var other = One(sell, new[] { double.NaN, 101.0, double.NaN }, id: "sells");
        var state = NavState(1, describe: true, a.Id, a, other);

        string off = Navigate(state, speakOtherSignals: false);
        _out.WriteLine(off);
        Assert.Contains("Green", off);
        Assert.DoesNotContain("Yellow", off);     // the same indicator's other marker
        Assert.DoesNotContain("diamond", off);
        Assert.DoesNotContain("Sell", off);       // another indicator's marker
        Assert.DoesNotContain("triangle", off);

        string on = Navigate(state, speakOtherSignals: true);
        _out.WriteLine(on);
        Assert.Contains("Yellow diamond", on);
        Assert.Contains("Sell", on);
    }

    // ── Line colours ──────────────────────────────────────────────────────────────

    private static ComponentConfig Line(string hex) => new()
    {
        Name = "SMA", DisplayName = "SMA", IsVisible = true, DisplayType = ComponentDisplayType.Line,
        ColorHex = hex, Thickness = 2f,
    };

    [Fact]
    public void A_line_says_its_colour_on_arrival_and_not_again_along_it()
    {
        var comp = Line("#FF9800");
        var s = One(comp, new[] { 1.0, 2.0, 3.0 });
        Assert.Equal("Orange line.", MarkerLook.LineSentence(s, comp, 1, fromIndex: -1));
        Assert.Equal("", MarkerLook.LineSentence(s, comp, 2, fromIndex: 1));
        // Coming from a bar where the line has no value: that is a change.
        var late = One(comp, new[] { double.NaN, 2.0, 3.0 });
        Assert.Equal("Orange line.", MarkerLook.LineSentence(late, comp, 1, fromIndex: 0));
        // Hidden: not drawn, so no colour.
        comp.IsVisible = false;
        Assert.Equal("", MarkerLook.LineSentence(s, comp, 1, fromIndex: -1));
    }

    [Fact]
    public void A_line_that_changes_colour_says_so_on_the_bar_it_changes()
    {
        var comp = Line("#00E676");
        comp.ColorRules = new List<ColorRule>
        {
            new() { Condition = ColorCondition.Rising, ColorHex = "#00E676" },
            new() { Condition = ColorCondition.Falling, ColorHex = "#FF1744" },
        };
        var s = One(comp, new[] { 1.0, 2.0, 3.0, 2.0, 1.0 });
        Assert.Equal("", MarkerLook.LineSentence(s, comp, 2, fromIndex: 1));
        Assert.Equal("Red line.", MarkerLook.LineSentence(s, comp, 3, fromIndex: 2));
        Assert.Equal("", MarkerLook.LineSentence(s, comp, 4, fromIndex: 3));
    }

    [Fact]
    public void A_line_coloured_against_a_sibling_names_the_colour_painted()
    {
        // Cipher B's slow stochastic: the secondary colour above the fast line, the primary below.
        var slow = Line("#00E676");
        slow.Name = "Slow"; slow.ColorHexSecondary = "#FF1744"; slow.ColorAboveComponent = "Fast";
        var s = One(slow, new[] { 50.0, 60.0 });
        s.Data.ComponentData["Fast"] = new[] { 55.0, 55.0 };
        Assert.Equal("green line", MarkerLook.DescribeLine(s, slow, 0));
        Assert.Equal("red line", MarkerLook.DescribeLine(s, slow, 1));
    }

    [Fact]
    public void Histogram_bars_say_their_colour_as_bars_not_lines()
    {
        var bars = Line("#00E676");
        bars.DisplayType = ComponentDisplayType.Histogram;
        var series = One(bars, new[] { 1.0, 2.0 });
        Assert.Equal("green bar", MarkerLook.DescribeLine(series, bars, 1));
        Assert.Equal("Green bar.", MarkerLook.LineSentence(series, bars, 1, fromIndex: -1));
        Assert.Equal("Green bar.", MarkerLook.BarSentence(null, series, bars, 1, fromIndex: -1, null, null));
    }

    [Fact]
    public void Moving_onto_a_line_says_its_colour_when_looks_are_described()
    {
        var comp = Line("#2196F3");
        var s = One(comp, new[] { 1.0, 2.0, 3.0 }, id: "ema");
        string Speak(bool describe, bool yMove)
        {
            var spy = new SpySpeechRouter();
            new NavigationFeedbackManager(spy, new SpeechFormatter()) { IsSpeechEnabled = true }
                .HandleNavigationFeedback(NavState(1, describe, s.Id, s), isXMove: !yMove, isYMove: yMove, prefixMessage: "");
            return string.Join(" | ", spy.SpokenTexts);
        }
        string on = Speak(describe: true, yMove: true);
        _out.WriteLine(on);
        Assert.Contains("Blue line.", on);
        Assert.DoesNotContain("line", Speak(describe: false, yMove: true));

        // Along it, one formatter: arriving says the colour, the next bar does not.
        var spy = new SpySpeechRouter();
        var nav = new NavigationFeedbackManager(spy, new SpeechFormatter()) { IsSpeechEnabled = true };
        nav.HandleNavigationFeedback(NavState(1, true, s.Id, s), isXMove: false, isYMove: true, prefixMessage: "");
        nav.HandleNavigationFeedback(NavState(2, true, s.Id, s), isXMove: true, isYMove: false, prefixMessage: "");
        Assert.Contains("Blue line", spy.SpokenTexts[0]);
        Assert.DoesNotContain("Blue line", spy.SpokenTexts[^1]);
    }

    // ── Where a line's colour is said: compared with the bar the user came from ──────────────
    //
    // Cody, 2026-11-17: "sometimes I may hear 'faint green line' when I'm far away from a
    // transition". The colour was compared with the bar to the LEFT, not the bar the user came
    // from: arrowing leftward said the old colour on the bar before the change and nothing on the
    // change, and a jump said it wherever the landing bar's left neighbour differed.

    /// <summary>Money Flow's colours: faint green at or above zero, faint red below.</summary>
    private static (ChartSeries Series, ComponentConfig Comp) MoneyFlow(double[] values)
    {
        var comp = Line("#663FFF00");
        comp.Name = "MF"; comp.DisplayName = "Money Flow"; comp.DisplayType = ComponentDisplayType.Oscillator;
        comp.ColorRules = new List<ColorRule>
        {
            new() { Condition = ColorCondition.AboveZero, ColorHex = "#663FFF00" },
            new() { Condition = ColorCondition.BelowZero, ColorHex = "#66FF1100" },
        };
        return (One(comp, values, pane: "Lower", id: "mcb"), comp);
    }

    /// <summary>Visits <paramref name="path"/> bar by bar (the first by moving onto the
    /// component) and returns what was said at each.</summary>
    private static List<string> Visit(ChartSeries s, params int[] path)
    {
        var spy = new SpySpeechRouter();
        var nav = new NavigationFeedbackManager(spy, new SpeechFormatter()) { IsSpeechEnabled = true };
        var said = new List<string>();
        for (int i = 0; i < path.Length; i++)
        {
            var state = NavState(path[i], true, s.Id, s) with { Data = Bars(s.Data.ComponentData.Values.First().Length) };
            nav.HandleNavigationFeedback(state, isXMove: i > 0, isYMove: i == 0, prefixMessage: "");
            said.Add(spy.SpokenTexts.Count > 0 ? spy.SpokenTexts[^1] : "");
            spy.SpokenTexts.Clear();
        }
        return said;
    }

    [Fact]
    public void Arrowing_left_names_the_colour_on_the_first_bar_heard_in_it_and_nowhere_else()
    {
        // Green on bars 0-3, red from bar 4.
        var (s, _) = MoneyFlow(new[] { 5.0, 6, 7, 8, -1, -2, -3, -4 });
        var said = Visit(s, 7, 6, 5, 4, 3, 2, 1);
        for (int i = 0; i < said.Count; i++) _out.WriteLine(said[i]);
        Assert.Contains("Faint red line", said[0]);                        // arriving
        Assert.All(said.Skip(1).Take(3), x => Assert.DoesNotContain("line.", x));   // bars 6, 5, 4: still red
        Assert.Contains("Faint green line", said[4]);                      // bar 3: the first green
        Assert.All(said.Skip(5), x => Assert.DoesNotContain("line.", x));  // bars 2, 1
    }

    [Fact]
    public void Arrowing_right_names_the_colour_on_the_bar_it_changes()
    {
        var (s, _) = MoneyFlow(new[] { 5.0, 6, 7, 8, -1, -2, -3, -4 });
        var said = Visit(s, 1, 2, 3, 4, 5);
        Assert.Contains("Faint green line", said[0]);
        Assert.DoesNotContain("line.", said[1]);
        Assert.DoesNotContain("line.", said[2]);
        Assert.Contains("Faint red line", said[3]);
        Assert.DoesNotContain("line.", said[4]);
    }

    [Fact]
    public void A_jump_names_the_colour_only_when_it_lands_on_a_different_one()
    {
        // Bar 7's left neighbour is red too, and bar 4's is green: neither is the question.
        var (s, _) = MoneyFlow(new[] { 5.0, 6, 7, 8, -1, -2, -3, -4 });
        var said = Visit(s, 5, 7, 4, 1);
        Assert.DoesNotContain("line.", said[1]);           // red to red
        Assert.DoesNotContain("line.", said[2]);           // red to red, though bar 3 is green
        Assert.Contains("Faint green line", said[3]);      // red to green
    }
}
