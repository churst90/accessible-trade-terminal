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
    }

    private readonly StrategyOutline _outline;
    private readonly OutlineConditionEvaluator _evaluator;
    private readonly IRiskPlanResolver _resolver;
    private readonly string[] _entryIds;
    private readonly RiskPlan?[] _plans;
    private readonly bool[] _hasStop;
    private readonly bool[] _hasTargets;
    private readonly bool _purePulse;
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

    // Limit bookkeeping.
    private int _lastIndex = -1;
    private DateTime _lastBarDate;
    private DateTime _currentDay = DateTime.MinValue;   // the calendar day on the market's clock
    private double _dayStartEquity;
    private double _peakEquity;
    private bool _halted;
    private int? _lastLossBar;
    private readonly Dictionary<DateTime, int> _entriesByDay = new();

    public OutlineStrategy(
        StrategyOutline outline,
        OutlineConditionEvaluator evaluator,
        IRiskPlanResolver resolver)
    {
        _outline = outline;
        _evaluator = evaluator;
        _resolver = resolver;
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
        _purePulse = outline.Entries.Count > 0
            && outline.Entries.All(e => IsPurePulse(outline, e.WhenCondition));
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
        _currentDay = DateTime.MinValue;
        _halted = false;
        _lastLossBar = null;
        _peakEquity = 0;
        _entriesByDay.Clear();
    }

    /// <summary>An outline places its own orders; the signal path has nothing to return.</summary>
    public StrategySignal? OnBar(Ohlcv newBar, IReadOnlyList<Ohlcv> history, WorkspaceState state) => null;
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
        TrackDayAndEquity(ctx, market);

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
                Once($"Strategy '{_outline.Name}' reads Heikin-Ashi signals and none were computed for it. It will not trade until they are.");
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
            if (!eval.Result)
            {
                st.State = SetupState.Inactive;
                st.ArmedPlan = null;
                continue;
            }

            ResolvedRiskPlan? plannedFor = null;
            string rationale;
            if (st.State == SetupState.Armed && st.ArmedPlan != null)
            {
                if (!TriggerFired(plan.Entry, entry.Side, market.History, signalHistory)) continue;
                st.State = SetupState.Active;
                plannedFor = st.ArmedPlan;
                rationale = $"Entry trigger fired at {TriggerPrice(plan.Entry, market.History):F4}.";
            }
            else if (st.State == SetupState.Active)
            {
                continue;
            }
            else
            {
                // An entry with both a stop and targets resolves as it always did. One without
                // either is worked out without inventing it (14.10 item 16).
                string? whyNot;
                var resolved = _hasStop[i] && _hasTargets[i]
                    ? _resolver.Resolve(plan, entry.Side, market.History, market.State, null, out whyNot)
                    : _resolver.ResolveOpen(plan, entry.Side, market.History, market.State, null, _hasStop[i], _hasTargets[i], out whyNot);
                if (resolved == null)
                {
                    if (whyNot != null) Once($"{OutlinePlaces.Entry(entry)}: setup skipped, {whyNot}.");
                    else if (_hasMinRewardRisk && _hasStop[i] && _hasTargets[i]) Skip($"{EntryName(entry)} was skipped: reward to risk below the limit");
                    continue;
                }

                bool immediate = plan.Entry.Kind == EntryTriggerKind.Immediate || _purePulse;
                if (!immediate)
                {
                    st.State = SetupState.Armed;
                    st.ArmedPlan = resolved;
                    continue;
                }

                st.State = SetupState.Active;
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
            }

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
                ctx.Equity, ctx.OpenTrades.Select(t => (t.Side, t.EntryPrice, t.Quantity)), at, pct, Properties);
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

    private void TrackDayAndEquity(IStrategyContext ctx, StrategyMarket market)
    {
        var day = OnClock(market.Bar.Date).Date;
        if (day != _currentDay)
        {
            _currentDay = day;
            _dayStartEquity = ctx.Equity;
        }
        if (ctx.Equity > _peakEquity) _peakEquity = ctx.Equity;
        var halt = _outline.Limits.FirstOrDefault(l => l.Kind == OutlineLimitKind.MaxDrawdownHalt);
        if (halt != null && !_halted && _peakEquity > 0
            && (_peakEquity - ctx.Equity) / _peakEquity * 100.0 >= halt.Value)
        {
            _halted = true;
            Once($"Trading halted at the bar of {market.Bar.Date:yyyy-MM-dd HH:mm}: equity fell {halt.Value:0.##} percent below its best.");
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
                case OutlineLimitKind.MaxDailyLoss:
                    if (_dayStartEquity > 0 && (_dayStartEquity - ctx.Equity) / _dayStartEquity * 100.0 >= limit.Value)
                    {
                        Skip($"{EntryName(entry)} was skipped: the daily loss limit is reached");
                        return false;
                    }
                    break;
                case OutlineLimitKind.MaxDrawdownHalt:
                    if (_halted)
                    {
                        Skip($"{EntryName(entry)} was skipped: trading is halted by the drawdown limit");
                        return false;
                    }
                    break;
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
