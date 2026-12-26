using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>Funding and borrow terms for a run. They belong to the run, not to a strategy.</summary>
internal readonly record struct CarryTerms(
    double FundingRatePerInterval = 0.0, double FundingIntervalHours = 8.0, double BorrowRateAnnual = 0.0);

/// <summary>
/// The simulated account: entries (market, limit, stop, stop-limit), several open entries up to the
/// pyramiding limit, exits per entry, one-cancels-all groups, costs, carry and the equity curve.
/// Deterministic and free of the clock. The rules inside one bar are those of
/// docs/STRATEGY_DESIGN.md section 7, in the order given there; the Terminal rules keep the
/// arithmetic the replay has always used, so the golden trade fixtures hold.
///
/// <para>The class is split by job: this file holds the state and the orders coming in,
/// <c>.Entries</c> the entry fills, <c>.Exits</c> the exits of the Terminal rules, <c>.Oca</c> the
/// groups, <c>.Book</c> the books and results, <c>.TradingView</c> the path-ordered rules.</para>
/// </summary>
internal sealed partial class SimulatedBroker : IStrategyBroker
{
    private readonly StrategyProperties _props;
    private readonly CarryTerms _carry;
    private readonly IFillModel _fill;
    private readonly IReadOnlyList<Ohlcv>? _fullSeries;
    private readonly List<Ohlcv> _seen = new();

    private readonly List<PendingEntry> _pending = new();
    private readonly List<CloseOrder> _pendingCloses = new();
    private readonly List<ExitLeg> _legs = new();
    private readonly List<Lot> _lots = new();
    private readonly List<TradeRecord> _trades = new();
    private readonly List<EquityPoint> _curve = new();
    private readonly List<string> _notes = new();
    private readonly List<TradeInfo> _closedInfo = new();

    private int _seq;
    private int _positionId;
    private double _equity;
    private double _peak;
    private double _maxDrawdown;
    private double _openProfit;      // as of the last bar marked
    private double _episodePnl;      // the result of the position since it was last flat
    private int _lastMarkIndex = -1;
    private double? _lastClose;      // the bar before: the bar market orders were given on

    // The ATR the trail reads, kept for the period it was computed with.
    private double[] _trailAtr = Array.Empty<double>();
    private int _trailAtrPeriod = -1;

    /// <param name="fill">The rules. When null the strategy properties choose them.</param>
    /// <param name="fullSeries">
    /// The whole series when the caller has it (a replay). Wilder's ATR at a bar uses only that
    /// bar and the ones before it, so one series computed up front equals computing it as the run
    /// goes. Without it the trail is worked out from the bars seen so far.
    /// </param>
    /// <param name="dayZone">The zone that decides what "the day" is for a daily loss limit. Null is UTC.</param>
    public SimulatedBroker(StrategyProperties props, CarryTerms carry, IFillModel? fill = null,
        IReadOnlyList<Ohlcv>? fullSeries = null, TimeZoneInfo? dayZone = null)
    {
        if (dayZone != null) DayZone = dayZone;
        _props = props;
        _carry = carry;
        _fill = fill ?? FillModels.For(props);
        _fullSeries = fullSeries;
        _equity = props.Capital;
        _peak = _equity;
    }

    public FillRules Rules => _fill.Rules;
    public double MaxDrawdown => _maxDrawdown;
    public IReadOnlyList<TradeRecord> Trades => _trades;
    public IReadOnlyList<EquityPoint> EquityCurve => _curve;
    public IReadOnlyList<string> Notes => _notes;

    // ── Orders in ────────────────────────────────────────────────────────────

    public void Submit(EntryOrder order, IReadOnlyDictionary<string, double>? featureSnapshot = null)
    {
        // A day halted by the loss limit, or a run stopped by a limit, takes no entry (section 7.2 item 21).
        if (RiskRefusesEntry(order.Id)) return;
        if (order.Quantity is { } q && !(q > 0))
        {
            _notes.Add($"Entry {order.Id} was skipped: its size is not above zero.");
            return;
        }
        // TradingView checks the pyramiding limit when the entry is given: one on the side already
        // full is not placed, even when another order reverses the position before it would fill
        // (probe s2: a crossunder's "S" and a bar_index "L" on one bar while long at the limit).
        if (_fill.Rules == FillRules.TradingView && _lots.Count >= _props.PyramidingLimit &&
            _lots.Count > 0 && _lots[0].Side == order.Side)
        {
            _notes.Add($"Entry {order.Id} was skipped: pyramiding limit {_props.PyramidingLimit}");
            return;
        }
        // The same id replaces the order that is still waiting, together with the exits that were
        // attached to it: the next signal of the adapter replaces the last. An entry already open
        // under that id is not touched; the new one adds to it if the pyramiding limit allows.
        var replaced = _pending.Where(p => p.Order.Id == order.Id).ToList();
        foreach (var old in replaced) RemovePending(old);
        // TradingView modifies the waiting order instead, and a modified market entry against an open
        // position on the other side only takes its own size off it: no reversal (probe s2, nine bars
        // where a crossover and a bar_index rule both called strategy.entry("L") while short).
        bool modified = _fill.Rules == FillRules.TradingView && order.Kind == OrderKind.Market &&
            replaced.Any(p => p.Order.Kind == OrderKind.Market);
        // TradingView sizes a reversal when the entry is given: a position on the other side then is
        // added to the order, and the order is not resized when the position changes before it fills
        // (probe p7: an "L2" limit given while flat took its 0.5 off a 1 short that opened later).
        double reversing = _fill.Rules == FillRules.TradingView && !modified ? ReversingWhenGiven(order.Side) : 0.0;
        _pending.Add(new PendingEntry { Order = order, Snapshot = featureSnapshot, Seq = ++_seq, Modified = modified, Reversing = reversing });
    }

