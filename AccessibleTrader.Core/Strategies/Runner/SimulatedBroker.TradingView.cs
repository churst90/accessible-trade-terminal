using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

internal sealed partial class SimulatedBroker
{
    /// <summary>One order that could fill along the path: where, what kind, and what happens when it does.</summary>
    private sealed record Candidate(int Priority, int Seq, double Level, bool StopLike, OrderSide Side,
        Action<double> Fill);

    /// <summary>
    /// TradingView's rules (section 7.2): the bar is the path open, nearer extreme, other extreme,
    /// close. Resting orders are tested in the order the price meets them. An order that is already
    /// marketable where the price stands fills there, so a gap fills at the open. No carry.
    /// </summary>
    private void WalkPath(int index, Ohlcv bar, Ohlcv? previous, bool lastBar, IPathFillModel model,
        List<FillInfo> fills)
    {
        var path = model.Path(bar);
        double cursor = path[0];
        UpdateTrailsAt(cursor);

        // Walks from the cursor to a point of the path, filling what the price meets on the way.
        void Drain(double target)
        {
            for (int guard = 0; guard < 10_000; guard++)
            {
                var next = NextCandidate(cursor, target, !lastBar);
                if (next is null) break;
                var (cand, price) = next.Value;
                cursor = price;
                cand.Fill(price);
                UpdateTrailsAt(cursor);
            }
        }

        // With a risk limit the open is a point of its own: what is already marketable there fills first
        // (a gap through a stop), then the loss limit is looked at before the price moves on.
        if (RiskInUse)
        {
            Drain(cursor);
            _inOpenPass = false;
            RiskCheckAt(index, bar, path[0], fills);
        }
        _inOpenPass = false;
        MarkAccountAt(index, bar, 0);

        for (int seg = 1; seg < path.Count; seg++)
        {
            _pathNext = seg;
            double target = path[seg];
            Drain(target);
            cursor = target;
            UpdateTrailsAt(cursor);
            MarkAccountAt(index, bar, seg);
            RiskCheckAt(index, bar, cursor, fills);
        }
        _pathNext = path.Count;

        // ATR trails ratchet at the close, as in the Terminal rules.
        if (!lastBar)
            foreach (var lot in _lots.ToList()) UpdateAtrTrail(lot, index, bar);

        (Candidate, double)? NextCandidate(double from, double to, bool exitsAllowed)
        {
            Candidate? best = null;
            double bestDist = double.MaxValue;
            foreach (var c in Candidates(index, bar, fills, exitsAllowed))
            {
                double dist;
                if (Marketable(c, from)) dist = 0.0;
                else if (Between(c.Level, from, to)) dist = Math.Abs(c.Level - from);
                else continue;

                if (best == null || dist < bestDist
                    || (dist == bestDist && (c.Priority < best.Priority
                        || (c.Priority == best.Priority && c.Seq < best.Seq))))
                {
                    best = c;
                    bestDist = dist;
                }
            }
            return best == null ? null : (best, bestDist == 0.0 && Marketable(best, from) ? from : best.Level);
        }
    }

    private static bool Between(double level, double a, double b) =>
        level >= Math.Min(a, b) && level <= Math.Max(a, b);

    /// <summary>
    /// Is the order already executable where the price stands? A stop is once the price is at or
    /// through it; a limit once the price is at it or better.
    /// </summary>
    private static bool Marketable(Candidate c, double price) => c.StopLike
        ? (c.Side == OrderSide.Buy ? price >= c.Level : price <= c.Level)
        : (c.Side == OrderSide.Buy ? price <= c.Level : price >= c.Level);

