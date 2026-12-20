using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Analysis;
using AccessibleTrader.Core.Services.Charts;
using AccessibleTrader.Core.Services.Feeds;
using AccessibleTrader.Sdk.Analysis;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;

namespace AccessibleTrader.Tests;

/// <summary>
/// Cody, 2026-12-19: <i>"the bar close issue where the timeframe and symbol is read before each
/// bar close, no need to combine, I just want to hear the timeframe and symbol so I know when I
/// hear it."</i> The focused tab's bar-close sentence used to start "Close ..." with no chart
/// named, so among several tabs closing at the same minute it was the one unnamed sentence.
/// It now starts with the same lead the background tabs do: "BTCUSDT 1h: ".
///
/// <para>
/// Each tab stays a separate sentence; this is a lead on each sentence, not a combined
/// announcement.
/// </para>
/// </summary>
public sealed class FocusedBarCloseLeadTests
{
    private static readonly ChartIdentity Btc1h = new("Spot", "Bitstamp", "BTCUSDT", "1h");
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static List<Ohlcv> HourlyBars(int n) => Enumerable.Range(0, n)
        .Select(i => new Ohlcv(Start.AddHours(i), 100 + i, 101 + i, 99 + i, 100.5 + i, 10))
        .ToList();

    private static WorkspaceState TimeBarState(List<Ohlcv> bars, ChartIdentity identity) => WorkspaceState.Initial with
    {
        Identity = identity,
        Data = new TimeSeriesBuffer<Ohlcv>(bars.ToArray()),
        CurrentDataIndex = bars.Count - 1,
        InitStatus = InitializationStatus.Ready,
        DataStatus = DataStatus.Ready,
        IsSpeechEnabled = true,
        AnnounceNewBars = true,
        DescribeChartPatterns = false,
        DescribeCandlePatterns = false,
        ChartStyle = PriceChartStyle.Candles,
    };

    private sealed class DirectRig
    {
        public MockWorkspaceStore Store { get; } = new();
        public SpyEventBus Bus { get; } = new();
        public List<string> Spoken { get; } = new();

        public DirectRig()
        {
            var speech = new CounterSpeechManager { OnSpeak = t => Spoken.Add(t) };
            var formatter = new SpeechFormatter();
            var router = new SpeechFeedbackRouter(speech, formatter, Store);
            _ = new AccessibilityFeedbackCoordinator(
                Store, new NavigationFeedbackManager(router, formatter), router,
                new AudioFeedbackRouter(new MockNavigationSonifier(), new MockEarconService()),
                formatter, Bus, new MockEarconService(), new SdkCandlePatternAnalyzer(),
                new ChartPatternCache(new ChartPatternDetector(new SwingStructureAnalyzer())),
                new ChartPatternFocus(), new MockAutoNarrationService());
        }
    }

    /// <summary>The real narrator, as DI wires it, with one narrated series so it will narrate
    /// this bar close instead of leaving the coordinator to speak it directly.</summary>
    private sealed class DeferredRig
    {
        public MockWorkspaceStore Store { get; } = new();
        public SpyEventBus Bus { get; } = new();
        public List<string> Spoken { get; } = new();

        public DeferredRig()
        {
            var speech = new CounterSpeechManager { OnSpeak = t => Spoken.Add(t) };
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

        public static ChartSeries NarratedSeries()
        {
            var cfg = new SeriesConfig
            {
                Id = "notes", Name = "Notes", FriendlyName = "Notes", IndicatorCode = "NOTES",
                Pane = "Main", IsAutoNarrated = true, IsVisible = true,
            };
            return new ChartSeries(cfg, new SeriesDataBuffer { SeriesId = "notes" });
        }
    }

    // ── Focused time-bar close, both routes ────────────────────────────────────

    [Fact]
    public void FocusedTimeBarClose_OnTheDirectRoute_StartsWithTheChartLead()
    {
        var bars = HourlyBars(20);
        var rig = new DirectRig();
        rig.Store.EmitState(TimeBarState(bars, Btc1h));
        rig.Spoken.Clear();

        rig.Bus.Publish(new NewBarEvent(bars[^2], bars[^1]));

        string said = Assert.Single(rig.Spoken);
        Assert.StartsWith("BTCUSDT 1h: close ", said);
        Assert.DoesNotContain("BTCUSDT 1h: Close ", said);
    }

