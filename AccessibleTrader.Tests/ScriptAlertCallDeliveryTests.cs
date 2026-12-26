using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Alerts;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests
{
    /// <summary>
    /// Pine phase 11, part 2: from a script's alert() call (<see cref="PineAlertCallEvent"/>) to
    /// the alert the user set on it. The focused chart and each background tab hear only the calls
    /// made on their own chart; what is said is the alert's name and the script's own message.
    /// The provider side (when a call counts) is PineAlertCallTests.
    /// </summary>
    public class ScriptAlertCallDeliveryTests
    {
        private static readonly ChartIdentity Btc1h = new("Crypto", "MEXC", "BTCUSDT", "1h");

        private static AlertDefinition Calls(string id, string code = "PINE_ABC", string? symbol = "BTCUSDT",
            string? timeframe = "1h", bool active = true) => new()
        {
            Id = id, Name = id, Delivery = AlertDelivery.Speech, IsActive = active,
            Target = AlertTarget.Indicator, Condition = AlertCondition.CallsAlert,
            IndicatorCode = code, ComponentName = "alert_calls",
            Symbol = symbol, Provider = symbol == null ? null : "MEXC", Timeframe = timeframe, Market = "Crypto",
        };

        private static PineAlertCallEvent Call(string message, ChartIdentity? on = null, string code = "PINE_ABC") =>
            new(code, on ?? Btc1h, message, new DateTime(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc));

        // ── The match ────────────────────────────────────────────────────────────

        [Fact]
        public void A_call_fires_each_active_calls_alert_alert_on_that_script_and_chart()
        {
            var alerts = new[]
            {
                Calls("mine"),
                Calls("off", active: false),
                Calls("other script", code: "PINE_XYZ"),
                Calls("4h", timeframe: "4h"),
                Calls("any chart", symbol: null, timeframe: null),
                Calls("is true") with { Condition = AlertCondition.IsTrue, ComponentName = "p1" },
            };
            var fired = ScriptAlertCalls.Fire(alerts, Call("Long at 61000"), "BTCUSDT", Btc1h).ToList();

            Assert.Equal(new[] { "mine", "any chart" }, fired.Select(f => f.Definition.Id));
            Assert.Equal("mine: Long at 61000", fired[0].SpeechText);
            Assert.Equal("BTCUSDT", fired[0].Symbol);
        }

        [Fact]
        public void A_call_made_on_another_chart_fires_nothing_here()
        {
            var on4h = Btc1h with { Timeframe = "4h" };
            Assert.Empty(ScriptAlertCalls.Fire(new[] { Calls("mine", symbol: null, timeframe: null) }, Call("x", on4h), "BTCUSDT", Btc1h));
            Assert.Empty(ScriptAlertCalls.Fire(new[] { Calls("mine", symbol: null, timeframe: null) }, Call("x", Btc1h with { Provider = "Kraken" }), "BTCUSDT", Btc1h));
        }

        [Fact]
        public void An_empty_message_says_the_script_called_alert_and_placeholders_stay_as_written()
        {
            Assert.Equal("mine: alert() called.",
                Assert.Single(ScriptAlertCalls.Fire(new[] { Calls("mine") }, Call("  "), "BTCUSDT", Btc1h)).SpeechText);
            // TradingView does not fill {{placeholders}} in an alert() message; neither do we.
            Assert.Equal("mine: Close {{close}}",
                Assert.Single(ScriptAlertCalls.Fire(new[] { Calls("mine") }, Call("Close {{close}}"), "BTCUSDT", Btc1h)).SpeechText);
        }

        [Fact]
        public void A_spaced_call_counts_the_calls_that_were_not_said()
        {
            Assert.Equal("mine: up at 121. Repeated 9 more times.",
                Assert.Single(ScriptAlertCalls.Fire(new[] { Calls("mine") }, Call("up at 121") with { Repeats = 9 }, "BTCUSDT", Btc1h)).SpeechText);
            Assert.Equal("mine: Above! Repeated once more.",
                Assert.Single(ScriptAlertCalls.Fire(new[] { Calls("mine") }, Call("Above!") with { Repeats = 1 }, "BTCUSDT", Btc1h)).SpeechText);
        }

        // ── The focused chart ────────────────────────────────────────────────────

        private static WorkspaceState Focused(ChartIdentity identity) => WorkspaceState.Initial with
        {
            Identity = identity, SymbolDisplayName = "BTCUSDT", InitStatus = InitializationStatus.Ready,
        };

        [Fact]
        public void The_focused_chart_says_its_own_calls_and_not_a_background_tabs()
        {
            var store = new MockWorkspaceStore();
            store.EmitState(Focused(Btc1h));
            var bus = new SpyEventBus();
            var library = Substitute.For<IWorkspaceLibraryService>();
            library.LoadAlerts().Returns(new List<AlertDefinition> { Calls("mine", symbol: null, timeframe: null) });
            var orch = new AlertOrchestrator(store,
                new AlertEvaluator(new SdkCandlePatternAnalyzer(), new IndicatorContextAnalyzer()),
                bus, library, NullLogger<AlertOrchestrator>.Instance);
            orch.Start();

            bus.Publish(Call("Long", Btc1h with { Timeframe = "4h" }));   // a background tab's poll
            Assert.Empty(bus.Log.OfType<AlertFiredEvent>());

            bus.Publish(Call("Long"));
            var said = Assert.Single(bus.Log.OfType<AlertFiredEvent>());
            Assert.Equal("mine: Long", said.Alert.SpeechText);

            orch.Stop();
            bus.Publish(Call("Again"));
            Assert.Single(bus.Log.OfType<AlertFiredEvent>());
        }

        [Fact]
        public void The_ordinary_evaluator_never_fires_a_calls_alert_alert_itself()
        {
            // Only a call fires it; a bar does not, whatever the hidden part reads.
            var evaluator = new AlertEvaluator(new SdkCandlePatternAnalyzer(), new IndicatorContextAnalyzer());
            var t = new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc);
            var bars = Enumerable.Range(0, 4).Select(i => new Ohlcv(t.AddHours(i), 100, 101, 99, 100, 1)).ToList();
            var buffer = new SeriesDataBuffer { SeriesId = "pine-1" };
            buffer.ComponentData["alert_calls"] = new double[] { 0, 1, 0, 1 };
            var config = new SeriesConfig { Id = "pine-1", Name = "Caller", IndicatorCode = "PINE_ABC", Pane = "Main" };
            config.Components.Add(new ComponentConfig { Name = "alert_calls", DisplayName = "Any alert() call", PineKind = "alertcall" });
            var state = WorkspaceState.Initial with
            {
                Identity = Btc1h, SymbolDisplayName = "BTCUSDT",
                Data = new TimeSeriesBuffer<Ohlcv>(bars), CurrentDataIndex = 3,
                ActiveSeries = ImmutableList.Create(new ChartSeries(config, buffer)),
                InitStatus = InitializationStatus.Ready,
            };
            // The previous reading 0 and this bar's 1 would be a crossing for any other condition.
            Assert.Empty(evaluator.EvaluateAlerts(new[] { Calls("mine") }, state, bars[3], bars[2],
                new Dictionary<string, double> { ["PINE_ABC.alert_calls"] = 0 }));
        }

        // ── A background tab ─────────────────────────────────────────────────────

        /// <summary>Remembers the parameters of every run it is asked for and computes nothing.</summary>
        private sealed class RecordingIndicators : IIndicatorService
        {
            public readonly List<Dictionary<string, object>> Runs = new();
            public void LoadIndicatorPlugins(IPluginLoaderService pluginLoader) { }
            public List<IndicatorMetadata> GetAvailableIndicators() => new();
            public void CalculateIndicator(string code, ReadOnlySpan<Ohlcv> data, Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
                => Runs.Add(new Dictionary<string, object>(parameters));
            public void UpdateLast(string code, ReadOnlySpan<Ohlcv> data, Dictionary<string, object> parameters, IIndicatorResultBuffer buffer)
                => Runs.Add(new Dictionary<string, object>(parameters));
            public int GetStabilityWindow(string code, Dictionary<string, object> parameters) => 0;
            public string GetDetailFact(string code, ReadOnlySpan<Ohlcv> data, IReadOnlyDictionary<string, double[]> calculatedResults, int index, Dictionary<string, object> parameters) => "";
        }

        private static BackgroundWorkspaceMonitor Monitor(IAlertOrchestrator alerts, SpyEventBus bus,
            IIndicatorService? indicators = null, ImmutableList<ChartSeries>? series = null)
        {
            var t = new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc);
            var bars = Enumerable.Range(0, 3).Select(i => new Ohlcv(t.AddHours(i), 100, 101, 99, 100, 1)).ToList();
            var feeds = Substitute.For<IMarketFeeds>();
            feeds.GetBarsAsync(Arg.Any<ChartIdentity>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns((IReadOnlyList<Ohlcv>)bars);
            var engine = Substitute.For<IStrategyEngine>();
            engine.ActiveStrategies.Returns(new List<ActiveStrategy>());
            return new BackgroundWorkspaceMonitor(Btc1h, "BTCUSDT", series ?? ImmutableList<ChartSeries>.Empty,
                feeds, indicators ?? Substitute.For<IIndicatorService>(), alerts,
                Substitute.For<IAlertEvaluator>(), engine, bus, NullLogger.Instance, TimeSpan.FromHours(1));
        }

        [Fact]
        public void A_background_tab_says_its_own_calls_with_its_symbol_first()
        {
            var alerts = Substitute.For<IAlertOrchestrator>();
            alerts.GetAlerts().Returns(new List<AlertDefinition>
            {
                Calls("mine"),
                // The tab's strict scope, as for its other alerts: an unbound alert is the
                // focused chart's, never a background tab's.
                Calls("unbound", symbol: null, timeframe: null),
            });
            var bus = new SpyEventBus();
            using var monitor = Monitor(alerts, bus);
            monitor.Start();

            bus.Publish(Call("Short", Btc1h with { Symbol = "ETHUSDT" }));
            Assert.Empty(bus.Log.OfType<AlertFiredEvent>());

            bus.Publish(Call("Short"));
            var said = Assert.Single(bus.Log.OfType<AlertFiredEvent>());
            Assert.Equal("BTCUSDT: mine: Short", said.Alert.SpeechText);
            Assert.Equal("BTCUSDT", said.Alert.Symbol);

            monitor.Dispose();
            bus.Publish(Call("Again"));
            Assert.Single(bus.Log.OfType<AlertFiredEvent>());
        }

        [Fact]
        public async Task A_background_tab_runs_only_its_alert_copy_live_never_its_strategies_copy()
        {
            var indicators = new RecordingIndicators();
            var runs = indicators.Runs;
            var config = new SeriesConfig { Id = "pine-1", Name = "Caller", IndicatorCode = "PINE_ABC", Pane = "Main" };
            config.Components.Add(new ComponentConfig { Name = "alert_calls", PineKind = "alertcall" });
            var series = ImmutableList.Create(new ChartSeries(config, new SeriesDataBuffer { SeriesId = "pine-1" }));
            using var monitor = Monitor(Substitute.For<IAlertOrchestrator>(), new SpyEventBus(), indicators, series);

            await monitor.EvaluateOnceAsync(CancellationToken.None);

            Assert.True(runs.Count >= 2, $"expected the alert and strategy runs, saw {runs.Count}");
            var live = Assert.Single(runs, r => r.ContainsKey(PineIndicatorProvider.LiveAlertsKey));
            Assert.Equal("MEXC", live["__provider"]);
            Assert.Equal("1h", live["__timeframe"]);
            Assert.Equal("Crypto", live["__market"]);
            Assert.Equal("BTCUSDT", live["__symbol"]);
        }

        [Fact]
        public void A_backtests_evaluation_series_is_never_live()
        {
            var indicators = new RecordingIndicators();
            var runs = indicators.Runs;
            var config = new SeriesConfig { Id = "pine-1", Name = "Caller", IndicatorCode = "PINE_ABC", Pane = "Main" };
            var series = new[] { new ChartSeries(config, new SeriesDataBuffer { SeriesId = "pine-1" }) };
            var t = new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc);
            var bars = Enumerable.Range(0, 3).Select(i => new Ohlcv(t.AddHours(i), 100, 101, 99, 100, 1)).ToArray();

            Core.Services.Strategies.EvaluationSeries.Compute(indicators, series, bars, "BTCUSDT", heikinAshi: false);

            var run = Assert.Single(runs);
            Assert.False(run.ContainsKey(PineIndicatorProvider.LiveAlertsKey));
        }

        // ── What the alert says about itself ─────────────────────────────────────

        [Fact]
        public void It_is_described_by_the_script_and_can_fire_but_is_not_watched_with_the_app_closed()
        {
            var config = new SeriesConfig { Id = "pine-1", Name = "Caller", FriendlyName = "Breakout", IndicatorCode = "PINE_ABC", Pane = "Main" };
            config.Components.Add(new ComponentConfig { Name = "alert_calls", DisplayName = "Any alert() call", PineKind = "alertcall" });
            var chart = new[] { new ChartSeries(config, new SeriesDataBuffer { SeriesId = "pine-1" }) };
            var alert = Calls("mine") with { SeriesId = "pine-1" };

            Assert.Equal("BTCUSDT Breakout calls alert()", AlertDescriptions.Describe(alert, chart));
            Assert.Equal("BTCUSDT PINE_ABC (no longer on this chart) calls alert()", AlertDescriptions.Describe(alert, Array.Empty<ChartSeries>()));
            Assert.Null(BackgroundWatchability.WhyUnfireable(alert, chart.Select(s => s.Config)));
            Assert.Equal("a script's alert() calls are heard only while the app is open",
                BackgroundWatchability.WhyUnwatchable(alert, chart.Select(s => s.Config)));
        }
    }
}
