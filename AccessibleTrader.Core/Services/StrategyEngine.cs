using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Logging;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services
{
    /// <summary>
    /// Implements IStrategyEngine.
    /// Listens for new bar data via IDataManager.DataUpdated and evaluates active strategies bar-by-bar.
    /// In Suggestion mode: publishes StrategySignalEvent for user confirmation.
    /// In Auto mode: publishes StrategySignalEvent then routes to IOrderExecutionService.
    /// </summary>
    public class StrategyEngine : IStrategyEngine, IDisposable
    {
        private readonly IEventBus _eventBus;
        private readonly IOrderExecutionService _orderService;
        private readonly IAppLogger _logger;
        private readonly ILogger<StrategyEngine> _msLogger;
        private readonly IDataManager _dataManager;
        private readonly IWorkspaceStore _store;
        private readonly IStrategyIndicatorCache _indicatorCache;
        // Computes the series the strategies read on the bars they read them on: real ones on a
        // Heikin-Ashi chart, Heikin-Ashi ones for a strategy reading its signals there (see
        // StrategyStateFor). Null only in tests that build the engine by hand.
        private readonly IIndicatorService? _indicators;
        private readonly Feeds.IMarketFeedHub? _feedHub;
        private readonly Strategies.IStrategyPositionManager? _positions;
        // Serializes ALL strategy evaluation — live bar-closes AND the
        // DataUpdated-driven load/tab-switch/prepend path. Strategies are
        // stateful; concurrent OnBar on one instance (and the unlocked signal
        // dictionaries) is never safe.
        private readonly object _evalGate = new();

        private ImmutableList<ActiveStrategy> _activeStrategies = ImmutableList<ActiveStrategy>.Empty;
        /// <summary>
        /// Instance id → the <c>Date</c> of the last bar that instance signalled on. Keyed on
        /// the BAR, not on a wall clock: two drivers can reach the same closed bar, and "one
        /// signal per instance per bar" is the rule the backtest replay obeys.
        /// </summary>
        private readonly Dictionary<string, DateTime> _lastSignalBars = new();
        // Pending signals awaiting user confirmation (Suggestion mode)
        private readonly Dictionary<string, StrategySignal> _pendingSignals = new();

        // Gap B of docs/STRATEGY_DESIGN.md: a strategy is told about its fills. Order id -> the
        // instance that placed it (entries here, managed exits through the position manager).
        // A fill can be published before PlaceOrderAsync has returned the id, so unmatched fills
        // wait a short while (bounded) and are delivered when the owner is registered.
        private readonly object _ownerGate = new();
        private readonly Dictionary<string, string> _orderOwners = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<Sdk.Trading.OrderUpdate>> _unmatchedFills = new(StringComparer.Ordinal);
        private const int MaxUnmatchedFillOrders = 64;
        private readonly IDisposable _fillSub;


        public IReadOnlyList<ActiveStrategy> ActiveStrategies => _activeStrategies;

        public StrategyEngine(
            IEventBus eventBus,
            IOrderExecutionService orderService,
            IAppLogger logger,
            ILogger<StrategyEngine> msLogger,
            IDataManager dataManager,
            IWorkspaceStore store,
            IStrategyIndicatorCache indicatorCache,
            Feeds.IMarketFeedHub? feedHub = null,
            Strategies.IStrategyPositionManager? positions = null,
            IIndicatorService? indicators = null)
        {
            _positions = positions;
            _indicators = indicators;
            _eventBus       = eventBus;
            _orderService   = orderService;
            _logger         = logger;
            _msLogger       = msLogger;
            _dataManager    = dataManager;
            _store          = store;
            _indicatorCache = indicatorCache;

            _dataManager.DataUpdated += OnDataUpdated;
            _fillSub = _eventBus.Subscribe<OrderFilledEvent>(OnVenueFill);
            if (_positions != null) _positions.ExitOrderPlaced += RegisterOrderOwner;

            // The live bar-close driver (2026-07-22 keyed-feeds fix): DataUpdated
            // has NEVER fired for live ticks, so focused-chart strategies only
            // evaluated on load/tab-switch/prepend. LiveAppend on the focused feed
            // means the previous bar just CLOSED — the correct, backtest-matching
            // moment to evaluate (see docs/KEYED_FEEDS_DESIGN.md).
            _feedHub = feedHub;
            if (_feedHub != null)
                _feedHub.FocusedFeedUpdated += OnFocusedFeedUpdated;

            // (StrategyConfirmedEvent subscription removed — event was never published)
        }

        /// <summary>
        /// Live holds one position per strategy until step 6 of docs/STRATEGY_DESIGN.md gives the
        /// position manager named entries. A strategy that states a pyramiding limit above 1 is
        /// therefore refused in Auto mode, with a sentence that names the number. Suggestion mode
        /// works. The limit is never silently lowered. Null when nothing is refused.
        /// </summary>
        public static string? PyramidingRefusal(ITradingStrategy strategy)
        {
            if (strategy is not IRunnableStrategy runnable) return null;
            int limit = runnable.Properties.PyramidingLimit;
            if (limit <= 1) return null;
            return $"{strategy.Name} adds up to {limit} entries. Adding to a position is not available live yet, "
                 + "so it cannot run in Auto mode. Suggestion mode still works.";
        }

        // A restore at startup also goes through AddStrategy: an Error-type message there takes the
        // Critical channel and holds it for seconds, so that path says it as Info.
        private void AnnounceRefusal(string sentence, FeedbackType type = FeedbackType.Error)
        {
            _logger.LogError(sentence, nameof(StrategyEngine));
            _eventBus.Publish(new FeedbackRequestEvent(type, sentence, true));
        }

        /// <summary>Remembers which instance placed an order and delivers any fill that arrived first.</summary>
        private void RegisterOrderOwner(string instanceId, string orderId)
        {
            if (string.IsNullOrEmpty(orderId)) return;
            List<Sdk.Trading.OrderUpdate>? early;
            lock (_ownerGate)
            {
                _orderOwners[orderId] = instanceId;
                _unmatchedFills.Remove(orderId, out early);
            }
            if (early != null)
                foreach (var update in early) DeliverFill(instanceId, update);
        }

        private void OnVenueFill(OrderFilledEvent e)
        {
            var update = e.Order;
            if (update == null || string.IsNullOrEmpty(update.OrderId)) return;
            string? owner;
            lock (_ownerGate)
            {
                if (!_orderOwners.TryGetValue(update.OrderId, out owner))
                {
                    // Not ours yet, or not ours at all. Keep a few, so a fill that beats the
                    // placement's return is not lost; drop the oldest-by-count beyond the cap.
                    if (_unmatchedFills.Count >= MaxUnmatchedFillOrders && !_unmatchedFills.ContainsKey(update.OrderId))
                        _unmatchedFills.Remove(_unmatchedFills.Keys.First());
                    if (!_unmatchedFills.TryGetValue(update.OrderId, out var list))
                        _unmatchedFills[update.OrderId] = list = new List<Sdk.Trading.OrderUpdate>();
                    if (list.Count < 16) list.Add(update);
                    return;
                }
                if (update.Status == Sdk.Trading.OrderStatus.Filled) _orderOwners.Remove(update.OrderId);
            }
            DeliverFill(owner, update);
        }

        private void DeliverFill(string instanceId, Sdk.Trading.OrderUpdate update)
        {
            if (update.FilledQuantity <= 0) return;
            // Under the evaluation gate: OnOrderFilled and OnBar must not run on one instance at once.
            lock (_evalGate)
            {
                var active = _activeStrategies.FirstOrDefault(a => a.InstanceId == instanceId);
                if (active == null) return;
                try { active.Strategy.OnOrderFilled(update); }
                catch (Exception ex)
                {
                    _logger.LogError($"Strategy '{active.Strategy.Name}' threw in OnOrderFilled: {ex.Message}",
                        nameof(StrategyEngine), ex);
                }
            }
        }

        private void OnDataUpdated()
        {
            if (_activeStrategies.IsEmpty) return;

            var state = _store.State;

            // A brick chart's Data holds bricks and its cursor indexes them. Strategies are
            // driven by the feed path (OnFocusedFeedUpdated) on the REAL bars; this
            // state-driven path has no honest bar to hand them, so it does nothing here.
            if (state.ChartStyle.IsBrickStyle()) return;

            _indicatorCache.BeginSeries(state.Identity, state.Data.Count);
            int idx = state.CurrentDataIndex;
            if (idx < 1 || idx >= state.Data.Count) return;

            // A STILL-FORMING bar is not a bar to trade on.
            //
            // No provider in the fleet drops the partial trailing candle: Binance /klines,
            // Kraken /0/public/OHLC, Schwab /pricehistory and Tradier /timesales all return
            // the currently-forming interval as the final element, IMarketDataProvider
            // documents nothing about it, and the one attempt at a filter anywhere
            // (OandaProvider's `|| candles.Last == c`) is a structural no-op for exactly the
            // one bar it exists to drop.
            //
            // The LiveAppend driver is safe by construction — it takes bars[Count-2], so the
            // forming bar is never the one evaluated. THIS driver is not: on load, tab switch
            // and prepend, CurrentDataIndex is normally the last index, which is the partial
            // candle straight from the fetch. In Auto mode that placed a real order off an
            // incomplete bar whose high, low and close were all still moving.
            //
            // Dropping it in the provider would be the wrong place: the chart WANTS to draw
            // and speak the forming bar. It is only untradeable, so the gate belongs here.
            if (!IsBarClosed(state.Data[idx], state.Identity.Timeframe))
                return;

            lock (_evalGate)
            {
                EvaluateBar(state.Data[idx], state.Data, state, state.Identity);
            }
        }

        /// <summary>
        /// True when <paramref name="bar"/>'s interval has finished, i.e. the venue can no
        /// longer revise it. Derived from the clock rather than trusted from the payload,
        /// because no provider marks it.
        ///
        /// <para>An unparseable or absent timeframe returns <c>true</c>: the pre-existing
        /// behaviour was to evaluate unconditionally, and a gate that silently stopped every
        /// strategy on a timeframe this cannot parse would be a worse failure than the one it
        /// prevents — a strategy that never fires is indistinguishable from a market with no
        /// signals, and nothing would say which.</para>
        /// </summary>
        internal static bool IsBarClosed(Sdk.Models.Ohlcv bar, string? timeframe)
        {
            if (string.IsNullOrEmpty(timeframe)) return true;

            long ms = Sdk.Models.TimeframeUtility.ToMilliseconds(timeframe);
            if (ms <= 0) return true;

            return bar.Date.AddMilliseconds(ms) <= DateTime.UtcNow;
        }

        private void OnFocusedFeedUpdated(Feeds.ChartFeed feed, Feeds.FeedUpdateKind kind)
        {
            if (kind != Feeds.FeedUpdateKind.LiveAppend) return;
            if (_activeStrategies.IsEmpty) return;

            // Snapshot the buffer NOW; the closed bars in it never mutate.
            var bars = feed.Bars;
            if (bars.Count < 2) return;

            // Evaluate OFF the pump thread — this event fires while the feed's
            // prepend lock is held, and strategy evaluation (indicator math,
            // signal publication, auto-execution dispatch) must never block the
            // live merge path.
            SafeFireAndForget.Run(() =>
            {
                lock (_evalGate)
                {
                    // The bars are this feed's; the indicators and the symbol come from the store,
                    // read now on the thread pool. A tab switch in between pairs one chart's bars
                    // with another chart's indicators, so that bar is left to the chart it came from.
                    var state = _store.State;
                    if (!Strategies.StrategyBinding.SameChart(state.Identity, feed.Identity))
                        return System.Threading.Tasks.Task.CompletedTask;

                    var closedBar = bars[bars.Count - 2];
                    var history = new PrefixView(bars, bars.Count - 1);
                    _indicatorCache.BeginSeries(feed.Identity, history.Count);
                    EvaluateBar(closedBar, history, state, feed.Identity);
                }
                return System.Threading.Tasks.Task.CompletedTask;
            }, _msLogger, "LiveBarCloseEvaluation");
        }

        /// <summary>History view that excludes the still-forming live bar, so the
        /// bar-close path hands strategies the same shape a backtest replay does:
        /// the closed bar is the LAST element of its own history.</summary>
        private sealed class PrefixView : IReadOnlyList<Sdk.Models.Ohlcv>
        {
            private readonly TimeSeriesBuffer<Sdk.Models.Ohlcv> _bars;
            public PrefixView(TimeSeriesBuffer<Sdk.Models.Ohlcv> bars, int count) { _bars = bars; Count = count; }
            public int Count { get; }
            public Sdk.Models.Ohlcv this[int index] => index < Count
                ? _bars[index]
                : throw new ArgumentOutOfRangeException(nameof(index));
            public IEnumerator<Sdk.Models.Ohlcv> GetEnumerator()
            {
                for (int i = 0; i < Count; i++) yield return _bars[i];
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        /// <param name="chart">The chart <paramref name="newBar"/> came from.</param>
        private void EvaluateBar(Sdk.Models.Ohlcv newBar, IReadOnlyList<Sdk.Models.Ohlcv> history,
                                 WorkspaceState state, Sdk.Models.ChartIdentity chart)
        {
            WorkspaceState? strategyState = null;
            foreach (var active in _activeStrategies)
            {
                if (active.IsPaused) continue;

                // Bound instances only evaluate while their chart is focused — evaluating a KAS
                // strategy against BTC bars was the cross-contamination this closes, and a Kraken
                // BTC 1h strategy against Bitstamp BTC 15m bars is the same thing (StrategyBinding).
                // Background monitors evaluate the non-focused ones.
                if (!Strategies.StrategyBinding.Matches(active, chart, state.SymbolDisplayName))
                    continue;

                try
                {
                    // ── EXITS BEFORE ENTRIES ──────────────────────────────────
                    // Same order the replay runs in (StrategyBacktester walks the bar's range
                    // against the open position before it asks the strategy anything), and for
                    // the same reason: a bar that reached the stop AND produced a fresh signal
                    // is a bar you were stopped out on, not one you reversed on.
                    RunManagedExits(active, newBar, history);

                    strategyState ??= StrategyStateFor(state, history, WantsHeikinAshi(state));
                    var signal = active.Strategy.OnBar(newBar, history, strategyState);
                    if (signal == null) continue;

                    // Deduplication is keyed on BAR IDENTITY, not on a wall clock.
                    //
                    // This used to be `(DateTime.UtcNow - last).TotalSeconds < 30`, which is
                    // wrong in both directions. Two independent drivers can land on the same
                    // closed bar — OnDataUpdated fires on load, tab switch and prepend;
                    // OnFocusedFeedUpdated fires on live append — so a prepend or a tab switch
                    // 31 seconds after a bar closed re-signalled that same bar and, in Auto
                    // mode, placed a SECOND order for it. GeneralOrderService's ClientOid dedup
                    // cannot help, because the engine mints a fresh signal object each time.
                    // Conversely, on a sub-30-second timeframe the window suppressed
                    // consecutive-bar signals that were entirely legitimate.
                    //
                    // One signal per instance per bar is the rule a backtest replay obeys, and
                    // matching it is the whole point.
                    if (_lastSignalBars.TryGetValue(active.InstanceId, out var lastBar)
                        && lastBar == newBar.Date)
                        continue;

                    _lastSignalBars[active.InstanceId] = newBar.Date;
                    _logger.LogInfo($"Strategy '{active.Strategy.Name}' signal: {signal.Side} — {signal.Rationale}",
                        nameof(StrategyEngine));

                    _eventBus.Publish(new StrategySignalEvent(active.Strategy.Name, signal, active.InstanceId));

                    if (active.ExecutionMode == StrategyExecutionMode.Auto)
                    {
                        // The state evaluated, not the store's when the hop lands: a tab switch in
                        // between must not send this chart's signal to the next chart's venue.
                        var evaluated = state;
                        SafeFireAndForget.Run(
                            () => ExecuteSignalAsync(active, signal, evaluated),
                            _msLogger,
                            $"ExecuteSignal_{active.Strategy.Name}");
                    }
                    else
                    {
                        // Store for later confirmation
                        _pendingSignals[active.InstanceId] = signal;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError($"Strategy '{active.Strategy.Name}' threw: {ex.Message}", nameof(StrategyEngine), ex);
                }
            }
        }

        /// <summary>A strategy evaluated against this chart reads its signals on Heikin-Ashi.</summary>
        private bool WantsHeikinAshi(WorkspaceState state) =>
            _activeStrategies.Any(a => !a.IsPaused
                && Strategies.StrategyCandles.WantsHeikinAshi(a.Strategy)
                && Strategies.StrategyBinding.Matches(a, state.Identity, state.SymbolDisplayName));

        /// <summary>
        /// The chart as a strategy reads it (<see cref="Strategies.StrategyCandles.For"/>). On a
        /// candle chart with no strategy reading Heikin-Ashi, the chart itself. On a Heikin-Ashi
        /// chart the chart's indicators compute on Heikin-Ashi candles
        /// (<see cref="Indicators.IndicatorCandles"/>), so the real ones are recomputed here on
        /// the bars the strategy is handed, once per bar close: stops and targets read them, and
        /// so does the signal of a strategy that has not asked for Heikin-Ashi. A strategy that
        /// has (<c>StrategySpec.SignalsOnHeikinAshi</c>) gets the Heikin-Ashi series beside them,
        /// on any chart. Orders never fill at Heikin-Ashi prices.
        /// </summary>
        private WorkspaceState StrategyStateFor(WorkspaceState state, IReadOnlyList<Sdk.Models.Ohlcv> history, bool heikinAshiWanted)
        {
            if (!Strategies.StrategyCandles.NeedsRebuild(state, heikinAshiWanted)) return state;
            if (_indicators == null)
            {
                _logger.LogWarning("Strategy evaluation: no indicator service is registered to compute the strategies' series on the bars they read; they read the chart as it is, and a strategy reading Heikin-Ashi signals on a candle chart does not trade.",
                    nameof(StrategyEngine));
                return state;
            }
            return Strategies.StrategyCandles.For(
                _indicators, state, history.ToArray(), heikinAshiWanted,
                (s, ex) => _logger.LogWarning($"Strategy evaluation: {s.Config.IndicatorCode} could not be computed for the strategies: {ex.Message}",
                    nameof(StrategyEngine)));
        }

        /// <summary>
        /// Walks the closed bar against whatever this strategy currently holds and dispatches
        /// the reduce-only exits it earns — the stop, the ladder rungs, and the ATR trail the
        /// backtester has always simulated and the live path used to discard.
        ///
        /// <para>The walk itself is synchronous and happens under <c>_evalGate</c>: the
        /// bookkeeping has to be applied before the next bar can be evaluated, or a stop that
        /// has already fired fires again. Only the placement is dispatched off the gate.</para>
        /// </summary>
        private void RunManagedExits(ActiveStrategy active, Sdk.Models.Ohlcv bar, IReadOnlyList<Sdk.Models.Ohlcv> history)
        {
            if (_positions == null) return;

            var exits = _positions.OnBarClosed(active.InstanceId, bar, history);
            if (exits.Count == 0) return;

            SafeFireAndForget.Run(
                () => _positions.PlaceExitsAsync(exits),
                _msLogger,
                $"ManagedExits_{active.Strategy.Name}");
        }

        private async Task ExecuteSignalAsync(ActiveStrategy active, StrategySignal signal, WorkspaceState state)
        {
            try
            {
                // The venue and symbol of the chart the strategy is bound to. Before 2026-11-05 both
                // were read from the store here, after a thread-pool hop, so the order went to
                // whichever tab was in front by then.
                var chart = active.Chart ?? state.Identity;
                var providerName = chart.Provider;
                if (string.IsNullOrEmpty(providerName)) return;

                // Last line: whatever put this instance in Auto mode, a pyramiding strategy places nothing.
                if (PyramidingRefusal(active.Strategy) is { } pyramiding)
                {
                    AnnounceRefusal(pyramiding);
                    return;
                }

                // ── A signal with no size is not an order ────────────────────────
                // This used to default to 1.0, which on a live venue is one whole BTC,
                // one whole ETH or one whole contract — chosen by nobody, from a strategy
                // that simply did not set the field, in Auto mode with nobody at the
                // keyboard. 1.0 sails under MaxOrderQuantity, so GeneralOrderService's
                // sanity clamp waves it straight through. Refuse it, out loud: a strategy
                // that has not stated a size has not stated an order, and the author needs
                // to hear that rather than discover it in a fill.
                if (signal.Quantity is not double qty || !double.IsFinite(qty) || qty <= 0)
                {
                    _logger.LogError(
                        $"Auto-execute for strategy '{active.Strategy.Name}' refused: the signal carried no quantity.",
                        nameof(StrategyEngine));
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Error,
                        $"{active.Strategy.Name} produced a {signal.Side} signal with no position size, so nothing "
                        + "was placed. The strategy must set Quantity on the signal.", true));
                    return;
                }

                // ── What is already open ─────────────────────────────────────────
                // This path used to place its order knowing nothing about the position the same
                // strategy already held. On a futures venue that pyramids — two positions, one
                // stop between them — and on a spot venue a Sell while flat is a naked sell the
                // exchange refuses. The replay reverses on a counter-signal; so does this now.
                string symbol = chart.Symbol;
                if (_positions != null)
                {
                    var plan = _positions.PlanEntry(active, signal, qty, providerName, symbol);

                    if (plan.Message != null)
                    {
                        _logger.LogInfo(plan.Message, nameof(StrategyEngine));
                        _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Info, plan.Message, false, Channel: AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Event));
                    }

                    if (plan.Disposition == Strategies.StrategyEntryDisposition.AlreadyOpen)
                        return;

                    if (plan.Disposition == Strategies.StrategyEntryDisposition.Reverse && plan.CloseFirst != null)
                    {
                        // Opening the reversed position while the old one is still on is exactly the
                        // pyramid this is here to prevent, so a refused close refuses the entry too.
                        bool closed = await _positions.PlaceExitsAsync(new[] { plan.CloseFirst })
                            .ConfigureAwait(false);
                        if (!closed)
                        {
                            _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Error,
                                $"{active.Strategy.Name} did not open its {signal.Side} position because the "
                                + "existing one could not be closed first.", true));
                            return;
                        }
                    }
                }

                var tradeSignal = new Sdk.Plugins.TradeSignal(
                    Symbol:     symbol,
                    Side:       signal.Side,
                    Quantity:   qty,
                    Type:       signal.OrderType,
                    Price:      signal.LimitPrice,
                    StopLoss:   signal.StopLoss,
                    // The FIRST rung only, and that has not changed: no broker takes a ladder on
                    // one order. What changed is that rungs two and three are no longer dropped —
                    // IStrategyPositionManager holds them and closes their portions as price
                    // reaches them. See ManagedExitRules.
                    TakeProfit: signal.TakeProfit
                );

                var placement = await _orderService.PlaceOrderAsync(providerName, tradeSignal).ConfigureAwait(false);

                // ── Read the answer ──────────────────────────────────────────
                //
                // This call used to discard the return value, which is the same defect
                // QuickTradeExecutor:72 documents having fixed — and it is worse here, because
                // nobody is at the keyboard. A strategy in Auto mode announces its signal on the
                // event bus, then places the order; if the order is refused for want of a price,
                // for want of balance, or because the provider is not connected, the user has
                // heard the signal and will hear nothing else. Believing you hold a position you
                // do not hold is the most expensive wrong belief this application can create.
                if (!placement.Succeeded)
                {
                    _logger.LogError(
                        $"Auto-execute for strategy '{active.Strategy.Name}' was not placed: {placement.Raw}",
                        nameof(StrategyEngine));
                    _eventBus.Publish(new FeedbackRequestEvent(FeedbackType.Error,
                        placement.RefusalAnnouncement(
                            $"{active.Strategy.Name} could not place its {signal.Side} order.",
                            // Nobody is at the keyboard for an auto strategy, so the one thing
                            // that must survive is WHICH strategy — even when the order may
                            // actually be live and "could not place" would be a lie.
                            $"{active.Strategy.Name}'s {signal.Side} order:"), true));
                    return;
                }

                // The order went. Hand the position — and the whole exit plan the order could not
                // carry — to the manager, which walks it against every subsequent bar close.
                // The reference price is the close of the bar the signal was decided on; the real
                // fill replaces it when the venue reports it (OrderFilledEvent), because a
                // breakeven stop anchored on a price nobody traded at is not breakeven.
                RegisterOrderOwner(active.InstanceId, placement.OrderId ?? placement.Raw);

                if (_positions != null)
                {
                    double reference = LastClose(state);
                    // OrderId is null for an ORDER_SUBMITTED acceptance (live, no id). Fall back to
                    // the raw code so the manager still has a stable key for the position, which
                    // is what it had before this was typed.
                    _positions.OpenPosition(active, signal, qty, providerName, symbol, reference,
                        placement.OrderId ?? placement.Raw);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError($"Auto-execute failed for strategy '{active.Strategy.Name}': {ex.Message}",
                    nameof(StrategyEngine), ex);
            }
        }

        /// <summary>The most recent closed price on the workspace, or 0 when there is none.</summary>
        private static double LastClose(WorkspaceState state)
        {
            // The real market's newest close, never a brick edge. CurrentDataIndex indexes the
            // drawn bricks on a brick chart, so it cannot be reused here.
            var data = state.MarketBars;
            return data == null || data.Count == 0 ? 0 : data[^1].Close;
        }

        // ── IStrategyEngine ───────────────────────────────────────────────────

        public string AddStrategy(
            ITradingStrategy strategy,
            IDictionary<string, object>? parameters = null,
            StrategyExecutionMode mode = StrategyExecutionMode.Suggestion,
            string? specId = null,
            string? bindSymbol = null,
            ChartIdentity? bindChart = null)
        {
            var instanceId = Guid.NewGuid().ToString("N");
            var @params = parameters ?? new Dictionary<string, object>();

            if (mode == StrategyExecutionMode.Auto && PyramidingRefusal(strategy) is { } refusal)
            {
                AnnounceRefusal(refusal, FeedbackType.Info);
                mode = StrategyExecutionMode.Suggestion;
            }

            // Initialise with current history: the real bars, never the drawn bricks.
            var state = _store.State;
            strategy.Initialize(state.MarketBars, state, @params);

            // Bind the instance to the chart it was started on. The foreground engine
            // evaluates it only while that symbol is focused; a background workspace
            // monitor picks it up while the symbol is NOT focused — one driver at a
            // time (see BackgroundWorkspaceMonitor). Empty symbol (blank chart) keeps
            // the legacy always-evaluate behaviour.
            string? boundSymbol = bindSymbol
                ?? (string.IsNullOrWhiteSpace(state.SymbolDisplayName) ? null : state.SymbolDisplayName);
            // The whole chart, so a second tab on the same symbol (another venue or timeframe) is
            // not this strategy's chart (StrategyBinding). A restore of an older save names only a
            // symbol, and stays bound by it rather than being bound to whatever chart is up.
            ChartIdentity? boundChart = bindChart
                ?? (bindSymbol == null && boundSymbol != null && !string.IsNullOrWhiteSpace(state.Identity.Symbol)
                    ? state.Identity : null);

            var active = new ActiveStrategy(instanceId, strategy, @params, mode, IsPaused: false, boundSymbol, specId,
                boundChart);
            _activeStrategies = _activeStrategies.Add(active);

            // A restart rebuilds every strategy flat. If this spec had a position open when the
            // process died, the broker still holds it — re-attach it here, BEFORE the first bar
            // can be evaluated, or the same conditions open a second one on top of the first with
            // the original order's stop the only protection either has.
            _positions?.Adopt(instanceId, specId);

            _logger.LogInfo($"Strategy '{strategy.Name}' added (id={instanceId}, mode={mode}, symbol={boundSymbol ?? "any"}, chart={(boundChart is { } c ? $"{c.Provider} {c.Symbol} {c.Timeframe}" : "any")})", nameof(StrategyEngine));
            return instanceId;
        }

        public void RemoveStrategy(string instanceId)
        {
            // Under _evalGate: OnStop must not run concurrently with OnBar on the same
            // instance (strategies are stateful), and the signal dictionaries are only safe
            // to mutate while the live bar-close evaluation — which runs on a threadpool
            // thread and also writes them — is not in flight.
            lock (_evalGate)
            {
                var active = _activeStrategies.FirstOrDefault(a => a.InstanceId == instanceId);
                if (active == null) return;

                StopStrategy(active.Strategy);
                ReleaseStrategy(active.Strategy);
                _activeStrategies = _activeStrategies.RemoveAll(a => a.InstanceId == instanceId);
                _pendingSignals.Remove(instanceId);
                _lastSignalBars.Remove(instanceId);
                // Removing the strategy stops the managed exits, so the record must go too —
                // otherwise it is persisted forever and re-adopted by the next instance of the
                // same spec, which would run a stop against a position the user has since closed.
                _positions?.Forget(instanceId);
            }
        }

        public void PauseStrategy(string instanceId, bool paused)
        {
            _activeStrategies = _activeStrategies.Select(a =>
                a.InstanceId == instanceId ? a with { IsPaused = paused } : a
            ).ToImmutableList();
        }

        public void SetExecutionMode(string instanceId, StrategyExecutionMode mode)
        {
            if (mode == StrategyExecutionMode.Auto)
            {
                var target = _activeStrategies.FirstOrDefault(a => a.InstanceId == instanceId);
                if (target != null && PyramidingRefusal(target.Strategy) is { } refusal)
                {
                    AnnounceRefusal(refusal);
                    return;
                }
            }
            _activeStrategies = _activeStrategies.Select(a =>
                a.InstanceId == instanceId ? a with { ExecutionMode = mode } : a
            ).ToImmutableList();
        }

        public void Dispose()
        {
            _dataManager.DataUpdated -= OnDataUpdated;
            _fillSub.Dispose();
            if (_positions != null) _positions.ExitOrderPlaced -= RegisterOrderOwner;
            if (_feedHub != null)
                _feedHub.FocusedFeedUpdated -= OnFocusedFeedUpdated;

            // Unsubscribing above stops new evaluations being dispatched, but one may still
            // be running on a threadpool thread; take _evalGate so OnStop waits for it rather
            // than racing OnBar on the same (stateful) strategy instance.
            lock (_evalGate)
            {
                foreach (var active in _activeStrategies)
                {
                    StopStrategy(active.Strategy);
                    ReleaseStrategy(active.Strategy);
                }
            }
        }

        /// <summary>
        /// The strategy's own teardown, which is allowed to fail.
        ///
        /// <para>
        /// A script strategy's <c>OnStop</c> is a round trip to a worker process, so it now throws
        /// for reasons that have nothing to do with the strategy's code — a worker the memory
        /// quota already killed, a pipe that broke. Letting that escape would abandon the rest of
        /// the removal (the worker never released, the managed position never forgotten) or, in
        /// <see cref="Dispose"/>, leave every strategy after this one running. Teardown reports
        /// and continues.
        /// </para>
        /// </summary>
        private void StopStrategy(ITradingStrategy strategy)
        {
            try { strategy.OnStop(); }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    $"Strategy '{strategy.Name}' threw from OnStop; carrying on with its teardown: {ex.Message}",
                    nameof(StrategyEngine));
            }
        }

        /// <summary>
        /// Releases whatever a strategy instance is holding beyond its own memory.
        ///
        /// <para>
        /// A script strategy is a proxy for code running in the sandbox worker, and dropping the
        /// reference does not end that process — it sits there holding one of the sixteen
        /// concurrency slots until the app exits, and a user who adds and removes four scripts a
        /// day runs out of slots without ever being told why. <c>OnStop</c> is the strategy's own
        /// teardown and deliberately does NOT kill the worker (the causality probe calls it
        /// between runs); this is the separate step that does.
        /// </para>
        /// </summary>
        private void ReleaseStrategy(ITradingStrategy strategy)
        {
            if (strategy is not IAsyncDisposable disposable) return;

            // Fire-and-forget: the worker's own DisposeAsync sends Shutdown, waits out a one
            // second grace window and then kills the process. Blocking a strategy removal — which
            // can run from the UI thread — on that is not worth the certainty.
            SafeFireAndForget.Run(
                async () => await disposable.DisposeAsync().ConfigureAwait(false),
                _msLogger,
                $"ReleaseStrategy_{strategy.Name}");
        }
    }
}
