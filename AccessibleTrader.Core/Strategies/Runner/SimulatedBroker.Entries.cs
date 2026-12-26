using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

internal sealed partial class SimulatedBroker
{
    /// <summary>
    /// Market entries and closes. They fill at <paramref name="price"/>, which is the bar's open
    /// (orders given on the bar before) or its close (<see cref="StrategyProperties.FillOnBarClose"/>).
    /// </summary>
    private void FillMarketOrders(int index, Ohlcv bar, double price, List<FillInfo> fills, double? signalClose = null)
    {
        var closes = _pendingCloses.ToList();
        _pendingCloses.Clear();
        var market = _pending.Where(p => p.Order.Kind == OrderKind.Market).OrderBy(p => p.Seq).ToList();
        _sizingBasis = (_equity, _lots.Select(l => (l.Side, l.EntryPrice, l.Remaining)).ToList());
        try { FillMarketEntries(index, bar, price, fills, signalClose, closes, market); }
        finally { _sizingBasis = null; }
    }

    private void FillMarketEntries(int index, Ohlcv bar, double price, List<FillInfo> fills, double? signalClose,
        List<CloseOrder> closes, List<PendingEntry> market)
    {

        foreach (var entry in market)
        {
            // An earlier market order of the same one-cancels-all group may have cancelled this one.
            if (!_pending.Remove(entry)) continue;
            double fillPrice = _fill.MarketEntry(price, entry.Order.Side, _props);
            double qty = ResolveQuantity(entry.Order, fillPrice, entry, out var why, signalClose ?? price);
            if (!(qty > 0) || !double.IsFinite(qty))
            {
                _notes.Add($"Entry {entry.Order.Id} was skipped: {why ?? "its size is not above zero"}.");
                _legs.RemoveAll(l => l.Waiting == entry);
                continue;
            }
            if (!Affordable(entry.Order.Side, qty, fillPrice))
            {
                _notes.Add($"Entry {entry.Order.Id} was skipped: not enough funds.");
                _legs.RemoveAll(l => l.Waiting == entry);
                continue;
            }

            // An entry with a whole-position close beside it is a reversal: both legs fill at the
            // one price the entry gets, which is the replay's behaviour since it began.
            var beside = closes.FirstOrDefault(c => string.IsNullOrEmpty(c.FromEntry) && c.Quantity == null && c.Portion >= 1.0);
            if (beside != null && _lots.Count > 0)
            {
                closes.Remove(beside);
                // TradingView fills the entry first: one that reverses closes the position itself,
                // under its own name and in its one order, and the close finds nothing left to
                // close (a close_all beside a reversing strategy.entry, probe p4). Beside an entry
                // on the SAME side its behaviour there is unverified; the Terminal path runs.
                bool reverses = _lots[0].Side != entry.Order.Side;
                if (!(reverses && _fill.Rules == FillRules.TradingView))
                    CloseEverything(index, bar, fillPrice, beside.Reason ?? "Closed", beside.Id, fills);
            }

            TryOpen(index, bar, entry, fillPrice, qty, noExit: false, fills);
        }

        // A close with no entry beside it exits like any other exit: against the trader.
        foreach (var close in closes) ExecuteClose(close, index, bar, price, fills);
    }

    /// <summary>Terminal rules: a resting entry waits for the market to reach it (section 7.1 items 3 and 6).</summary>
    private void FillResting(int index, Ohlcv bar, IRestingFillModel model, List<FillInfo> fills)
    {
        foreach (var entry in _pending.Where(p => p.Order.Kind != OrderKind.Market).OrderBy(p => p.Seq).ToList())
        {
            if (!_pending.Contains(entry)) continue;   // cancelled by an OCA partner this bar

            double? price = model.TryFillResting(entry.Order, entry.StopTriggered, bar, _props, out bool triggered);
            if (triggered) entry.StopTriggered = true;
            if (price is not double fillPrice) continue;
            FillPending(index, bar, entry, fillPrice, fills);
        }
    }

    /// <summary>A resting entry has been reached and fills at <paramref name="fillPrice"/>.</summary>
    private void FillPending(int index, Ohlcv bar, PendingEntry entry, double fillPrice, List<FillInfo> fills)
    {
        _pending.Remove(entry);
        double qty = ResolveQuantity(entry.Order, fillPrice, entry, out var why) - entry.Reduced;
        if (!(qty > 0) || !double.IsFinite(qty))
        {
            _notes.Add($"Entry {entry.Order.Id} was skipped: {why ?? "it had no usable size"}.");
            _legs.RemoveAll(l => l.Waiting == entry);
            return;
        }
        if (!Affordable(entry.Order.Side, qty, fillPrice))
        {
            _notes.Add($"Entry {entry.Order.Id} was skipped: not enough funds.");
            _legs.RemoveAll(l => l.Waiting == entry);
            return;
        }
        // It filled inside this bar, in an order nobody can know: it is not stopped out on the bar
        // it filled on (7.1 item 7).
        TryOpen(index, bar, entry, fillPrice, qty, noExit: true, fills);
    }

