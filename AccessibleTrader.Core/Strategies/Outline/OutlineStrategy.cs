using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.MarketEvents;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Core.Strategies.BuiltIn;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Sdk.Trading;

namespace AccessibleTrader.Core.Strategies.Outline;

/// <summary>
/// A strategy that takes the backtester's run settings and says what it skipped. The backtester
/// asks for both: it hands over AllowReverseOnSignal and SameSideSignal before the run, and adds
/// <see cref="RunNotes"/> to the result's notes after it.
/// </summary>
public interface IOutlineRunHost
{
    void UseRunSettings(bool allowReverseOnSignal, SameSideSignal sameSideSignal);
    IReadOnlyList<string> RunNotes { get; }
}

/// <summary>
/// Runs a <see cref="StrategyOutline"/> as orders (docs/STRATEGY_DESIGN.md section 14.10). Every
/// entry has its own setup state, the one <c>ConfigurableStrategy</c> keeps for a saved spec:
/// inactive, armed (waiting for its legacy entry trigger) and active. When an entry signals, it
/// gives the context an entry order of its type, then its exits as brackets: one stop order, one
/// order per target rung, plus the exit-after-bars and exit-on-condition checks made on each bar.
/// The limits decide whether the entry is given at all and say why in <see cref="RunNotes"/>.
///
/// <para>An outline migrated from a saved spec gives the same trades here as the spec gives
/// through <c>ConfigurableStrategy</c> and the signal adapter; the golden cases prove it.</para>
/// </summary>
public sealed class OutlineStrategy : ITradingStrategy, IRunnableStrategy, IReadsHeikinAshiSignals, IOutlineRunHost
{
    private enum SetupState { Inactive, Armed, Active }

    private sealed class EntryState
    {
        public SetupState State;
        public ResolvedRiskPlan? ArmedPlan;
        public int MostRungs;
        public int? WaitingBars;           // bars a resting order has waited; null when none is resting
        public bool NoPlanSaid;

        // The setup bookkeeping ConfigurableStrategy keeps, one set per entry.
        public int BarsSinceArmed;
        public int BarsSinceFirstConfirm;
        public Dictionary<string, bool> LastLeaves = new();
        public string? LastResolveFailureSaid;
        public bool AutoPromotionSaid;
        public bool StopOrderSaid;
    }

    private readonly StrategyOutline _outline;
    private readonly OutlineConditionEvaluator _evaluator;
    private readonly IRiskPlanResolver _resolver;
    private readonly string[] _entryIds;
    private readonly RiskPlan?[] _plans;
    private readonly bool[] _hasStop;
    private readonly bool[] _hasTargets;
    private readonly bool[] _purePulse;
    private readonly Dictionary<string, ConditionLeaf> _leafById = new(StringComparer.Ordinal);
    private readonly bool _hasMinRewardRisk;

    private EntryState[] _states = Array.Empty<EntryState>();
    private readonly Dictionary<string, int> _skips = new();
    private readonly List<string> _skipOrder = new();
    private readonly List<string> _once = new();

    // The market's own clock (14.10 item 18): trading hours and the day of "trades a day" and
    // "daily loss" are read on it. UTC until the run says otherwise.
    private TimeZoneInfo _clock = TimeZoneInfo.Utc;
    private TimeZoneInfo _marketClock = TimeZoneInfo.Utc;
    private TimeZoneInfo? _clockOverride;

    private bool _allowReverse = true;
    private SameSideSignal _sameSide = SameSideSignal.CloseAndReopen;

    private List<Ohlcv>? _heikinAshiHistory;
    private double _signalConfidence = 1.0;

    // What the setup events and the first-call speech need. All optional: an outline built with
    // the three-argument constructor says nothing and waits for nothing, as it always did.
    private readonly IEventBus? _eventBus;
    private readonly string _instanceId;
    private readonly IMultiTimeframeDataService? _mtf;
    private readonly ISignalCatalog? _catalog;
    private readonly int _liveWarmupBars;
    private readonly Func<double?>? _accountEquity;

    // HTF warm-up, as ConfigurableStrategy keeps it (STRATEGY_DESIGN 14.10 item 17).
    private readonly List<Task> _prewarmTasks = new();
    private volatile bool _prewarmComplete;
    private volatile bool _prewarmNotified;
    private bool _hasHtfLeaves;
    private volatile bool _liveWarmupNotified;
    private bool _retiredNotified;
    private bool _heikinAshiMissingNotified;
    private bool _unenforcedLimitsNotified;

    // Limit bookkeeping.
    private int _lastIndex = -1;
    private DateTime _lastBarDate;
    private int? _lastLossBar;
    private readonly Dictionary<DateTime, int> _entriesByDay = new();

