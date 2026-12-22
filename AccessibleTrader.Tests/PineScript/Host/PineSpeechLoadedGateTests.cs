using System.Text.Json;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

/// <summary>
/// The colour gate, continuous dots and the marker density gate are measured on the chart's own
/// loaded bars, not on the 64-bar probe the provider ran at import, and the user's "say colour
/// changes" choice is kept with the workspace.
/// </summary>
public sealed class PineSpeechLoadedGateTests
{
    private const uint Aqua = 0xFF00BCD4, Red = 0xFFF23645;

    private static double[] Packed(params uint[] c) => c.Select(x => (double)x).ToArray();

    private static (PineIndicatorProvider, IndicatorMetadata) AlternatingOnTheProbe()
        => PineSpeechTestKit.Load("""
            plot(close, "Momentum", color=bar_index % 2 == 0 ? color.aqua : color.red)
            """, "indicator(\"Test\", overlay=true)");

    private static string? CloseLastBar(ChartSeries template, double[] argb, int bars)
    {
        var all = PineSpeechTestKit.Bars(bars);
        var vals = Enumerable.Range(1, bars).Select(i => (double)i).ToArray();
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = PineSpeechTestKit.WithData(template, "Momentum", vals, argb);
        scanner.Seed(seed, PineSpeechTestKit.State(all.Take(bars - 1).ToList(), seed));
        var s = PineSpeechTestKit.WithData(template, "Momentum", vals, argb);
        return scanner.ScanAll(new[] { s }, PineSpeechTestKit.State(all, s), bars - 1, true);
    }

    [Fact]
    public void A_colour_gate_off_on_the_probe_is_on_for_a_chart_whose_bars_change_rarely()
    {
        var (p, m) = AlternatingOnTheProbe();
        var t = PineSpeechTestKit.Series(p, m, PineSpeechTestKit.Bars(4), id: "pine-loaded");
        Assert.False(t.Components[0].SayColourChanges); // the probe flipped every bar

        // This chart: nine aqua bars then red. Two names, one change in ten: the gate is on.
        var argb = Packed(Aqua, Aqua, Aqua, Aqua, Aqua, Aqua, Aqua, Aqua, Aqua, Red);
        var s = PineSpeechTestKit.WithData(t, "Momentum", Enumerable.Range(1, 10).Select(i => (double)i).ToArray(), argb);
        Assert.True(PineSpeech.SaysColourChanges(s, s.Components[0]));
        string? said = CloseLastBar(t, argb, 10);
        Assert.NotNull(said);
        Assert.Contains("Momentum turned red.", said);
    }

    [Fact]
    public void A_colour_gate_on_on_the_probe_is_off_for_a_chart_whose_bars_flip_every_bar()
    {
        var (p, m) = PineSpeechTestKit.Load("""
            plot(close, "Momentum", color=bar_index < 40 ? color.aqua : color.red)
            """, "indicator(\"Test\", overlay=true)");
        var t = PineSpeechTestKit.Series(p, m, PineSpeechTestKit.Bars(4), id: "pine-loaded");
        Assert.True(t.Components[0].SayColourChanges); // one change on the probe

        var argb = Packed(Aqua, Red, Aqua, Red, Aqua, Red, Aqua, Red, Aqua, Red);
        Assert.DoesNotContain("turned", CloseLastBar(t, argb, 10) ?? "");
    }

    [Fact]
    public void The_users_choice_beats_the_gate_on_the_loaded_bars()
    {
        var (p, m) = AlternatingOnTheProbe();
        var t = PineSpeechTestKit.Series(p, m, PineSpeechTestKit.Bars(4), id: "pine-loaded");
        t.Components[0].UserSayColourChanges = false;
        var argb = Packed(Aqua, Aqua, Aqua, Aqua, Aqua, Aqua, Aqua, Aqua, Aqua, Red);
        Assert.DoesNotContain("turned", CloseLastBar(t, argb, 10) ?? "");
    }

    [Fact]
    public void A_background_tint_is_gated_on_its_colours_alone()
    {
        // bgcolor has no value of its own (NaN on every bar). Gating on value and colour counted
        // no drawn bars, so the gate was always on, however often the tint flipped.
        var (p, m) = PineSpeechTestKit.Load("""
            bgcolor(close > open ? color.green : na, title="Tint")
            """, "indicator(\"Test\", overlay=true)");
        var s = PineSpeechTestKit.Series(p, m, PineSpeechTestKit.Bars(4), id: "pine-bg");
        var comp = s.Components[0];
        var flips = Packed(Aqua, Red, Aqua, Red, Aqua, Red, Aqua, Red);
        PineSpeechTestKit.SetComponentData(s, comp.Name, Enumerable.Repeat(double.NaN, 8).ToArray());
        PineSpeechTestKit.SetComponentData(s, comp.Name + ComponentCompanions.Argb, flips);
        var gate = PineSpeech.LoadedColourGate(s, comp);
        Assert.NotNull(gate);
        Assert.Equal(88, gate!.ChangePct); // 7 changes over 8 drawn bars
        Assert.False(PineSpeech.SaysColourChanges(s, comp));
    }