    /// <summary>
    /// Opens the entry as a lot, after the pyramiding and reversal rules: the same side adds while
    /// the count of open entries is under the limit; the other side closes the whole position at
    /// this one price and opens the new one.
    /// </summary>
    private bool TryOpen(int index, Ohlcv bar, PendingEntry entry, double fillPrice, double qty, bool noExit,
        List<FillInfo> fills)
    {
        double orderShare = 1.0;
        // An entry given against a position that is still there, the same size, reverses it. Any other
        // TradingView entry is a plain order of its size plus the reversal it was given with: against
        // a smaller position it reverses, against a larger one it only takes its size off, and on the
        // same side it adds the whole (probe p7: an "L2" given while short 1 filled as 1.5 after an
        // "L" had reversed the short).
        bool opposite = _lots.Count > 0 && _lots[0].Side != entry.Order.Side;
        bool reversal = opposite && !entry.Modified && (_fill.Rules != FillRules.TradingView ||
            Math.Abs(entry.Reversing - _lots.Sum(l => l.Remaining)) <= ManagedExitRules.QuantityEpsilon);
        if (!reversal) qty += entry.Reversing;
        if (_lots.Count > 0)
        {
            if (_lots[0].Side == entry.Order.Side)
            {
                if (_lots.Count >= _props.PyramidingLimit)
                {
                    _notes.Add($"Entry {entry.Order.Id} was skipped: pyramiding limit {_props.PyramidingLimit}");
                    _legs.RemoveAll(l => l.Waiting == entry);
                    return false;
                }
            }
            else if (!reversal)
            {
                // A modified entry (and under the TradingView rules one given against another position,
                // or none) is a plain order of its size: it takes that much off the position,
                // oldest trades first. Larger than the position, the rest opens on the entry's side
                // (probe p6, 2026-12-26: a 2.5 "L" against a 1 short opened 1.5).
                double take = Math.Min(qty, _lots.Sum(l => l.Remaining));
                double left = take;
                foreach (var lot in _lots.ToList())
                {
                    if (left <= ManagedExitRules.QuantityEpsilon) break;
                    double part = Math.Min(lot.Remaining, left);
                    BookExit(lot, index, bar, part, fillPrice, $"Reduced by entry {entry.Order.Id}", entry.Order.Id,
                        entry.Order.Comment, fills, stop: false, target: false, orderShare: part / qty);
                    left -= part;
                }
                qty -= take;
                if (qty <= ManagedExitRules.QuantityEpsilon)
                {
                    _legs.RemoveAll(l => l.Waiting == entry);
                    RiskAfterExit(index, bar, fillPrice, fills, _inOpenPass);
                    return true;
                }
                // Only a per-order commission is shared out: the others are already in proportion to
                // the quantity (p6: 1.5 contracts at 2 a contract paid 3 to get in, not 1.8).
                if (_props.CommissionKind == CommissionKind.PerOrder) orderShare = qty / (qty + take);
            }
            else
            {
                // TradingView sends a reversal as ONE order (the closing quantity plus the new
                // entry's), so a per-order commission is paid once and split by quantity across
                // the trades it closes and the one it opens.
                double closing = _lots.Sum(l => l.Remaining);
                if (_fill.Rules == FillRules.TradingView && _props.CommissionKind == CommissionKind.PerOrder)
                    orderShare = qty / (closing + qty);
                CloseEverything(index, bar, fillPrice, $"Reversed by entry {entry.Order.Id}", entry.Order.Id, fills,
                    alsoOpening: orderShare < 1.0 ? qty : 0.0);
            }
        }

        OpenLot(index, bar, entry, fillPrice, qty, noExit, fills, orderShare);
        OcaAfterEntry(entry, qty);
        // A reversal's closing fill is tested now that the new position exists, so the limit can close it too.
        RiskAfterExit(index, bar, fillPrice, fills, _inOpenPass);
        return true;
    }

