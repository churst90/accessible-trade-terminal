using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Analysis;
using AccessibleTrader.Sdk.Analysis;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;

namespace AccessibleTrader.Tests;

/// <summary>
/// The new-bar announcement (<c>AnnounceNewBars</c>): "Close X[, candle pattern]. [chart pattern
/// outcome.] New bar: Open Y".
///
/// <para>
/// Two things landed here on 2026-09-03. A CHART pattern whose story ends on the bar that just
/// closed — a neckline closed through, a triangle aged out intact — is spoken as part of the
/// announcement, in the same words the arrow keys use on that bar. And the candle analyser is
/// handed the closed bar's real predecessors: the store commits the appended bar BEFORE it
/// publishes the event, so <c>Data[^2]</c> is the closed bar itself, and the old
/// <c>prev = Data[^2]</c> tested an engulfing pattern against its own bar.
/// </para>
/// </summary>
public sealed class NewBarNarrationTests
{
    private static readonly List<Ohlcv> Bars = Enumerable.Range(0, 100)
        .Select(i => new Ohlcv(new DateTime(2026, 1, 1).AddDays(i), 100 + i, 101 + i, 99 + i, 100.5 + i, 10))
        .ToList();

    private sealed class FixedPatterns : IChartPatternCache
    {
        private readonly IReadOnlyList<ChartPattern> _all;
        public FixedPatterns(params ChartPattern[] all) => _all = all;
        public IReadOnlyList<ChartPattern> For(ChartIdentity identity, IReadOnlyList<Ohlcv>? bars) => _all;
    }

    /// <summary>Records what it was asked and answers "nothing special".</summary>
    private sealed class RecordingAnalyzer : ISdkCandlePatternAnalyzer
    {
        public (Ohlcv Current, Ohlcv? Prev, Ohlcv? Prev2, IReadOnlyList<Ohlcv>? Recent)? Call;
        /// <summary>What it claims to have found. None — "nothing special" — unless a test says otherwise.</summary>
        public CandlePattern Finds = CandlePattern.None;
        public CandleAnalysis Analyze(Ohlcv current, Ohlcv? previous = null, Ohlcv? twoBarsAgo = null, IReadOnlyList<Ohlcv>? recent = null)
        {
            Call = (current, previous, twoBarsAgo, recent);
            return new CandleAnalysis
            {
                Direction = CandleDirection.Bullish, Type = CandleType.Normal, Pattern = Finds,
                PatternBarCount = 1, BodyPercent = 50, UpperWickPercent = 25, LowerWickPercent = 25,
                ChangePercent = 0, IsReversal = false, IsContinuation = false,
            };
        }
    }

    private static (SpyEventBus Bus, List<string> Spoken, RecordingAnalyzer Analyzer) Build(
        bool describePatterns, params ChartPattern[] patterns) =>
        Build(describePatterns, describeCandlePatterns: true, patterns);

    private static (SpyEventBus Bus, List<string> Spoken, RecordingAnalyzer Analyzer) Build(
        bool describePatterns, bool describeCandlePatterns, params ChartPattern[] patterns) =>
        Build(describePatterns, describeCandlePatterns, heikinAshi: false, PriceChartStyle.Candles, patterns);

