using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 10 part 2: a script's drawings reach speech where a user meets them: arrowing onto a bar with the script
// focused, the detail key, and bar close. All read what was there when the last bar closed.
public class ScriptDrawingsSpeechPathTests
{
    private const string Labels = """
        indicator("Marks", overlay = true)
        if bar_index == 2
            label.new(bar_index, high, "Buy")
        if bar_index == 5
            label.new(bar_index, high, "Forming")
        if bar_index == 0
            box.new(0, 200, 3, 50)
        plot(close, "Close line")
        """;

    // Six bars: 0 to 4 closed, 5 forming. The label on bar 5 exists only in the forming bar's run.
    private static (ChartSeries Series, List<Ohlcv> Bars) Script(string body, int bars = 6)
    {
        var (provider, meta) = PineSpeechTestKit.Load(body);
        var list = PineSpeechTestKit.Bars(bars);
        var series = PineSpeechTestKit.Series(provider, meta, list);
        Assert.True(provider.TryGetDrawings(meta.Code, new Dictionary<string, object>(), out var closed, out var current));
        ScriptDrawingStamp.Set(series.Data, closed, current);
        return (series, list);
    }

    private static string Arrow(ChartSeries series, List<Ohlcv> bars, int index)
    {
        var state = PineSpeechTestKit.State(bars, series) with
        {
            CurrentDataIndex = index,
            LastInteractionContext = InteractionContext.Component,
        };
        return new SpeechFormatter().FormatPointFeedback(state, true, false, series, bars[index], "");
    }

    [Fact]
    public void Arrowing_onto_a_labelled_bar_reads_the_label_after_the_value()
    {
        var (series, bars) = Script(Labels);
        string said = Arrow(series, bars, 2);
        Assert.EndsWith("Label 1, Buy.", said);
        Assert.DoesNotContain("Label", Arrow(series, bars, 3));
    }

    [Fact]
    public void A_label_only_the_forming_bar_made_is_not_read()
    {
        var (series, bars) = Script(Labels);
        Assert.DoesNotContain("Forming", Arrow(series, bars, 5));
    }

    [Fact]
    public void The_detail_key_reads_the_label_and_where_price_sits_against_the_box()
    {
        var (series, bars) = Script(Labels);
        var state = PineSpeechTestKit.State(bars, series) with { CurrentDataIndex = 2 };
        var bus = new SpyEventBus();
        new BarDetailService(bus, null).AnnounceDetails(state);
        string said = bus.Log.OfType<AnnouncementEvent>().Last().Message;
        Assert.Contains("Label 1, Buy", said);
        Assert.Contains($"Box 1, {SpeechPriceFormatter.FormatPrice(50)} to {SpeechPriceFormatter.FormatPrice(200)}, price inside", said);
    }

    [Fact]
    public void Bar_close_reads_a_label_made_on_the_bar_that_closed_once()
    {
        // Four bars: 0 to 2 closed, as they are when bar 2 has just closed.
        var (series, bars) = Script(Labels, 4);
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        scanner.Seed(series, PineSpeechTestKit.State(bars.Take(2).ToList(), series));
        string? said = scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars.Take(3).ToList(), series), 2, true);
        Assert.Contains("Label 1, Buy.", said);
        // The same bar again (a tick, a redraw) does not say it twice; the next bar has no new label.
        Assert.DoesNotContain("Buy", scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars.Take(3).ToList(), series), 2, true) ?? "");
        Assert.DoesNotContain("Buy", scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars.Take(4).ToList(), series), 3, true) ?? "");
    }

    // A label made on bar 2 whose text the forming bar's run rewrites: the closed set says "Buy", the current "Changed".
    private const string Rewritten = """
        indicator("Marks", overlay = true)
        var label lbl = na
        if bar_index == 2
            lbl := label.new(bar_index, high, "Buy")
        if barstate.islast and bar_index > 2
            label.set_text(lbl, "Changed")
        plot(close, "Close line")
        """;

    [Fact]
    public void Bar_close_and_the_detail_key_read_the_label_as_the_bar_closed_not_as_the_forming_bar_changed_it()
    {
        // Four bars: 0 to 2 closed, 3 forming. The forming run rewrote the label; that is painted, not read.
        var (series, bars) = Script(Rewritten, 4);
        Assert.Equal("Changed", ScriptDrawingStamp.Current(series.Data).Labels.Single().Text);

        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        scanner.Seed(series, PineSpeechTestKit.State(bars.Take(2).ToList(), series));
        string said = scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars.Take(3).ToList(), series), 2, true) ?? "";
        Assert.Contains("Label 1, Buy.", said);
        Assert.DoesNotContain("Changed", said);

        var bus = new SpyEventBus();
        new BarDetailService(bus, null).AnnounceDetails(PineSpeechTestKit.State(bars, series) with { CurrentDataIndex = 2 });
        string detail = bus.Log.OfType<AnnouncementEvent>().Last().Message;
        Assert.Contains("Label 1, Buy", detail);
        Assert.DoesNotContain("Changed", detail);
    }

    [Fact]
    public void A_script_labelling_every_bar_is_not_read_at_bar_close_and_says_so_once()
    {
        var (series, bars) = Script("""
            indicator("Every", overlay = true)
            label.new(bar_index, high, str.tostring(bar_index))
            plot(close, "Close line")
            """, 21);
        // Bar 19 has just closed: twenty labels on twenty bars.
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        scanner.Seed(series, PineSpeechTestKit.State(bars.Take(19).ToList(), series));
        string? first = scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars, series), 19, true);
        Assert.Contains("Too many labels to read at each bar close. They are listed in Script drawings, Alt+Y.", first);
        Assert.DoesNotContain("Label 20", first);
        string? next = scanner.ScanAll(new[] { series }, PineSpeechTestKit.State(bars, series), 20, true);
        Assert.DoesNotContain("Too many labels", next ?? "");
    }
}