    [Fact]
    public void FocusedTimeBarClose_OnTheDeferredRoute_StartsWithTheChartLead()
    {
        var seed = HourlyBars(20);
        var after = HourlyBars(21);
        var rig = new DeferredRig();

        rig.Store.EmitState(TimeBarState(seed, Btc1h) with
        {
            ActiveSeries = ImmutableList.Create(DeferredRig.NarratedSeries()),
        });
        rig.Bus.Publish(new RedrawEvent());
        rig.Spoken.Clear();

        rig.Store.EmitState(TimeBarState(after, Btc1h) with
        {
            ActiveSeries = ImmutableList.Create(DeferredRig.NarratedSeries()),
        });
        rig.Bus.Publish(new NewBarEvent(after[^2], after[^1]));
        Assert.Empty(rig.Spoken);   // handed to the narrator, not spoken directly
        rig.Bus.Publish(new RedrawEvent());

        string said = Assert.Single(rig.Spoken);
        Assert.StartsWith("BTCUSDT 1h: close ", said);
        Assert.DoesNotContain("BTCUSDT 1h: Close ", said);
    }

    // ── Focused brick and point-and-figure close ───────────────────────────────

    private static WorkspaceState RenkoState()
    {
        double[] closes = { 100, 110, 120, 125 };
        var bars = closes.Select((c, i) =>
            new Ohlcv(Start.AddHours(i), c - 1, c + 1, c - 2, c, 100)).ToList();
        var built = BrickChartBuilder.Build(bars, 10, TimeSpan.FromHours(1));
        return WorkspaceState.Initial with
        {
            Identity = Btc1h,
            Data = built.Bricks,
            BrickSpans = built.Spans,
            BrickBoxSize = 10,
            Renko = new RenkoSettings(RenkoBoxMode.Fixed, 10),
            ChartStyle = PriceChartStyle.Renko,
            CurrentDataIndex = built.Bricks.Count - 1,
            InitStatus = InitializationStatus.Ready,
            DataStatus = DataStatus.Ready,
            IsSpeechEnabled = true,
            AnnounceNewBars = true,
        };
    }

    [Fact]
    public void FocusedRenkoBrickClose_StartsWithTheChartLead()
    {
        var state = RenkoState();
        var rig = new DirectRig();
        rig.Store.EmitState(state);
        rig.Spoken.Clear();

        rig.Bus.Publish(new NewBarEvent(state.Data[^2], state.Data[^1]));

        string said = Assert.Single(rig.Spoken);
        Assert.StartsWith("BTCUSDT 1h: new ", said);
    }

    private static readonly double[] PnfSwing = { 100, 100.5, 101.2, 103.7, 102, 100.9, 99.9, 104, 105 };

    private static WorkspaceState PnfState(double[]? closes = null)
    {
        var bars = (closes ?? PnfSwing).Select((c, i) =>
            new Ohlcv(Start.AddHours(i), c, c + 1, c - 1, c, 10)).ToList();
        var settings = new RenkoSettings(PnfMode: RenkoBoxMode.Fixed, PnfSize: 1, PnfReversal: 3);
        Assert.True(BuiltCharts.TryResolveBox(PriceChartStyle.PointAndFigure, bars, settings, out double box, out _));
        var built = BuiltCharts.Build(PriceChartStyle.PointAndFigure, bars, settings, box, TimeSpan.FromHours(1));
        return WorkspaceState.Initial with
        {
            Identity = Btc1h,
            Data = built.Bricks,
            BrickSpans = built.Spans,
            BrickBoxSize = box,
            Renko = settings,
            ChartStyle = PriceChartStyle.PointAndFigure,
            CurrentDataIndex = built.Bricks.Count - 1,
            InitStatus = InitializationStatus.Ready,
            DataStatus = DataStatus.Ready,
            IsSpeechEnabled = true,
            AnnounceNewBars = true,
        };
    }

    [Fact]
    public void FocusedPointAndFigureColumnClose_StartsWithTheChartLead()
    {
        var state = PnfState();
        var rig = new DirectRig();
        rig.Store.EmitState(state);
        rig.Spoken.Clear();

        rig.Bus.Publish(new NewBarEvent(state.Data[^2], state.Data[^1]));

        string said = Assert.Single(rig.Spoken);
        Assert.StartsWith("BTCUSDT 1h: new ", said);
    }

