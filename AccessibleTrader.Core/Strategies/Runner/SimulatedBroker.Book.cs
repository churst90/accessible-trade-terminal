using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

internal sealed partial class SimulatedBroker
{
    public BrokerSnapshot Snapshot
    {
        get
        {
            double size = _lots.Sum(l => Buy(l) ? l.Remaining : -l.Remaining);
            double held = _lots.Sum(l => l.Remaining);
            double average = held > 0 ? _lots.Sum(l => l.EntryPrice * l.Remaining) / held : 0.0;
            var open = _lots.Select(l =>
            {
                double entryShare = l.InitialQty > 0 ? l.EntryCommission * l.Remaining / l.InitialQty : 0.0;
                var (runup, drawdown) = l.Marked ? Extremes(l, l.Remaining, entryShare) : (0.0, 0.0);
                return new TradeInfo(
                    l.Id, l.Side, l.Remaining, l.EntryPrice, l.Time,
                    Commission: entryShare, EntryBarIndex: l.BarIndex, EntryComment: l.Comment)
                {
                    EntryCommission = entryShare, MaxRunup = runup, MaxDrawdown = drawdown,
                };
            }).ToList();
            return new BrokerSnapshot(_equity, size, average, open, _closedInfo, _openProfit);
        }
    }

    /// <summary>
    /// Books one exit fill: the exit row, the equity, the closed-trade info and the fill the
    /// strategy is told about. The lot is gone, with its exits, when nothing is left of it.
    /// </summary>
    private void BookExit(Lot lot, int index, Ohlcv bar, double qty, double price, string reason, string exitId,
        string? exitComment, List<FillInfo> fills, bool stop, bool target, double orderShare = 1.0)
    {
        // TradingView charges a per-order commission once per ORDER: a close that ends several
        // entries is one order, and each trade carries its quantity's share of it.
        bool tv = _fill.Rules == FillRules.TradingView;
        double commission = tv && _props.CommissionKind == CommissionKind.PerOrder
            ? _props.CommissionRate * orderShare
            : _fill.Commission(price, qty, _props);
        double carry = TakeCarry(lot, qty);
        double pnl = Buy(lot)
            ? (price - lot.EntryPrice) * qty - commission - carry
            : (lot.EntryPrice - price) * qty - commission - carry;

        _staleEquity ??= _equity;   // what the risk limits compare against, before this fill's result
        _equity += pnl;
        SampleDrawdown(_equity);
        _episodePnl += pnl;

        double risk = lot.InitialStop.HasValue ? Math.Abs(lot.EntryPrice - lot.InitialStop.Value) * qty : 0.0;
        // TradingView's trade carries the entry's commission as well as the exit's (its profit is
        // after both). The Terminal rules keep the exit row's own figures, as they always have.
        double entryShare = lot.InitialQty > 0 ? lot.EntryCommission * qty / lot.InitialQty : 0.0;
        double rowPnl = tv ? pnl - entryShare : pnl;
        double rowCommission = tv ? commission + entryShare : commission;
        _trades.Add(new TradeRecord(
            lot.Id, exitId, lot.Side, lot.Time, lot.EntryPrice, bar.Date, price,
            qty, rowPnl, rowCommission, carry, risk > 0 ? rowPnl / risk : double.NaN, reason,
            PositionId: lot.PositionId, StopPrice: lot.InitialStop,
            BarsInTrade: index - lot.BarIndex, FeatureSnapshot: lot.Snapshot));

        // One closed trade per exit fill: the part of the entry this fill closed, after its costs.
        ExcursionsToExit(lot, index, bar, price);
        var (runup, drawdown) = Extremes(lot, qty, entryShare);
        _closedInfo.Add(new TradeInfo(
            lot.Id, lot.Side, qty, lot.EntryPrice, lot.Time, price, bar.Date, pnl - entryShare,
            Commission: entryShare + commission, EntryBarIndex: lot.BarIndex, ExitBarIndex: index,
            ExitId: exitId, EntryComment: lot.Comment, ExitComment: exitComment)
        {
            EntryCommission = entryShare, MaxRunup = runup, MaxDrawdown = drawdown,
        });

        lot.Remaining -= qty;
        if (lot.Remaining <= ManagedExitRules.QuantityEpsilon)
        {
            _lots.Remove(lot);
            // Under the TradingView rules an exit for the whole entry that still has some of its own
            // quantity to fill keeps working while the position lasts, though other exits, first in,
            // first out, closed its trade (probe p7: "XL" took all of "L2", then L2's "XL2" closed
            // the rest of "L").
            _legs.RemoveAll(l => l.Lot == lot && !(_lots.Count > 0 && WholeOwnExit(l.Spec) && OwnLeft(lot) > ManagedExitRules.QuantityEpsilon));
            if (_lots.Count == 0) _legs.RemoveAll(l => l.Lot != null);
        }

        TrackFillExtremes(price);

        bool flat = _lots.Count == 0;
        double episode = _episodePnl;
        if (flat) _episodePnl = 0.0;

        fills.Add(new FillInfo(exitId, lot.Id, ManagedExitRules.ClosingSide(lot.Side), qty, price, bar.Date,
            IsEntry: false, reason, commission,
            PositionClosed: flat, RealizedPnl: pnl, PositionPnl: flat ? episode : null,
            StopFill: stop, TargetFill: target));
    }