    private static (SpyEventBus Bus, List<string> Spoken, RecordingAnalyzer Analyzer) Build(
        bool describePatterns, bool describeCandlePatterns, bool heikinAshi, PriceChartStyle style,
        params ChartPattern[] patterns)
    {
        var store = new MockWorkspaceStore();
        var bus = new SpyEventBus();
        var speech = new CounterSpeechManager();
        var spoken = new List<string>();
        speech.OnSpeak = t => spoken.Add(t);
        var formatter = new SpeechFormatter();
        var speechRouter = new SpeechFeedbackRouter(speech, formatter, store);
        var analyzer = new RecordingAnalyzer();

        _ = new AccessibilityFeedbackCoordinator(
            store,
            new NavigationFeedbackManager(speechRouter, formatter),
            speechRouter,
            new AudioFeedbackRouter(new MockNavigationSonifier(), new MockEarconService()),
            formatter,
            bus,
            new MockEarconService(),
            analyzer,
            new FixedPatterns(patterns),
            new ChartPatternFocus(),
            new MockAutoNarrationService());

        // The state AS THE STORE PUBLISHES IT: the new bar already appended, so the closed bar
        // is Data[^2].
        store.EmitState(WorkspaceState.Initial with
        {
            Data = new TimeSeriesBuffer<Ohlcv>(Bars.ToArray()),
            CurrentDataIndex = Bars.Count - 1,
            // The bars are DAILY, and the announcement's stamp follows the chart's timeframe —
            // so the identity has to agree with the data. WorkspaceState.Initial carries
            // ChartIdentity.Empty, whose timeframe is "1h", which made the fixture describe an
            // hourly chart holding daily bars and read the stamp as a time of day.
            Identity = new ChartIdentity("Spot", "Test", "BTC/USD", "1d"),
            AnnounceNewBars = true,
            DescribeChartPatterns = describePatterns,
            DescribeCandlePatterns = describeCandlePatterns,
            IsHeikinAshi = heikinAshi,
            ChartStyle = style,
        });
        return (bus, spoken, analyzer);
    }

    private static ChartPattern ResolvingAt(int bar, ChartPatternState state) => new(
        Kind: ChartPatternKind.DoubleTop,
        State: state,
        StartBarIndex: 40, EndBarIndex: 90, KnownAtIndex: 92,
        TriggerLevel: 150, StartTime: default, EndTime: default,
        CompletedAtIndex: state == ChartPatternState.Completed ? bar : null,
        ExpiresAtIndex: bar,
        BreaksBelow: true, MeasuredTarget: 130);

    /// <summary>A narrator that will speak this close, recording the halves it is handed.</summary>
    private sealed class DeferringNarration : IAutoNarrationService
    {
        public (string First, string? Last)? Deferred;
        public bool WillNarrateBarClose() => true;
        public void DeferBarCloseSentence(string sentence, string? last = null) => Deferred = (sentence, last);
    }

    private static void CloseBar(SpyEventBus bus) =>
        bus.Publish(new NewBarEvent(Bars[^2], Bars[^1]));   // bar 98 closed, bar 99 opened

    /// <summary>
    /// Cody, 2026-10-22: <i>"if ha is on and a bar closes, speak that close, simple as that. if ha
    /// is off, speak the real close."</i> On a Heikin-Ashi chart the close is the Heikin-Ashi
    /// close of the bar that closed and the open the Heikin-Ashi open of the bar that opened —
    /// both differ from the raw ones on these bars (raw close 198.5, open 199).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCloseAndOpenSpoken_AreTheCandlesTheChartDraws(bool heikinAshi)
    {
        var (bus, spoken, _) = Build(describePatterns: false, describeCandlePatterns: false, heikinAshi, PriceChartStyle.Candles);
        CloseBar(bus);

        var drawn = heikinAshi ? Core.Services.ChartMath.CalculateHeikinAshi(Bars) : Bars;
        string close = SpeechPriceFormatter.FormatPrice(drawn[^2].Close);
        string open = SpeechPriceFormatter.FormatPrice(drawn[^1].Open);
        if (heikinAshi)
        {
            // Vacuity: on these bars the two candle types must say different numbers.
            Assert.NotEqual(SpeechPriceFormatter.FormatPrice(Bars[^2].Close), close);
            Assert.NotEqual(SpeechPriceFormatter.FormatPrice(Bars[^1].Open), open);
        }
        // Switching the chart to Heikin-Ashi says "Heikin-Ashi candles" first; the bar close is the other line.
        string said = Assert.Single(spoken, s => s.StartsWith("BTC/USD 1d: close ", StringComparison.Ordinal));
        Assert.StartsWith($"BTC/USD 1d: close {close}{ClosedBarStamp}.", said);
        Assert.EndsWith($"New bar: Open {open}{NewBarStamp}", said);
    }

