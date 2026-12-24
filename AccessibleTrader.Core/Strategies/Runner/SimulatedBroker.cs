using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>Funding and borrow terms for a run. They belong to the run, not to a strategy.</summary>
internal readonly record struct CarryTerms(
    double FundingRatePerInterval = 0.0, double FundingIntervalHours = 8.0, double BorrowRateAnnual = 0.0);

/// <summary>
/// The simulated account: one position at a time, resting entries, exits, costs, carry and the
/// equity curve. Deterministic and free of the clock. The rules inside one bar are those of
/// docs/STRATEGY_DESIGN.md section 7.1, in that order, and the arithmetic is the arithmetic the
/// replay has always used, so the golden trade fixtures hold.
/// </summary>
internal sealed class SimulatedBroker : IStrategyBroker
{
    private sealed class PendingEntry
    {
        public required EntryOrder Order;
        public IReadOnlyDictionary<string, double>? Snapshot;
        public List<ExitOrder> Exits = new();
    }

    /// <summary>The exits a position runs: one protective order and a ladder of rungs.</summary>
    private sealed class ExitSet
    {
        public double? Stop;
        public StopAdjustOnTp1 Adjust = StopAdjustOnTp1.MoveToBreakeven;
        public int TrailPeriod = 14;
        public double TrailMultiple = 1.5;
        public Queue<double> Prices = new();
        public Queue<double> Portions = new();

        public static ExitSet From(IReadOnlyList<ExitOrder> exits)
        {
            var set = new ExitSet();
            foreach (var e in exits)
            {
                if (e.ProfitPrice.HasValue)
                {
                    set.Prices.Enqueue(e.ProfitPrice.Value);
                    set.Portions.Enqueue(e.Portion);
                }
                else
                {
                    set.Stop = e.LossPrice;
                    set.Adjust = e.AfterFirstTarget;
                    if (e.Trail is { } t)
                    {
                        if (t.AtrMultiple.HasValue) set.TrailMultiple = t.AtrMultiple.Value;
                        set.TrailPeriod = t.AtrPeriod;
                    }
                }
            }
            return set;
        }
    }

    private sealed class Position
    {
        public required string EntryId;
        public OrderSide Side;
        public double EntryPrice;
        public double InitialQty;
        public double RemainingQty;
        public DateTime Time;
        public double? Stop;            // moves: breakeven, ATR trail
        public double? InitialStop;     // never moves: R is measured against the risk taken at entry
        public int BarIndex;
        public int NoExitChecksOnBar = -1;
        public Queue<double> TpPrices = new();
        public Queue<double> TpPortions = new();
        public bool StopMoved;
        public StopAdjustOnTp1 Adjust;
        public int TrailPeriod;
        public double TrailMultiple;
        public double Carry;
        public IReadOnlyDictionary<string, double>? Snapshot;
        public int PositionId;
        public double PositionPnl;
    }

    private readonly StrategyProperties _props;
    private readonly CarryTerms _carry;
    private readonly IFillModel _fill;
    private readonly IReadOnlyList<Ohlcv>? _fullSeries;
    private readonly List<Ohlcv> _seen = new();

    private readonly List<PendingEntry> _pending = new();
    private readonly List<CloseOrder> _pendingCloses = new();
    private readonly List<TradeRecord> _trades = new();
    private readonly List<EquityPoint> _curve = new();
    private readonly List<string> _notes = new();
    private readonly List<TradeInfo> _closedInfo = new();

    private Position? _pos;
    private int _positionId;
    private double _equity;
    private double _peak;
    private double _maxDrawdown;
    private double _openProfit;   // as of the last bar marked

    // The ATR the trail reads, kept for the period it was computed with.
    private double[] _trailAtr = Array.Empty<double>();
    private int _trailAtrPeriod = -1;

    /// <param name="fullSeries">
    /// The whole series when the caller has it (a replay). Wilder's ATR at a bar uses only that
    /// bar and the ones before it, so one series computed up front equals computing it as the run
    /// goes. Without it the trail is worked out from the bars seen so far.
    /// </param>
    public SimulatedBroker(StrategyProperties props, CarryTerms carry, IFillModel? fill = null,
        IReadOnlyList<Ohlcv>? fullSeries = null)
    {
        _props = props;
        _carry = carry;
        _fill = fill ?? new TerminalFillModel();
        _fullSeries = fullSeries;
        _equity = props.Capital;
        _peak = _equity;
    }

