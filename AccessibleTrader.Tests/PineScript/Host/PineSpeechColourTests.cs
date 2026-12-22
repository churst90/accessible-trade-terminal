using System.Collections.Immutable;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using NSubstitute;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

public sealed class PineSpeechColourTests
{
    private static ChartSeries Template(string title = "Momentum")
    {
        var (p, meta) = PineSpeechTestKit.Load($"""
            plot(close, "{title}", color=bar_index % 2 == 0 ? color.green : color.red)
            """, "indicator(\"Test\", overlay=true)");
        var series = PineSpeechTestKit.Series(p, meta, PineSpeechTestKit.Bars(4), id: "pine-colour");
        series.Components[0].UserSayColourChanges = true;
        return series;
    }

    private static ChartSeries With(ChartSeries template, string comp, double[] values, double[] argb)
        => PineSpeechTestKit.WithData(template, comp, values, argb);

    private static void Seed(NarrationScanner scanner, ChartSeries template, string comp,
        double[] values, double[] argb, IReadOnlyList<Ohlcv> bars, int seedIndex)
    {
        var s = With(template, comp, values, argb);
        scanner.Seed(s, PineSpeechTestKit.State(bars.Take(seedIndex + 1).ToList(), s));
    }

    private static double[] Packed(params uint[] colours) => colours.Select(c => (double)c).ToArray();
    private static double[] PackedNullable(params uint?[] colours) => colours.Select(c => c.HasValue ? (double)c.Value : double.NaN).ToArray();

    [Theory]
    [InlineData(0xFF00BCD4u, "aqua")]
    [InlineData(0xFF363A45u, "black")]
    [InlineData(0xFF2962FFu, "blue")]
    [InlineData(0xFFE040FBu, "fuchsia")]
    [InlineData(0xFF787B86u, "gray")]
    [InlineData(0xFF4CAF50u, "green")]
    [InlineData(0xFF00E676u, "lime")]
    [InlineData(0xFF880E4Fu, "maroon")]
    [InlineData(0xFF311B92u, "navy")]
    [InlineData(0xFF808000u, "olive")]
    [InlineData(0xFFFF9800u, "orange")]
    [InlineData(0xFF9C27B0u, "purple")]
    [InlineData(0xFFF23645u, "red")]
    [InlineData(0xFFB2B5BEu, "silver")]
    [InlineData(0xFF089981u, "teal")]
    [InlineData(0xFFFFFFFFu, "white")]
    [InlineData(0xFFFDD835u, "yellow")]
    public void Colour_constants_are_named_through_PineSearch(uint argb, string expected)
    {
        Assert.Equal(expected, PineSpeech.PineColourName(argb));
    }

