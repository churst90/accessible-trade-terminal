using System.Diagnostics;
using System.Reflection;
using System.Text;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Tier 2 coverage for <see cref="ConditionEvaluator"/>'s multi-timeframe path.
    /// Targets two invariants:
    ///
    /// 1) <c>HtfLastClosedIndexExclusive</c> (private static binary search) must return how many
    ///    HTF bars had ENDED by the main-TF bar's open — `bars[0..result]` is the slice of
    ///    already-closed HTF bars. Until 2026-10-18 it counted bars that had merely OPENED before
    ///    the main bar (a look-ahead; see the weekly and monthly tests below). Tested via
    ///    reflection to pin edge cases (empty / before-all / after-all / perfect alignment).
    ///
    /// 2) The per-(leafId, timeframe) warning dedup initialised 2026-04-23 (Week 4) replaces
    ///    a process-wide static bool. Each distinct missing-HTF leaf must surface its
    ///    degradation at least once per ConditionEvaluator instance, while a single chatty
    ///    leaf is rate-limited to one log line. Tested via a TraceListener that captures
    ///    Debug.WriteLine output during two Evaluate calls on the same missing HTF leaf.
    /// </summary>
    public class ConditionEvaluatorHtfTests
    {
        // ── Reflection access to the private static binary-search helper ─────

        private static int InvokeHtfLastClosedIndexExclusive(IReadOnlyList<Ohlcv> htfBars, DateTime mainBarDate, string htfTimeframe = "1d")
        {
            var method = typeof(ConditionEvaluator).GetMethod(
                "HtfLastClosedIndexExclusive",
                BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new MissingMethodException("HtfLastClosedIndexExclusive not found.");
            return (int)method.Invoke(null, new object?[] { htfBars, htfTimeframe, mainBarDate })!;
        }

        // ── Binary-search edge cases ──────────────────────────────────────────

        [Fact]
        public void HtfLastClosedIndex_EmptyHtf_ReturnsZero()
        {
            var bars = new List<Ohlcv>();
            int idx = InvokeHtfLastClosedIndexExclusive(bars, new DateTime(2026, 04, 23));
            Assert.Equal(0, idx);
        }

        [Fact]
        public void HtfLastClosedIndex_MainBarBeforeAllHtf_ReturnsZero()
        {
            var bars = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 04, 20), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 21), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 22), 1, 1, 1, 1, 0),
            };
            int idx = InvokeHtfLastClosedIndexExclusive(bars, new DateTime(2026, 04, 19));
            Assert.Equal(0, idx);
        }

        [Fact]
        public void HtfLastClosedIndex_MainBarAfterAllHtf_ReturnsCount()
        {
            var bars = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 04, 20), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 21), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 22), 1, 1, 1, 1, 0),
            };
            int idx = InvokeHtfLastClosedIndexExclusive(bars, new DateTime(2026, 04, 30));
            Assert.Equal(3, idx);
        }

        [Fact]
        public void HtfLastClosedIndex_PerfectAlignment_ExcludesEqualDateBar()
        {
            // An HTF bar whose open-time equals the main-TF bar's time has not yet closed and
            // must not be visible to the strategy; the one before it ended exactly then and is.
            // So when mainBarDate == bars[2].Date the result is 2 — bar0 and bar1.
            var bars = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 04, 20), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 21), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 22), 1, 1, 1, 1, 0),
            };
            int idx = InvokeHtfLastClosedIndexExclusive(bars, new DateTime(2026, 04, 22));
            Assert.Equal(2, idx);
        }

        [Fact]
        public void HtfLastClosedIndex_MainBarInsideAnHtfBar_ExcludesTheBarStillForming()
        {
            var bars = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 04, 20, 00, 00, 00), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 21, 00, 00, 00), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 22, 00, 00, 00), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 23, 00, 00, 00), 1, 1, 1, 1, 0),
            };
            // Main bar at 04/21 12:00 sits INSIDE the daily bar that opened 04/21 00:00 and ends
            // 04/22 00:00. That bar is still forming, so only bar0 has closed. This test pinned 2
            // until 2026-10-18 — the look-ahead itself: the forming bar counted as closed.
            int idx = InvokeHtfLastClosedIndexExclusive(bars, new DateTime(2026, 04, 21, 12, 00, 00));
            Assert.Equal(1, idx);
        }

        // ── Behavioural coverage: HTF routing + warning dedup ─────────────────

        [Fact]
        public void Evaluate_HtfLeafWithNoCachedData_ReturnsFalseAndSetsLastDegradation()
        {
            var catalog = new StubCatalog();
            var mtf = new StubMtf();  // no cached bars, no cached indicator
            var eval = new ConditionEvaluator(catalog, mtf, levels: null);

            var leaf = new ConditionLeaf(
                Id: "leafA",
                SignalDescriptorId: "TEST.Value",
                Operator: LeafOperator.GreaterThan,
                Value: 0,
                Timeframe: "1h");
            var result = eval.Evaluate(leaf, NewHistory(new[] { 1.0, 2.0, 3.0 }), StubState());

            Assert.False(result.OverallTrue);
            Assert.NotNull(eval.LastDegradation);
            // Spoken to the user by the alerts path, so it names the signal and the timeframe —
            // not the leaf's GUID, which it read aloud until 2026-10.
            Assert.Contains("Test Value", eval.LastDegradation!);
            Assert.Contains("1h", eval.LastDegradation!);
            Assert.DoesNotContain("leafA", eval.LastDegradation!);
        }

        // ── No timeframe service (Strategy Lab) ───────────────────────────────
        // Until 2026-12-24 a leaf on another timeframe read the CHART's series when no service was
        // given, so "1d close above 2.5" on a 5m chart tested the 5m close (STRATEGY_DESIGN
        // decision 9). These pin the fix: false and said why, as the crossed-line path already was.

        [Fact]
        public void Evaluate_HigherTimeframeLeafWithNoTimeframeService_IsFalseAndSaysWhy()
        {
            var eval = new ConditionEvaluator(new StubCatalog(), mtf: null, levels: null);
            var leaf = new ConditionLeaf("leafD", "CANDLES.body", LeafOperator.GreaterThan, Value: 2.5, Timeframe: "1d");

            // The 5m close is 3, above 2.5: reading the chart's series would make this true.
            var result = eval.Evaluate(leaf, NewHistory(new[] { 1.0, 2.0, 3.0 }), StubState());

            Assert.False(result.OverallTrue, "a 1d leaf with no timeframe service read the 5m chart instead");
            Assert.NotNull(eval.LastDegradation);
            Assert.Contains("1d", eval.LastDegradation!);
            Assert.Contains("Candles", eval.LastDegradation!);
        }

        [Fact]
        public void Evaluate_LeafOnTheChartsOwnTimeframeWithNoTimeframeService_ReadsTheChart()
        {
            var eval = new ConditionEvaluator(new StubCatalog(), mtf: null, levels: null);
            var leaf = new ConditionLeaf("leaf5", "CANDLES.body", LeafOperator.GreaterThan, Value: 2.5, Timeframe: "5m");

            var result = eval.Evaluate(leaf, NewHistory(new[] { 1.0, 2.0, 3.0 }), StubState());

            Assert.True(result.OverallTrue, $"a 5m leaf on a 5m chart was refused: {eval.LastDegradation}");
            Assert.Null(eval.LastDegradation);
        }

        /// <summary>
        /// Why the fix moved no Strategy Lab number: no catalogue spec names a timeframe in its
        /// tree, and the Lab runs catalogue specs only. A spec added with one would be false in
        /// every Lab run (the Lab has no timeframe service), so this says so before anyone reads
        /// a Lab result for it.
        /// </summary>
        [Fact]
        public void No_lab_catalogue_spec_names_a_timeframe_in_its_conditions()
        {
            static IEnumerable<ConditionLeaf> Leaves(ConditionNode n) => n switch
            {
                ConditionLeaf l => new[] { l },
                ConditionGroup g => g.Children.SelectMany(Leaves),
                _ => Array.Empty<ConditionLeaf>(),
            };

            var specs = AccessibleTrader.StrategyLab.Catalogue.StrategyCatalogue.AllSpecs().ToList();
            Assert.NotEmpty(specs);
            var named = specs
                .SelectMany(s => Leaves(s.Conditions)
                    .Where(l => !string.IsNullOrEmpty(l.Timeframe) || !string.IsNullOrEmpty(l.SecondTimeframe))
                    .Select(l => $"{s.Id}: {l.SignalDescriptorId} on {l.Timeframe ?? l.SecondTimeframe}"))
                .ToList();

            Assert.True(named.Count == 0,
                "The Strategy Lab has no timeframe service, so these leaves are false in every Lab run:\n" + string.Join("\n", named));
        }

        [Fact]
        public void Evaluate_HtfLeafMissingDataTwice_DebugWritesOnlyOncePerLeaf()
        {
            // Per-(leafId,timeframe) dedup: the same evaluator calling Evaluate twice with the
            // same missing-HTF leaf must log exactly one line. A second distinct leaf logs a
            // second line. Uses Trace.Listeners since Debug.WriteLine routes through it.
            var catalog = new StubCatalog();
            var mtf = new StubMtf();
            var eval = new ConditionEvaluator(catalog, mtf, levels: null);

            var leafA = new ConditionLeaf("leafA", "TEST.Value", LeafOperator.GreaterThan, 0, Timeframe: "1h");
            var leafB = new ConditionLeaf("leafB", "TEST.Value", LeafOperator.GreaterThan, 0, Timeframe: "4h");

            var capture = new CapturingListener();
            Trace.Listeners.Add(capture);
            try
            {
                eval.Evaluate(leafA, NewHistory(new[] { 1.0 }), StubState());
                eval.Evaluate(leafA, NewHistory(new[] { 1.0 }), StubState());
                eval.Evaluate(leafB, NewHistory(new[] { 1.0 }), StubState());
            }
            finally
            {
                Trace.Listeners.Remove(capture);
            }

            int linesForA = capture.Lines.Count(l => l.Contains("leafA") && l.Contains("1h"));
            int linesForB = capture.Lines.Count(l => l.Contains("leafB") && l.Contains("4h"));
#if DEBUG
            // One deduped Debug.WriteLine per (leaf, timeframe).
            Assert.Equal(1, linesForA);
            Assert.Equal(1, linesForB);
#else
            // Debug.WriteLine compiles out entirely in Release (CI runs Release —
            // this mismatch kept the CI suite red from 1.4.0 through 1.6.0).
            Assert.Equal(0, linesForA);
            Assert.Equal(0, linesForB);
#endif

            // LastDegradation is overwritten each Evaluate — the most recent call wins.
            Assert.NotNull(eval.LastDegradation);
            Assert.Contains("4h", eval.LastDegradation!);
        }

        [Fact]
        public void Evaluate_HtfPriceLeaf_MainBarAfterAllHtf_UsesLastHtfClose()
        {
            // Price leaf, no indicator cache, HTF bars with close = 500. Main-TF bar is after
            // all HTF bars, so endExclusive = htfBars.Count and the evaluator reads close=500.
            // Leaf: close > 100 → true. The leaf is CANDLES.body — the close. Until 2026-10 it
            // was TEST.Value, an indicator, and passed only because an uncomputed indicator
            // fell through to the close (ConditionTreeLineCrossTests pins that it no longer does).
            var catalog = new StubCatalog();
            var mtf = new StubMtf();
            mtf.CachedBars[("binance", "BTC/USDT", "1d")] = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 04, 20), 100, 100, 100, 100, 0),
                new Ohlcv(new DateTime(2026, 04, 21), 200, 200, 200, 200, 0),
                new Ohlcv(new DateTime(2026, 04, 22), 500, 500, 500, 500, 0),
            };

            var eval = new ConditionEvaluator(catalog, mtf, levels: null);
            var leaf = new ConditionLeaf("priceLeaf", "CANDLES.body", LeafOperator.GreaterThan, Value: 100, Timeframe: "1d");

            // Main-TF history ends AFTER all HTF bars → binary search returns HTF count.
            var history = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 04, 23, 12, 0, 0), 500, 500, 500, 500, 0),
            };
            var result = eval.Evaluate(leaf, history, StubState());

            Assert.True(result.OverallTrue);
            Assert.Null(eval.LastDegradation);
        }

        [Fact]
        public void Evaluate_HtfPriceLeaf_MainBarBeforeAllHtf_ReturnsFalseWithNoDataAvailable()
        {
            // Main-TF is earlier than every HTF bar, so endExclusive = 0. Price leaf sees
            // no closed HTF bars → returns false. This path is the future-leak guard:
            // a backtest replaying bars from before the HTF cache begins must not peek
            // at future HTF closes.
            var catalog = new StubCatalog();
            var mtf = new StubMtf();
            mtf.CachedBars[("binance", "BTC/USDT", "1d")] = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 04, 20), 100, 100, 100, 100, 0),
                new Ohlcv(new DateTime(2026, 04, 21), 200, 200, 200, 200, 0),
            };

            var eval = new ConditionEvaluator(catalog, mtf, levels: null);
            var leaf = new ConditionLeaf("priceLeaf", "CANDLES.body", LeafOperator.GreaterThan, Value: 0, Timeframe: "1d");

            var history = new List<Ohlcv>
            {
                // Before all HTF bars → binary search returns 0 → EvaluateHtfPriceLeaf
                // sees upTo=0 and returns false.
                new Ohlcv(new DateTime(2026, 04, 18, 12, 0, 0), 1, 1, 1, 1, 0),
            };
            var result = eval.Evaluate(leaf, history, StubState());
            Assert.False(result.OverallTrue);
        }

        [Fact]
        public void Evaluate_HtfIndicatorLeaf_ClipsToEndExclusive()
        {
            // Cached indicator has four values. Main-TF bar perfectly aligns with the LAST
            // HTF bar's Date, so strictly-less semantics means the last bar is excluded and
            // the evaluator reads index 2 (value=10). Leaf is GreaterThan 5 → true.
            // If the clip were broken and the evaluator read index 3 instead (value=-99),
            // the leaf would return false and this test would fail.
            var catalog = new StubCatalog();
            var mtf = new StubMtf();
            mtf.CachedBars[("binance", "BTC/USDT", "1d")] = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 04, 20), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 21), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 22), 1, 1, 1, 1, 0),
                new Ohlcv(new DateTime(2026, 04, 23), 1, 1, 1, 1, 0),
            };
            mtf.CachedIndicators[("binance", "BTC/USDT", "1d", "TEST")] =
                new Dictionary<string, double[]>
                {
                    ["Value"] = new[] { 1.0, 2.0, 10.0, -99.0 }
                };

            var eval = new ConditionEvaluator(catalog, mtf, levels: null);
            var leaf = new ConditionLeaf("indLeaf", "TEST.Value", LeafOperator.GreaterThan, Value: 5, Timeframe: "1d");

            var history = new List<Ohlcv>
            {
                // Perfect alignment with the last HTF bar — the last HTF bar is the one
                // currently forming and must be excluded.
                new Ohlcv(new DateTime(2026, 04, 23), 1, 1, 1, 1, 0),
            };
            var result = eval.Evaluate(leaf, history, StubState());
            Assert.True(result.OverallTrue);
        }

        // ── A higher-timeframe bar is closed when it has ENDED, not when it has opened ──
        //
        // Defect demonstrated 2026-10-18 (recorded "found, NOT fixed" on 2026-10-09). The clip
        // counted an HTF bar as closed once its open time was before the chart bar's, so on a
        // Wednesday daily bar a weekly leaf read the week that opened on Monday — and that bar,
        // in a backtest, holds the week's FINAL close, high and low. Every HTF leaf in a backtest
        // saw up to one HTF bar of the future; an alert read the forming week as if it had closed.

        [Fact]
        public void Evaluate_WeeklyLeaf_MidWeek_DoesNotSeeTheWeekStillForming()
        {
            // Week of Mon 13 Apr closed at 100; week of Mon 20 Apr will close at 500. On Wednesday
            // 22 Apr only the 13 Apr week has ended, so "weekly close > 300" is false.
            var catalog = new StubCatalog();
            var mtf = new StubMtf();
            mtf.CachedBars[("binance", "BTC/USDT", "1w")] = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 04, 13), 100, 100, 100, 100, 0),
                new Ohlcv(new DateTime(2026, 04, 20), 500, 500, 500, 500, 0),
            };
            var eval = new ConditionEvaluator(catalog, mtf, levels: null);
            var leaf = new ConditionLeaf("wk", "CANDLES.body", LeafOperator.GreaterThan, Value: 300, Timeframe: "1w");

            var wednesday = new List<Ohlcv> { new Ohlcv(new DateTime(2026, 04, 22), 1, 1, 1, 1, 0) };
            Assert.False(eval.Evaluate(leaf, wednesday, StubState()).OverallTrue,
                "a Wednesday must not see the close of the week that ends the following Monday");

            // The week of 20 Apr ends at Mon 27 Apr 00:00; the chart bar opening then may read it.
            var nextMonday = new List<Ohlcv> { new Ohlcv(new DateTime(2026, 04, 27), 1, 1, 1, 1, 0) };
            Assert.True(eval.Evaluate(leaf, nextMonday, StubState()).OverallTrue,
                $"the week of 20 Apr has closed by 27 Apr; degradation: {eval.LastDegradation}");
        }

        [Fact]
        public void Evaluate_MonthlyLeaf_OnTheLastDayOfA31DayMonth_DoesNotSeeThatMonth()
        {
            // A month bar ends on the calendar, not 30 days after it opens: on 31 March the March
            // bar is still forming.
            var catalog = new StubCatalog();
            var mtf = new StubMtf();
            mtf.CachedBars[("binance", "BTC/USDT", "1M")] = new List<Ohlcv>
            {
                new Ohlcv(new DateTime(2026, 02, 01), 100, 100, 100, 100, 0),
                new Ohlcv(new DateTime(2026, 03, 01), 500, 500, 500, 500, 0),
            };
            var eval = new ConditionEvaluator(catalog, mtf, levels: null);
            var leaf = new ConditionLeaf("mo", "CANDLES.body", LeafOperator.GreaterThan, Value: 300, Timeframe: "1M");

            var march31 = new List<Ohlcv> { new Ohlcv(new DateTime(2026, 03, 31), 1, 1, 1, 1, 0) };
            Assert.False(eval.Evaluate(leaf, march31, StubState()).OverallTrue);

            var april1 = new List<Ohlcv> { new Ohlcv(new DateTime(2026, 04, 01), 1, 1, 1, 1, 0) };
            Assert.True(eval.Evaluate(leaf, april1, StubState()).OverallTrue,
                $"March has closed by 1 April; degradation: {eval.LastDegradation}");
        }

        // ── Stubs ────────────────────────────────────────────────────────────

        private static WorkspaceState StubState()
        {
            return WorkspaceState.Initial with
            {
                Identity = new ChartIdentity("Spot", "binance", "BTC/USDT", "5m"),
            };
        }

        private static IReadOnlyList<Ohlcv> NewHistory(double[] closes)
        {
            var list = new List<Ohlcv>(closes.Length);
            var t0 = new DateTime(2026, 04, 23, 0, 0, 0);
            for (int i = 0; i < closes.Length; i++)
                list.Add(new Ohlcv(t0.AddMinutes(i * 5), closes[i], closes[i], closes[i], closes[i], 0));
            return list;
        }

        private sealed class StubCatalog : ISignalCatalog
        {
            public IReadOnlyList<SignalDescriptor> All { get; }
                = new[]
                {
                    new SignalDescriptor("TEST.Value", "TEST", "Value", SignalKind.Line, "Test Value"),
                    new SignalDescriptor("CANDLES.body", "CANDLES", "body", SignalKind.Line, "Candles — Body (close)"),
                };
            public SignalDescriptor? GetById(string id) => All.FirstOrDefault(d => d.Id == id);
            public IReadOnlyList<SignalDescriptor> GetForIndicator(string code)
                => All.Where(d => d.IndicatorCode == code).ToList();
            public void Refresh() { }
        }

        private sealed class StubMtf : IMultiTimeframeDataService
        {
            public Dictionary<(string p, string s, string tf), IReadOnlyList<Ohlcv>> CachedBars { get; } = new();
            public Dictionary<(string p, string s, string tf, string code), Dictionary<string, double[]>> CachedIndicators { get; } = new();

            public Task<IReadOnlyList<Ohlcv>> GetBarsAsync(string market, string provider, string symbol, string timeframe, int count)
                => Task.FromResult(GetCachedBars(provider, symbol, timeframe));

            public IReadOnlyList<Ohlcv> GetCachedBars(string provider, string symbol, string timeframe)
                => CachedBars.TryGetValue((provider, symbol, timeframe), out var v) ? v : Array.Empty<Ohlcv>();

            public void Clear() { CachedBars.Clear(); CachedIndicators.Clear(); }

            public Task PrewarmIndicatorAsync(string market, string provider, string symbol, string timeframe,
                string indicatorCode, Dictionary<string, object> parameters, int count)
                => Task.CompletedTask;

            public Dictionary<string, double[]>? GetCachedIndicator(string provider, string symbol, string timeframe, string indicatorCode)
                => CachedIndicators.TryGetValue((provider, symbol, timeframe, indicatorCode), out var v) ? v : null;
        }

        private sealed class CapturingListener : TraceListener
        {
            public List<string> Lines { get; } = new();
            private readonly StringBuilder _buf = new();
            public override void Write(string? message) => _buf.Append(message);
            public override void WriteLine(string? message)
            {
                _buf.Append(message);
                Lines.Add(_buf.ToString());
                _buf.Clear();
            }
        }
    }
}
