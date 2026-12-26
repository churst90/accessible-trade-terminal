using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

internal sealed partial class SimulatedBroker
{
    private static bool Buy(Lot lot) => lot.Side == OrderSide.Buy;

    /// <summary>
    /// Works the leg's prices out from its lot's own fill: a distance is measured from that entry,
    /// and a price given as well wins (the contract's rule).
    /// </summary>
    private void Attach(ExitLeg leg, Lot lot)
    {
        var s = leg.Spec;
        double sign = Buy(lot) ? 1.0 : -1.0;
        leg.Profit = s.ProfitPrice ?? (s.ProfitDistance is double pd ? lot.EntryPrice + sign * pd : null);
        leg.Loss = s.LossPrice ?? (s.LossDistance is double ld ? lot.EntryPrice - sign * ld : null);
        leg.Moved = false;

        if (s.Trail is { OffsetPrice: double } t)
        {
            leg.Trailing = false;
            leg.Activation = t.ActivationPrice
                ?? (t.ActivationDistance is double ad ? lot.EntryPrice + sign * ad : null);
            leg.TrailBest = lot.EntryPrice;
            if (leg.Activation == null)
            {
                // No activation: the trail runs from the fill.
                leg.Trailing = true;
                leg.Loss = TightenToward(lot, leg.Loss, lot.EntryPrice - sign * t.OffsetPrice!.Value);
            }
        }

        // R is measured against the risk taken at entry: the first stop the lot ever had.
        lot.InitialStop ??= leg.Loss;
    }

    private static double? TightenToward(Lot lot, double? current, double candidate) =>
        current is not double c ? candidate : (Buy(lot) ? Math.Max(c, candidate) : Math.Min(c, candidate));

    /// <summary>How much of the lot a leg covers when it fills.</summary>
    private double LegSize(ExitLeg leg, Lot lot)
    {
        if (WholeOwnExit(leg.Spec)) return Math.Min(OwnLeft(lot), _lots.Sum(l => l.Remaining));
        double size = leg.Spec.Quantity
            ?? (leg.Spec.Portion >= 1.0
                ? lot.Remaining
                : ManagedExitRules.CloseQuantity(lot.Remaining, lot.InitialQty, leg.Spec.Portion));
        return Math.Min(size, lot.Remaining);
    }

    /// <summary>
    /// TradingView, first in, first out: an exit for the whole entry is the entry's own quantity less
    /// what its exits have filled, taken from the oldest trades, whoever's they are. One that has filled
    /// all of it is used up and is not given again (probe p7: "XL2" took 1 of "L" and 0.5 of "L2", the
    /// rest of L2 had no exit after; "XL" then closed 1 though 0.5 of L was left).
    /// </summary>
    private bool WholeOwnExit(ExitOrder spec) =>
        _fill.Rules == FillRules.TradingView && _props.CloseOldestFirst && spec.Quantity == null && spec.Portion >= 1.0;

    private static double OwnLeft(Lot lot) => Math.Max(0.0, lot.InitialQty - lot.ExitedOwn);

    private static string StopReason(ExitLeg leg) =>
        leg.Moved ? "Breakeven stop" : leg.Trailing ? "Trailing stop hit" : "Stop hit";

    /// <summary>Terminal rules for exits: every lot, stops before targets (section 7.1 items 1 and 2).</summary>
    private void CheckExits(int index, Ohlcv bar, List<FillInfo> fills)
    {
        foreach (var lot in _lots.ToList())
        {
            if (!_lots.Contains(lot) || lot.NoExitBar == index) continue;

            // Stops first. If one bar reaches both a stop and a target the stop wins: the
            // pessimistic rule, and the one the live manager makes too (ManagedExitRules is shared).
            foreach (var leg in _legs.Where(l => l.Lot == lot && l.Loss.HasValue).OrderBy(l => l.Seq).ToList())
            {
                if (!_legs.Contains(leg) || !_lots.Contains(lot)) continue;
                if (!ManagedExitRules.StopHit(lot.Side, leg.Loss!.Value, bar)) continue;

                // Not the stop itself: when the bar OPENS past it the market gapped through and was
                // never at that price. Exit slippage too: a stop firing into a fast move is where
                // real slippage is worst.
                double px = _fill.Exit(BarFill.StopExit(leg.Loss.Value, bar.Open, lot.Side), lot.Side, _props);
                FillLeg(leg, lot, index, bar, px, StopReason(leg), fills, stop: true, target: false);
            }

            // Targets, nearest first. Each closes its share of the entry's INITIAL quantity.
            if (_lots.Contains(lot))
            {
                var targets = _legs.Where(l => l.Lot == lot && l.Profit.HasValue).OrderBy(l => l.Seq).ToList();
                targets = Buy(lot)
                    ? targets.OrderBy(l => l.Profit!.Value).ThenBy(l => l.Seq).ToList()
                    : targets.OrderByDescending(l => l.Profit!.Value).ThenBy(l => l.Seq).ToList();
                foreach (var leg in targets)
                {
                    if (!_legs.Contains(leg) || !_lots.Contains(lot)) continue;
                    double tp = leg.Profit!.Value;
                    if (!ManagedExitRules.TargetHit(lot.Side, tp, bar)) continue;

                    // A bar that opened beyond the rung filled there, which is better than the rung.
                    double px = _fill.Exit(BarFill.TargetExit(tp, bar.Open, lot.Side), lot.Side, _props);
                    FillLeg(leg, lot, index, bar, px, $"TP rung hit at {tp:F4}", fills, stop: false, target: true);
                }
            }

            if (_lots.Contains(lot))
            {
                UpdateAtrTrail(lot, index, bar);
                UpdatePriceTrails(lot, bar.High, bar.Low);
            }
        }
    }