    public OutlineStrategy(
        StrategyOutline outline,
        OutlineConditionEvaluator evaluator,
        IRiskPlanResolver resolver,
        IEventBus? eventBus = null,
        string? instanceId = null,
        IMultiTimeframeDataService? mtf = null,
        ISignalCatalog? catalog = null,
        int liveWarmupBars = 0,
        Func<double?>? accountEquity = null)
    {
        _outline = outline;
        _evaluator = evaluator;
        _resolver = resolver;
        _eventBus = eventBus;
        _instanceId = instanceId ?? outline.Id;
        _mtf = mtf;
        _catalog = catalog;
        _liveWarmupBars = Math.Max(0, liveWarmupBars);
        _accountEquity = accountEquity;
        foreach (var condition in outline.Conditions)
            foreach (var member in condition.Members)
                if (member.Signal != null) _leafById.TryAdd(member.Signal.Id, member.Signal);
        _entryIds = outline.Entries.Select(e => e.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        _plans = new RiskPlan?[outline.Entries.Count];
        _hasStop = new bool[_plans.Length];
        _hasTargets = new bool[_plans.Length];
        for (int i = 0; i < _plans.Length; i++)
        {
            var exits = outline.Entries[i].Exits;
            _hasStop[i] = exits.Any(e => e.Kind == OutlineExitKind.Stop && e.Stop != null);
            _hasTargets[i] = exits.Any(e => e.Kind == OutlineExitKind.Targets && e.Rungs is { Count: > 0 });
            try { _plans[i] = OutlineMigrator.BuildRiskPlan(outline, outline.Entries[i], allowNoStop: true); }
            catch (InvalidOperationException) { _plans[i] = null; }
        }
        _hasMinRewardRisk = outline.Limits.Any(l => l.Kind == OutlineLimitKind.MinRewardRisk);
        _purePulse = outline.Entries.Select(e => IsPurePulse(outline, e.WhenCondition)).ToArray();
        Properties = new StrategyProperties(
            Capital: outline.Properties.NotionalEquity,
            SizeMode: SizeMode.FixedQuantity,
            SizeValue: 1.0,
            PyramidingLimit: Math.Max(1, outline.Properties.PyramidingLimit),
            FillRules: outline.Properties.FillRules);
        _states = NewStates();
    }

    public StrategyOutline Outline => _outline;
    public StrategyProperties Properties { get; private set; }

    /// <summary>Fills market orders at the bar's close instead of the next open. Internal: the outline has no setting for it yet, so only a test or a later outline property sets it.</summary>
    internal void UseFillOnBarClose(bool on) => Properties = Properties with { FillOnBarClose = on };
    public bool SignalsOnHeikinAshi => _outline.Properties.SignalsOnHeikinAshi;

    // ----- ITradingStrategy: identity only; the orders are placed through IRunnableStrategy -----

    public string Id => _outline.Id;
    public string Name => _outline.Name;
    public string Description => _outline.Description;
    public StrategyComplexityLevel Complexity => StrategyComplexityLevel.Advanced;
    public IReadOnlyList<StrategyParameter> Parameters { get; } = Array.Empty<StrategyParameter>();

    public void Initialize(IReadOnlyList<Ohlcv> history, WorkspaceState state, IDictionary<string, object> parameterValues)
    {
        // The run's market is the chart's (the workspace state). A host that knows better calls UseClock.
        _marketClock = MarketEventChartZone.For(state.SelectedMarketType);
        _clock = _clockOverride ?? _marketClock;
        _states = NewStates();
        _skips.Clear();
        _skipOrder.Clear();
        _once.Clear();
        _heikinAshiHistory = null;
        _lastIndex = -1;
        _lastLossBar = null;
        _entriesByDay.Clear();
        _heikinAshiMissingNotified = false;
        _liveWarmupNotified = false;
        _unenforcedLimitsNotified = false;
        StartHtfPrewarm(history, state);
    }

    // ----- Higher-timeframe warm-up (the same rules ConfigurableStrategy applies) -------------------

    /// <summary>Every signal any condition of the outline holds, in the order the conditions list them.</summary>
    private IEnumerable<ConditionLeaf> AllSignals() =>
        _outline.Conditions.SelectMany(c => c.Members).Where(m => m.Signal != null).Select(m => m.Signal!);

    private void StartHtfPrewarm(IReadOnlyList<Ohlcv> history, WorkspaceState state)
    {
        _prewarmTasks.Clear();
        _prewarmComplete = false;
        _prewarmNotified = false;
        var signals = AllSignals().ToList();
        _hasHtfLeaves = signals.Any(l => !string.IsNullOrEmpty(l.Timeframe));

        if (_mtf != null && _hasHtfLeaves)
        {
            string market = state.Identity.Market ?? string.Empty;
            string provider = state.Identity.Provider ?? string.Empty;
            string symbol = state.Identity.Symbol ?? string.Empty;
            int prewarmCount = Math.Max(200, history?.Count ?? 200);

            var seenIndicator = new HashSet<(string tf, string code)>();
            var seenTimeframe = new HashSet<string>();
            foreach (var leaf in signals.Where(l => !string.IsNullOrEmpty(l.Timeframe)))
            {
                seenTimeframe.Add(leaf.Timeframe!);
                var desc = _catalog?.GetById(leaf.SignalDescriptorId);
                if (desc != null && !string.IsNullOrEmpty(desc.IndicatorCode))
                    seenIndicator.Add((leaf.Timeframe!, desc.IndicatorCode));
            }
            foreach (var (tf, code) in seenIndicator)
                _prewarmTasks.Add(_mtf.PrewarmIndicatorAsync(market, provider, symbol, tf, code,
                    new Dictionary<string, object>(), prewarmCount));
            foreach (var tf in seenTimeframe)
                _prewarmTasks.Add(_mtf.GetBarsAsync(market, provider, symbol, tf, prewarmCount));

            // A leaf bound to one instance of its indicator, and the line a crosses-line leaf
            // crosses on a higher timeframe, as ConfigurableStrategy prewarms them.
            if (_catalog != null)
            {
                var all = new ConditionGroup("outline-signals", LogicOperator.And, signals.Cast<ConditionNode>().ToList());
                foreach (var need in ConditionEvaluator.TimeframeNeeds(all, _catalog))
                {
                    if (need.Parameters is not { Count: > 0 } && !need.IsCrossedLine) continue;
                    if (ConditionEvaluator.IsPriceCode(need.Descriptor.IndicatorCode))
                    {
                        _prewarmTasks.Add(_mtf.GetBarsAsync(market, provider, symbol, need.Timeframe, prewarmCount));
                        continue;
                    }
                    var parameters = new Dictionary<string, object>();
                    if (need.Parameters != null)
                        foreach (var kv in need.Parameters) parameters[kv.Key] = kv.Value;
                    _prewarmTasks.Add(_mtf.PrewarmIndicatorAsync(market, provider, symbol, need.Timeframe,
                        need.Descriptor.IndicatorCode, parameters, prewarmCount));
                }
            }
        }

        if (!_hasHtfLeaves || _prewarmTasks.Count == 0) _prewarmComplete = true;
    }

    /// <summary>True once every higher-timeframe prewarm task started in Initialize has completed (or there were none).</summary>
    public bool IsPrewarmComplete
    {
        get
        {
            if (_prewarmComplete) return true;
            if (_prewarmTasks.Count == 0) { _prewarmComplete = true; return true; }
            foreach (var t in _prewarmTasks)
                if (!t.IsCompleted) return false;
            _prewarmComplete = true;
            return true;
        }
    }

    // ----- Setup events and speech (the same words ConfigurableStrategy uses) ---------------------

    /// <summary>The name an entry's events carry: the outline's, and for an outline with several entries, "Name, Entry 2".</summary>
    private string EventName(int slot) =>
        _outline.Entries.Count <= 1 ? _outline.Name : $"{_outline.Name}, {OutlinePlaces.Entry(_outline.Entries[slot])}";

    private string EventInstance(int slot) =>
        _outline.Entries.Count <= 1 ? _instanceId : $"{_instanceId}:{_outline.Entries[slot].Number}";

    private void Say(FeedbackType type, string message, AccessibleTrader.Core.Services.Accessibility.SpeechChannel? channel = null)
    {
        if (_eventBus == null) return;
        if (channel is { } c) _eventBus.Publish(new FeedbackRequestEvent(type, message, Channel: c));
        else _eventBus.Publish(new FeedbackRequestEvent(type, message));
    }

    private string? RetiredLeafReason(string conditionName, HashSet<string> seen)
    {
        if (_catalog == null || !seen.Add(conditionName)) return null;
        var condition = _outline.Conditions.FirstOrDefault(c => string.Equals(c.Name, conditionName, StringComparison.OrdinalIgnoreCase));
        if (condition == null) return null;
        foreach (var member in condition.Members)
        {
            if (member.Signal != null)
            {
                foreach (var id in new[] { member.Signal.SignalDescriptorId, member.Signal.SecondSignalDescriptorId })
                    if (!string.IsNullOrEmpty(id) && _catalog.GetById(id) == null && _catalog.RefusalReason(id) is { } why)
                        return why;
            }
            if (!string.IsNullOrWhiteSpace(member.ConditionName)
                && RetiredLeafReason(member.ConditionName!, seen) is { } found)
                return found;
        }
        return null;
    }

    private static string? RetiredRiskReason(RiskPlan? risk)
    {
        if (risk == null) return null;
        if (risk.Stop?.Kind == StopSourceKind.BelowComponent
            && Core.Services.Indicators.RetiredIndicators.SignalReason($"{risk.Stop.IndicatorCode}.{risk.Stop.ComponentName}") is { } stopWhy)
            return $"has a stop that can never be placed: {stopWhy}";
        foreach (var rung in risk.TpLadder ?? Array.Empty<TpLadderRung>())
            if (rung.Kind == TargetSourceKind.AtComponent
                && Core.Services.Indicators.RetiredIndicators.SignalReason($"{rung.IndicatorCode}.{rung.ComponentName}") is { } tpWhy)
                return $"has a profit target that can never be placed: {tpWhy}";
        return null;
    }

    private static string DescribeTrigger(EntryTrigger trigger) => trigger.Kind switch
    {
        EntryTriggerKind.OnPullbackToLevel => $"Waiting for pullback to {trigger.LevelPrice:F4}.",
        EntryTriggerKind.OnBreakoutOf => $"Waiting for breakout of {trigger.LevelPrice:F4}.",
        EntryTriggerKind.OnNextNCandleClose => $"Waiting for {trigger.NCandles} confirming candle closes.",
        _ => "Entry pending."
    };

    /// <summary>
    /// The first-call checks, before anything is evaluated. Returns true when this bar must not be
    /// evaluated at all: a live chart that has not loaded enough bars, or whose higher-timeframe
    /// data is still being fetched. A backtest is never held back, and says nothing.
    /// </summary>
    private bool HeldBack(IReadOnlyList<Ohlcv> history, WorkspaceState state)
    {
        bool publish = !state.IsBacktesting;

        if (!_retiredNotified)
        {
            _retiredNotified = true;
            if (publish)
            {
                for (int i = 0; i < _outline.Entries.Count; i++)
                {
                    var entry = _outline.Entries[i];
                    if (RetiredLeafReason(entry.WhenCondition, new HashSet<string>(StringComparer.OrdinalIgnoreCase)) is { } retired)
                        Say(FeedbackType.Error,
                            $"Strategy '{EventName(i)}' has a condition that can never be true: {retired}. Edit the strategy to replace it.");
                    if (RetiredRiskReason(_plans[i]) is { } risk)
                        Say(FeedbackType.Error, $"Strategy '{EventName(i)}' {risk}. Edit the strategy to replace it.");
                }
            }
        }

        int barsToEvaluate = _liveWarmupBars + 1;
        if (publish && _liveWarmupBars > 0 && history.Count < barsToEvaluate)
        {
            if (!_liveWarmupNotified)
            {
                _liveWarmupNotified = true;
                Say(FeedbackType.Info,
                    $"Strategy '{_outline.Name}': indicators warming up \u2014 {history.Count} of " +
                    $"{barsToEvaluate} bars loaded. Signals begin once warm.",
                    AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Event);
            }
            return true;
        }

        if (_hasHtfLeaves && !IsPrewarmComplete && publish)
        {
            if (!_prewarmNotified)
            {
                _prewarmNotified = true;
                Say(FeedbackType.Info,
                    $"Strategy '{_outline.Name}': higher-timeframe data still warming up. Setups will begin firing once cache is ready.",
                    AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Event);
            }
            return true;
        }
        return false;
    }
    /// <summary>
    /// The live engine's way in (Suggestion and Auto on a chart). It asks for one signal a bar, so the
    /// outline runs its normal per-bar work against a recording context that holds no position, and the
    /// first entry it gives, with that entry's stop and targets, becomes the signal. The events and the
    /// speech are made by the same code the backtest runs, so the two cannot drift apart.
    /// A live signal cannot know the account's fills, so the limits that need them (daily loss, drawdown,
    /// waiting after a loss, trades a day) are not applied here; the strategy says so once.
    /// </summary>
    public StrategySignal? OnBar(Ohlcv newBar, IReadOnlyList<Ohlcv> history, WorkspaceState state)
    {
        SayUnenforcedLimitsOnce(state);
        double equity = _accountEquity?.Invoke() ?? Properties.Capital;
        var capture = new CaptureContext(Properties, equity);
        OnBar(capture, new StrategyMarket(newBar, history, state, history.Count - 1));
        return ToSignal(capture);
    }

    private void SayUnenforcedLimitsOnce(WorkspaceState state)
    {
        if (_unenforcedLimitsNotified || state.IsBacktesting) return;
        var names = new List<string>();
        foreach (var limit in _outline.Limits)
        {
            string? name = limit.Kind switch
            {
                OutlineLimitKind.MaxDailyLoss => "the daily loss limit",
                OutlineLimitKind.MaxDrawdownHalt => "the drawdown limit",
                OutlineLimitKind.WaitBarsAfterLoss => "the wait after a loss",
                OutlineLimitKind.MaxTradesPerDay => "the trades a day limit",
                _ => null
            };
            if (name != null && !names.Contains(name)) names.Add(name);
        }
        _unenforcedLimitsNotified = true;
        if (names.Count == 0) return;
        Say(FeedbackType.Info,
            $"Strategy '{_outline.Name}': {string.Join(", ", names)} " +
            $"{(names.Count == 1 ? "is" : "are")} applied in backtests only. A live suggestion cannot see your account's fills, so it does not apply {(names.Count == 1 ? "it" : "them")}.",
            AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Event);
    }

    private StrategySignal? ToSignal(CaptureContext capture)
    {
        var entry = capture.Entries.FirstOrDefault();
        if (entry == null) return null;

        if (entry.Kind is OrderKind.Stop or OrderKind.StopLimit)
        {
            var slotEntry = _outline.Entries.FirstOrDefault(e => e.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) == entry.Id);
            string name = slotEntry != null ? OutlinePlaces.Entry(slotEntry) : "An entry";
            Once($"{name} was not given live: stop orders are not placed from a live suggestion.");
            if (!_unsupportedOrderSaid)
            {
                _unsupportedOrderSaid = true;
                Say(FeedbackType.Alert, $"Strategy '{_outline.Name}': {name} is a stop order. Live suggestions place market and limit orders only, so it was not given.");
            }
            return null;
        }

        var stop = capture.Exits.FirstOrDefault(e => e.FromEntry == entry.Id && e.LossPrice != null);
        var rungs = capture.Exits.Where(e => e.FromEntry == entry.Id && e.ProfitPrice != null && e.LossPrice == null).ToList();
        var ladder = rungs.Select(r => r.ProfitPrice!.Value).ToList();
        var portions = rungs.Select(r => r.Portion).ToList();
        return new StrategySignal(
            Side: entry.Side,
            OrderType: entry.Kind == OrderKind.Limit ? OrderType.Limit : OrderType.Market,
            Quantity: entry.Quantity,
            LimitPrice: entry.Limit,
            StopLoss: stop?.LossPrice,
            TakeProfit: ladder.Count > 0 ? ladder[0] : null,
            Rationale: entry.Comment ?? "",
            Confidence: _signalConfidence,
            TpLadder: ladder,
            TpClosePortions: portions,
            StopAdjust: stop?.AfterFirstTarget ?? StopAdjustOnTp1.None,
            TrailAtrPeriod: stop?.Trail?.AtrPeriod ?? 14,
            TrailAtrMultiple: stop?.Trail?.AtrMultiple ?? 1.5);
    }

