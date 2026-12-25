using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Charts;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Alerts;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services.Workspace
{
    /// <summary>
    /// A self-contained evaluation loop for ONE non-focused workspace (tab): fetches
    /// its symbol's bars on a polling cadence, recomputes the tab's indicators, and
    /// evaluates that symbol's alerts and strategies — publishing the same
    /// AlertFiredEvent / Setup* events the focused pipeline publishes, so delivery
    /// (speech, earcons, Discord webhooks, journal) all Just Works.
    ///
    /// Architecture note (why this is NOT a WorkspaceStore refactor): the focused
    /// chart keeps the entire existing single-workspace pipeline untouched — store,
    /// DataManager, live stream, full sonification. A monitor never touches any of
    /// that; it builds its own private <see cref="WorkspaceState"/> from freshly
    /// fetched bars (the same technique the StrategyLab's WorkspaceFactory uses for
    /// backtests) and evaluates against it. Background workspaces therefore hear
    /// their EARCONS and SPEECH (alerts, setups) but never contribute to the
    /// sonification bed — playback and navigation audio belong exclusively to the
    /// focused chart, per the product's audio policy.
    ///
    /// Data cadence: polling via <see cref="IMarketFeeds.GetBarsAsync"/> (which
    /// rides each provider's own rate limiter), NOT a second live websocket — so
    /// providers whose transport allows one subscription are never fought over, and
    /// N monitors cost N small REST calls per poll interval. Alerts and setups fire
    /// within one poll interval of the condition becoming true; at the daily/4h
    /// timeframes the validated strategies run on, that is indistinguishable from
    /// live. (A tick-level background feed would require the keyed-feed DataManager
    /// refactor documented in the multi-workspace spec — deliberately deferred.)
    /// </summary>
    public sealed class BackgroundWorkspaceMonitor : IDisposable
    {
        private readonly ChartIdentity _identity;
        private readonly string _symbolDisplayName;
        private readonly ImmutableList<ChartSeries> _seriesTemplate;
        private readonly IMarketFeeds _feeds;
        private readonly IIndicatorService _indicators;
        private readonly IAlertOrchestrator _alerts;
        private readonly IAlertEvaluator _alertEvaluator;
        private readonly IStrategyEngine _strategyEngine;
        // The tab shows Heikin-Ashi candles, so its indicators compute on them (IndicatorCandles).
        private readonly bool _heikinAshi;
        // The tab's drawn chart type and, for a brick chart, the frozen box and settings. Alerts
        // read the chart as drawn; strategies keep the real bars.
        private readonly PriceChartStyle _chartStyle;
        private readonly RenkoSettings _renko;
        private readonly double _brickBoxSize;
        private readonly IEventBus _eventBus;
        private readonly ILogger _logger;
        private readonly TimeSpan _pollInterval;
        private readonly int _barsToFetch;
        private readonly Strategies.IStrategyPositionManager? _positions;
        // Loads the higher-timeframe data advanced alerts read; null = none can be loaded here.
        private readonly Strategies.IConditionEvaluator? _conditionEvaluator;

        private readonly CancellationTokenSource _cts = new();
        private Task? _loop;

        // Alert crossover memory ("previous tick" values), keyed
        // "IndicatorCode.ComponentName" — same contract as AlertOrchestrator.
        private readonly Dictionary<string, double> _previousValues = new();
        private bool _warmedUp;

        // Instance id → the Date of the last closed bar it signalled on: one signal per bar, the
        // rule the focused engine and the replay obey.
        private readonly Dictionary<string, DateTime> _lastSignalBars = new();

        public ChartIdentity Identity => _identity;
        public string SymbolDisplayName => _symbolDisplayName;
        public DateTime? LastEvaluatedUtc { get; private set; }
        public int LastBarCount { get; private set; }
        public string? LastError { get; private set; }

        public BackgroundWorkspaceMonitor(
            ChartIdentity identity,
            string symbolDisplayName,
            ImmutableList<ChartSeries> seriesTemplate,
            IMarketFeeds feeds,
            IIndicatorService indicators,
            IAlertOrchestrator alerts,
            IAlertEvaluator alertEvaluator,
            IStrategyEngine strategyEngine,
            IEventBus eventBus,
            ILogger logger,
            TimeSpan pollInterval,
            int barsToFetch = 400,
            Strategies.IStrategyPositionManager? positions = null,
            Strategies.IConditionEvaluator? conditionEvaluator = null,
            bool heikinAshi = false,
            PriceChartStyle chartStyle = PriceChartStyle.Candles,
            RenkoSettings? renko = null,
            double brickBoxSize = 0)
        {
            _heikinAshi = heikinAshi;
            _chartStyle = chartStyle;
            _renko = renko ?? new RenkoSettings();
            _brickBoxSize = brickBoxSize;
            _positions = positions;
            _conditionEvaluator = conditionEvaluator;
            _identity = identity;
            _symbolDisplayName = string.IsNullOrWhiteSpace(symbolDisplayName)
                ? identity.Symbol : symbolDisplayName;
            _seriesTemplate = seriesTemplate;
            _feeds = feeds;
            _indicators = indicators;
            _alerts = alerts;
            _alertEvaluator = alertEvaluator;
            _strategyEngine = strategyEngine;
            _eventBus = eventBus;
            _logger = logger;
            _pollInterval = pollInterval;
            _barsToFetch = Math.Clamp(barsToFetch, 50, 2000);
        }

        public void Start()
        {
            // A script's alert() calls on this tab, heard while its poll runs the script.
            _scriptCalls ??= _eventBus.Subscribe<PineAlertCallEvent>(OnScriptAlertCall);
            _loop ??= Task.Run(() => RunLoopAsync(_cts.Token));
        }

        private IDisposable? _scriptCalls;

        private void OnScriptAlertCall(PineAlertCallEvent call)
        {
            // The same strict scope as the tab's other alerts: only alerts bound to this symbol.
            var bound = _alerts.GetAlerts().Where(a => a.Symbol != null);
            foreach (var fired in Alerts.ScriptAlertCalls.Fire(bound, call, _symbolDisplayName, _identity))
                _eventBus.Publish(new AlertFiredEvent(fired with
                {
                    Symbol = _symbolDisplayName,
                    SpeechText = $"{_symbolDisplayName}: {fired.SpeechText}",
                }));
        }

        private async Task RunLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await EvaluateOnceAsync(ct).ConfigureAwait(false);
                    LastError = null;
                }
                catch (OperationCanceledException) { break; }
                catch (Exception ex)
                {
                    // A failed poll must never kill the loop — providers hiccup.
                    LastError = ex.Message;
                    _logger.LogWarning(ex, "Background monitor poll failed for {Symbol}", _symbolDisplayName);
                }

                try { await Task.Delay(_pollInterval, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }

        /// <summary>One full poll: fetch → compute indicators → evaluate. Internal-visible for tests.</summary>
        internal async Task EvaluateOnceAsync(CancellationToken ct)
        {
            // Through the IMarketFeeds seam (debt item 7): background identities fetch
            // via the provider's rate-limited path; if this identity ever IS the focused
            // chart, the bars come from the live store with no network call at all.
            var bars = await _feeds.GetBarsAsync(_identity, _barsToFetch, ct).ConfigureAwait(false);
            if (bars.Count < 2) return;
            ct.ThrowIfCancellationRequested();

            // Alerts read the tab as it is drawn — Heikin-Ashi indicators on a Heikin-Ashi tab, as
            // in the foreground; strategies read indicators on the real bars, plus Heikin-Ashi
            // ones beside them for a strategy that reads its signals there (StrategyCandles, the
            // same as the focused engine). One state when the tab shows candles and nothing
            // wants Heikin-Ashi.
            // Alerts read the chart as drawn: a Renko tab evaluates on its bricks.
            var state = BuildState(bars, _heikinAshi, forceRealBars: false);
            bool heikinAshiWanted = _strategyEngine.ActiveStrategies.Any(a => !a.IsPaused
                && Strategies.StrategyCandles.WantsHeikinAshi(a.Strategy)
                && IsMine(a));
            // Strategies always keep the real bars, whatever the tab draws.
            var strategyBase = BuildState(bars, _heikinAshi, forceRealBars: true);
            var strategyState = Strategies.StrategyCandles.For(_indicators, strategyBase, bars.ToArray(), heikinAshiWanted,
                (series, ex) => _logger.LogWarning(ex, "Background monitor: indicator {Code} failed for {Symbol}",
                    series.Config.IndicatorCode, _symbolDisplayName));
            LastBarCount = bars.Count;
            LastEvaluatedUtc = DateTime.UtcNow;

            // These bars are the only live price this symbol has while its tab is
            // unfocused. Publishing them costs nothing extra — they are already
            // fetched — and it is what lets the paper broker fill resting orders
            // and keep P&L moving on a chart the user is not watching.
            _eventBus.Publish(new MonitoredBarEvent(_identity, bars[bars.Count - 1]));

            EvaluateAlerts(state, bars);
            EvaluateStrategies(strategyState, bars);
        }

        /// <summary>
        /// Builds a private, fully-evaluable WorkspaceState from fresh bars: the tab's
        /// series template with every indicator recomputed against the new data. Never
        /// dispatched anywhere — this state exists only for evaluation.
        /// </summary>
        private WorkspaceState BuildState(IReadOnlyList<Ohlcv> bars, bool heikinAshi, bool forceRealBars)
        {
            var realBars = new TimeSeriesBuffer<Ohlcv>(bars);
            var displayBars = realBars;
            var spans = System.Collections.Immutable.ImmutableArray<BrickSpan>.Empty;
            double box = 0;
            bool brick = !forceRealBars && _chartStyle.IsBrickStyle();

            if (brick)
            {
                if (BuiltCharts.TryBuild(_chartStyle, bars, _renko, _brickBoxSize,
                        BrickChartBuilder.BarLength(_identity, bars), out var built, out box))
                {
                    displayBars = built.Bricks;
                    spans = built.Spans;
                }
                else
                {
                    displayBars = TimeSeriesBuffer<Ohlcv>.Empty;
                }
            }

            var computed = Strategies.EvaluationSeries.Compute(
                _indicators, _seriesTemplate, displayBars.ToArray(), _identity.Symbol, heikinAshi,
                (series, ex) => _logger.LogWarning(ex, "Background monitor: indicator {Code} failed for {Symbol}",
                    series.Config.IndicatorCode, _symbolDisplayName),
                // The alerts' state is the tab as drawn, live: a script's alert() calls on it are
                // heard (OnScriptAlertCall). The strategies' copy keeps them to itself.
                _identity, liveAlerts: !forceRealBars);

            return WorkspaceState.Initial with
            {
                Identity = _identity,
                SymbolDisplayName = _symbolDisplayName,
                Data = displayBars,
                TimeBars = brick ? realBars : null,
                BrickSpans = spans,
                BrickBoxSize = box,
                Renko = _renko,
                ChartStyle = brick ? _chartStyle : PriceChartStyle.Candles,
                ActiveSeries = computed,
                IsHeikinAshi = !brick && heikinAshi,
                CurrentDataIndex = Math.Max(0, displayBars.Count - 1),
                InitStatus = InitializationStatus.Ready,
                DataStatus = DataStatus.Ready,
            };
        }

        // ── Alerts ───────────────────────────────────────────────────────────

        private void EvaluateAlerts(WorkspaceState state, IReadOnlyList<Ohlcv> bars)
        {
            // STRICT scoping: a monitor only evaluates alerts explicitly bound to its
            // symbol. Null-symbol ("any / current chart") alerts belong to the focused
            // pipeline — evaluating them here too would double-fire every alert.
            //
            // And to its chart: the timeframe and provider the alert was set on. Matching the
            // symbol alone put Cody's 4-hour "touches 61,450" on his 1d, 1w and 1M BTCUSDT tabs,
            // whose candles spanned it, every ten seconds (Alerts.AlertScope, 2026-11-22).
            var applicable = _alerts.GetAlerts()
                .Where(a => a.IsActive
                         && a.Symbol != null
                         && Alerts.AlertScope.AppliesTo(a, _symbolDisplayName, _identity))
                .ToList();
            if (applicable.Count == 0) { _warmedUp = false; _previousValues.Clear(); return; }

            var lastBar = bars[^1];
            var prevBar = bars[^2];

            if (!_warmedUp)
            {
                // First pass after (re)start: populate crossover memory without firing,
                // mirroring AlertOrchestrator's warm-up tick.
                SnapshotIndicatorValues(state);
                _warmedUp = true;
                return;
            }

            // A tree alert whose higher-timeframe data is still loading waits a poll.
            var ready = Strategies.TreeAlertTimeframes.ReadyToEvaluate(applicable, _conditionEvaluator, state);

            foreach (var fired in _alertEvaluator.EvaluateAlerts(ready, state, lastBar, prevBar, _previousValues))
            {
                // The symbol prefix makes background alerts self-identifying in speech;
                // delivery channels get the structured Symbol field as usual.
                var announced = fired with
                {
                    Symbol = _symbolDisplayName,
                    SpeechText = $"{_symbolDisplayName}: {fired.SpeechText}",
                };
                _eventBus.Publish(new AlertFiredEvent(announced));
            }

            SnapshotIndicatorValues(state);
        }

        private void SnapshotIndicatorValues(WorkspaceState state)
        {
            int idx = state.CurrentDataIndex;
            foreach (var series in state.ActiveSeries)
            {
                if (string.IsNullOrEmpty(series.Config.IndicatorCode)) continue;
                // Left-out parts too: an alert may watch one, and its cross needs the bar before.
                foreach (var comp in ComponentInclusion.Computed(series.Config))
                {
                    var data = series.GetComponentData(comp.Name);
                    if (data == null || idx < 0 || idx >= data.Length) continue;
                    _previousValues[$"{series.Config.IndicatorCode}.{comp.Name}"] = data[idx];
                    _previousValues[AlertEvaluator.InstanceKey(series, comp.Name)] = data[idx];
                }
            }
        }

        // ── Strategies ───────────────────────────────────────────────────────

        /// <summary>
        /// A strategy bound to THIS tab's chart. The foreground engine skips these while their chart
        /// isn't focused (see StrategyEngine.EvaluateBar), so exactly one driver runs at a time. An
        /// unbound strategy (started on a blank chart) belongs to the foreground.
        /// </summary>
        private bool IsMine(ActiveStrategy a) =>
            Strategies.StrategyBinding.IsBound(a) && Strategies.StrategyBinding.Matches(a, _identity, _symbolDisplayName);

        /// <summary>
        /// Strategies read CLOSED bars here as they do on the focused chart.
        ///
        /// <para>
        /// ── Why not the newest bar ─────────────────────────────────────────────────────
        /// The fetch ends with the still-forming bar, and until 2026-11-05 this walked the managed
        /// stop and targets against it and asked the strategy for a signal on it. Its high and low
        /// reach back to the bar's open, so on a 4h chart a low printed three hours before the entry
        /// could fire the stop (the paper broker's d7a7ce7c bug, again); and a signal on a bar that
        /// is still moving can vanish by its close. The focused engine has never traded a forming
        /// bar (StrategyEngine.OnDataUpdated), and the position manager's levels are documented as
        /// judged at bar close.
        /// </para>
        /// </summary>
        private void EvaluateStrategies(WorkspaceState state, IReadOnlyList<Ohlcv> bars)
        {
            int closed = StrategyEngine.IsBarClosed(bars[^1], _identity.Timeframe) ? bars.Count : bars.Count - 1;
            if (closed < 1) return;
            var lastBar = bars[closed - 1];
            IReadOnlyList<Ohlcv> history = closed == bars.Count ? bars : bars.Take(closed).ToArray();

            foreach (var active in _strategyEngine.ActiveStrategies)
            {
                if (active.IsPaused) continue;
                if (!IsMine(active)) continue;

                try
                {
                    // ── Managed exits run here too, and that asymmetry is deliberate ──────
                    // Entries below are announce-only from a background monitor: opening a
                    // position for a chart the user is not looking at stays a focused-chart act.
                    // Exits do NOT follow that rule. Declining to open a position is the
                    // conservative choice; declining to close one is not — a stop that only
                    // runs while its tab happens to be on screen is worse than no stop, because
                    // the user believes it is there. So the stop, the ladder rungs and the ATR
                    // trail are walked against this symbol's bars at the monitor's polling
                    // cadence, exactly as the focused engine walks them at bar close.
                    RunManagedExits(active, lastBar, history);

                    var signal = active.Strategy.OnBar(lastBar, history, state);
                    if (signal == null) continue;

                    // Each poll re-reads the same closed bar until the next one closes.
                    if (_lastSignalBars.TryGetValue(active.InstanceId, out var last) && last == lastBar.Date)
                        continue;
                    _lastSignalBars[active.InstanceId] = lastBar.Date;

                    // Background signals are announce-only: even an Auto-mode strategy
                    // never places orders from a background monitor. Auto execution
                    // stays a focused-chart, eyes-on (ears-on) act by design.
                    _eventBus.Publish(new StrategySignalEvent(active.Strategy.Name, signal, active.InstanceId));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Background monitor: strategy {Name} threw for {Symbol}",
                        active.Strategy.Name, _symbolDisplayName);
                }
            }
        }

        /// <summary>
        /// Walks this monitor's latest bar against the strategy's open position and dispatches
        /// any reduce-only exits it earns. The walk is synchronous so a second poll cannot fire
        /// the same level twice; only the placement is dispatched.
        /// </summary>
        private void RunManagedExits(ActiveStrategy active, Ohlcv bar, IReadOnlyList<Ohlcv> history)
        {
            if (_positions == null) return;

            var exits = _positions.OnBarClosed(active.InstanceId, bar, history);
            if (exits.Count == 0) return;

            _ = Task.Run(async () =>
            {
                try { await _positions.PlaceExitsAsync(exits).ConfigureAwait(false); }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Background monitor: managed exits for {Name} on {Symbol} threw",
                        active.Strategy.Name, _symbolDisplayName);
                }
            });
        }

        public void Dispose()
        {
            // Cancel, but only dispose the CTS after the loop task has actually
            // finished — disposing while the loop is inside Task.Delay(token)
            // races the token registration and throws ObjectDisposedException
            // (surfaced as an unobserved-task error during app shutdown / Ctrl+C).
            _scriptCalls?.Dispose();
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
            var loop = _loop;
            if (loop == null || loop.IsCompleted)
                _cts.Dispose();
            else
                loop.ContinueWith(_ => _cts.Dispose(), TaskScheduler.Default);
        }
    }
}