    /// <summary>
    /// The position on the other side an entry given now reverses: the position as the market entries
    /// already waiting will leave it, each its own size plus the reversal it was given with (probe s1:
    /// "L1" then "L2" given while short, and only L1 reverses; probe s2: "S" then "L" while long, and L
    /// reverses the short S opens). Resting entries are not counted (not probed).
    /// </summary>
    private double ReversingWhenGiven(OrderSide side)
    {
        double position = _lots.Sum(l => Buy(l) ? l.Remaining : -l.Remaining);
        double close = _lastClose ?? 0.0;
        foreach (var waiting in _pending.Where(p => p.Order.Kind == OrderKind.Market).OrderBy(p => p.Seq))
        {
            double size = ResolveQuantity(waiting.Order, close, waiting, out _, close) + waiting.Reversing;
            if (double.IsFinite(size)) position += waiting.Order.Side == OrderSide.Buy ? size : -size;
        }
        return side == OrderSide.Buy ? Math.Max(0.0, -position) : Math.Max(0.0, position);
    }

    public void Submit(ExitOrder order)
    {
        if (order.Quantity is { } q ? !(q > 0) : !(order.Portion > 0))
        {
            _notes.Add($"Exit {order.Id} was skipped: its size is not above zero.");
            return;
        }

        // Null or empty FromEntry covers every entry that is open or waiting now, each separately.
        bool all = string.IsNullOrEmpty(order.FromEntry);
        var waiting = _pending.Where(p => all || p.Order.Id == order.FromEntry).ToList();
        var open = _lots.Where(l => all || l.Id == order.FromEntry).ToList();
        if (waiting.Count == 0 && open.Count == 0)
        {
            _notes.Add(all
                ? $"Exit {order.Id} was skipped: there is no entry to cover."
                : $"Exit {order.Id} was skipped: there is no entry named {order.FromEntry}.");
            return;
        }

        foreach (var w in waiting)
        {
            _legs.RemoveAll(l => l.Waiting == w && l.Spec.Id == order.Id);
            _legs.Add(new ExitLeg { Spec = order, Seq = ++_seq, Waiting = w });
        }
        foreach (var lot in open)
        {
            var replaced = _legs.FirstOrDefault(l => l.Lot == lot && l.Spec.Id == order.Id);
            _legs.RemoveAll(l => l.Lot == lot && l.Spec.Id == order.Id);
            var leg = new ExitLeg { Spec = order, Seq = ++_seq, Lot = lot };
            _legs.Add(leg);
            Attach(leg, lot);
            if (replaced != null) { KeepRunningTrail(replaced, leg, lot); KeepEarnedStop(replaced, leg, lot); }
        }
    }

    /// <summary>
    /// An exit given again with the same id replaces the order, but a price trail that has started
    /// keeps the best price it has seen: a Pine script calls <c>strategy.exit</c> on every bar, and
    /// starting the trail over each time would mean it never fires.
    /// </summary>
    private static void KeepRunningTrail(ExitLeg replaced, ExitLeg leg, Lot lot)
    {
        if (!replaced.Trailing || leg.Spec.Trail?.OffsetPrice is not double offset) return;
        double best = leg.Trailing
            ? (Buy(lot) ? Math.Max(leg.TrailBest, replaced.TrailBest) : Math.Min(leg.TrailBest, replaced.TrailBest))
            : replaced.TrailBest;
        leg.Trailing = true;
        leg.TrailBest = best;
        leg.Loss = TightenToward(lot, leg.Loss, Buy(lot) ? best - offset : best + offset);
    }

    /// <summary>
    /// The same stop order given again (same stop price or distance, trail and after-target rule) keeps
    /// what it has earned: a stop already moved to break-even by the first target, and an ATR trail's
    /// ratchet. Different levels are a new order and start fresh, which is what a new signal means.
    /// </summary>
    private static void KeepEarnedStop(ExitLeg replaced, ExitLeg leg, Lot lot)
    {
        var a = replaced.Spec;
        var b = leg.Spec;
        if (a.LossPrice != b.LossPrice || a.LossDistance != b.LossDistance
            || a.AfterFirstTarget != b.AfterFirstTarget || a.Trail != b.Trail) return;
        bool atr = b.Trail?.AtrMultiple != null;
        if (!replaced.Moved && !atr) return;
        if (replaced.Loss is double earned) leg.Loss = TightenToward(lot, leg.Loss, earned);
        leg.Moved = replaced.Moved;
    }