    /// <summary>Takes the orders an outline gives on one live bar. It holds no position and never fills anything.</summary>
    private sealed class CaptureContext : IStrategyContext
    {
        private readonly double _equity;
        public CaptureContext(StrategyProperties properties, double equity) { Properties = properties; _equity = equity; }
        public List<EntryOrder> Entries { get; } = new();
        public List<ExitOrder> Exits { get; } = new();
        public void Entry(EntryOrder order) => Entries.Add(order);
        public void Exit(ExitOrder order) => Exits.Add(order);
        public void Close(CloseOrder order) { }
        public void Cancel(CancelOrder order) { }
        public void CloseAll(string? comment = null) { }
        public void SetRiskLimit(RiskLimit limit) { }
        public double PositionSize => 0;
        public double AveragePrice => 0;
        public double Equity => _equity;
        public double OpenProfit => 0;
        public int OpenTradeCount => 0;
        public IReadOnlyList<TradeInfo> OpenTrades { get; } = Array.Empty<TradeInfo>();
        public IReadOnlyList<TradeInfo> ClosedTrades { get; } = Array.Empty<TradeInfo>();
        public StrategyProperties Properties { get; }
    }

    private bool _unsupportedOrderSaid;
    public void OnOrderFilled(OrderUpdate fill) { }
    public void OnStop() { }
    public StrategyMetrics GetMetrics() => new(0, 0, 0, 0, 0, 0);