    private static double TakeCarry(Lot lot, double closeQty)
    {
        if (lot.Carry == 0.0 || lot.Remaining <= 0 || closeQty <= 0) return 0.0;
        double taken = lot.Carry * Math.Min(1.0, closeQty / lot.Remaining);
        lot.Carry -= taken;
        return taken;
    }

    private void SampleDrawdown(double value)
    {
        if (value > _peak) _peak = value;
        double drawdown = _peak > 0 ? (_peak - value) / _peak : 0;
        if (drawdown > _maxDrawdown) _maxDrawdown = drawdown;
    }

    public void MarkToMarket(int index, Ohlcv bar)
    {
        // Drawdown and the equity curve belong to the account, not just its closed trades. Marked
        // once at the bar close so an intrabar move that recovers before the close is not counted.
        // TradingView marks at the close rounded to the tick, as it fills (probe s1: 77331.01 counts as 77331).
        double close = _fill.Rules == FillRules.TradingView ? TradingViewFillModel.ToTick(bar.Close, _props.Mintick) : bar.Close;
        double unrealised = _lots.Sum(l => (Buy(l)
            ? (close - l.EntryPrice) * l.Remaining
            : (l.EntryPrice - close) * l.Remaining) - l.Carry);
        double marked = _equity + unrealised;
        _openProfit = unrealised;
        SampleDrawdown(marked);
        MarkExtremes(index, bar);

        var point = new EquityPoint(bar.Date, index == 0 ? _equity : marked);
        // A bar can be marked twice (fills at the close come after the first mark); the later one stands.
        if (_lastMarkIndex == index && _curve.Count > 0) _curve[^1] = point;
        else _curve.Add(point);
        _lastMarkIndex = index;
    }

    public IReadOnlyList<FillInfo> EndOfData(int index, Ohlcv lastBar, Ohlcv? previous)
    {
        var fills = new List<FillInfo>();
        foreach (var lot in _lots.ToList())
        {
            // The bar loop stops one short of the last bar, so its holding interval never accrued.
            // Without this the last bar of every run is held for free.
            if (_fill.Rules == FillRules.Terminal && previous != null && lot.BarIndex < index && lot.CarryThrough < index)
            {
                lot.Carry += StrategyBacktester.CarryCostForInterval(
                    previous.Value.Date, lastBar.Date, lastBar.Close, lot.Remaining, lot.Side, _carry);
                lot.CarryThrough = index;
            }

            double price = _fill.Exit(lastBar.Close, lot.Side, _props);
            BookExit(lot, index, lastBar, lot.Remaining, price, "End of data", "end-of-data", "End of data",
                fills, stop: false, target: false);
        }

        _curve.Add(new EquityPoint(lastBar.Date, _equity));
        return fills;
    }
}