    private IEnumerable<Candidate> Candidates(int index, Ohlcv bar, List<FillInfo> fills, bool exitsAllowed)
    {
        var list = new List<Candidate>();

        if (exitsAllowed)
        {
            foreach (var leg in _legs.Where(l => l.Lot != null).ToList())
            {
                var lot = leg.Lot!;
                var closing = ManagedExitRules.ClosingSide(lot.Side);
                if (leg.Loss is double loss)
                    list.Add(new Candidate(0, leg.Seq, StopOnTick(loss, closing), StopLike: true, closing, price =>
                    {
                        if (!_legs.Contains(leg) || _lots.Count == 0) return;
                        double px = _fill.Exit(price, lot.Side, _props);
                        FillLeg(leg, lot, index, bar, px, StopReason(leg), fills, stop: true, target: false);
                    }));
                if (leg.Profit is double profit)
                    list.Add(new Candidate(1, leg.Seq, profit, StopLike: false, closing, price =>
                    {
                        if (!_legs.Contains(leg) || _lots.Count == 0) return;
                        // A limit pays no slippage: it fills at its price or better.
                        FillLeg(leg, lot, index, bar, TradingViewFillModel.ToTick(price, _props.Mintick),
                            $"TP rung hit at {profit:F4}", fills, stop: false, target: true);
                    }));
            }
        }

        foreach (var p in _pending.Where(p => p.Order.Kind != OrderKind.Market).ToList())
        {
            var o = p.Order;
            switch (o.Kind)
            {
                case OrderKind.Limit:
                    list.Add(new Candidate(2, p.Seq, LimitOnTick(o.Limit!.Value, o.Side), false, o.Side,
                        price => EntryFilled(p, price, slip: false)));
                    break;
                case OrderKind.Stop:
                    list.Add(new Candidate(2, p.Seq, StopOnTick(o.Stop!.Value, o.Side), true, o.Side,
                        price => EntryFilled(p, price, slip: true)));
                    break;
                case OrderKind.StopLimit when !p.StopTriggered:
                    list.Add(new Candidate(2, p.Seq, StopOnTick(o.Stop!.Value, o.Side), true, o.Side, price =>
                    {
                        // The stop fires and becomes a limit order, which fills at once if the
                        // price is already inside the limit.
                        p.StopTriggered = true;
                        double limit = LimitOnTick(o.Limit!.Value, o.Side);
                        bool inside = o.Side == OrderSide.Buy ? price <= limit : price >= limit;
                        if (inside) EntryFilled(p, price, slip: false);
                    }));
                    break;
                case OrderKind.StopLimit:
                    list.Add(new Candidate(2, p.Seq, LimitOnTick(o.Limit!.Value, o.Side), false, o.Side,
                        price => EntryFilled(p, price, slip: false)));
                    break;
            }
        }

        return list;

        void EntryFilled(PendingEntry p, double price, bool slip)
        {
            if (!_pending.Contains(p)) return;
            double px = slip ? _fill.MarketEntry(price, p.Order.Side, _props)
                : TradingViewFillModel.ToTick(price, _props.Mintick);
            FillPending(index, bar, p, px, fills);
            // Unlike the Terminal rules, an entry that fills part-way through the bar can be
            // stopped out later in that same bar's path.
            foreach (var lot in _lots) if (lot.NoExitBar == index) lot.NoExitBar = -1;
        }
    }

    /// <summary>
    /// A stop order rests on the symbol's tick, rounded against the trader: a buy stop up, a sell
    /// stop down (a long's trailing stop included). Worked out from TradingView trade lists (stop
    /// entries and stop exits at 20-bar highs and lows with cents, and trailing exits). The
    /// rounding also decides whether the bar reached the stop; a bar that opens through it fills
    /// at the open, on the nearest tick.
    /// </summary>
    private double StopOnTick(double level, OrderSide side) =>
        TradingViewFillModel.ToTick(level, _props.Mintick, side == OrderSide.Buy ? TickRounding.Up : TickRounding.Down);

    /// <summary>
    /// A limit entry rests on the tick at its price or better: a buy limit rounded down, a sell limit
    /// up (probe p7: buy limits at low - 200 on cent lows, 65161.65 filled at 65161, 27 trades). Exit
    /// limits keep the nearest tick: their rounding is not probed.
    /// </summary>
    private double LimitOnTick(double level, OrderSide side) =>
        TradingViewFillModel.ToTick(level, _props.Mintick, side == OrderSide.Buy ? TickRounding.Down : TickRounding.Up);

    private void UpdateTrailsAt(double price)
    {
        foreach (var lot in _lots.ToList()) UpdatePriceTrails(lot, price, price);
    }

    /// <summary>
    /// TradingView sizes a percent-of-equity order from the bar the order was given on: the
    /// equity there (realised result, entry commissions paid, and the open profit marked at that
    /// bar's close) times the percent, less a cash-per-order commission, divided by that close,
    /// rounded DOWN to six decimals. The fill price plays no part in the size.
    /// </summary>
    private double TradingViewPercentQuantity(double signalClose, OrderSide? side) =>
        TradingViewSizing.PercentOfEquityQuantity(
            _sizingBasis?.Equity ?? _equity, _sizingBasis?.Lots ?? _lots.Select(l => (l.Side, l.EntryPrice, l.Remaining)),
            signalClose, _props.SizeValue, _props, side);

    // The account as it stood when the bar's market orders were given: every order filling at one open
    // is sized from it, not from what an earlier fill there left (probe s2: an "S" that reversed and an
    // "L" given beside it both sized 0.442712).
    private (double Equity, List<(OrderSide, double, double)> Lots)? _sizingBasis;

    /// <summary>
    /// TradingView at 100 percent margin fills an entry only if it can pay for it: the quantity
    /// at the fill price must not exceed the equity not already tied up in an open position on the
    /// same side. An entry that cannot be paid for is never opened. Terminal rules: always true.
    /// </summary>
    private bool Affordable(OrderSide side, double qty, double fillPrice)
    {
        if (_fill.Rules != FillRules.TradingView) return true;
        if ((side == OrderSide.Buy ? _props.MarginLong : _props.MarginShort) <= 0) return true;
        double equity = _equity;
        double tied = 0.0;
        foreach (var lot in _lots)
        {
            equity += (lot.Side == OrderSide.Buy ? fillPrice - lot.EntryPrice : lot.EntryPrice - fillPrice) * lot.Remaining;
            if (lot.Side == side) tied += lot.Remaining * fillPrice;
        }
        return qty * fillPrice <= equity - tied + 1e-9;
    }
}