    [Fact]
    public void Colour_names_ignore_alpha_and_never_say_faint()
    {
        Assert.Equal("red", PineSpeech.PineColourName(0x80F23645u));
        Assert.Equal("red", PineSpeech.PineColourName(0x00F23645u));
        string custom = PineSpeech.PineColourName(0x808B0000u);
        Assert.Equal("dark red", custom);
        Assert.DoesNotContain("faint", custom, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Gate_three_names_is_spoken_four_is_not()
    {
        var (p3, m3) = PineSpeechTestKit.Load("""
            plot(close, "Three", color=bar_index < 20 ? color.green : bar_index < 40 ? color.blue : color.red)
            """, "indicator(\"Test\", overlay=true)");
        var c3 = PineSpeechTestKit.Series(p3, m3, PineSpeechTestKit.Bars(4)).Components[0];
        Assert.True(c3.SayColourChanges);
        Assert.Contains("3 names", c3.SpeechNote);
        Assert.Contains("spoken", c3.SpeechNote);

        var (p4, m4) = PineSpeechTestKit.Load("""
            plot(close, "Four", color=bar_index < 16 ? color.green : bar_index < 32 ? color.blue : bar_index < 48 ? color.red : color.yellow)
            """, "indicator(\"Test\", overlay=true)");
        var c4 = PineSpeechTestKit.Series(p4, m4, PineSpeechTestKit.Bars(4)).Components[0];
        Assert.False(c4.SayColourChanges);
        Assert.Contains("4 names", c4.SpeechNote);
        Assert.Contains("not spoken", c4.SpeechNote);
    }

    [Fact]
    public void Gate_twenty_percent_changes_is_spoken_twenty_two_is_not()
    {
        // 13 changes over 64 probe bars = 20.3% -> 20%; 14 changes = 21.9% -> 22%.
        var (p20, m20) = PineSpeechTestKit.Load("""
            plot(close, "At20", color=bar_index <= 13 ? (bar_index % 2 == 0 ? color.green : color.red) : color.red)
            """, "indicator(\"Test\", overlay=true)");
        var c20 = PineSpeechTestKit.Series(p20, m20, PineSpeechTestKit.Bars(4)).Components[0];
        Assert.True(c20.SayColourChanges);
        Assert.Contains("20%", c20.SpeechNote);

        var (p22, m22) = PineSpeechTestKit.Load("""
            plot(close, "Over20", color=bar_index <= 14 ? (bar_index % 2 == 0 ? color.green : color.red) : color.green)
            """, "indicator(\"Test\", overlay=true)");
        var c22 = PineSpeechTestKit.Series(p22, m22, PineSpeechTestKit.Bars(4)).Components[0];
        Assert.False(c22.SayColourChanges);
        Assert.Contains("22%", c22.SpeechNote);
    }

    [Fact]
    public void Gradient_or_over_twelve_names_is_never_named_per_bar()
    {
        var (p, m) = PineSpeechTestKit.Load("""
            plot(close, "G", color=color.from_gradient(close, 100, 200, color.red, color.green))
            """, "indicator(\"Test\", overlay=true)");
        var c = PineSpeechTestKit.Series(p, m, PineSpeechTestKit.Bars(4)).Components[0];
        Assert.True(c.PineIsGradient);
        Assert.False(c.SayColourChanges);
        Assert.Equal("Colour varies smoothly.", c.SpeechNote);
    }

    [Fact]
    public void Bar_close_colour_clause_is_spoken_after_the_seed_bar_only()
    {
        var t = Template();
        var bars = PineSpeechTestKit.Bars(4);
        var vals = new double[] { 1, 2, 3, 4 };
        var seedArgb = Packed(0xFF00BCD4, 0xFF00BCD4, 0xFF00BCD4, 0xFF00BCD4);
        var argb = Packed(0xFF00BCD4, 0xFF00BCD4, 0xFFF23645, 0xFFF23645); // seed bar aqua, then red
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        Seed(scanner, t, "Momentum", vals, seedArgb, bars, 2);

        // Closing the seed bar with a changed colour says nothing.
        var seedClose = scanner.ScanAll(new[] { With(t, "Momentum", vals, argb) },
            PineSpeechTestKit.State(bars.Take(3).ToList(), With(t, "Momentum", vals, argb)), 2, true);
        Assert.Null(seedClose);

        // The next close compares against the seed and speaks.
        var next = With(t, "Momentum", vals, argb);
        string? said = scanner.ScanAll(new[] { next }, PineSpeechTestKit.State(bars, next), 3, true);
        Assert.NotNull(said);
        Assert.Contains("Momentum turned red.", said);
    }

    [Fact]
    public void Bar_close_colour_clause_skips_gaps_and_does_not_repeat_same_colour()
    {
        var t = Template();
        var bars = PineSpeechTestKit.Bars(5);
        var vals = new double[] { 1, 2, 3, 4, 5 };
        var argb = PackedNullable(0xFF00BCD4, 0xFF00BCD4, null, 0xFF00BCD4, 0xFFF23645);
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        Seed(scanner, t, "Momentum", vals, PackedNullable(0xFF00BCD4, 0xFF00BCD4, 0xFF00BCD4, 0xFF00BCD4, 0xFF00BCD4), bars, 0);

        var states = new[] { 1, 2, 3 };
        foreach (int i in states)
        {
            var s = With(t, "Momentum", vals, argb);
            Assert.Null(scanner.ScanAll(new[] { s }, PineSpeechTestKit.State(bars.Take(i + 1).ToList(), s), i, true));
        }

        var s4 = With(t, "Momentum", vals, argb);
        string? said = scanner.ScanAll(new[] { s4 }, PineSpeechTestKit.State(bars, s4), 4, true);
        Assert.NotNull(said);
        Assert.Contains("Momentum turned red.", said);
    }

    [Fact]
    public void Three_changes_in_a_row_brake_and_wait_for_three_stable_bars()
    {
        var t = Template();
        var bars = PineSpeechTestKit.Bars(10);
        var vals = Enumerable.Range(1, 10).Select(i => (double)i).ToArray();
        uint[] colours = { 0xFF00BCD4, 0xFFF23645, 0xFF00BCD4, 0xFFF23645, 0xFF00BCD4, 0xFF00BCD4, 0xFF00BCD4, 0xFF00BCD4, 0xFF4CAF50, 0xFF4CAF50 };
        var argb = Packed(colours);
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        Seed(scanner, t, "Momentum", vals, argb, bars, 0);

        string? said1 = scanner.ScanAll(new[] { With(t, "Momentum", vals, argb) }, PineSpeechTestKit.State(bars.Take(2).ToList(), With(t, "Momentum", vals, argb)), 1, true);
        Assert.Contains("turned red", said1);
        string? said2 = scanner.ScanAll(new[] { With(t, "Momentum", vals, argb) }, PineSpeechTestKit.State(bars.Take(3).ToList(), With(t, "Momentum", vals, argb)), 2, true);
        Assert.Contains("turned aqua", said2);
        string? brake = scanner.ScanAll(new[] { With(t, "Momentum", vals, argb) }, PineSpeechTestKit.State(bars.Take(4).ToList(), With(t, "Momentum", vals, argb)), 3, true);
        Assert.NotNull(brake);
        Assert.Contains("Momentum colour is changing every bar, not announcing it.", brake);

        // Unstable then two stable closes: still in brake, then a change is silent.
        Assert.Null(scanner.ScanAll(new[] { With(t, "Momentum", vals, argb) }, PineSpeechTestKit.State(bars.Take(5).ToList(), With(t, "Momentum", vals, argb)), 4, true));
        Assert.Null(scanner.ScanAll(new[] { With(t, "Momentum", vals, argb) }, PineSpeechTestKit.State(bars.Take(6).ToList(), With(t, "Momentum", vals, argb)), 5, true));
        Assert.Null(scanner.ScanAll(new[] { With(t, "Momentum", vals, argb) }, PineSpeechTestKit.State(bars.Take(7).ToList(), With(t, "Momentum", vals, argb)), 6, true));
        Assert.Null(scanner.ScanAll(new[] { With(t, "Momentum", vals, argb) }, PineSpeechTestKit.State(bars.Take(8).ToList(), With(t, "Momentum", vals, argb)), 7, true));
        string? after = scanner.ScanAll(new[] { With(t, "Momentum", vals, argb) }, PineSpeechTestKit.State(bars.Take(9).ToList(), With(t, "Momentum", vals, argb)), 8, true);
        Assert.NotNull(after);
        Assert.Contains("Momentum turned green.", after);
    }

    [Fact]
    public void Bgcolor_turn_change_and_clear_after_three_tinted_bars()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            bgcolor(bar_index % 2 == 0 ? color.green : color.red, title="Tint")
            """, "indicator(\"Test\", overlay=true)");
        var t = PineSpeechTestKit.Series(p, meta, PineSpeechTestKit.Bars(8), id: "pine-bg");
        t.Components[0].UserSayColourChanges = true;
        var bars = PineSpeechTestKit.Bars(12);
        var vals = new double[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
        // seed bar 0 green, bar1 green same, bar2 clear (run=2 -> no cleared), bar3 red start,
        // bar4 red, bar5 red (run=3), bar6 clear -> cleared, bar7 blue, bar8 blue, bar9 green (change).
        uint?[] c = { 0xFF4CAF50, 0xFF4CAF50, null, 0xFFF23645, 0xFFF23645, 0xFFF23645, null, 0xFF2962FF, 0xFF2962FF, 0xFF4CAF50, 0xFF4CAF50, 0xFF4CAF50 };
        var argb = PackedNullable(c);
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = With(t, "Tint", vals, argb);
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(1).ToList(), seed));

        Assert.Null(scanner.ScanAll(new[] { With(t, "Tint", vals, argb) }, PineSpeechTestKit.State(bars.Take(2).ToList(), With(t, "Tint", vals, argb)), 1, true));
        // 2 tinted bars then clear: no "cleared".
        Assert.Null(scanner.ScanAll(new[] { With(t, "Tint", vals, argb) }, PineSpeechTestKit.State(bars.Take(3).ToList(), With(t, "Tint", vals, argb)), 2, true));
        string? turned = scanner.ScanAll(new[] { With(t, "Tint", vals, argb) }, PineSpeechTestKit.State(bars.Take(4).ToList(), With(t, "Tint", vals, argb)), 3, true);
        Assert.Contains("Tint turned red.", turned);
        Assert.Null(scanner.ScanAll(new[] { With(t, "Tint", vals, argb) }, PineSpeechTestKit.State(bars.Take(5).ToList(), With(t, "Tint", vals, argb)), 4, true));
        Assert.Null(scanner.ScanAll(new[] { With(t, "Tint", vals, argb) }, PineSpeechTestKit.State(bars.Take(6).ToList(), With(t, "Tint", vals, argb)), 5, true));
        string? cleared = scanner.ScanAll(new[] { With(t, "Tint", vals, argb) }, PineSpeechTestKit.State(bars.Take(7).ToList(), With(t, "Tint", vals, argb)), 6, true);
        Assert.Contains("Tint cleared.", cleared);
        string? blue = scanner.ScanAll(new[] { With(t, "Tint", vals, argb) }, PineSpeechTestKit.State(bars.Take(8).ToList(), With(t, "Tint", vals, argb)), 7, true);
        Assert.Contains("Tint turned blue.", blue);
        Assert.Null(scanner.ScanAll(new[] { With(t, "Tint", vals, argb) }, PineSpeechTestKit.State(bars.Take(9).ToList(), With(t, "Tint", vals, argb)), 8, true));
        string? changed = scanner.ScanAll(new[] { With(t, "Tint", vals, argb) }, PineSpeechTestKit.State(bars.Take(10).ToList(), With(t, "Tint", vals, argb)), 9, true);
        Assert.Contains("Tint changed from blue to green.", changed);
    }

    [Fact]
    public void Barcolor_says_turned_and_not_painted()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            barcolor(bar_index % 2 == 0 ? color.green : color.red, title="Paint")
            """, "indicator(\"Test\", overlay=true)");
        var t = PineSpeechTestKit.Series(p, meta, PineSpeechTestKit.Bars(4), id: "pine-bar");
        t.Components[0].UserSayColourChanges = true;
        var bars = PineSpeechTestKit.Bars(4);
        var vals = new double[] { 1, 2, 3, 4 };
        var argb = Packed(0xFF4CAF50, 0xFFF23645, 0xFFF23645, 0xFF4CAF50);
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = With(t, "Paint", vals, argb);
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(1).ToList(), seed));
        var s1 = With(t, "Paint", vals, argb);
        string? said = scanner.ScanAll(new[] { s1 }, PineSpeechTestKit.State(bars.Take(2).ToList(), s1), 1, true);
        Assert.Contains("Paint turned red.", said);
        var s3 = With(t, "Paint", vals, argb);
        string? said2 = scanner.ScanAll(new[] { s3 }, PineSpeechTestKit.State(bars, s3), 3, true);
        Assert.Contains("Paint turned green.", said2);
    }

    [Fact]
    public void Fill_colour_clause_is_suppressed_when_same_script_crossed_that_close()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            u = plot(100, "Upper", color=color.green)
            l = plot(90, "Lower", color=color.green)
            fill(u, l, color=bar_index == 1 ? color.red : color.blue, title="Band")
            """, "indicator(\"Test\", overlay=true)");
        var template = PineSpeechTestKit.Series(p, meta, PineSpeechTestKit.Bars(4), id: "pine-fillcross");
        var fill = template.Components.First(c => c.PineKind == "fill");
        fill.UserSayColourChanges = true;
        var bars = PineSpeechTestKit.Bars(4);
        bars[0] = new Ohlcv(bars[0].Date, 95, 96, 94, 95, 10);
        bars[1] = new Ohlcv(bars[1].Date, 95, 106, 94, 105, 10);
        bars[2] = new Ohlcv(bars[2].Date, 105, 106, 104, 105, 10);
        bars[3] = new Ohlcv(bars[3].Date, 105, 106, 104, 105, 10);
        var vals = new double[] { 1, 2, 3, 4 };
        uint[] c = { 0xFF2962FF, 0xFFF23645, 0xFF2962FF, 0xFF2962FF }; // changes on bars 1 and 2
        var argb = Packed(c);
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = PineSpeechTestKit.WithData(template, fill.Name, vals, argb);
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(1).ToList(), seed));

        // bar 1: price crosses above Upper (100) AND fill turns red; fill's colour is suppressed.
        var s1 = PineSpeechTestKit.WithData(template, fill.Name, vals, argb);
        string? withCross = scanner.ScanAll(new[] { s1 }, PineSpeechTestKit.State(bars.Take(2).ToList(), s1), 1, true);
        Assert.NotNull(withCross);
        Assert.Contains("crossed above", withCross, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Band turned red", withCross);

        // bar 2: no cross, fill turns blue; its colour now speaks.
        var s2 = PineSpeechTestKit.WithData(template, fill.Name, vals, argb);
        string? withoutCross = scanner.ScanAll(new[] { s2 }, PineSpeechTestKit.State(bars.Take(3).ToList(), s2), 2, true);
        Assert.NotNull(withoutCross);
        Assert.Contains("Band turned blue.", withoutCross);
    }

    [Fact]
    public void Stopped_muted_or_hidden_script_does_not_speak_colour_or_levels()
    {
        var t = Template();
        var bars = PineSpeechTestKit.Bars(4);
        var vals = new double[] { 1, 2, 3, 4 };
        var argb = Packed(0xFF4CAF50, 0xFFF23645, 0xFFF23645, 0xFFF23645);

        foreach (var mode in new[] { "stopped", "muted", "hidden" })
        {
            var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
            var s = With(t, "Momentum", vals, argb);
            if (mode == "stopped") s.Data.ScriptStopped = true;
            if (mode == "muted") s.Config.IsMuted = true;
            if (mode == "hidden") s.Config.IsVisible = false;
            scanner.Seed(s, PineSpeechTestKit.State(bars.Take(1).ToList(), s));
            var next = With(t, "Momentum", vals, argb);
            if (mode == "stopped") next.Data.ScriptStopped = true;
            if (mode == "muted") next.Config.IsMuted = true;
            if (mode == "hidden") next.Config.IsVisible = false;
            string? said = scanner.ScanAll(new[] { next }, PineSpeechTestKit.State(bars.Take(2).ToList(), next), 1, true);
            Assert.Null(said);
        }
    }

    [Fact]
    public void Subpane_hline_cross_uses_line_not_oscillator_context()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Zone", overlay=false)
            plot(close, "Score")
            hline(70, "OB")
            """);
        var bars = PineSpeechTestKit.Bars(31, start: 60, step: 0);
        // Seed below 70, close above 70 by making close = 80 on the closed bar.
        bars[30] = new Ohlcv(bars[30].Date, 60, 85, 59, 80, 10);
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seedBars = bars.Take(30).ToList();
        var seed = PineSpeechTestKit.Series(p, meta, seedBars, id: "pine-zone");
        scanner.Seed(seed, PineSpeechTestKit.State(seedBars, seed));
        var closed = PineSpeechTestKit.Series(p, meta, bars, id: "pine-zone");
        string? said = scanner.ScanAll(new[] { closed }, PineSpeechTestKit.State(bars, closed), 30, true);
        Assert.NotNull(said);
        Assert.Contains("crossed above", said!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ob", said!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("entered overbought", said!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Untitled_hline_is_named_Level_with_its_price()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Levels", overlay=false)
            plot(close, "Score")
            hline(70)
            """);
        var levels = p.GetDefaultLevels(meta.Code);
        Assert.Equal("Level 70", levels[0].Name);
    }

    [Theory]
    [InlineData(0, 0, 100, "Neutral")]
    [InlineData(50, 0, 100, "Neutral")]
    [InlineData(70, 0, 100, "Auto")]
    public void Levels_get_roles_by_value(double value, double low, double high, string role)
    {
        var (p, meta) = PineSpeechTestKit.Load($"""
            indicator("Levels", overlay=false)
            plot(50, "Score")
            hline({low})
            hline({value})
            hline({high})
            """);
        var desc = p.GetDefaultLevels(meta.Code).First(d => Math.Abs(d.Value - value) < 1e-9);
        Assert.Equal(role, desc.Role.ToString());
    }

    [Fact]
    public void Pine_overlay_hline_is_a_named_near_level_but_not_in_subpane()
    {
        var (pOverlay, metaOverlay) = PineSpeechTestKit.Load("""
            indicator("Bands", overlay=true)
            plot(close, "Close")
            hline(112, "Upper band")
            """);
        var bars = PineSpeechTestKit.Bars(3);
        bars[1] = new Ohlcv(bars[1].Date, 110, 112, 109, 111, 10);
        var s = PineSpeechTestKit.Series(pOverlay, metaOverlay, bars, id: "pine-near");
        var state = PineSpeechTestKit.State(bars, s) with { CurrentDataIndex = 1, LastInteractionContext = InteractionContext.Component };
        var candles = MakeCandles(bars);
        var all = state with
        {
            ActiveSeries = ImmutableList.Create(candles, s),
            FocusedSeriesId = candles.Id,
        };
        var spy = new SpySpeechRouter();
        new NavigationFeedbackManager(spy, new SpeechFormatter(), null, Substitute.For<IAlertOrchestrator>()) { IsSpeechEnabled = true }
            .HandleNavigationFeedback(all, isXMove: true, isYMove: false, prefixMessage: "");
        Assert.Contains(spy.SpokenTexts, t => t.Contains("Upper band", StringComparison.OrdinalIgnoreCase));

        var (pSub, metaSub) = PineSpeechTestKit.Load("""
            indicator("Zone", overlay=false)
            plot(close, "Score")
            hline(112, "Upper band")
            """);
        var sub = PineSpeechTestKit.Series(pSub, metaSub, bars, id: "pine-near-sub");
        var allSub = all with { ActiveSeries = ImmutableList.Create(candles, sub) };
        var spy2 = new SpySpeechRouter();
        new NavigationFeedbackManager(spy2, new SpeechFormatter(), null, Substitute.For<IAlertOrchestrator>()) { IsSpeechEnabled = true }
            .HandleNavigationFeedback(allSub, isXMove: true, isYMove: false, prefixMessage: "");
        Assert.DoesNotContain(spy2.SpokenTexts, t => t.Contains("Upper band", StringComparison.OrdinalIgnoreCase));
    }

    private static ChartSeries MakeCandles(IReadOnlyList<Ohlcv> bars)
    {
        var config = new SeriesConfig { Id = "candles", IndicatorCode = "candles", Name = "Price", IsVisible = true };
        var buf = new SeriesDataBuffer { SeriesId = "candles" };
        config.Components.Add(new ComponentConfig { Name = "Body", DisplayName = "Body", IsVisible = true });
        buf.ComponentData["Body"] = bars.Select(_ => 0.0).ToArray();
        return new ChartSeries(config, buf);
    }

    [Fact]
    public void Hidden_or_muted_hline_is_silent_near_the_candles()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Bands", overlay=true)
            plot(close, "Close")
            hline(112, "Upper band")
            """);
        var bars = PineSpeechTestKit.Bars(3);
        bars[1] = new Ohlcv(bars[1].Date, 110, 112, 109, 111, 10);
        foreach (var mode in new[] { "hidden", "muted" })
        {
            var s = PineSpeechTestKit.Series(p, meta, bars, id: "pine-hidden-" + mode);
            if (mode == "hidden") s.Levels[0].IsVisible = false;
            else s.Config.IsMuted = true;
            var candles = MakeCandles(bars);
            var all = PineSpeechTestKit.State(bars, s) with
            {
                CurrentDataIndex = 1,
                LastInteractionContext = InteractionContext.Component,
                ActiveSeries = ImmutableList.Create(candles, s),
                FocusedSeriesId = candles.Id,
            };
            var spy = new SpySpeechRouter();
            new NavigationFeedbackManager(spy, new SpeechFormatter(), null, Substitute.For<IAlertOrchestrator>()) { IsSpeechEnabled = true }
                .HandleNavigationFeedback(all, isXMove: true, isYMove: false, prefixMessage: "");
            Assert.DoesNotContain(spy.SpokenTexts, t => t.Contains("Upper band", StringComparison.OrdinalIgnoreCase));
        }
    }

}