    public double MaxDrawdown => _maxDrawdown;
    public IReadOnlyList<TradeRecord> Trades => _trades;
    public IReadOnlyList<EquityPoint> EquityCurve => _curve;
    public IReadOnlyList<string> Notes => _notes;

    public BrokerSnapshot Snapshot
    {
        get
        {
            var open = _pos is { } p
                ? new List<TradeInfo> { new(p.EntryId, p.Side, p.RemainingQty, p.EntryPrice, p.Time) }
                : new List<TradeInfo>();
            return new BrokerSnapshot(
                _equity,
                _pos is { } q ? (q.Side == OrderSide.Buy ? q.RemainingQty : -q.RemainingQty) : 0.0,
                _pos?.EntryPrice ?? 0.0,
                open, _closedInfo, _openProfit);
        }
    }

    // ── Orders in ────────────────────────────────────────────────────────────

    public void Submit(EntryOrder order, IReadOnlyDictionary<string, double>? featureSnapshot = null)
    {
        if (order.Kind == OrderKind.StopLimit)
        {
            _notes.Add($"Entry {order.Id} was skipped: stop-limit entries are not available yet.");
            return;
        }
        // The same id replaces the order that is still waiting, together with the exits that were
        // attached to it: the next signal of the adapter replaces the last.
        _pending.RemoveAll(p => p.Order.Id == order.Id);
        _pending.Add(new PendingEntry { Order = order, Snapshot = featureSnapshot });
    }

    public void Submit(ExitOrder order)
    {
        // Exits given beside a waiting entry belong to it. Otherwise they re-arm the open position.
        var waiting = _pending.LastOrDefault(p => p.Order.Id == order.FromEntry);
        if (waiting != null) { waiting.Exits.Add(order); return; }

        if (_pos is { } pos && pos.EntryId == order.FromEntry)
        {
            _rearm.Add(order);
            ApplyRearm(pos);
            return;
        }

        _notes.Add($"Exit {order.Id} was skipped: there is no entry named {order.FromEntry}.");
    }

    // Exits given this bar to a position that is already open. Cleared at the start of each bar.
    private readonly List<ExitOrder> _rearm = new();

    private void ApplyRearm(Position pos)
    {
        var set = ExitSet.From(_rearm);
        pos.Stop = set.Stop;
        pos.TpPrices = set.Prices;
        pos.TpPortions = set.Portions;
        pos.Adjust = set.Adjust;
        pos.TrailPeriod = set.TrailPeriod;
        pos.TrailMultiple = set.TrailMultiple;
        pos.StopMoved = false;
    }

    public void Submit(CloseOrder order)
    {
        _pendingCloses.RemoveAll(c => c.Id == order.Id);
        _pendingCloses.Add(order);
    }

    public void Cancel(string id)
    {
        _pending.RemoveAll(p => p.Order.Id == id);
        _pendingCloses.RemoveAll(c => c.Id == id);
    }

    public void CloseAll(string? comment = null) =>
        Submit(new CloseOrder("close-all", 1.0, comment ?? "Closed by the strategy"));

    // ── The bar ──────────────────────────────────────────────────────────────

    public IReadOnlyList<FillInfo> ProcessBar(int index, Ohlcv bar, Ohlcv? previous, bool lastBar)
    {
        var fills = new List<FillInfo>();
        _rearm.Clear();
        if (_fullSeries == null) _seen.Add(bar);

        // 1. Orders given on the previous bar fill. A market order fills at this bar's open.
        FillAtOpen(index, bar, fills);

        // 2. A resting entry waits for the market to reach it. Exits on a position that was
        //    already open went first (a close fills at the open, before any resting entry).
        FillResting(index, bar, fills);

        // The last bar is reserved for closing what is left; no exit is checked on it.
        if (lastBar) return fills;

        // 3. Carry for the interval this bar spanned. `BarIndex < index` excludes the bar the
        //    position opened on: the fill was at that bar's open, so it was not held across the
        //    interval that ended there.
        if (_pos is { } held && index > 0 && held.BarIndex < index && previous != null)
        {
            held.Carry += StrategyBacktester.CarryCostForInterval(
                previous.Value.Date, bar.Date, bar.Close, held.RemainingQty, held.Side, _carry);
        }

        // 4. Exits.
        CheckExits(index, bar, fills);
        return fills;
    }