    /// <summary>
    /// How the announcement names the bar that closed. Daily bars here, so it is the date — the
    /// bar's OWN date, in every zone. This used to be built from FormatLongDate (the local
    /// date of the midnight stamp) because "April 9 2026" failed west of UTC — the test was
    /// agreeing with the defect Cody reported 2026-10-09 ("the daily chart's newest bar reads
    /// October 8" on the 9th). Bar 98 is 1 January 2026 plus 98 days.
    /// Added 2026-09-05: Cody asked for the closing bar's timestamp, which nothing carried.
    /// </summary>
    private const string ClosedBarStamp = " on April 9 2026";

    /// <summary>The bar that opened, on the same clock (Cody, 2026-11-08: "New bar: open [price]
    /// at [timestamp]"): bar 99, the day after.</summary>
    private const string NewBarStamp = " on April 10 2026";

    /// <summary>
    /// Cody, 2026-09-05: <i>"if I'm on a 1 minute chart and hear a new bar… the timestamp of the
    /// candle closing should also be announced."</i> The unit follows the chart: a time of day
    /// intraday, where the date does not change for hours, and a date on a daily chart, where
    /// every bar would otherwise be "00:00".
    /// </summary>
    [Fact]
    public void OnAnIntradayChart_TheClosedBarIsNamedByItsTime()
    {
        var store = new MockWorkspaceStore();
        var bus = new SpyEventBus();
        var speech = new CounterSpeechManager();
        var spoken = new List<string>();
        speech.OnSpeak = t => spoken.Add(t);
        var formatter = new SpeechFormatter();
        var router = new SpeechFeedbackRouter(speech, formatter, store);

        _ = new AccessibilityFeedbackCoordinator(
            store, new NavigationFeedbackManager(router, formatter), router,
            new AudioFeedbackRouter(new MockNavigationSonifier(), new MockEarconService()),
            formatter, bus, new MockEarconService(), new RecordingAnalyzer(),
            new FixedPatterns(), new ChartPatternFocus(), new MockAutoNarrationService());

        var minutes = Enumerable.Range(0, 10)
            .Select(i => new Ohlcv(new DateTime(2026, 9, 5, 14, 0, 0, DateTimeKind.Utc).AddMinutes(i),
                                   100 + i, 101 + i, 99 + i, 100.5 + i, 10))
            .ToList();

        store.EmitState(WorkspaceState.Initial with
        {
            Data = new TimeSeriesBuffer<Ohlcv>(minutes.ToArray()),
            CurrentDataIndex = minutes.Count - 1,
            Identity = new ChartIdentity("Spot", "Test", "BTC/USD", "1m"),
            AnnounceNewBars = true,
            DescribeCandlePatterns = false,
        });

        bus.Publish(new NewBarEvent(minutes[^2], minutes[^1]));

        string said = Assert.Single(spoken);
        Assert.Equal($"BTC/USD 1m: close 108.50 at {SpeechTimeFormatter.FormatTime(minutes[^2].Date)}. "
                   + $"New bar: Open 109.00 at {SpeechTimeFormatter.FormatTime(minutes[^1].Date)}", said);
    }

    [Fact]
    public void TheCandleAnalyserGetsTheClosedBarsRealPredecessors()
    {
        var (bus, _, analyzer) = Build(describePatterns: false);
        CloseBar(bus);

        var call = analyzer.Call!.Value;
        Assert.Equal(Bars[98], call.Current);
        Assert.Equal(Bars[97], call.Prev);         // was Bars[98]: the closed bar as its own predecessor
        Assert.Equal(Bars[96], call.Prev2);
        // The window is BOUNDED now (CandlePatternSpeech.ContextBars) rather than the whole
        // loaded series. It used to be all 99 bars, which cost an O(n) copy on every bar close
        // and on every arrow keypress once the other routes started using the same helper. What
        // the analyser actually reads is three bars plus the trend lookback; the cap is far above
        // both. What matters is unchanged and asserted on the next line: it ends AT the closed bar.
        Assert.Equal(CandlePatternSpeech.ContextBars, call.Recent!.Count);
        Assert.Equal(Bars[98], call.Recent[^1]);
    }