    public void Submit(CloseOrder order)
    {
        // TradingView looks for the trades when the close is given: one for an entry that has not
        // filled yet (given on the same bar, say) does nothing, even once the entry fills (probe s1).
        if (_fill.Rules == FillRules.TradingView &&
            !_lots.Any(l => string.IsNullOrEmpty(order.FromEntry) || l.Id == order.FromEntry))
            return;
        _pendingCloses.RemoveAll(c => c.Id == order.Id);
        _pendingCloses.Add(order);
    }

    /// <summary>Removes a waiting entry, close or exit with this id. What has filled is not affected.</summary>
    public void Cancel(string id)
    {
        foreach (var p in _pending.Where(p => p.Order.Id == id).ToList()) RemovePending(p);
        _pendingCloses.RemoveAll(c => c.Id == id);
        _legs.RemoveAll(l => l.Spec.Id == id);
    }

    public void CloseAll(string? comment = null) =>
        Submit(new CloseOrder("close-all", 1.0, comment ?? "Closed by the strategy"));

    private void RemovePending(PendingEntry p)
    {
        _pending.Remove(p);
        _legs.RemoveAll(l => l.Waiting == p);
    }

    // ── The bar ──────────────────────────────────────────────────────────────

    public IReadOnlyList<FillInfo> ProcessBar(int index, Ohlcv bar, Ohlcv? previous, bool lastBar)
    {
        var fills = new List<FillInfo>();
        if (_fullSeries == null) _seen.Add(bar);
        RiskBeginBar(index, bar);

        // 1. Orders given on the previous bar fill. A market order fills at this bar's open.
        _inOpenPass = true;
        _pathNext = _fill is IPathFillModel ? 1 : -1;
        FillMarketOrders(index, bar, bar.Open, fills, _lastClose ?? bar.Open);

        if (_fill is IPathFillModel path) WalkPath(index, bar, previous, lastBar, path, fills);
        else
        {
            _inOpenPass = false;
            RiskCheckAt(index, bar, bar.Open, fills);
            BarLevel(index, bar, previous, lastBar, (IRestingFillModel)_fill, fills);
        }
        _inOpenPass = false;
        RiskEndOfBar(index, bar, fills);
        _lastClose = bar.Close;
        return fills;
    }

    /// <summary>The Terminal order of events inside a bar (section 7.1).</summary>
    private void BarLevel(int index, Ohlcv bar, Ohlcv? previous, bool lastBar, IRestingFillModel model,
        List<FillInfo> fills)
    {
        // The last bar is reserved for closing what is left; no exit is checked on it.
        if (lastBar)
        {
            FillResting(index, bar, model, fills);
            RiskCheckBarLevel(index, bar, fills);
            return;
        }

        // 3. Carry for the interval this bar spanned. A lot opened on this bar is excluded: the
        //    fill was at the open, so it was not held across the interval that ended there.
        AccrueCarry(index, bar, previous);

        // 4. Exits go first. A pending entry that fills on this bar cannot be stopped out on it
        //    (section 7.1 item 7), and a reversal by a resting entry closes what the exits left.
        CheckExits(index, bar, fills);

        // 2. A resting entry waits for the market to reach it.
        FillResting(index, bar, model, fills);

        RiskCheckBarLevel(index, bar, fills);
    }

    /// <summary>
    /// Terminal rules know no order of events inside the bar, so the loss limit is looked at where the
    /// rules already look: the open (after the market fills), the extreme that hurts the position (the
    /// same one a stop is tested against), and the close.
    /// </summary>
    private void RiskCheckBarLevel(int index, Ohlcv bar, List<FillInfo> fills)
    {
        if (_lossLimit == null || _lots.Count == 0) return;
        RiskCheckAt(index, bar, Buy(_lots[0]) ? bar.Low : bar.High, fills);
        RiskCheckAt(index, bar, bar.Close, fills);
    }

    private void AccrueCarry(int index, Ohlcv bar, Ohlcv? previous)
    {
        // TradingView has no funding or borrow (section 7.2 item 7).
        if (_fill.Rules != FillRules.Terminal || previous == null || index <= 0) return;
        foreach (var lot in _lots)
        {
            if (lot.BarIndex >= index || lot.CarryThrough >= index) continue;
            lot.Carry += StrategyBacktester.CarryCostForInterval(
                previous.Value.Date, bar.Date, bar.Close, lot.Remaining, lot.Side, _carry);
            lot.CarryThrough = index;
        }
    }

    /// <summary>
    /// With <see cref="StrategyProperties.FillOnBarClose"/>, market orders and closes given on this
    /// bar fill at its close instead of the next bar's open. Resting orders still wait.
    /// </summary>
    public IReadOnlyList<FillInfo> FillAtBarClose(int index, Ohlcv bar)
    {
        var fills = new List<FillInfo>();
        if (_fill is IPathFillModel) _pathNext = 4;
        if (_props.FillOnBarClose) FillMarketOrders(index, bar, bar.Close, fills);
        return fills;
    }
}