    [Fact]
    public void Say_colour_changes_choice_survives_a_save_and_a_restore()
    {
        var (_, m) = AlternatingOnTheProbe();
        var saved = new ComponentConfig { Name = m.Components[0].Name, IsVisible = true, UserSayColourChanges = true };
        var json = JsonSerializer.Serialize(saved);
        var back = JsonSerializer.Deserialize<ComponentConfig>(json)!;
        Assert.True(back.UserSayColourChanges);
        Assert.True(back.Clone().UserSayColourChanges);

        var factory = new IndicatorModelFactory(PineSpeechTestKit.Styling(), new MockIndicatorPreferencesService());
        var restored = factory.CreateSeriesFromMetadata(m, m.Name, m.DefaultPane,
            new List<(string Name, string Value)>(), new List<ComponentConfig> { back }, "pine-restore");
        Assert.True(restored.Components[0].UserSayColourChanges);
    }

    [Fact]
    public void Dense_marker_is_drawn_and_unmuted_but_not_narrated_until_picked_with_N()
    {
        var (p, m) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(close > open, title="Busy", style=shape.circle, location=location.abovebar)
            """);
        var bars = PineSpeechTestKit.Bars(8);
        var series = PineSpeechTestKit.Series(p, m, bars, id: "pine-dense");
        var busy = series.Components[0];
        Assert.False(busy.IsMuted);
        var fires = Enumerable.Repeat(1.0, 8).ToArray();
        PineSpeechTestKit.SetComponentData(series, busy.Name, fires);
        Assert.True(PineSpeech.IsQuietByDensity(series, busy));
        Assert.Contains("Fires on 100% of bars", PineSpeech.LoadedSpeechNote(series, busy));

        var seed = PineSpeechTestKit.Series(p, m, bars.Take(7).ToList(), id: "pine-dense");
        PineSpeechTestKit.SetComponentData(seed, busy.Name, Enumerable.Repeat(1.0, 7).ToArray());
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(7).ToList(), seed));
        Assert.DoesNotContain("Busy", scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars, series), 7, true) ?? "");

        // Picked with N: narrated.
        busy.IsAutoNarrated = true;
        Assert.False(PineSpeech.IsQuietByDensity(series, busy));
        var scanner2 = new NarrationScanner(new IndicatorContextAnalyzer());
        scanner2.Seed(seed, PineSpeechTestKit.State(bars.Take(7).ToList(), seed));
        Assert.Contains("Busy", scanner2.ScanAll(new[] { series }, PineSpeechTestKit.State(bars, series), 7, true) ?? "");
    }

    [Fact]
    public void Circles_plot_is_a_dotted_line_when_this_charts_bars_fill_it()
    {
        var (p, m) = PineSpeechTestKit.Load("""
            indicator("Dots", overlay=true)
            plot(bar_index % 8 == 0 ? close : na, "Dots", style=plot.style_circles, color=color.red)
            """);
        var s = PineSpeechTestKit.Series(p, m, PineSpeechTestKit.Bars(4), id: "pine-dots");
        var comp = s.Components[0];
        Assert.False(comp.PineIsContinuous); // sparse on the probe
        PineSpeechTestKit.SetComponentData(s, comp.Name, Enumerable.Range(1, 10).Select(i => (double)i).ToArray());
        Assert.True(PineSpeech.IsContinuous(s, comp));
        Assert.False(PineSpeech.IsPineMarkerKind(s, comp));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Before_bars_load_the_provider_defaults_answer(bool fromProvider)
    {
        // No values and no colour companion yet: the provider's guesses from its probe answer,
        // because there are no loaded bars to measure. DeclaredKnobObservabilityTests exempts
        // both knobs on the strength of this.
        var series = new ChartSeries(new SeriesConfig { Id = "pine-empty", IndicatorCode = PineIndicatorProvider.CodePrefix + "x" },
            new SeriesDataBuffer { SeriesId = "pine-empty" });
        var dots = new ComponentConfig
        {
            Name = "dots", PineKind = "plot", DisplayType = ComponentDisplayType.Dot,
            PineIsContinuous = fromProvider, SayColourChanges = fromProvider,
        };
        series.Config.Components.Add(dots);
        Assert.Equal(fromProvider, PineSpeech.IsContinuous(series, dots));
        Assert.Equal(fromProvider, PineSpeech.SaysColourChanges(series, dots));
    }
}