    private void FillAtOpen(int index, Ohlcv bar, List<FillInfo> fills)
    {
        var closes = _pendingCloses.ToList();
        _pendingCloses.Clear();
        var market = _pending.Where(p => p.Order.Kind == OrderKind.Market).ToList();
        foreach (var m in market) _pending.Remove(m);

        // An entry with a close beside it is a reversal: both legs fill at the one price the
        // entry gets, which is the replay's behaviour since it began.
        foreach (var entry in market)
        {
            double fillPrice = _fill.MarketEntry(bar.Open, entry.Order.Side, _props);
            // A market entry is taken at the size it was given, as the replay always has.
            double qty = ResolveQuantity(entry.Order, fillPrice);

            if (_pos != null && closes.Count > 0)
            {
                var close = closes[0];
                CloseWhole(index, bar, fillPrice, close.Reason ?? "Closed", fills);
                closes.Clear();
            }
            else if (_pos != null)
            {
                _notes.Add($"Entry {entry.Order.Id} was skipped: pyramiding limit {_props.PyramidingLimit}"
                    + " (adding to a position is not available yet).");
                continue;
            }

            OpenPosition(index, bar, entry, fillPrice, qty, commissionPrice: fillPrice, fills);
            CancelOca(entry.Order);
        }

        // A close with no entry beside it exits at the open like any other exit: against the trader.
        foreach (var close in closes)
        {
            if (_pos is not { } pos) continue;
            double px = _fill.Exit(bar.Open, pos.Side, _props);
            double qty = close.Portion >= 1.0
                ? pos.RemainingQty
                : ManagedExitRules.CloseQuantity(pos.RemainingQty, pos.InitialQty, close.Portion);
            if (qty <= 0) continue;
            if (qty >= pos.RemainingQty - ManagedExitRules.QuantityEpsilon)
                CloseWhole(index, bar, px, close.Reason ?? "Closed by the strategy", fills);
            else
                BookExitRow(index, bar, qty, px, close.Reason ?? "Closed by the strategy", fills, stop: false, target: false);
        }
    }

    private void FillResting(int index, Ohlcv bar, List<FillInfo> fills)
    {
        foreach (var entry in _pending.Where(p => p.Order.Kind is OrderKind.Limit or OrderKind.Stop).ToList())
        {
            if (!_pending.Contains(entry)) continue;   // cancelled by an OCA partner this bar

            if (_pos != null)
            {
                // One position at a time in this step. The order is dropped, and the result says so.
                _pending.Remove(entry);
                _notes.Add($"Entry {entry.Order.Id} was skipped: pyramiding limit {_props.PyramidingLimit}"
                    + " (adding to a position is not available yet).");
                continue;
            }

            double? price = _fill.TryFillResting(entry.Order, bar, _props);
            if (price is not double fillPrice) continue;

            double qty = ResolveQuantity(entry.Order, fillPrice);
            _pending.Remove(entry);
            if (!(qty > 0) || !double.IsFinite(qty))
            {
                _notes.Add($"Entry {entry.Order.Id} was skipped: it had no usable size.");
                continue;
            }

            OpenPosition(index, bar, entry, fillPrice, qty, commissionPrice: fillPrice, fills);
            // It filled inside this bar, in an order nobody can know: it is not stopped out on the
            // bar it filled on (7.1 item 7).
            _pos!.NoExitChecksOnBar = index;
            CancelOca(entry.Order);
        }
    }

    private void CancelOca(EntryOrder filled)
    {
        if (filled.OcaGroup == null) return;
        _pending.RemoveAll(p => p.Order.OcaGroup == filled.OcaGroup && p.Order.Id != filled.Id);
    }

    private double ResolveQuantity(EntryOrder order, double price)
    {
        if (order.Quantity.HasValue) return order.Quantity.Value;
        return _props.SizeMode switch
        {
            SizeMode.FixedQuantity => _props.SizeValue,
            SizeMode.FixedCash => price > 0 ? _props.SizeValue / price : 0.0,
            SizeMode.PercentOfEquity => price > 0 ? _equity * _props.SizeValue / 100.0 / price : 0.0,
            _ => 0.0,   // RiskToStop needs the stop, which arrives with the sizing step
        };
    }