    /// <summary>
    /// A leg's price has been reached and it fills. The whole order is gone afterwards, which is
    /// what makes a bracket "one fills, the other is gone". The first profit fill moves the
    /// protective orders of the entry once.
    /// </summary>
    private void FillLeg(ExitLeg leg, Lot lot, int index, Ohlcv bar, double price, string reason,
        List<FillInfo> fills, bool stop, bool target)
    {
        double qty = LegSize(leg, lot);
        _legs.Remove(leg);
        if (qty <= 0) return;

        // TradingView names the exit row by the exit's comment when it has one, else by its id.
        string label = _fill.Rules == FillRules.TradingView && leg.Spec.Comment != null ? leg.Spec.Comment : leg.Spec.Id;
        if (_props.CloseOldestFirst)
        {
            // First in, first out: the leg's size, taken from the oldest open trades.
            double want = qty;
            foreach (var oldest in _lots.ToList())
            {
                if (want <= ManagedExitRules.QuantityEpsilon) break;
                double take = Math.Min(oldest.Remaining, want);
                BookExit(oldest, index, bar, take, price, reason, label, leg.Spec.Comment ?? reason, fills, stop, target,
                    orderShare: take / qty);
                want -= take;
            }
            lot.ExitedOwn += qty;
        }
        else
        {
            BookExit(lot, index, bar, qty, price, reason, label, leg.Spec.Comment ?? reason, fills, stop, target);
        }
        OcaAfterExit(leg);
        RiskAfterExit(index, bar, price, fills, _inOpenPass);

        if (target && _lots.Contains(lot)) MoveStopsAfterFirstTarget(lot);
    }

    private void MoveStopsAfterFirstTarget(Lot lot)
    {
        foreach (var leg in _legs.Where(l => l.Lot == lot && l.IsProtective && !l.Moved).ToList())
        {
            leg.Loss = ManagedExitRules.StopAfterFirstTarget(leg.Spec.AfterFirstTarget, lot.EntryPrice, leg.Loss);
            leg.Moved = true;
        }
    }

    /// <summary>The ATR trail: after the first target for today's managed form, from the fill for a trail that asks for it.</summary>
    private void UpdateAtrTrail(Lot lot, int index, Ohlcv bar)
    {
        if (_fullSeries != null && index >= _fullSeries.Count) return;
        foreach (var leg in _legs.Where(l => l.Lot == lot && (l.Spec.Trail?.AtrMultiple != null || l.Spec.AfterFirstTarget == StopAdjustOnTp1.TrailByAtr)).ToList())
        {
            bool afterTarget = leg.Spec.AfterFirstTarget == StopAdjustOnTp1.TrailByAtr;
            if (afterTarget && !(leg.Moved && leg.Loss.HasValue)) continue;
            double multiple = leg.Spec.Trail?.AtrMultiple ?? 1.5;
            int period = leg.Spec.Trail?.AtrPeriod ?? 14;
            if (!afterTarget && leg.Spec.Trail?.AtrMultiple == null) continue;

            double current = leg.Loss ?? (Buy(lot) ? double.NegativeInfinity : double.PositiveInfinity);
            double atr = TrailAtrAt(index, period);
            double next = ManagedExitRules.AtrTrailStop(atr, bar.Close, multiple, lot.Side, current);
            if (double.IsFinite(next)) leg.Loss = next;
        }
    }

    /// <summary>
    /// Price trails: once activated, the stop sits <c>OffsetPrice</c> behind the best price seen
    /// since, and only ever moves toward the market. Terminal rules update it at the bar's end;
    /// TradingView rules at each point of the bar's path.
    /// </summary>
    private void UpdatePriceTrails(Lot lot, double high, double low)
    {
        foreach (var leg in _legs.Where(l => l.Lot == lot && l.Spec.Trail?.OffsetPrice != null).ToList())
        {
            double offset = leg.Spec.Trail!.OffsetPrice!.Value;
            if (!leg.Trailing)
            {
                // TradingView activates on the price rounded to the nearest tick: a 64657.92 high
                // reaches a 64658 activation (probe p3, bar 5566). Its best price stays the real one.
                bool tv = _fill.Rules == FillRules.TradingView;
                double h = tv ? TradingViewFillModel.ToTick(high, _props.Mintick) : high;
                double l = tv ? TradingViewFillModel.ToTick(low, _props.Mintick) : low;
                bool reached = leg.Activation is double a && (Buy(lot) ? h >= a : l <= a);
                if (!reached) continue;
                leg.Trailing = true;
                leg.TrailBest = leg.Activation!.Value;
            }
            leg.TrailBest = Buy(lot) ? Math.Max(leg.TrailBest, high) : Math.Min(leg.TrailBest, low);
            double candidate = Buy(lot) ? leg.TrailBest - offset : leg.TrailBest + offset;
            leg.Loss = TightenToward(lot, leg.Loss, candidate);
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
}