    private void OpenLot(int index, Ohlcv bar, PendingEntry entry, double fillPrice, double qty, bool noExit,
        List<FillInfo> fills, double orderShare = 1.0)
    {
        // The entry is charged UNCONDITIONALLY: a reversal pays to get out and pays again to get in
        // (under the TradingView rules a per-order commission is one charge, shared; see TryOpen).
        double entryCommission = _fill.Commission(fillPrice, qty, _props) * orderShare;
        _equity -= entryCommission;

        var lot = new Lot
        {
            Id = entry.Order.Id,
            Side = entry.Order.Side,
            EntryPrice = fillPrice,
            InitialQty = qty,
            Remaining = qty,
            Time = bar.Date,
            BarIndex = index,
            Comment = entry.Order.Comment,
            EntryCommission = entryCommission,
            Snapshot = entry.Snapshot,
            PositionId = ++_positionId,
            NoExitBar = noExit ? index : -1,
            PathFrom = _inOpenPass || _pathNext < 0 ? 1 : _pathNext,
        };
        _lots.Add(lot);
        TrackFillExtremes(fillPrice);
        // A fill at the close (orders processed on the close) is itself the trade's first point: one that
        // never went against it from there has its commission for a drawdown (probe p7, 43 trades).
        if (_pathNext >= 4) Excursion(lot, fillPrice);

        // The exits that waited for this entry now belong to the lot, priced from its own fill.
        foreach (var leg in _legs.Where(l => l.Waiting == entry).ToList())
        {
            leg.Waiting = null;
            leg.Lot = lot;
            Attach(leg, lot);
        }

        fills.Add(new FillInfo(entry.Order.Id, entry.Order.Id, entry.Order.Side, qty, fillPrice, bar.Date,
            IsEntry: true, entry.Order.Comment ?? "Entry", entryCommission));
    }

    /// <summary>Closes every open lot at one price and one reason (a reversal, or a whole-position close beside an entry).</summary>
    private void CloseEverything(int index, Ohlcv bar, double price, string reason, string exitId, List<FillInfo> fills,
        double alsoOpening = 0.0)
    {
        double total = _lots.Sum(l => l.Remaining) + alsoOpening;
        foreach (var lot in _lots.ToList())
            BookExit(lot, index, bar, lot.Remaining, price, reason, exitId, reason, fills, stop: false, target: false,
                orderShare: total > 0 ? lot.Remaining / total : 1.0);
    }

    /// <summary>A close given on an earlier bar, executed at <paramref name="price"/> (against the trader).</summary>
    private void ExecuteClose(CloseOrder close, int index, Ohlcv bar, double price, List<FillInfo> fills)
    {
        var named = (string.IsNullOrEmpty(close.FromEntry)
            ? _lots.ToList()
            : _lots.Where(l => l.Id == close.FromEntry).ToList());
        double open = named.Sum(l => l.Remaining);
        if (open <= 0) return;

        double want = close.Quantity ?? (close.Portion >= 1.0 ? open : open * close.Portion);
        want = Math.Min(want, open);
        // First in, first out: the size is the named entry's, the contracts the oldest trades'.
        var targets = _props.CloseOldestFirst ? _lots.ToList() : named;
        double wantAtStart = want;
        string reason = close.Reason ?? "Closed by the strategy";
        double lastPx = price;

        foreach (var lot in targets)   // oldest first
        {
            if (want <= ManagedExitRules.QuantityEpsilon) break;
            double take = Math.Min(lot.Remaining, want);
            double px = _fill.Exit(price, lot.Side, _props);
            lastPx = px;
            // TradingView names the exit row by its comment (or the default text); the one close
            // order is split across the entries by quantity.
            string label = _fill.Rules == FillRules.TradingView ? reason : close.Id;
            BookExit(lot, index, bar, take, px, reason, label, reason, fills, stop: false, target: false,
                orderShare: take / wantAtStart);
            want -= take;
        }
        RiskAfterExit(index, bar, lastPx, fills, _inOpenPass);
    }

    private double ResolveQuantity(EntryOrder order, double price, PendingEntry? entry, out string? why,
        double? signalClose = null)
    {
        why = null;
        if (order.Quantity.HasValue) return order.Quantity.Value;
        switch (_props.SizeMode)
        {
            case SizeMode.FixedQuantity: return _props.SizeValue;
            case SizeMode.FixedCash: return price > 0 ? _props.SizeValue / price : 0.0;
            case SizeMode.PercentOfEquity:
                // A market order sizes at its signal close moved by the slippage; a resting order at
                // its fill price, which has any slippage in it already (not probed).
                if (_fill.Rules == FillRules.TradingView)
                    return signalClose is { } c ? TradingViewPercentQuantity(c, order.Side) : TradingViewPercentQuantity(price, null);
                return price > 0 ? _equity * _props.SizeValue / 100.0 / price : 0.0;
            case SizeMode.RiskToStop:
            {
                // Size so that the loss at the stop is SizeValue percent of equity.
                double? distance = StopDistance(entry, price);
                if (distance is not double d || !(d > 0))
                {
                    why = "its size is set by the risk to the stop and it has no stop";
                    return 0.0;
                }
                return _equity * _props.SizeValue / 100.0 / d;
            }
            default: return 0.0;
        }
    }

    /// <summary>How far the first loss-bearing exit waiting on this entry sits from the fill price.</summary>
    private double? StopDistance(PendingEntry? entry, double price)
    {
        if (entry == null) return null;
        foreach (var leg in _legs.Where(l => l.Waiting == entry).OrderBy(l => l.Seq))
        {
            var s = leg.Spec;
            if (s.LossPrice is double lp) return Math.Abs(price - lp);
            if (s.LossDistance is double ld) return ld;
            if (s.Trail?.OffsetPrice is double off) return off;
        }
        return null;
    }
}