    private void OpenPosition(int index, Ohlcv bar, PendingEntry entry, double fillPrice, double qty,
        double commissionPrice, List<FillInfo> fills)
    {
        // The entry is charged UNCONDITIONALLY: a reversal pays to get out and pays again to get in.
        double entryCommission = _fill.Commission(commissionPrice, qty, _props);
        _equity -= entryCommission;

        var set = ExitSet.From(entry.Exits);
        _positionId++;
        _pos = new Position
        {
            EntryId = entry.Order.Id,
            Side = entry.Order.Side,
            EntryPrice = fillPrice,
            InitialQty = qty,
            RemainingQty = qty,
            Time = bar.Date,
            Stop = set.Stop,
            InitialStop = set.Stop,
            BarIndex = index,
            TpPrices = set.Prices,
            TpPortions = set.Portions,
            Adjust = set.Adjust,
            TrailPeriod = set.TrailPeriod,
            TrailMultiple = set.TrailMultiple,
            Snapshot = entry.Snapshot,
            PositionId = _positionId,
        };

        fills.Add(new FillInfo(entry.Order.Id, entry.Order.Id, entry.Order.Side, qty, fillPrice, bar.Date,
            IsEntry: true, entry.Order.Comment ?? "Entry", entryCommission));
    }

    private void CloseWhole(int index, Ohlcv bar, double price, string reason, List<FillInfo> fills)
    {
        var pos = _pos!;
        // A reversal closes at the price its entry fills at, and the closing commission is on that
        // price too. A plain close is an exit and pays its own way.
        BookExitRow(index, bar, pos.RemainingQty, price, reason, fills, stop: false, target: false);
    }

    private void BookExitRow(int index, Ohlcv bar, double qty, double price, string reason,
        List<FillInfo> fills, bool stop, bool target)
    {
        var pos = _pos!;
        double commission = _fill.Commission(price, qty, _props);
        double carry = TakeCarry(pos, qty);
        double pnl = pos.Side == OrderSide.Buy
            ? (price - pos.EntryPrice) * qty - commission - carry
            : (pos.EntryPrice - price) * qty - commission - carry;

        _equity += pnl;
        SampleDrawdown(_equity);
        pos.PositionPnl += pnl;

        double risk = pos.InitialStop.HasValue ? Math.Abs(pos.EntryPrice - pos.InitialStop.Value) * qty : 0.0;
        _trades.Add(new TradeRecord(
            pos.EntryId, reason, pos.Side, pos.Time, pos.EntryPrice, bar.Date, price,
            qty, pnl, commission, carry, risk > 0 ? pnl / risk : double.NaN, reason,
            PositionId: pos.PositionId, StopPrice: pos.InitialStop,
            BarsInTrade: index - pos.BarIndex, FeatureSnapshot: pos.Snapshot));

        pos.RemainingQty -= qty;
        bool closed = pos.RemainingQty <= ManagedExitRules.QuantityEpsilon;
        var closingSide = ManagedExitRules.ClosingSide(pos.Side);
        double positionPnl = pos.PositionPnl;
        var side = pos.Side;
        string entryId = pos.EntryId;
        var time = pos.Time;
        double entryPrice = pos.EntryPrice;
        if (closed)
        {
            _closedInfo.Add(new TradeInfo(entryId, side, pos.InitialQty, entryPrice, time, price, bar.Date, positionPnl));
            _pos = null;
        }

        fills.Add(new FillInfo(reason, entryId, closingSide, qty, price, bar.Date,
            IsEntry: false, reason, commission,
            PositionClosed: closed, RealizedPnl: pnl, PositionPnl: closed ? positionPnl : null,
            StopFill: stop, TargetFill: target));
    }

    private static double TakeCarry(Position pos, double closeQty)
    {
        if (pos.Carry == 0.0 || pos.RemainingQty <= 0 || closeQty <= 0) return 0.0;
        double taken = pos.Carry * Math.Min(1.0, closeQty / pos.RemainingQty);
        pos.Carry -= taken;
        return taken;
    }

    private void SampleDrawdown(double value)
    {
        if (value > _peak) _peak = value;
        double drawdown = _peak > 0 ? (_peak - value) / _peak : 0;
        if (drawdown > _maxDrawdown) _maxDrawdown = drawdown;
    }