    /// <summary>The clock the hours and the day are read on. Overrides the market the run starts with. Null goes back to the market's own.</summary>
    public void UseClock(TimeZoneInfo? clock)
    {
        _clockOverride = clock;
        _clock = clock ?? _marketClock;
    }

    /// <summary>The clock in use: the market's (New York for stock, index, options, futures and bonds), otherwise UTC.</summary>
    public TimeZoneInfo Clock => _clock;

    private DateTime OnClock(DateTime utc) =>
        ReferenceEquals(_clock, TimeZoneInfo.Utc)
            ? utc
            : TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _clock);

    public void UseRunSettings(bool allowReverseOnSignal, SameSideSignal sameSideSignal)
    {
        _allowReverse = allowReverseOnSignal;
        _sameSide = sameSideSignal;
    }

    /// <summary>"Entry 2 was skipped 5 times: pyramiding limit 2." and the like, in the order first met.</summary>
    public IReadOnlyList<string> RunNotes
    {
        get
        {
            var notes = new List<string>(_once);
            foreach (var reason in _skipOrder)
            {
                int n = _skips[reason];
                notes.Add(n == 1 ? reason : reason.Replace("was skipped:", $"was skipped {n} times:"));
            }
            return notes;
        }
    }

    private EntryState[] NewStates() => _outline.Entries.Select(_ => new EntryState()).ToArray();

    // ----- IRunnableStrategy ------------------------------------------------------------------

    public void OnBar(IStrategyContext ctx, StrategyMarket market)
    {
        _lastIndex = market.Index;
        _lastBarDate = market.Bar.Date;
        bool publish = !market.State.IsBacktesting && _eventBus != null;
        if (HeldBack(market.History, market.State)) return;
        GiveRiskLimits(ctx);

        // The state the conditions read: Heikin-Ashi when the outline says so.
        IReadOnlyList<Ohlcv> signalHistory = market.History;
        WorkspaceState signalState = market.State;
        bool haMissing = false;
        if (SignalsOnHeikinAshi)
        {
            if (StrategyCandles.SignalState(market.State) is { } haState)
            {
                signalState = haState;
                signalHistory = HeikinAshiHistory(market.History);
            }
            else
            {
                haMissing = true;
                string haWords = $"Strategy '{_outline.Name}' reads Heikin-Ashi signals and none were computed for it. It will not trade until they are.";
                Once(haWords);
                if (!_heikinAshiMissingNotified)
                {
                    _heikinAshiMissingNotified = true;
                    if (publish) Say(FeedbackType.Error, haWords);
                }
            }
        }

        CancelWaitingOrders(ctx);
        CloseByBarsAndCondition(ctx, market, signalHistory, signalState, haMissing);

        if (haMissing) return;

        for (int i = 0; i < _outline.Entries.Count; i++)
        {
            var entry = _outline.Entries[i];
            var plan = _plans[i];
            if (plan == null)
            {
                Once($"{OutlinePlaces.Entry(entry)} was not run: it has no size.");
                continue;
            }

            var eval = _evaluator.EvaluateDetailed(_outline, entry.WhenCondition, signalHistory, signalState);
            var st = _states[i];
            var leafNow = eval.LeafResults ?? new Dictionary<string, bool>();

            // Signals that went from true to false since the last bar are dropouts, even when the
            // condition as a whole is still true. A tree of one-bar pulses drops out by nature
            // every bar, so it says nothing.
            if (publish && !_purePulse[i])
            {
                var dropped = new List<string>();
                foreach (var (leafId, wasTrue) in st.LastLeaves)
                {
                    bool nowTrue = leafNow.TryGetValue(leafId, out var v) && v;
                    if (wasTrue && !nowTrue && _leafById.TryGetValue(leafId, out var leaf))
                        dropped.Add(_catalog?.GetById(leaf.SignalDescriptorId)?.DisplayLabel ?? leafId);
                }
                if (dropped.Count > 0)
                    _eventBus!.Publish(new SetupDroppedEvent(
                        StrategyName: EventName(i), InstanceId: EventInstance(i), DroppedLeafLabels: dropped,
                        SetupStillActive: eval.Result && st.State != SetupState.Inactive,
                        Symbol: market.State.SymbolDisplayName));
            }
            st.LastLeaves = new Dictionary<string, bool>(leafNow);

            if (!eval.Result)
            {
                st.State = SetupState.Inactive;
                st.ArmedPlan = null;
                st.BarsSinceArmed = 0;
                st.BarsSinceFirstConfirm = 0;
                continue;
            }

            ResolvedRiskPlan? plannedFor = null;
            string rationale;
            if (st.State == SetupState.Armed && st.ArmedPlan != null)
            {
                st.BarsSinceArmed++;
                if (!TriggerFired(plan.Entry, entry.Side, market.History, signalHistory))
                {
                    if (publish) _eventBus!.Publish(new SetupReconfirmedEvent(
                        StrategyName: EventName(i), InstanceId: EventInstance(i), Side: entry.Side,
                        BarsSinceFirstConfirm: st.BarsSinceArmed, Symbol: market.State.SymbolDisplayName));
                    continue;
                }
                st.State = SetupState.Active;
                st.BarsSinceFirstConfirm = 0;
                plannedFor = st.ArmedPlan;
                double trig = TriggerPrice(plan.Entry, market.History);
                rationale = $"Entry trigger fired at {trig:F4}.";
                if (publish) _eventBus!.Publish(new SetupEntryReachedEvent(
                    StrategyName: EventName(i), InstanceId: EventInstance(i), Side: entry.Side,
                    TriggerPrice: trig, BarsArmed: st.BarsSinceArmed, Symbol: market.State.SymbolDisplayName));
            }
            else if (st.State == SetupState.Active)
            {
                st.BarsSinceFirstConfirm++;
                if (publish) _eventBus!.Publish(new SetupReconfirmedEvent(
                    StrategyName: EventName(i), InstanceId: EventInstance(i), Side: entry.Side,
                    BarsSinceFirstConfirm: st.BarsSinceFirstConfirm, Symbol: market.State.SymbolDisplayName));
                continue;
            }
            else
            {
                // An entry with both a stop and targets resolves as it always did. One without
                // either is worked out without inventing it (14.10 item 16).
                string? whyNot;
                // A run sizes against the plan's own notional; only a live chart reads the account.
                double? equity = market.State.IsBacktesting ? null : _accountEquity?.Invoke();
                var resolved = _hasStop[i] && _hasTargets[i]
                    ? _resolver.Resolve(plan, entry.Side, market.History, market.State, equity, out whyNot)
                    : _resolver.ResolveOpen(plan, entry.Side, market.History, market.State, equity, _hasStop[i], _hasTargets[i], out whyNot);
                if (resolved == null)
                {
                    if (whyNot != null && publish && whyNot != st.LastResolveFailureSaid)
                    {
                        st.LastResolveFailureSaid = whyNot;
                        Say(FeedbackType.Alert, $"Strategy '{EventName(i)}': setup skipped, {whyNot}.");
                    }
                    if (whyNot != null) Once($"{OutlinePlaces.Entry(entry)}: setup skipped, {whyNot}.");
                    else if (_hasMinRewardRisk && _hasStop[i] && _hasTargets[i]) Skip($"{EntryName(entry)} was skipped: reward to risk below the limit");
                    continue;
                }

                bool immediate = plan.Entry.Kind == EntryTriggerKind.Immediate || _purePulse[i];
                if (_purePulse[i] && plan.Entry.Kind != EntryTriggerKind.Immediate && !st.AutoPromotionSaid && publish)
                {
                    st.AutoPromotionSaid = true;
                    Say(FeedbackType.Alert,
                        $"Strategy '{EventName(i)}': entry trigger overridden from {plan.Entry.Kind} to Immediate because every condition is a one-bar pulse. Edit the strategy to set Immediate explicitly, or add a persistent condition so the trigger can resolve.");
                }
                if (!immediate)
                {
                    st.State = SetupState.Armed;
                    st.BarsSinceArmed = 0;
                    st.ArmedPlan = resolved;
                    if (publish) _eventBus!.Publish(new SetupArmedEvent(
                        StrategyName: EventName(i), InstanceId: EventInstance(i), Side: entry.Side,
                        TriggerDescription: DescribeTrigger(plan.Entry), ResolvedPlan: resolved,
                        Symbol: market.State.SymbolDisplayName));
                    continue;
                }

                st.State = SetupState.Active;
                st.BarsSinceFirstConfirm = 0;
                plannedFor = resolved;
                string normalized = eval.MaxScore > 0 ? (eval.Score / eval.MaxScore).ToString("F2") : "1.00";
                string targets = resolved.TpPrices.Count == 1
                    ? $"target {resolved.TpPrices[0]:F4}"
                    : string.Join(", ", resolved.TpPrices.Select((tp, k) => $"target {k + 1} {tp:F4}"));
                if (!_hasStop[i] || !_hasTargets[i])
                {
                    // No ratio without both a stop and a target; say only what there is.
                    var parts = new List<string> { $"Entry {resolved.EntryPrice:F4}" };
                    if (_hasStop[i]) parts.Add($"stop {resolved.StopPrice:F4}");
                    if (resolved.TpPrices.Count > 0) parts.Add(targets);
                    rationale =
                        $"{(entry.Side == OrderSide.Buy ? "Long" : "Short")} setup, {_outline.Name}, score {normalized}. " +
                        string.Join(", ", parts) + ". " + resolved.Notes;
                }
                else
                rationale =
                    $"{(entry.Side == OrderSide.Buy ? "Long" : "Short")} setup, {_outline.Name}, score {normalized}. " +
                    $"Entry {resolved.EntryPrice:F4}, stop {resolved.StopPrice:F4}, {targets} " +
                    $"(R:R {resolved.RewardRiskRatio:F2}). " +
                    resolved.Notes;

                if (publish) _eventBus!.Publish(new SetupConfirmedEvent(
                    StrategyName: EventName(i), InstanceId: EventInstance(i), Side: entry.Side,
                    Rationale: rationale, ResolvedPlan: resolved, Symbol: market.State.SymbolDisplayName));
            }

            _signalConfidence = eval.MaxScore > 0 ? eval.Score / eval.MaxScore : 1.0;
            if (market.InWarmup) continue;
            GiveEntry(ctx, market, i, plannedFor!, plan, rationale);
        }
    }

    public void OnFill(IStrategyContext ctx, FillInfo fill)
    {
        if (fill.IsEntry)
        {
            var fillDay = OnClock(fill.Time).Date;
            _entriesByDay[fillDay] = _entriesByDay.GetValueOrDefault(fillDay) + 1;
        }
        if (fill.PositionClosed && fill.PositionPnl is < 0)
            _lastLossBar = fill.Time > _lastBarDate ? _lastIndex + 1 : _lastIndex;
        if (fill.IsEntry)
        {
            int slot = Array.IndexOf(_entryIds, fill.EntryId);
            if (slot >= 0) _states[slot].WaitingBars = null;
        }
    }

    // ----- Giving an entry --------------------------------------------------------------------

    private void GiveEntry(IStrategyContext ctx, StrategyMarket market, int slot, ResolvedRiskPlan resolved,
        RiskPlan plan, string rationale)
    {
        var entry = _outline.Entries[slot];
        string id = _entryIds[slot];
        var bar = market.Bar;

        // Like the signal adapter, "open" is the net position, so a fill still being booked
        // cannot hide a position that is there.
        bool open = ctx.PositionSize != 0;
        var held = ctx.PositionSize > 0 ? OrderSide.Buy : OrderSide.Sell;
        bool otherSideOpen = open && held != entry.Side;
        bool ownOpen = open && !otherSideOpen
            && (_outline.Entries.Count == 1 || ctx.OpenTrades.Any(t => t.EntryId == id));

        // An entry on the other side follows the run's reverse-on-signal setting (14.10 item 10):
        // on, the broker's own reversal closes the position and opens this one; off, it is skipped.
        if (otherSideOpen && !_allowReverse)
        {
            Skip($"{EntryName(entry)} was skipped: a trade on the other side is open and reversing on a signal is off");
            return;
        }
        if (open && !_allowReverse) return;

        if (ownOpen && _sameSide == SameSideSignal.RearmOnly)
        {
            SubmitExits(ctx, slot, entry, resolved, plan);
            return;
        }

        if (!LimitsAdmit(ctx, entry, bar)) return;

        double? qty = SizeOf(ctx, entry, resolved, PriceOf(entry, resolved, bar, market.History, out _, out _), bar.Close);
        if (qty is not > 0)
        {
            Skip($"{EntryName(entry)} was skipped: the size came to zero");
            return;
        }

        var order = EntryOrderFor(entry, id, qty.Value, resolved, market, rationale);
        if (order == null) return;

        // The gates ask before anything is given, so a refused reversal does not close the
        // position it could not replace.
        if (!AskGate(ctx, id)) return;

        if (ownOpen)
            ctx.Close(new CloseOrder($"{id}-close", 1.0, $"Reversed by {rationale}", FromEntry: _outline.Entries.Count == 1 ? null : id));

        ctx.Entry(order);
        _states[slot].WaitingBars = order.Kind == OrderKind.Market ? null : 0;
        SubmitExits(ctx, slot, entry, resolved, plan);
    }

    private static bool AskGate(IStrategyContext ctx, string id) =>
        ctx is not IEntryGate gate || gate.AdmitsEntry(id, out _);

    private double? SizeOf(IStrategyContext ctx, OutlineEntry entry, ResolvedRiskPlan resolved, double price, double close)
    {
        if (entry.PercentOfEquity is not { } pct) return resolved.Quantity;
        if (Properties.FillRules == FillRules.TradingView)
        {
            // The same rule as the Pine path (7.2 item 15): equity with the open profit marked at the
            // signal close, on the tick, divided by that close, rounded down to six decimals. A resting
            // order sizes at its own price, as the broker does for a limit or stop fill.
            double at = entry.Order == OutlineOrderType.Market ? close : price;
            if (at <= 0 || double.IsNaN(at)) return null;
            return TradingViewSizing.PercentOfEquityQuantity(
                ctx.Equity, ctx.OpenTrades.Select(t => (t.Side, t.EntryPrice, t.Quantity)), at, pct, Properties,
                entry.Order == OutlineOrderType.Market ? entry.Side : null);
        }
        if (price <= 0 || double.IsNaN(price)) return null;
        return ctx.Equity * pct / 100.0 / price;
    }

    private EntryOrder? EntryOrderFor(OutlineEntry entry, string id, double qty, ResolvedRiskPlan resolved,
        StrategyMarket market, string rationale)
    {
        double price = PriceOf(entry, resolved, market.Bar, market.History, out double? limit, out double? stop);
        if (double.IsNaN(price))
        {
            Skip($"{EntryName(entry)} was skipped: the order price could not be worked out");
            return null;
        }
        return new EntryOrder(id, entry.Side, qty, limit, stop, Comment: rationale);
    }

    /// <summary>
    /// The price rule (section 14.10): the offset is measured from the signal bar's close, in
    /// percent of it or in ATRs at that bar. A buy limit sits below the close and a buy stop above;
    /// a sell is the mirror. A stop limit's limit sits beyond its stop by the limit offset.
    /// Returns the price the order is expected at, for sizing.
    /// </summary>
    private double PriceOf(OutlineEntry entry, ResolvedRiskPlan resolved, Ohlcv bar, IReadOnlyList<Ohlcv> history,
        out double? limit, out double? stop)
    {
        limit = null;
        stop = null;
        double close = bar.Close;
        if (entry.Order == OutlineOrderType.Market) return resolved.EntryPrice;

        double Distance(OutlinePriceOffset? o) =>
            o == null ? double.NaN
            : o.Unit == OutlineOffsetUnit.Atr ? o.Amount * RiskPlanResolver.ComputeAtr(history, o.AtrPeriod)
            : close * o.Amount / 100.0;

        double sign = entry.Side == OrderSide.Buy ? 1 : -1;
        double first = Distance(entry.Offset);
        switch (entry.Order)
        {
            case OutlineOrderType.Limit:
                limit = close - sign * first;
                return limit.Value;
            case OutlineOrderType.Stop:
                stop = close + sign * first;
                return stop.Value;
            case OutlineOrderType.StopLimit:
                stop = close + sign * first;
                limit = stop.Value + sign * Distance(entry.LimitOffset);
                return limit.Value;
            default:
                return resolved.EntryPrice;
        }
    }

    private void SubmitExits(IStrategyContext ctx, int slot, OutlineEntry entry, ResolvedRiskPlan resolved, RiskPlan plan)
    {
        string id = _entryIds[slot];
        var st = _states[slot];
        var signal = new StrategySignal(
            Side: entry.Side, OrderType: OrderType.Market, Quantity: resolved.Quantity, LimitPrice: null,
            StopLoss: resolved.StopPrice, TakeProfit: resolved.TpPrices.Count > 0 ? resolved.TpPrices[0] : null,
            Rationale: "", Confidence: 1.0,
            TpLadder: resolved.TpPrices, TpClosePortions: resolved.ClosePortions);
        var (prices, portions) = AccessibleTrader.Core.Services.Trading.ManagedExitRules.BuildLadder(signal);
        var rungPrices = prices.ToArray();
        var rungPortions = portions.ToArray();

        var trailExit = entry.Exits.FirstOrDefault(e => e.Kind == OutlineExitKind.TrailByAtr);
        double trailMultiple = trailExit?.AtrMultiple ?? plan.Stop.AtrMultiple;
        int trailPeriod = trailExit?.AtrMultiple != null ? trailExit.AtrPeriod : plan.Stop.AtrPeriod;
        var trail = plan.StopAdjust == StopAdjustOnTp1.TrailByAtr
            ? new TrailSpec(null, null, trailMultiple, trailPeriod)
            : null;

        if (_hasStop[slot])
            ctx.Exit(new ExitOrder($"{id}-stop", id, null, resolved.StopPrice, trail, AfterFirstTarget: plan.StopAdjust));
        for (int i = 0; i < rungPrices.Length; i++)
            ctx.Exit(new ExitOrder($"{id}-tp{i + 1}", id, rungPrices[i], null, null, rungPortions[i]));
        for (int i = rungPrices.Length; i < st.MostRungs; i++) ctx.Cancel(new CancelOrder($"{id}-tp{i + 1}"));
        st.MostRungs = Math.Max(st.MostRungs, rungPrices.Length);
    }

    // ----- Per-bar exits and waiting orders ---------------------------------------------------

    private void CancelWaitingOrders(IStrategyContext ctx)
    {
        for (int i = 0; i < _states.Length; i++)
        {
            var st = _states[i];
            if (st.WaitingBars == null) continue;
            st.WaitingBars++;
            if (_outline.Entries[i].CancelAfterBars is { } limit && st.WaitingBars > limit)
            {
                ctx.Cancel(new CancelOrder(_entryIds[i]));
                st.WaitingBars = null;
                Skip($"{EntryName(_outline.Entries[i])} was skipped: the order waited {limit} " +
                     $"{(limit == 1 ? "bar" : "bars")} and was cancelled");
            }
        }
    }

    private void CloseByBarsAndCondition(IStrategyContext ctx, StrategyMarket market,
        IReadOnlyList<Ohlcv> signalHistory, WorkspaceState signalState, bool haMissing)
    {
        if (ctx.OpenTrades.Count == 0) return;
        foreach (var trade in ctx.OpenTrades.ToList())
        {
            var entry = _outline.Entries.FirstOrDefault(e =>
                e.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) == trade.EntryId);
            if (entry == null) continue;

            foreach (var exit in entry.Exits)
            {
                if (exit.Kind == OutlineExitKind.ExitAfterBars && exit.Bars >= 1
                    && trade.EntryBarIndex >= 0 && market.Index - trade.EntryBarIndex >= exit.Bars)
                {
                    ctx.Close(new CloseOrder($"{trade.EntryId}-bars", 1.0,
                        $"Closed after {exit.Bars} {(exit.Bars == 1 ? "bar" : "bars")}", FromEntry: trade.EntryId));
                    break;
                }
                if (exit.Kind == OutlineExitKind.ExitOnCondition && !haMissing && !string.IsNullOrWhiteSpace(exit.ConditionName)
                    && _evaluator.Evaluate(_outline, exit.ConditionName!, signalHistory, signalState))
                {
                    ctx.Close(new CloseOrder($"{trade.EntryId}-when", 1.0,
                        $"Closed because {exit.ConditionName} was true", FromEntry: trade.EntryId));
                    break;
                }
            }
        }
    }

    // ----- Limits -----------------------------------------------------------------------------

    /// <summary>
    /// The daily loss and drawdown limits are the broker's account-wide risk limits (STRATEGY_DESIGN 7.2 items
    /// 21 to 23, 14.11 item 2): open loss counts for the day, closed equity for the drawdown, and reaching either
    /// closes everything. Given on every bar, as a Pine script does; the day is read on this run's clock.
    /// </summary>
    private void GiveRiskLimits(IStrategyContext ctx)
    {
        foreach (var limit in _outline.Limits)
        {
            if (limit.Kind == OutlineLimitKind.MaxDailyLoss)
                ctx.SetRiskLimit(new RiskLimit(RiskLimitKind.MaxIntradayLoss, limit.Value, RiskLimitUnit.PercentOfEquity,
                    DayZone: _clock));
            else if (limit.Kind == OutlineLimitKind.MaxDrawdownHalt)
                ctx.SetRiskLimit(new RiskLimit(RiskLimitKind.MaxDrawdown, limit.Value, RiskLimitUnit.PercentOfEquity));
        }
    }

    private bool LimitsAdmit(IStrategyContext ctx, OutlineEntry entry, Ohlcv bar)
    {
        foreach (var limit in _outline.Limits)
        {
            switch (limit.Kind)
            {
                case OutlineLimitKind.TradingHours when limit.EndValue is { } end:
                {
                    double minute = OnClock(bar.Date).TimeOfDay.TotalMinutes;
                    bool inside = limit.Value < end
                        ? minute >= limit.Value && minute < end
                        : minute >= limit.Value || minute < end;
                    if (!inside)
                    {
                        Skip($"{EntryName(entry)} was skipped: outside the trading hours");
                        return false;
                    }
                    break;
                }
                case OutlineLimitKind.WaitBarsAfterLoss:
                    // "Wait N bars" is N whole bars after the bar the loss closed on, before the entry can
                    // FILL. A market order given on bar S fills at the open of S+1, or at the close of S
                    // with FillOnBarClose, so that mode needs one more bar between the loss and the signal.
                    if (_lastLossBar is int lossBar
                        && _lastIndex - lossBar < limit.Value + (Properties.FillOnBarClose ? 1 : 0))
                    {
                        Skip($"{EntryName(entry)} was skipped: waiting {limit.Value:0} " +
                             $"{(limit.Value == 1 ? "bar" : "bars")} after a loss");
                        return false;
                    }
                    break;
                case OutlineLimitKind.MaxTradesPerDay:
                    if (_entriesByDay.GetValueOrDefault(OnClock(bar.Date).Date) >= limit.Value)
                    {
                        Skip($"{EntryName(entry)} was skipped: {limit.Value:0} " +
                             $"{(limit.Value == 1 ? "trade" : "trades")} already made today");
                        return false;
                    }
                    break;
            }
        }
        return true;
    }

    // ----- Setup helpers (the same rules ConfigurableStrategy applies) ---------------------------

    private static string EntryName(OutlineEntry entry) => OutlinePlaces.Entry(entry);

    private void Skip(string reasonWithoutEnd)
    {
        string reason = reasonWithoutEnd.EndsWith('.') ? reasonWithoutEnd : reasonWithoutEnd + ".";
        if (!_skips.TryGetValue(reason, out int n)) _skipOrder.Add(reason);
        _skips[reason] = n + 1;
    }

    private void Once(string note)
    {
        if (!_once.Contains(note)) _once.Add(note);
    }

    private static bool IsPurePulse(StrategyOutline outline, string conditionName)
    {
        var byName = outline.Conditions.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
        bool Walk(OutlineCondition c, HashSet<string> seen)
        {
            if (c.Members.Count == 0 || !seen.Add(c.Name)) return false;
            foreach (var m in c.Members)
            {
                if (!string.IsNullOrWhiteSpace(m.ConditionName))
                {
                    if (!byName.TryGetValue(m.ConditionName!, out var child) || !Walk(child, seen)) return false;
                }
                else if (m.Signal == null || !IsPulseOperator(m.Signal.Operator)) return false;
            }
            seen.Remove(c.Name);
            return true;
        }
        return byName.TryGetValue(conditionName, out var root) && Walk(root, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
    }

    private static bool IsPulseOperator(LeafOperator op) => op is
        LeafOperator.Fired or LeafOperator.CrossesAbove or LeafOperator.CrossesBelow
        or LeafOperator.CrossesAboveLine or LeafOperator.CrossesBelowLine or LeafOperator.ChangesDirection
        or LeafOperator.PriceBreaksLevel or LeafOperator.PriceRejectsLevel or LeafOperator.WickIntoLvn;

    private static bool TriggerFired(EntryTrigger trigger, OrderSide side, IReadOnlyList<Ohlcv> history,
        IReadOnlyList<Ohlcv> signalHistory)
    {
        if (history.Count == 0) return false;
        var bar = history[^1];
        switch (trigger.Kind)
        {
            case EntryTriggerKind.Immediate:
                return true;
            case EntryTriggerKind.OnPullbackToLevel:
                return side == OrderSide.Buy ? bar.Low <= trigger.LevelPrice : bar.High >= trigger.LevelPrice;
            case EntryTriggerKind.OnBreakoutOf:
                return side == OrderSide.Buy ? bar.High >= trigger.LevelPrice : bar.Low <= trigger.LevelPrice;
            case EntryTriggerKind.OnNextNCandleClose:
                if (signalHistory.Count < trigger.NCandles) return false;
                for (int i = signalHistory.Count - trigger.NCandles; i < signalHistory.Count; i++)
                {
                    var b = signalHistory[i];
                    bool inDir = side == OrderSide.Buy ? b.Close > b.Open : b.Close < b.Open;
                    if (!inDir) return false;
                }
                return true;
            default:
                return true;
        }
    }

    private static double TriggerPrice(EntryTrigger trigger, IReadOnlyList<Ohlcv> history)
    {
        if (history.Count == 0) return 0.0;
        return trigger.Kind is EntryTriggerKind.OnPullbackToLevel or EntryTriggerKind.OnBreakoutOf
            ? trigger.LevelPrice
            : history[^1].Close;
    }

    private IReadOnlyList<Ohlcv> HeikinAshiHistory(IReadOnlyList<Ohlcv> history)
    {
        if (history.Count <= 1) return history;
        var ha = _heikinAshiHistory;
        if (ha != null && ha.Count == history.Count - 1
            && ha[0].Date == history[0].Date && ha[^1].Date == history[^2].Date)
        {
            var prev = ha[^1];
            var d = history[^1];
            double close = (d.Open + d.High + d.Low + d.Close) / 4;
            double open = (prev.Open + prev.Close) / 2;
            ha.Add(new Ohlcv(d.Date, open, Math.Max(d.High, Math.Max(open, close)),
                             Math.Min(d.Low, Math.Min(open, close)), close, d.Volume));
            return ha;
        }
        _heikinAshiHistory = ChartMath.CalculateHeikinAshi(history as List<Ohlcv> ?? history.ToList());
        return _heikinAshiHistory;
    }
}
