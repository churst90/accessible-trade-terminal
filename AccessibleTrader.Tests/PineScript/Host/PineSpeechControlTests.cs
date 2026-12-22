using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Analysis;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Analysis;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using NSubstitute;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

public sealed class PineSpeechControlTests
{
    private static (PineIndicatorProvider P, IndicatorMetadata Meta) ColourScript() =>
        PineSpeechTestKit.Load("""
            plot(close, "Momentum", color=bar_index % 2 == 0 ? color.green : color.red)
            """, "indicator(\"Test\")");

    private static ChartSeries ColourSeries(PineIndicatorProvider p, IndicatorMetadata meta, string id = "pine-ctl")
    {
        var bars = PineSpeechTestKit.Bars(200);
        var s = PineSpeechTestKit.Series(p, meta, bars, id: id);
        s.Components[0].UserSayColourChanges = true;
        return s;
    }

    private static ChartSeries DataAt(ChartSeries template, int seedIndex, int redFrom)
    {
        var n = 200;
        var vals = Enumerable.Range(1, n).Select(i => (double)i).ToArray();
        var argb = Enumerable.Range(0, n)
            .Select(i => (double)(i >= redFrom ? 0xFFF23645u : (i == seedIndex ? 0xFF4CAF50u : 0xFF4CAF50u)))
            .ToArray();
        return PineSpeechTestKit.WithData(template, template.Components[0].Name, vals, argb);
    }

    [Fact]
    public void Component_muted_or_hidden_silences_colour_clause()
    {
        var (p, meta) = ColourScript();
        var bars = PineSpeechTestKit.Bars(4);
        foreach (var mode in new[] { "muted", "hidden" })
        {
            var template = PineSpeechTestKit.Series(p, meta, bars, id: "pine-comp-" + mode);
            template.Components[0].UserSayColourChanges = true;
            var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
            var seed = PineSpeechTestKit.WithData(template, template.Components[0].Name,
                new double[] { 1, 2, 3, 4 }, new double[] { 0xFF4CAF50, 0xFF4CAF50, 0xFF4CAF50, 0xFF4CAF50 });
            if (mode == "muted") seed.Components[0].IsMuted = true;
            else seed.Components[0].IsVisible = false;
            scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(1).ToList(), seed));

