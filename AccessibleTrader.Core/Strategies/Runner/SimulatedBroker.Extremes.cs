using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

// The account's and each trade's largest drawdown and run-up, for Pine's strategy.max_drawdown,
// strategy.max_runup, strategy.closedtrades.max_drawdown and the rest (Pine phase 12, 2026-12-26).
// Worked out from two TradingView probes (s1 and s2), and it matches them on every bar and every trade.
//
// The account: a peak and a trough start at the capital. At every fill, with the realised equity after
// it (entry commissions of open lots paid) and the open lots marked at the fill price, the peak takes
// the realised equity less any open LOSS and the trough the realised equity plus any open GAIN. At the
// end of each bar the equity is marked at the high and the low (on the tick under the TradingView
// rules): the drawdown is the peak less that equity and the run-up that equity less the trough. Each
// of the four figures (and the percents, of the peak and of the equity) keeps its own largest value.
// The close needs no mark of its own: the open trades are all on one side, so the equity at the close
// lies between the two.
//
// A trade: the furthest the price went against it and for it from the entry, over the bars it was open
// (the whole of each bar, high and low) and, on the bar it closes, along TradingView's path (open, the
// nearer extreme, the other, close) up to the exit price. Its drawdown is that times the quantity plus
// the entry's commission; its run-up the same less the commission, never below zero. A trade that opens
// and closes at the same open never moved, so the path stops at once and both are zero (with slippage,
// where the entry and exit prices differ from the open, not probed).
internal sealed partial class SimulatedBroker
{
    private double _extremePeak = double.NaN, _extremeTrough = double.NaN;
    private double _maxDd, _maxDdPercent, _maxRu, _maxRuPercent;
    private double _heldAll, _heldLong, _heldShort;

    public StrategyStatistics Statistics =>
        new(_maxDd, _maxDdPercent, _maxRu, _maxRuPercent, _heldAll, _heldLong, _heldShort);

    private double OnTick(double price) =>
        _fill.Rules == FillRules.TradingView ? TradingViewFillModel.ToTick(price, _props.Mintick) : price;

    private double MarkedEquity(double price) =>
        _equity + _lots.Sum(l => (Buy(l) ? price - l.EntryPrice : l.EntryPrice - price) * l.Remaining - l.Carry);

    private void StartExtremes()
    {
        if (!double.IsNaN(_extremePeak)) return;
        _extremePeak = _props.Capital;
        _extremeTrough = _props.Capital;
    }

    /// <summary>After a fill: the peak and the trough take the realised equity with the open loss or gain.</summary>
    private void TrackFillExtremes(double price)
    {
        StartExtremes();
        double open = MarkedEquity(price) - _equity;
        _extremePeak = Math.Max(_extremePeak, _equity + Math.Min(0.0, open));
        _extremeTrough = Math.Min(_extremeTrough, _equity + Math.Max(0.0, open));
    }

    /// <summary>At the end of a bar: the account at the high and the low, and how much each lot has moved.</summary>
    private void MarkExtremes(Ohlcv bar)
    {
        StartExtremes();
        foreach (double p in new[] { OnTick(bar.High), OnTick(bar.Low) })
        {
            double equity = MarkedEquity(p);
            double dd = _extremePeak - equity, ru = equity - _extremeTrough;
            _maxDd = Math.Max(_maxDd, dd);
            _maxRu = Math.Max(_maxRu, ru);
            if (_extremePeak > 0) _maxDdPercent = Math.Max(_maxDdPercent, dd / _extremePeak * 100.0);
            if (equity > 0) _maxRuPercent = Math.Max(_maxRuPercent, ru / equity * 100.0);
        }

        foreach (var lot in _lots)
        {
            Excursion(lot, OnTick(bar.High));
            Excursion(lot, OnTick(bar.Low));
            lot.Marked = true;
        }

        double size = _lots.Sum(l => Buy(l) ? l.Remaining : -l.Remaining);
        _heldAll = Math.Max(_heldAll, Math.Abs(size));
        if (size > 0) _heldLong = Math.Max(_heldLong, size);
        if (size < 0) _heldShort = Math.Max(_heldShort, -size);
    }

    private static void Excursion(Lot lot, double price)
    {
        double move = Buy(lot) ? price - lot.EntryPrice : lot.EntryPrice - price;
        if (move > lot.Favourable) lot.Favourable = move;
        if (-move > lot.Adverse) lot.Adverse = -move;
    }

    /// <summary>
    /// On the bar a lot closes on: the points of the bar's path the price passed before the exit price,
    /// then the exit price.
    /// </summary>
    private void ExcursionsToExit(Lot lot, Ohlcv bar, double price)
    {
        double o = OnTick(bar.Open), h = OnTick(bar.High), l = OnTick(bar.Low), c = OnTick(bar.Close);
        var path = Math.Abs(h - o) < Math.Abs(o - l) ? new[] { o, h, l, c } : new[] { o, l, h, c };
        for (int i = 1; i < path.Length; i++)
        {
            if (price >= Math.Min(path[i - 1], path[i]) && price <= Math.Max(path[i - 1], path[i])) break;
            Excursion(lot, path[i]);
        }
        Excursion(lot, price);
    }

    /// <summary>A lot's run-up and drawdown in money for a quantity of it, with its entry commission share.</summary>
    private static (double Runup, double Drawdown) Extremes(Lot lot, double qty, double entryCommission) =>
        (Math.Max(0.0, lot.Favourable * qty - entryCommission), lot.Adverse * qty + entryCommission);
}