    [Fact]
    public void TheClosedBarsCandlePatternIsNamedWhenDescribeCandlePatternsIsOn()
    {
        var (bus, spoken, analyzer) = Build(describePatterns: false, describeCandlePatterns: true);
        analyzer.Finds = CandlePattern.BullishEngulfing;
        CloseBar(bus);

        Assert.Equal($"BTC/USD 1d: close 198.50{ClosedBarStamp}, Bullish engulfing. New bar: Open 199.00{NewBarStamp}", Assert.Single(spoken));
    }

    /// <summary>
    /// A candle pattern is a shape of candles, so it is named only where candles are drawn
    /// (Cody, 2026-11-21, asking what happens on Renko). The arrow keys already read a line,
    /// area, baseline, high-low or HLC chart without one; the bar close named "Bullish
    /// engulfing" over a line nobody could see engulf anything.
    /// </summary>
    [Theory]
    [InlineData(PriceChartStyle.Line)]
    [InlineData(PriceChartStyle.Area)]
    [InlineData(PriceChartStyle.Baseline)]
    [InlineData(PriceChartStyle.HighLow)]
    [InlineData(PriceChartStyle.HlcArea)]
    [InlineData(PriceChartStyle.Bars)]
    public void OnAChartThatDrawsNoCandles_TheCloseIsSaidWithoutACandlePattern(PriceChartStyle style)
    {
        var (bus, spoken, analyzer) = Build(false, true, heikinAshi: false, style);
        spoken.Clear(); // the chart type's own announcement, from the fixture's switch to it
        analyzer.Finds = CandlePattern.BullishEngulfing;
        CloseBar(bus);

        Assert.Equal($"BTC/USD 1d: close 198.50{ClosedBarStamp}. New bar: Open 199.00{NewBarStamp}", Assert.Single(spoken));
    }

    [Theory]
    [InlineData(PriceChartStyle.HollowCandles)]
    [InlineData(PriceChartStyle.VolumeCandles)]
    public void EveryCandleStyle_StillNamesThePattern(PriceChartStyle style)
    {
        var (bus, spoken, analyzer) = Build(false, true, heikinAshi: false, style);
        spoken.Clear(); // the chart type's own announcement, from the fixture's switch to it
        analyzer.Finds = CandlePattern.BullishEngulfing;
        CloseBar(bus);

        Assert.Contains("Bullish engulfing", Assert.Single(spoken));
    }

    [Fact]
    public void TurningDescribeCandlePatternsOff_DropsTheClauseAndKeepsTheClose()
    {
        // Cody, 2026-09-04: the Narration tab promised "the closing price of each bar as it
        // finishes, with its candle pattern" and there was no switch that could make the second
        // half untrue. The clause is the ONLY thing that goes — the price a user opted in for is
        // still spoken, which is why this asserts the whole sentence rather than a DoesNotContain.
        var (bus, spoken, analyzer) = Build(describePatterns: false, describeCandlePatterns: false);
        analyzer.Finds = CandlePattern.BullishEngulfing;
        CloseBar(bus);

        Assert.Equal($"BTC/USD 1d: close 198.50{ClosedBarStamp}. New bar: Open 199.00{NewBarStamp}", Assert.Single(spoken));
    }

    [Fact]
    public void AChartPatternConfirmedOnTheClosedBarIsSpokenBetweenCloseAndOpen()
    {
        var (bus, spoken, _) = Build(describePatterns: true, ResolvingAt(98, ChartPatternState.Completed));
        CloseBar(bus);

        string said = Assert.Single(spoken);
        Assert.Equal(
            $"BTC/USD 1d: close 198.50{ClosedBarStamp}. Double top confirmed on this close: downward breakout, closed below the neckline at 150.00, measured target 130.00. New bar: Open 199.00{NewBarStamp}",
            said);
    }