    [Fact]
    public void GrowingPointAndFigureColumn_AlsoStartsWithTheChartLead()
    {
        var at104 = PnfState(PnfSwing[..^1]);
        var at105 = PnfState();
        Assert.Equal((at104.Data[^1].Date, at104.Data[^1].Open), (at105.Data[^1].Date, at105.Data[^1].Open));

        var rig = new DirectRig();
        rig.Store.EmitState(at104);
        rig.Spoken.Clear();
        rig.Bus.Publish(new NewBarEvent(at104.Data[^2], at104.Data[^1]));
        rig.Spoken.Clear();

        rig.Store.EmitState(at105);
        rig.Bus.Publish(new IntraBarUpdateEvent(at105.Data[^1], at104.Data[^1]));

        string said = Assert.Single(rig.Spoken);
        Assert.StartsWith("BTCUSDT 1h: X column, ", said);
    }

    // ── Empty identity keeps the old capitalised shape ─────────────────────────

    [Fact]
    public void EmptyIdentity_StartsTheCloseWithACapitalCAndNoLead()
    {
        var bars = HourlyBars(20);
        var empty = new ChartIdentity("Spot", "Bitstamp", "", "");
        var rig = new DirectRig();
        rig.Store.EmitState(TimeBarState(bars, empty));
        rig.Spoken.Clear();

        rig.Bus.Publish(new NewBarEvent(bars[^2], bars[^1]));

        string said = Assert.Single(rig.Spoken);
        Assert.StartsWith("Close ", said);
        Assert.False(said.StartsWith(":"), $"empty identity left a leading colon: \"{said}\"");
    }

    // ── The lead function itself ───────────────────────────────────────────────

    [Fact]
    public void Lead_BothParts_AreJoinedByOneSpaceThenColonSpace()
    {
        Assert.Equal("BTCUSDT 1h: ", ChartSpeechLead.For(Btc1h));
    }

    [Fact]
    public void Lead_SymbolOnly_LeavesOutTheBlankTimeframe()
    {
        Assert.Equal("BTCUSDT: ", ChartSpeechLead.For(new ChartIdentity("Spot", "Bitstamp", "BTCUSDT", "")));
    }

    [Fact]
    public void Lead_TimeframeOnly_LeavesOutTheBlankSymbol()
    {
        Assert.Equal("1h: ", ChartSpeechLead.For(new ChartIdentity("Spot", "Bitstamp", "", "1h")));
    }

    [Fact]
    public void Lead_BothBlank_IsEmpty()
    {
        Assert.Equal("", ChartSpeechLead.For(new ChartIdentity("Spot", "Bitstamp", "", "")));
    }

    [Fact]
    public void Lead_WhitespaceOnlyParts_AreBlank()
    {
        Assert.Equal("", ChartSpeechLead.For(new ChartIdentity("Spot", "Bitstamp", "   ", "\t")));
        Assert.Equal("BTCUSDT: ", ChartSpeechLead.For(new ChartIdentity("Spot", "Bitstamp", "BTCUSDT", "  ")));
        Assert.Equal("1h: ", ChartSpeechLead.For(new ChartIdentity("Spot", "Bitstamp", "  ", "1h")));
    }

    // ── Focused lead equals background lead ────────────────────────────────────

    [Fact]
    public void TheFocusedLead_EqualsTheBackgroundLead_ForTheSameIdentity()
    {
        var bars = HourlyBars(20);
        var rig = new DirectRig();
        rig.Store.EmitState(TimeBarState(bars, Btc1h));
        rig.Spoken.Clear();
        rig.Bus.Publish(new NewBarEvent(bars[^2], bars[^1]));

        string focused = Assert.Single(rig.Spoken);
        string background = BackgroundBarAnnouncer.BackgroundSentence(Btc1h, bars[^2], bars[^1]);

        string focusedLower = focused.ToLowerInvariant();
        string backgroundLower = background.ToLowerInvariant();
        int focusedCut = focusedLower.IndexOf("close ", StringComparison.Ordinal) + "close ".Length;
        int backgroundCut = backgroundLower.IndexOf("close ", StringComparison.Ordinal) + "close ".Length;
        Assert.StartsWith(backgroundLower[..backgroundCut], focusedLower);
        Assert.Equal(backgroundLower[..backgroundCut], focusedLower[..focusedCut]);
    }
}