            var next = PineSpeechTestKit.WithData(seed, seed.Components[0].Name,
                new double[] { 1, 2, 3, 4 }, new double[] { 0xFF4CAF50, 0xFFF23645, 0xFFF23645, 0xFFF23645 });
            string? said = scanner.ScanAll(new[] { next }, PineSpeechTestKit.State(bars.Take(2).ToList(), next), 1, true);
            Assert.Null(said);
        }
    }

    [Fact]
    public void Stopped_script_says_none_of_its_colour_clause()
    {
        var (p, meta) = ColourScript();
        var bars = PineSpeechTestKit.Bars(4);
        var template = PineSpeechTestKit.Series(p, meta, bars, id: "pine-stop");
        template.Components[0].UserSayColourChanges = true;
        var scanner = new NarrationScanner(new IndicatorContextAnalyzer());
        var seed = PineSpeechTestKit.WithData(template, template.Components[0].Name,
            new double[] { 1, 2, 3, 4 }, new double[] { 0xFF4CAF50, 0xFF4CAF50, 0xFF4CAF50, 0xFF4CAF50 });
        scanner.Seed(seed, PineSpeechTestKit.State(bars.Take(1).ToList(), seed));
        var next = PineSpeechTestKit.WithData(seed, seed.Components[0].Name,
            new double[] { 1, 2, 3, 4 }, new double[] { 0xFF4CAF50, 0xFFF23645, 0xFFF23645, 0xFFF23645 });
        next.Data.ScriptStopped = true;
        string? said = scanner.ScanAll(new[] { next }, PineSpeechTestKit.State(bars.Take(2).ToList(), next), 1, true);
        Assert.Null(said);
    }

    private sealed class NarrationHarness
    {
        public MockWorkspaceStore Store { get; } = new();
        public SpyEventBus Bus { get; } = new();
        public List<string> Spoken { get; } = new();

        public NarrationHarness()
        {
            var speech = new CounterSpeechManager();
            speech.OnSpeak = t => Spoken.Add(t);
            var formatter = new SpeechFormatter();
            var router = new SpeechFeedbackRouter(speech, formatter, Store);
            var narrator = new AutoNarrationService(Store, Bus, router, new IndicatorContextAnalyzer());
            _ = new AccessibilityFeedbackCoordinator(
                Store, new NavigationFeedbackManager(router, formatter), router,
                new AudioFeedbackRouter(new MockNavigationSonifier(), new MockEarconService()),
                formatter, Bus, new MockEarconService(), new SdkCandlePatternAnalyzer(),
                new ChartPatternCache(new ChartPatternDetector(new SwingStructureAnalyzer())),
                new ChartPatternFocus(), narrator);
        }

        public List<string> CloseBar(WorkspaceState after, Ohlcv closed, Ohlcv opened)
        {
            Spoken.Clear();
            Store.EmitState(after);
            Bus.Publish(new NewBarEvent(closed, opened));
            Bus.Publish(new RedrawEvent());
            return Spoken.ToList();
        }
    }

    private static WorkspaceState StateFor(IReadOnlyList<Ohlcv> bars, ChartSeries s,
        bool speech = true, bool events = true, bool announceNewBars = true)
    {
        var st = PineSpeechTestKit.State(bars, s, speechEnabled: speech, eventSpeech: events) with
        {
            AnnounceNewBars = announceNewBars,
            NarrateSignalsOnBarClose = true,
        };
        return st;
    }

    private static List<string> RunColourThroughNarration(bool speech, bool events)
    {
        var (p, meta) = ColourScript();
        var bars = PineSpeechTestKit.Bars(200);
        var template = ColourSeries(p, meta, "pine-f2");
        // bar 98 green (seed), bar 99 red (the second close)
        ChartSeries Build() => DataAt(template, 98, redFrom: 99);
        var h = new NarrationHarness();
        h.Store.EmitState(StateFor(bars.Take(99).ToList(), Build(), speech, events));
        h.Bus.Publish(new RedrawEvent());

        // First close (bar 98, green): colour seed silence.
        h.CloseBar(StateFor(bars.Take(100).ToList(), Build(), speech, events), bars[98], bars[99]);
        // Second close (bar 99, red): the colour clause is news now.
        return h.CloseBar(StateFor(bars.Take(101).ToList(), Build(), speech, events), bars[99], bars[100]);
    }

    [Fact]
    public void F2_silences_colour_clauses_and_shift_F2_does_not_silence_narration_clauses()
    {
        var normal = RunColourThroughNarration(speech: true, events: true);
        Assert.Contains(normal, t => t.Contains("Momentum turned red.", StringComparison.Ordinal));

        var f2 = RunColourThroughNarration(speech: false, events: true);
        Assert.DoesNotContain(f2, t => t.Contains("Momentum turned red.", StringComparison.Ordinal));

        var shiftF2 = RunColourThroughNarration(speech: true, events: false);
        Assert.Contains(shiftF2, t => t.Contains("Momentum turned red.", StringComparison.Ordinal));
    }

    [Fact]
    public void Playback_says_markers_and_never_colours()
    {
        var (p, meta) = PineSpeechTestKit.Load("""
            indicator("Marks", overlay=true)
            plotshape(bar_index == 3, title="Buy", style=shape.triangleup, location=location.belowbar)
            plot(close, "Momentum", color=bar_index % 2 == 0 ? color.green : color.red)
            """);
        var bars = PineSpeechTestKit.Bars(6);
        var series = PineSpeechTestKit.Series(p, meta, bars, id: "pine-play");
        var mark = series.Components.First(c => c.DisplayName == "Buy");
        var vals = Enumerable.Repeat(double.NaN, 6).ToArray();
        vals[3] = 1;
        PineSpeechTestKit.SetComponentData(series, mark.Name, vals);
        var plot = series.Components.First(c => c.DisplayName == "Momentum");
        PineSpeechTestKit.SetComponentData(series, plot.Name, new double[] { 1, 2, 3, 4, 5, 6 });
        PineSpeechTestKit.SetComponentData(series, plot.Name + ComponentCompanions.Argb,
            new double[] { 0xFF4CAF50, 0xFFF23645, 0xFF4CAF50, 0xFFF23645, 0xFF4CAF50, 0xFFF23645 });
        var state = PineSpeechTestKit.State(bars, series) with { CurrentDataIndex = 3 };
        Assert.True(mark.IsVisible && !mark.IsMuted);
        string? said = PlaybackNarration.SignalsForStep(state, 3, null);
        Assert.NotNull(said);
        Assert.Contains("Buy at", said);
        Assert.DoesNotContain("turned", said, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("green", said, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("red", said, StringComparison.OrdinalIgnoreCase);
    }
}