    [Fact]
    public void AChartPatternThatAgedOutOnTheClosedBarIsSpokenAsHavingHeld()
    {
        var (bus, spoken, _) = Build(describePatterns: true, ResolvingAt(98, ChartPatternState.Expired));
        CloseBar(bus);

        string said = Assert.Single(spoken);
        Assert.Contains("Double top ends on this close without confirming — the neckline at 150.00 held.", said);
    }

    /// <summary>
    /// When the narrator will speak this bar close, the coordinator hands it the close as the
    /// first half and the new bar's open as the last, so the narration ladder lands between them
    /// (Cody, 2026-11-02: "I should hear the close and the indicator narration ladder. Then the
    /// open of the newest bar"). It used to hand over one sentence ending in the open, and the
    /// ladder was spoken after it.
    /// </summary>
    [Fact]
    public void WhenTheNarratorSpeaksTheClose_TheOpenIsHandedOverToGoLast()
    {
        var store = new MockWorkspaceStore();
        var bus = new SpyEventBus();
        var speech = new CounterSpeechManager();
        var spoken = new List<string>();
        speech.OnSpeak = t => spoken.Add(t);
        var formatter = new SpeechFormatter();
        var router = new SpeechFeedbackRouter(speech, formatter, store);
        var narrator = new DeferringNarration();

        _ = new AccessibilityFeedbackCoordinator(
            store, new NavigationFeedbackManager(router, formatter), router,
            new AudioFeedbackRouter(new MockNavigationSonifier(), new MockEarconService()),
            formatter, bus, new MockEarconService(), new RecordingAnalyzer(),
            new FixedPatterns(ResolvingAt(98, ChartPatternState.Completed)), new ChartPatternFocus(), narrator);
        store.EmitState(WorkspaceState.Initial with
        {
            Data = new TimeSeriesBuffer<Ohlcv>(Bars.ToArray()),
            CurrentDataIndex = Bars.Count - 1,
            Identity = new ChartIdentity("Spot", "Test", "BTC/USD", "1d"),
            AnnounceNewBars = true,
            DescribeChartPatterns = true,
        });

        CloseBar(bus);

        Assert.Empty(spoken);   // the narrator speaks it, once, with its findings
        var (first, last) = narrator.Deferred!.Value;
        Assert.Equal($"BTC/USD 1d: close 198.50{ClosedBarStamp}. Double top confirmed on this close: downward breakout, "
                   + "closed below the neckline at 150.00, measured target 130.00.", first);
        Assert.Equal($"New bar: Open 199.00{NewBarStamp}", last);
    }

    [Fact]
    public void APatternResolvingOnSomeOtherBarSaysNothing()
    {
        var (bus, spoken, _) = Build(describePatterns: true, ResolvingAt(97, ChartPatternState.Completed));
        CloseBar(bus);
        Assert.Equal($"BTC/USD 1d: close 198.50{ClosedBarStamp}. New bar: Open 199.00{NewBarStamp}", Assert.Single(spoken));
    }

    [Fact]
    public void WithPatternDescriptionsOff_TheOutcomeIsNotSpoken()
    {
        var (bus, spoken, _) = Build(describePatterns: false, ResolvingAt(98, ChartPatternState.Completed));
        CloseBar(bus);
        Assert.Equal($"BTC/USD 1d: close 198.50{ClosedBarStamp}. New bar: Open 199.00{NewBarStamp}", Assert.Single(spoken));
    }

    [Fact]
    public void ClosedBarIndex_FindsTheBarByDate_AndFallsBackToTheLastBar()
    {
        Assert.Equal(98, AccessibilityFeedbackCoordinator.ClosedBarIndex(Bars, Bars[98]));
        Assert.Equal(99, AccessibilityFeedbackCoordinator.ClosedBarIndex(Bars, Bars[99]));
        // A publisher that fires before appending: the last bar is the closed one.
        var stranger = new Ohlcv(new DateTime(2030, 1, 1), 1, 1, 1, 1, 1);
        Assert.Equal(99, AccessibilityFeedbackCoordinator.ClosedBarIndex(Bars, stranger));
        Assert.Equal(-1, AccessibilityFeedbackCoordinator.ClosedBarIndex(null, stranger));
    }
}
