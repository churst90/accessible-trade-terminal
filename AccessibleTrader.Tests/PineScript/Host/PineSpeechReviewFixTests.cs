using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

/// <summary>Fixes from the phase 5 code and accessibility reviews (2026-12-22).</summary>
public sealed class PineSpeechReviewFixTests
{
    private const uint Aqua = 0xFF00BCD4, Red = 0xFFF23645;

    private static WorkspaceState Focused(IReadOnlyList<Ohlcv> bars, ChartSeries series, int componentIndex,
        int index, bool describeLooks = false)
        => PineSpeechTestKit.State(bars, series, describeLooks: describeLooks) with
        {
            FocusedSeriesId = series.Id,
            FocusedComponentIndex = componentIndex,
            LastInteractionContext = InteractionContext.Component,
            SpeechOrder = "Full",
            SpeakTimestamps = false,
            CurrentDataIndex = index,
        };

    private static string Arrive(ChartSeries series, IReadOnlyList<Ohlcv> bars, int componentIndex, int index,
        bool describeLooks = false)
        => new SpeechFormatter().FormatPointFeedback(Focused(bars, series, componentIndex, index, describeLooks),
            false, true, series, bars[index], "");

    [Fact]
    public void A_fill_between_unnamed_plots_has_no_doubled_space()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Band", overlay=true)
            u = plot(105, color=color.green)
            l = plot(100, color=color.green)
            fill(u, l, color=color.red, title="Band")
            """);
        var bars = PineSpeechTestKit.Bars(3);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-fill-blank");
        var fill = series.Components.First(c => c.PineKind == "fill");
        fill.PineFillUpperName = "";
        fill.PineFillLowerName = "";
        foreach (var c in series.Components.Where(c => c.PineKind == "plot")) c.DisplayName = "";
        string said = Arrive(series, bars, series.Components.IndexOf(fill), 1);
        Assert.Contains("Band: between 105.00 and 100.00, red.", said);
        Assert.DoesNotContain("  ", said);
    }

    [Fact]
    public void A_background_tint_read_while_arrowing_ends_with_a_full_stop()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            bgcolor(color.green, title="Tint")
            """, "indicator(\"Test\", overlay=true)");
        var bars = PineSpeechTestKit.Bars(3);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-tint-stop");
        Assert.Contains("Tint: green.", Arrive(series, bars, 0, 1));
    }

    [Fact]
    public void A_Pine_marker_says_what_it_looks_like_when_looks_are_on()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(true, title="Buy", style=shape.triangleup, location=location.belowbar, color=color.green)
            """);
        var bars = PineSpeechTestKit.Bars(3);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-look");
        string on = Arrive(series, bars, 0, 1, describeLooks: true);
        Assert.Contains("up triangle below the candle.", on);
        string off = Arrive(series, bars, 0, 1, describeLooks: false);
        Assert.DoesNotContain("below the candle", off);
    }

    private static ChartSeries Template()
    {
        var (p, m) = PineSpeechTestKit.Load("""
            plot(close, "Momentum", color=bar_index % 2 == 0 ? color.aqua : color.red)
            """, "indicator(\"Test\", overlay=true)");
        var t = PineSpeechTestKit.Series(p, m, PineSpeechTestKit.Bars(4), id: "pine-review");
        t.Components[0].UserSayColourChanges = true;
        return t;
    }

    [Fact]
    public void A_plot_first_drawn_after_a_blank_seed_bar_is_starting_not_turning()
    {
        var t = Template();
        var bars = PineSpeechTestKit.Bars(4);
        var vals = new[] { double.NaN, 2, 3, 4 };
        var argb = new double[] { double.NaN, Red, Red, Aqua };
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = PineSpeechTestKit.WithData(t, "Momentum", vals, argb);
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(1).ToList(), seed));

        var s = PineSpeechTestKit.WithData(t, "Momentum", vals, argb);
        Assert.DoesNotContain("turned", scanner.ScanAll(new[] { s }, PineSpeechTestKit.State(bars.Take(2).ToList(), s), 1, true) ?? "");
        Assert.DoesNotContain("turned", scanner.ScanAll(new[] { s }, PineSpeechTestKit.State(bars.Take(3).ToList(), s), 2, true) ?? "");
        Assert.Contains("Momentum turned aqua.", scanner.ScanAll(new[] { s }, PineSpeechTestKit.State(bars, s), 3, true) ?? "");
    }

    [Fact]
    public void A_close_scanned_twice_counts_once_toward_the_brake()
    {
        var t = Template();
        var bars = PineSpeechTestKit.Bars(5);
        var vals = new double[] { 1, 2, 3, 4, 5 };
        var argb = new double[] { Aqua, Red, Aqua, Red, Red };
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = PineSpeechTestKit.WithData(t, "Momentum", vals, argb);
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(1).ToList(), seed));
        var s = PineSpeechTestKit.WithData(t, "Momentum", vals, argb);
        string? Scan(int i) => scanner.ScanAll(new[] { s }, PineSpeechTestKit.State(bars.Take(i + 1).ToList(), s), i, true);

        Assert.Contains("turned red", Scan(1) ?? "");
        Scan(1); // the same close again (a settle): no new change, and must not reset the count
        Assert.Contains("turned aqua", Scan(2) ?? "");
        Assert.Contains("colour is changing every bar", Scan(3) ?? "");
    }

    [Fact]
    public void A_tint_changing_every_close_is_said_once_then_held()
    {
        var (p, m) = PineSpeechTestKit.Load("""
            bgcolor(bar_index % 2 == 0 ? color.aqua : color.red, title="Tint")
            """, "indicator(\"Test\", overlay=true)");
        var t = PineSpeechTestKit.Series(p, m, PineSpeechTestKit.Bars(4), id: "pine-tint-brake");
        var tint = t.Components.Single(c => c.PineKind == "bgcolor");
        tint.UserSayColourChanges = true;
        var bars = PineSpeechTestKit.Bars(9);
        var vals = new double[9];
        var argb = new double[] { Aqua, Red, Aqua, Red, Aqua, Aqua, Aqua, Aqua, Red };
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = PineSpeechTestKit.WithData(t, tint.Name, vals, argb);
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(1).ToList(), seed));
        var s = PineSpeechTestKit.WithData(t, tint.Name, vals, argb);
        string Scan(int i) => scanner.ScanAll(new[] { s }, PineSpeechTestKit.State(bars.Take(i + 1).ToList(), s), i, true) ?? "";

        Assert.Contains("Tint changed from aqua to red.", Scan(1));
        Assert.Contains("Tint changed from red to aqua.", Scan(2));
        Assert.Contains("Tint is changing every bar, not announcing it.", Scan(3));
        Assert.DoesNotContain("Tint", Scan(4));
        for (int i = 5; i <= 7; i++) Assert.DoesNotContain("Tint", Scan(i)); // three still closes release it
        Assert.Contains("Tint changed from aqua to red.", Scan(8));
    }

    [Fact]
    public void Detail_key_reads_a_plot_in_its_script_format_with_its_colour()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            plot(close, "Share", color=bar_index % 2 == 0 ? color.aqua : color.red, format=format.percent, precision=2)
            plot(close, color=color.aqua)
            """, "indicator(\"Test\")");
        var bars = PineSpeechTestKit.Bars(3);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-detail-format");
        var share = series.Components[0];
        PineSpeechTestKit.SetComponentData(series, share.Name, new[] { 12.3456, 12.5, 12.75 });
        PineSpeechTestKit.SetComponentData(series, share.Name + ComponentCompanions.Argb, new double[] { Aqua, Red, Aqua });
        var untitled = series.Components[1];
        PineSpeechTestKit.SetComponentData(series, untitled.Name, new[] { 1.0, 2.0, 3.0 });
        PineSpeechTestKit.SetComponentData(series, untitled.Name + ComponentCompanions.Argb, new double[] { Aqua, Aqua, Aqua });

        string share0 = PineSpeech.DetailReading(series, share, 0, labelled: true);
        Assert.Equal("Share 12.35 percent in aqua", share0);
        Assert.Equal("Share 12.50 percent in red", PineSpeech.DetailReading(series, share, 1, labelled: true));
        string plain = PineSpeech.DetailReading(series, untitled, 0, labelled: false);
        Assert.Matches(@"^1\.00, from line \d+$", plain); // one colour only: no colour word
    }

    [Theory]
    [InlineData("✓ Buy", "check mark Buy")]
    [InlineData("✘ Sell", "heavy ballot x Sell")]
    [InlineData("△", "white up triangle")]
    [InlineData("▽", "white down triangle")]
    [InlineData("➤ go", "right arrowhead go")]
    [InlineData("\U0001F1FA\U0001F1F8 open", "flag US open")]
    public void Common_marker_symbols_have_their_own_names(string text, string expected)
        => Assert.Equal(expected, PineSpeech.TextForSpeech(text, sayEmojiNames: true));

    [Fact]
    public void A_flag_is_dropped_whole_when_emoji_names_are_off()
        => Assert.Equal("open", PineSpeech.TextForSpeech("\U0001F1FA\U0001F1F8 open", sayEmojiNames: false));
}
