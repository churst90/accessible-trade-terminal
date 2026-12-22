using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Theming;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Theming;
using NSubstitute;
using AccessibleTrader.Tests.Mocks;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

public sealed class PineSpeechPlotTests
{
    private static WorkspaceState FocusedState(IReadOnlyList<Ohlcv> bars, ChartSeries series,
        int componentIndex = 0, bool describeLooks = false, bool sayEmoji = true)
        => PineSpeechTestKit.State(bars, series, describeLooks: describeLooks, sayEmoji: sayEmoji) with
        {
            FocusedSeriesId = series.Id,
            FocusedComponentIndex = componentIndex,
            LastInteractionContext = InteractionContext.Component,
            SpeechOrder = "Full",
            SpeakTimestamps = false,
        };

    private static string Point(SpeechFormatter f, WorkspaceState state, ChartSeries series, Ohlcv pt,
        bool isYMove = true, bool isXMove = false)
    {
        int idx = -1;
        if (state.Data != null)
            for (int i = 0; i < state.Data.Count; i++)
                if (state.Data[i].Date == pt.Date) { idx = i; break; }
        if (idx >= 0) state = state with { CurrentDataIndex = idx };
        return f.FormatPointFeedback(state, isXMove, isYMove, series, pt, "");
    }

    [Fact]
    public void Pine_plots_speak_name_value_and_colour_on_arrival_then_colour_only_on_change()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            plot(close, "Signal", color=close > open ? color.red : color.green)
            """, "indicator(\"Test\")");
        var bars = PineSpeechTestKit.Bars(4, start: 100, step: 0);
        bars[0] = new Ohlcv(bars[0].Date, 99, 63600, 63500, 63512.3, 10);
        bars[1] = new Ohlcv(bars[1].Date, 99, 63700, 63500, 63520.0, 10);
        bars[2] = new Ohlcv(bars[2].Date, 99, 63800, 63500, 63530.0, 10);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-plot");
        var comp = series.Components[0];
        // Multi-name plot: bar 0 dark red, bar 1 dark red, bar 2 aqua.
        PineSpeechTestKit.SetComponentData(series, comp.Name, new[] { 63512.3, 63520.0, 63530.0, 0 });
        PineSpeechTestKit.SetComponentData(series, comp.Name + ComponentCompanions.Argb,
            new double[] { 0xFF8B0000, 0xFF8B0000, 0xFF00BCD4, 0xFF00BCD4 });

        var f = new SpeechFormatter();
        string arrival = Point(f, FocusedState(bars, series), series, bars[0], isYMove: true);
        Assert.Contains("Signal: 63512.30, dark red.", arrival);
        string next = Point(f, FocusedState(bars, series) with { CurrentDataIndex = 1 }, series, bars[1], isYMove: false, isXMove: true);
        Assert.Contains("Signal: 63520.00.", next);
        Assert.DoesNotContain("dark red", next);
        string changed = Point(f, FocusedState(bars, series) with { CurrentDataIndex = 2 }, series, bars[2], isYMove: false, isXMove: true);
        Assert.Contains("Signal: 63530.00, aqua.", changed);
    }

    [Fact]
    public void Pine_not_drawn_and_no_value_are_different_words()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            plot(close, "Signal", color=color.red)
            """, "indicator(\"Test\")");
        var bars = PineSpeechTestKit.Bars(3);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-nd");
        var comp = series.Components[0];
        PineSpeechTestKit.SetComponentData(series, comp.Name, new[] { 123.4, double.NaN, 125.0 });
        PineSpeechTestKit.SetComponentData(series, comp.Name + ComponentCompanions.Argb,
            new double[] { 0x00F23645, 0xFFF23645, 0xFFF23645 });

        string notDrawn = Point(new SpeechFormatter(), FocusedState(bars, series), series, bars[0]);
        Assert.Contains("Signal: not drawn.", notDrawn);
        string noValue = Point(new SpeechFormatter(), FocusedState(bars, series) with { CurrentDataIndex = 1 }, series, bars[1]);
        Assert.Contains("Signal: no value.", noValue);
    }

    [Fact]
    public void Pine_gradient_says_colour_varies_smoothly_on_arrival_only()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            plot(close, "G", color=color.from_gradient(close, 100, 200, color.red, color.green))
            """, "indicator(\"Test\")");
        var bars = PineSpeechTestKit.Bars(3);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-grad");
        var comp = series.Components[0];
        PineSpeechTestKit.SetComponentData(series, comp.Name, new[] { 100.0, 101.0, 102.0 });
        PineSpeechTestKit.SetComponentData(series, comp.Name + ComponentCompanions.Argb,
            new double[] { 0xFFF23645, 0xFF9C27B0, 0xFF4CAF50 });
        var f = new SpeechFormatter();
        string arrival = Point(f, FocusedState(bars, series), series, bars[0]);
        Assert.Contains("G: 100.00. Colour varies smoothly.", arrival);
        string sweep = Point(f, FocusedState(bars, series) with { CurrentDataIndex = 1 }, series, bars[1], isYMove: false, isXMove: true);
        Assert.DoesNotContain("Colour varies smoothly", sweep);
        Assert.DoesNotContain("purple", sweep);
    }

    [Fact]
    public void Pine_single_colour_follows_DescribeSignalLooks()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            plot(close, "Signal", color=color.red)
            """, "indicator(\"Test\")");
        var bars = PineSpeechTestKit.Bars(2);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-single");
        var comp = series.Components[0];
        PineSpeechTestKit.SetComponentData(series, comp.Name, new[] { 100.0, 101.0 });
        PineSpeechTestKit.SetComponentData(series, comp.Name + ComponentCompanions.Argb,
            new double[] { 0xFFF23645, 0xFFF23645 });
        string off = Point(new SpeechFormatter(), FocusedState(bars, series, describeLooks: false), series, bars[0]);
        Assert.DoesNotContain("red", off, StringComparison.OrdinalIgnoreCase);
        var lookFormatter = new SpeechFormatter();
        string on = Point(lookFormatter, FocusedState(bars, series, describeLooks: true), series, bars[0]);
        Assert.Contains("Red line.", on);
        string sweep = Point(lookFormatter, FocusedState(bars, series, describeLooks: true) with { CurrentDataIndex = 1 },
            series, bars[1], isYMove: false, isXMove: true);
        Assert.DoesNotContain("Red line.", sweep);
    }

    [Fact]
    public void Pine_percent_and_volume_formats_are_spoken()
    {
        var (pPct, metaPct) = PineSpeechTestKit.Load("""
            plot(12.5, "Rate", format=format.percent, color=color.red)
            """, "indicator(\"Test\")");
        var bars = PineSpeechTestKit.Bars(2);
        var pct = PineSpeechTestKit.Series(pPct, metaPct, bars, id: "pine-pct");
        string percent = Point(new SpeechFormatter(), FocusedState(bars, pct), pct, bars[0]);
        Assert.Contains("Rate: 12.5 percent.", percent);

        var (pVol, metaVol) = PineSpeechTestKit.Load("""
            plot(1500000, "Vol", format=format.volume, color=color.red)
            """, "indicator(\"Test\")");
        var vol = PineSpeechTestKit.Series(pVol, metaVol, bars, id: "pine-vol");
        string volume = Point(new SpeechFormatter(), FocusedState(bars, vol), vol, bars[0]);
        Assert.Contains("Vol: 1.5 million.", volume);
    }

    [Fact]
    public void Untitled_component_first_arrival_reads_its_script_line_but_does_not_repeat_it()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            plot(close)
            """, "indicator(\"Test\")");
        var bars = PineSpeechTestKit.Bars(3);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-line");
        var comp = series.Components[0];
        Assert.Equal("Plot 1", comp.DisplayName);
        var f = new SpeechFormatter();
        string first = Point(f, FocusedState(bars, series), series, bars[0]);
        Assert.Contains("Line ", first);
        Assert.Contains("plot(close)", first);
        string second = Point(f, FocusedState(bars, series) with { CurrentDataIndex = 1 }, series, bars[1], isYMove: false, isXMove: true);
        Assert.DoesNotContain("plot(close)", second);
    }

    [Fact]
    public void Detail_key_reads_not_drawn_and_script_line_for_untitled_plot()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            plot(close)
            """, "indicator(\"Test\")");
        var bars = PineSpeechTestKit.Bars(3);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-detail");
        var comp = series.Components[0];
        PineSpeechTestKit.SetComponentData(series, comp.Name, new[] { 63512.3, 63520.0, 63530.0 });
        PineSpeechTestKit.SetComponentData(series, comp.Name + ComponentCompanions.Argb,
            new double[] { 0x00F23645, 0xFFF23645, 0xFFF23645 });
        var state = FocusedState(bars, series) with { CurrentDataIndex = 0 };
        var bus = new SpyEventBus();
        new BarDetailService(bus).AnnounceDetails(state);
        string said = string.Join(" ", bus.Log.OfType<AnnouncementEvent>().Select(a => a.Message));
        Assert.Contains("not drawn; value 63512.30", said);
        // Where the output comes from, not the code itself (that is in Properties).
        Assert.Matches(@"not drawn; value 63512\.30, from line \d+", said);
        Assert.DoesNotContain("plot(close)", said);
    }

    [Fact]
    public void Detail_key_on_a_hidden_focused_Pine_series_reads_the_same_way()
    {
        // A hidden focused series is read by its own fact, not the ladder: the same words.
        var (p, meta) = PineSpeechTestKit.Load("""
            plot(close)
            """, "indicator(\"Test\")");
        var bars = PineSpeechTestKit.Bars(3);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-detail-hidden");
        series.IsVisible = false;
        var comp = series.Components[0];
        PineSpeechTestKit.SetComponentData(series, comp.Name, new[] { 63512.3, 63520.0, 63530.0 });
        PineSpeechTestKit.SetComponentData(series, comp.Name + ComponentCompanions.Argb,
            new double[] { 0x00F23645, 0xFFF23645, 0xFFF23645 });
        var state = FocusedState(bars, series) with { CurrentDataIndex = 0 };
        var bus = new SpyEventBus();
        new BarDetailService(bus).AnnounceDetails(state);
        string said = string.Join(" ", bus.Log.OfType<AnnouncementEvent>().Select(a => a.Message));
        Assert.Matches(@"not drawn; value 63512\.30, from line \d+", said);
        Assert.DoesNotContain("plot(close)", said);
    }

    [Fact]
    public void Fill_speaks_arrival_then_values_and_colour_on_change_never_inside_or_bullish()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Band", overlay=true)
            u = plot(105, "Upper", color=color.green)
            l = plot(100, "Lower", color=color.green)
            fill(u, l, color=bar_index == 3 ? color.red : color.green, title="Band")
            """);
        var bars = PineSpeechTestKit.Bars(5);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-fill");
        var fill = series.Components.First(c => c.PineKind == "fill");
        int fillIndex = series.Components.IndexOf(fill);
        PineSpeechTestKit.SetComponentData(series, fill.Name + ComponentCompanions.Argb,
            new double[] { 0xFF4CAF50, 0xFF4CAF50, 0xFF4CAF50, 0xFFF23645, 0xFF4CAF50 });
        var f = new SpeechFormatter();
        var state3 = FocusedState(bars, series, fillIndex) with { CurrentDataIndex = 3 };
        string arrival = Point(f, state3, series, bars[3]);
        Assert.Contains("Band: between Upper 105.00 and Lower 100.00, red.", arrival);
        Assert.DoesNotContain("inside", arrival, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bullish", arrival, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bearish", arrival, StringComparison.OrdinalIgnoreCase);

        var state4 = FocusedState(bars, series, fillIndex) with { CurrentDataIndex = 4 };
        string moved = Point(f, state4, series, bars[4], isYMove: false, isXMove: true);
        Assert.Contains("105.00 and 100.00, green.", moved);
        var state2 = FocusedState(bars, series, fillIndex) with { CurrentDataIndex = 3 };
        // same colour again -> values only
        PineSpeechTestKit.SetComponentData(series, fill.Name + ComponentCompanions.Argb,
            new double[] { 0xFF4CAF50, 0xFF4CAF50, 0xFF4CAF50, 0xFFF23645, 0xFFF23645 });
        string same = Point(f, state2, series, bars[3], isYMove: false, isXMove: true);
        Assert.Contains("105.00 and 100.00.", same);
        Assert.DoesNotContain("red", same, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Script_candle_speaks_ohlc_rising_and_na_no_value()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Script Candle", overlay=true)
            plotcandle(open, high, low, close, title="MyCandle", color=close >= open ? color.green : color.red)
            """);
        var bars = new List<Ohlcv>
        {
            new(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), 100, 101.2, 99.8, 100.5, 10),
            new(new DateTime(2026, 1, 1, 1, 0, 0, DateTimeKind.Utc), 100.5, 101, 99, 99.5, 10),
        };
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-candle");
        var comp = series.Components[0];
        Assert.Equal("candle", comp.PineKind);
        var f = new SpeechFormatter();
        var state = FocusedState(bars, series) with { CurrentDataIndex = 0 };
        string said = Point(f, state, series, bars[0]);
        Assert.Contains("MyCandle: Open 100.00, high 101.20, low 99.80, close 100.50, rising.", said);
        Assert.DoesNotContain("Bullish", said);
        Assert.DoesNotContain("Bearish", said);
        Assert.DoesNotContain("Hammer", said);

        PineSpeechTestKit.SetComponentData(series, comp.Name, new[] { double.NaN, 99.5 });
        string na = Point(f, state, series, bars[0]);
        Assert.Contains("MyCandle: no value.", na);
    }

    [Fact]
    public void Barcolor_paints_the_candle_sentence_on_arrival_and_change_only_when_different()
    {
        var (pc, metac) = PineSpeechTestKit.Load("""
            indicator("Painted Candle", overlay=true)
            plotcandle(open, high, low, close, title="Body")
            """);
        var (pb, metab) = PineSpeechTestKit.Load("""
            indicator("Paint", overlay=true)
            barcolor(color.red, title="Paint")
            """);
        var bars = new List<Ohlcv>
        {
            new(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), 100, 101, 99, 100.5, 10), // rising/app green
            new(new DateTime(2026, 1, 1, 1, 0, 0, DateTimeKind.Utc), 100.5, 102, 100, 101.5, 10),
            new(new DateTime(2026, 1, 1, 2, 0, 0, DateTimeKind.Utc), 101.5, 102, 100, 100.2, 10), // falling/app red
        };
        var candle = PineSpeechTestKit.Series(pc, metac, bars, id: "candles");
        var paint = PineSpeechTestKit.Series(pb, metab, bars, id: "pine-paint");
        var paintComp = paint.Components[0];
        PineSpeechTestKit.SetComponentData(paint, paintComp.Name + ComponentCompanions.Argb,
            new double[] { 0xFFF23645, 0xFFF23645, 0xFFF23645 });
        var state = PineSpeechTestKit.State(bars, candle) with
        {
            ActiveSeries = ImmutableList.Create(candle, paint),
            FocusedSeriesId = candle.Id,
            FocusedComponentIndex = 0,
            LastInteractionContext = InteractionContext.Component,
            SpeechOrder = "Full",
            SpeakTimestamps = false,
        };
        var f = new SpeechFormatter();
        string arrival = Point(f, state, candle, bars[0]);
        Assert.Contains("Painted red by Paint.", arrival);
        string sweep = Point(f, state with { CurrentDataIndex = 1 }, candle, bars[1], isYMove: false, isXMove: true);
        Assert.DoesNotContain("Painted", sweep);
        // On bar 2 the app's own candle is red too: no painted clause even though arrival at a new bar.
        string sameAsApp = Point(f, state with { CurrentDataIndex = 2 }, candle, bars[2]);
        Assert.DoesNotContain("Painted", sameAsApp);

        // Barcolor green over a rising (green) candle never says painted.
        var (pg, metag) = PineSpeechTestKit.Load("""
            indicator("Paint", overlay=true)
            barcolor(color.green, title="Paint")
            """);
        var greenPaint = PineSpeechTestKit.Series(pg, metag, bars, id: "pine-paint-g");
        var gc = greenPaint.Components[0];
        PineSpeechTestKit.SetComponentData(greenPaint, gc.Name + ComponentCompanions.Argb,
            new double[] { 0xFF4CAF50, 0xFF4CAF50, 0xFF4CAF50 });
        var stateG = state with { ActiveSeries = ImmutableList.Create(candle, greenPaint) };
        string notDifferent = Point(new SpeechFormatter(), stateG, candle, bars[0]);
        Assert.DoesNotContain("Painted", notDifferent);

        // The comparison is with the theme's own candle, not the word "green": the default
        // theme's rising candle is teal (one family with green, so silent above), and on a theme
        // whose rising candles are blue the same green paint is a different colour and is said.
        var blueTheme = BaseThemeResolver.Resolve(ThemeType.Classic) with
        {
            CandleBullishBody = new SkiaSharp.SKColor(0x21, 0x96, 0xF3),
            CandleBearishBody = new SkiaSharp.SKColor(0xFF, 0x98, 0x00),
        };
        var themes = NSubstitute.Substitute.For<IThemeService>();
        themes.Current.Returns(blueTheme);
        var blueFormatter = new SpeechFormatter(Microsoft.Extensions.Logging.Abstractions.NullLogger<SpeechFormatter>.Instance,
            themeService: themes);
        Assert.Contains("Painted green by Paint.", Point(blueFormatter, stateG, candle, bars[0]));
    }

    [Fact]
    public void Marker_names_title_text_fallback_density_and_emoji()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(bar_index % 17 == 0, title="Buy", text="ENTRY   now", style=shape.triangleup, location=location.belowbar)
            plotshape(close > open, title="Busy", style=shape.circle, location=location.abovebar)
            plotshape(close > open and bar_index == 3, text="L", style=shape.diamond, location=location.top)
            plotshape(close > open and bar_index == 3, text="🚀", title="Launch", style=shape.flag, location=location.bottom)
            """);
        var series = PineSpeechTestKit.Series(p, meta, PineSpeechTestKit.Bars(4), id: "pine-marks");
        var byName = series.Components.ToDictionary(c => c.DisplayName);
        Assert.Equal("Buy", byName["Buy"].DisplayName);
        Assert.Equal("ENTRY now", byName["Buy"].PineText);
        Assert.Equal("Shapes", byName["Buy"].ScriptOutputName);
        Assert.Equal("L", byName["L"].DisplayName);

        var busy = byName["Busy"];
        // Dense: never muted (it is still arrowed and drawn), only kept out of bar-close narration.
        Assert.False(busy.IsMuted);
        Assert.StartsWith("Fires on 50% of bars, so it is not narrated", busy.SpeechNote);
        Assert.False(byName["Buy"].IsMuted);

        var launch = byName["Launch"];
        Assert.Equal("Launch", launch.DisplayName);
        string withEmoji = PineSpeech.MarkerMessage(launch, "101.00", 1, sayEmojiNames: true);
        Assert.Contains("Launch: rocket", withEmoji);
        string offEmoji = PineSpeech.MarkerMessage(launch, "101.00", 1, sayEmojiNames: false);
        Assert.DoesNotContain("rocket", offEmoji);
        Assert.Equal("Launch", offEmoji.Split(" at ")[0]);

        string textName = PineSpeech.MarkerMessage(byName["Buy"], "101.00", 1, sayEmojiNames: true);
        Assert.Equal("Buy: ENTRY now at 101.00.", textName);
    }

    [Fact]
    public void Marker_emoji_off_falls_back_to_shape_when_no_title()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(close > open and bar_index == 3, text="🚀", style=shape.triangleup, location=location.belowbar)
            """);
        var s = PineSpeechTestKit.Series(p, meta, PineSpeechTestKit.Bars(4), id: "pine-emoji");
        var comp = s.Components[0];
        string on = PineSpeech.MarkerMessage(comp, "101.00", 1, sayEmojiNames: true);
        Assert.Contains("rocket", on);
        string off = PineSpeech.MarkerMessage(comp, "101.00", 1, sayEmojiNames: false);
        Assert.Contains("Up triangle below bar at 101.00.", off);
    }

    [Fact]
    public void Continuous_plot_dots_are_not_marker_signals()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Dots", overlay=true)
            plot(close, "Dots", style=plot.style_circles, color=color.red)
            """);
        var bars = PineSpeechTestKit.Bars(4);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-dots");
        var comp = series.Components[0];
        Assert.True(PineSpeech.IsContinuous(series, comp));
        Assert.False(comp.IsMuted);
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = PineSpeechTestKit.Series(p, meta, bars.Take(2).ToList(), id: "pine-dots");
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(2).ToList(), seed));
        string? said = scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars, series), 3, true);
        Assert.DoesNotContain("Dots at", said ?? "");
    }

    [Fact]
    public void Hindsight_marker_says_bars_ago_and_is_silent_intra_bar()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(bar_index == 3, title="Buy", style=shape.triangleup, location=location.belowbar, offset=-2)
            """);
        var bars = PineSpeechTestKit.Bars(8);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-hindsight");
        var comp = series.Components[0];
        Assert.True(comp.IsHindsight);
        var vals = Enumerable.Repeat(double.NaN, 8).ToArray();
        vals[3] = 1;
        PineSpeechTestKit.SetComponentData(series, comp.Name, vals);
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = PineSpeechTestKit.Series(p, meta, bars.Take(2).ToList(), id: "pine-hindsight");
        PineSpeechTestKit.SetComponentData(seed, seed.Components[0].Name, Enumerable.Repeat(double.NaN, 2).ToArray());
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(2).ToList(), seed));

        string? forming = scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars, series), 5, isBarClose: false);
        Assert.DoesNotContain("Buy at", forming ?? "");
        string? said = scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars, series), 5, isBarClose: true);
        Assert.NotNull(said);
        Assert.Contains("Buy at", said);
        Assert.Contains("2 bars ago on", said);
    }

    [Fact]
    public void Marker_density_gate_fires_at_more_than_twenty_five_percent_only()
    {
        var (p25, m25) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(bar_index % 4 == 0, title="Edge", style=shape.circle, location=location.abovebar)
            """);
        var c25 = PineSpeechTestKit.Series(p25, m25, PineSpeechTestKit.Bars(4)).Components[0];
        Assert.Equal(25, PineSpeech.MarkerDensityPercent(
            PineSpeechTestKit.Series(p25, m25, PineSpeechTestKit.Bars(4)).Data.ComponentData[c25.Name]));
        Assert.False(c25.IsMuted);
        Assert.Null(c25.SpeechNote);

        var (p34, m34) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(bar_index % 3 == 0, title="Busy", style=shape.circle, location=location.abovebar)
            """);
        var c34 = PineSpeechTestKit.Series(p34, m34, PineSpeechTestKit.Bars(4)).Components[0];
        Assert.False(c34.IsMuted);
        Assert.Contains("Fires on", c34.SpeechNote);
    }

    [Fact]
    public void Untitled_plots_count_plot_calls_only_not_shapes()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(bar_index == 3, title="Mark", style=shape.circle, location=location.abovebar)
            plot(close)
            plot(open)
            """);
        var s = PineSpeechTestKit.Series(p, meta, PineSpeechTestKit.Bars(4));
        var plots = s.Components.Where(c => c.PineKind == "plot").Select(c => c.DisplayName).ToArray();
        Assert.Equal(new[] { "Plot 1", "Plot 2" }, plots);
    }


    [Fact]
    public void Marker_text_of_any_length_names_it_and_punctuation_falls_back_to_the_shape()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(bar_index == 3, text="entry now", style=shape.triangleup, location=location.belowbar)
            plotshape(bar_index == 3, title="Title", text="L", style=shape.diamond, location=location.abovebar)
            """);
        var s = PineSpeechTestKit.Series(p, meta, PineSpeechTestKit.Bars(4), id: "pine-marker-text");
        var byName = s.Components.ToDictionary(c => c.DisplayName);
        Assert.True(byName.ContainsKey("entry now"));
        Assert.Equal("entry now at 100.50.", PineSpeech.MarkerMessage(byName["entry now"], "100.50", 1, true));
        Assert.Equal("Title: L at 100.50.", PineSpeech.MarkerMessage(byName["Title"], "100.50", 1, true));
        // Whole words: "Long" adds nothing to "Long entry", but "L" is not hidden by the l in "Title".
        var longEntry = new ComponentConfig { Name = "p9", DisplayName = "Long entry", PineKind = "shape",
            PineTitle = "Long entry", PineText = "long", PineFallbackName = "Up triangle below bar" };
        Assert.Equal("Long entry at 100.50.", PineSpeech.MarkerMessage(longEntry, "100.50", 1, true));

        var (p2, m2) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(bar_index == 3, text="TP", style=shape.diamond, location=location.abovebar)
            plotshape(bar_index == 3, text="--", style=shape.diamond, location=location.top)
            """);
        var s2 = PineSpeechTestKit.Series(p2, m2, PineSpeechTestKit.Bars(4), id: "pine-marker-glyph");
        Assert.Equal("TP at 100.50.", PineSpeech.MarkerMessage(s2.Components.Single(c => c.DisplayName == "TP"), "100.50", 1, true));
        var dashes = s2.Components.Single(c => c.PineText == "--");
        Assert.Equal("Diamond top of pane", dashes.DisplayName);
        Assert.Equal("Diamond top of pane at 100.50.", PineSpeech.MarkerMessage(dashes, "100.50", 1, true));
    }

    [Fact]
    public void Unknown_emoji_and_symbol_fall_back_to_emoji_and_symbol()
    {
        var comp = new ComponentConfig
        {
            Name = "p0", DisplayName = "Mark",
            PineKind = "shape", PineTitle = null, PineText = "🫠", PineFallbackName = "Circle above bar",
        };
        Assert.Contains("emoji", PineSpeech.MarkerMessage(comp, "100.00", 1, true));
        comp.PineText = "☄";
        Assert.Contains("symbol", PineSpeech.MarkerMessage(comp, "100.00", 1, true));
        Assert.Equal("Circle above bar at 100.00.", PineSpeech.MarkerMessage(comp, "100.00", 1, false));
    }

    [Fact]
    public void Duplicate_titles_get_2_and_3_in_script_order()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plot(close, "Wave")
            plot(open, "Wave")
            plot(high, "Wave")
            """);
        var s = PineSpeechTestKit.Series(p, meta, PineSpeechTestKit.Bars(4));
        Assert.Equal(new[] { "Wave", "Wave 2", "Wave 3" }, s.Components.Select(c => c.DisplayName));
    }

}