    private void CheckExits(int index, Ohlcv bar, List<FillInfo> fills)
    {
        if (_pos is not { } pos || pos.NoExitChecksOnBar == index) return;

        // Stop first. If one bar reaches both a stop and a target the stop wins: the pessimistic
        // rule, and the one the live manager makes too (ManagedExitRules is shared).
        if (pos.Stop.HasValue && ManagedExitRules.StopHit(pos.Side, pos.Stop.Value, bar))
        {
            // Not pos.Stop: when the bar OPENS past the stop the market gapped through it and was
            // never at that price. Exit slippage too: a stop firing into a fast move is where real
            // slippage is worst.
            double exitPrice = _fill.Exit(BarFill.StopExit(pos.Stop.Value, bar.Open, pos.Side), pos.Side, _props);
            BookExitRow(index, bar, pos.RemainingQty, exitPrice,
                pos.StopMoved ? "Breakeven stop" : "Stop hit", fills, stop: true, target: false);
            return;
        }

        // Target rungs, in order. Each closes its portion of the INITIAL quantity.
        while (_pos is { } p && p.TpPrices.Count > 0)
        {
            double tpPrice = p.TpPrices.Peek();
            if (!ManagedExitRules.TargetHit(p.Side, tpPrice, bar)) break;

            p.TpPrices.Dequeue();
            double portion = p.TpPortions.Count > 0 ? p.TpPortions.Dequeue() : 1.0;
            double closeQty = ManagedExitRules.CloseQuantity(p.RemainingQty, p.InitialQty, portion);
            if (closeQty <= 0) break;

            // A bar that opened beyond the rung filled there, which is better than the rung.
            double fillPx = _fill.Exit(BarFill.TargetExit(tpPrice, bar.Open, p.Side), p.Side, _props);
            BookExitRow(index, bar, closeQty, fillPx, $"TP rung hit at {tpPrice:F4}", fills, stop: false, target: true);

            if (_pos is not { } still) break;   // that rung closed the position
            // The stop moves once, after the first rung, and is not tested again this bar.
            if (!still.StopMoved)
            {
                still.Stop = ManagedExitRules.StopAfterFirstTarget(still.Adjust, still.EntryPrice, still.Stop);
                still.StopMoved = true;
            }
        }

        // ATR trail, once the first rung has gone and the author asked for one.
        if (_pos is { } t && t.StopMoved && t.Adjust == StopAdjustOnTp1.TrailByAtr && t.Stop.HasValue
            && (_fullSeries == null || index < _fullSeries.Count))
        {
            double atr = TrailAtrAt(index, t.TrailPeriod);
            t.Stop = ManagedExitRules.AtrTrailStop(atr, bar.Close, t.TrailMultiple, t.Side, t.Stop.Value);
        }
    }

    private double TrailAtrAt(int index, int period)
    {
        if (_fullSeries != null)
        {
            if (_trailAtrPeriod != period)
            {
                _trailAtr = ManagedExitRules.TrailAtrSeries(_fullSeries, period);
                _trailAtrPeriod = period;
            }
            return index < _trailAtr.Length ? _trailAtr[index] : double.NaN;
        }

        // Without the whole series, work it out from the bars seen so far: Wilder's value at the
        // newest bar uses only that bar and the ones before it, so the answer is the same number.
        _trailAtr = ManagedExitRules.TrailAtrSeries(_seen, period);
        _trailAtrPeriod = period;
        return _trailAtr.Length > 0 ? _trailAtr[^1] : double.NaN;
    }

    public void MarkToMarket(int index, Ohlcv bar)
    {
        // Drawdown and the equity curve belong to the account, not just its closed trades. Marked
        // once at the bar close so an intrabar move that recovers before the close is not counted.
        double marked = _equity;
        if (_pos is { } pos)
        {
            double unrealised = pos.Side == OrderSide.Buy
                ? (bar.Close - pos.EntryPrice) * pos.RemainingQty - pos.Carry
                : (pos.EntryPrice - bar.Close) * pos.RemainingQty - pos.Carry;
            marked += unrealised;
        }
        _openProfit = marked - _equity;
        SampleDrawdown(marked);
        if (index == 0) _curve.Add(new EquityPoint(bar.Date, _equity));
        else _curve.Add(new EquityPoint(bar.Date, marked));
    }

    public IReadOnlyList<FillInfo> EndOfData(int index, Ohlcv lastBar, Ohlcv? previous)
    {
        var fills = new List<FillInfo>();
        if (_pos is { } pos && pos.RemainingQty > 0)
        {
            // The bar loop stops one short of the last bar, so its holding interval never accrued.
            // Without this the last bar of every run is held for free.
            if (previous != null && pos.BarIndex < index)
            {
                pos.Carry += StrategyBacktester.CarryCostForInterval(
                    previous.Value.Date, lastBar.Date, lastBar.Close, pos.RemainingQty, pos.Side, _carry);
            }

            double price = _fill.Exit(lastBar.Close, pos.Side, _props);
            BookExitRow(index, lastBar, pos.RemainingQty, price, "End of data", fills, stop: false, target: false);
        }

        _curve.Add(new EquityPoint(lastBar.Date, _equity));
        return fills;
    }
}
