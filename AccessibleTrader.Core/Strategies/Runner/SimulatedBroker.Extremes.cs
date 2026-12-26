using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

// The account's and each trade's largest drawdown and run-up, for Pine's strategy.max_drawdown,
// strategy.max_runup, strategy.closedtrades.max_drawdown and the rest (Pine phase 12, 2026-12-26).
// Worked out from TradingView probes s1, s2, p6 and p7; it matches them on every bar and every trade but
// the one difference named below.
//
// The account: a peak and a trough start at the capital. At every fill, with the realised equity after
// it (entry commissions of open lots paid) and the open lots marked at the fill price, the peak takes
// the realised equity less any open LOSS and the trough the realised equity plus any open GAIN. The
// equity is then marked (the drawdown is the peak less that equity and the run-up that equity less
// the trough; each of the four figures, and the percents, of the peak and of the equity, keeps its own
// largest value). Under the Terminal rules the mark is at the end of each bar, at the high and the low.
// Under the TradingView rules it is at each point of the path (open, the nearer extreme, the other,
// close) as the walk reaches it, on the tick, with the realised equity and the lots as they stand
// then: a short closed by a limit on the way down still counts at the high it passed first, and a lot
// that filled inside the bar counts only at the points after its fill (probes p6 and p7). A fill at the
// close (orders processed on the close) is a point too, shown on the next bar (probe p7 bar 973).
// Known difference: once the equity is below zero TradingView still gives a max_runup_percent that no
// formula of the run-up and the equity tried reproduces; the terminal keeps the percent it had (p7,
// from 2025-02-10 08:00).
//
// A trade: the furthest the price went against it and for it from the entry, over the bars it was open
// (the whole of each bar, high and low), except that on the bar it opens and the bar it closes only the
// points of TradingView's path the price passed after the entry and before the exit count, with the
// exit price. Its drawdown is its worst profit at those points, the entry's commission paid, turned into
// a loss, and its run-up its best profit, each never below zero (a trade that never went below its entry
// has a drawdown under its commission, often none). So a stop entry on the way up from the low never saw
// the low, a trade that opens and closes at one open moved only from its entry to its exit price (with
// slippage, 6 against it), and an entry at the close saw nothing of its bar but its fill price, its first
// point: one that never went against it from there has its commission for a drawdown (probes p6 and p7,
// 2026-12-26).
internal sealed partial class SimulatedBroker
{
    private double _extremePeak = double.NaN, _extremeTrough = double.NaN;
    private double _maxDd, _maxDdPercent, _maxRu, _maxRuPercent;
    private double _heldAll, _heldLong, _heldShort;
    // Where the TradingView path walk is: the index of the next point the price will reach (1 during
    // the open, 4 at the close), or -1 under the Terminal rules, which have no path.
    private int _pathNext = -1;

    public StrategyStatistics Statistics =>
        new(_maxDd, _maxDdPercent, _maxRu, _maxRuPercent, _heldAll, _heldLong, _heldShort);

    private double OnTick(double price) =>
        _fill.Rules == FillRules.TradingView ? TradingViewFillModel.ToTick(price, _props.Mintick) : price;

    private double MarkedEquity(double price, Func<Lot, bool>? counts = null) =>
        _equity + _lots.Where(l => counts?.Invoke(l) ?? true)
            .Sum(l => (Buy(l) ? price - l.EntryPrice : l.EntryPrice - price) * l.Remaining - l.Carry);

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
        // A fill at the close is a point the account is marked at (probe p7: a short opened at the close
        // marks a drawdown of its commission there, shown on the next bar).
        if (_pathNext >= 4) MarkAccount(price);
        double open = MarkedEquity(price) - _equity;
        _extremePeak = Math.Max(_extremePeak, _equity + Math.Min(0.0, open));
        _extremeTrough = Math.Min(_extremeTrough, _equity + Math.Max(0.0, open));
    }

    /// <summary>At the end of a bar: the account at the high and the low, and how much each lot has moved.</summary>
    private void MarkExtremes(int index, Ohlcv bar)
    {
        StartExtremes();
        var path = TickPath(bar);
        // Under the TradingView rules the account was marked as the price reached each point of the
        // path (MarkAccountAt); otherwise at the high and the low with every lot.
        if (_pathNext < 0)
        {
            MarkAccount(OnTick(bar.High));
            MarkAccount(OnTick(bar.Low));
        }

        foreach (var lot in _lots)
        {
            if (_pathNext >= 0 && lot.BarIndex == index)
            {
                for (int i = lot.PathFrom; i < path.Length; i++) Excursion(lot, path[i]);
            }
            else
            {
                Excursion(lot, OnTick(bar.High));
                Excursion(lot, OnTick(bar.Low));
            }
            lot.Marked = true;
        }

        double size = _lots.Sum(l => Buy(l) ? l.Remaining : -l.Remaining);
        _heldAll = Math.Max(_heldAll, Math.Abs(size));
        if (size > 0) _heldLong = Math.Max(_heldLong, size);
        if (size < 0) _heldShort = Math.Max(_heldShort, -size);
    }

    /// <summary>
    /// Under the TradingView rules: the account as the price reaches a point of the bar's path, with the
    /// realised equity as it stands then and the lots open then, a lot filled on the way to that point
    /// included and one closed on the way left out (probe p7: a short closed by a limit on the way down
    /// still counts at the high it passed first).
    /// </summary>
    private void MarkAccountAt(int index, Ohlcv bar, int point)
    {
        StartExtremes();
        MarkAccount(TickPath(bar)[point], l => l.BarIndex != index || l.PathFrom <= point);
    }

    private void MarkAccount(double price, Func<Lot, bool>? counts = null)
    {
        double equity = MarkedEquity(price, counts);
        double dd = _extremePeak - equity, ru = equity - _extremeTrough;
        _maxDd = Math.Max(_maxDd, dd);
        _maxRu = Math.Max(_maxRu, ru);
        if (_extremePeak > 0) _maxDdPercent = Math.Max(_maxDdPercent, dd / _extremePeak * 100.0);
        if (equity > 0) _maxRuPercent = Math.Max(_maxRuPercent, ru / equity * 100.0);
    }

    private static void Excursion(Lot lot, double price)
    {
        double move = Buy(lot) ? price - lot.EntryPrice : lot.EntryPrice - price;
        if (move > lot.Favourable) lot.Favourable = move;
        if (-move > lot.Adverse) lot.Adverse = -move;
    }

    private double[] TickPath(Ohlcv bar)
    {
        double o = OnTick(bar.Open), h = OnTick(bar.High), l = OnTick(bar.Low), c = OnTick(bar.Close);
        return Math.Abs(h - o) < Math.Abs(o - l) ? new[] { o, h, l, c } : new[] { o, l, h, c };
    }

    /// <summary>
    /// On the bar a lot closes on: the points of the bar's path the price passed before the exit price
    /// (and after the entry, on the bar it opened), then the exit price.
    /// </summary>
    private void ExcursionsToExit(Lot lot, int index, Ohlcv bar, double price)
    {
        var path = TickPath(bar);
        if (_pathNext >= 0)
        {
            int end = _inOpenPass ? 0 : Math.Min(_pathNext, path.Length);
            for (int i = lot.BarIndex == index ? lot.PathFrom : 0; i < end; i++) Excursion(lot, path[i]);
            Excursion(lot, price);
            return;
        }
        for (int i = 1; i < path.Length; i++)
        {
            if (price >= Math.Min(path[i - 1], path[i]) && price <= Math.Max(path[i - 1], path[i])) break;
            Excursion(lot, path[i]);
        }
        Excursion(lot, price);
    }

    /// <summary>A lot's run-up and drawdown in money for a quantity of it, with its entry commission share.</summary>
    private static (double Runup, double Drawdown) Extremes(Lot lot, double qty, double entryCommission) =>
        (Math.Max(0.0, lot.Favourable * qty - entryCommission), Math.Max(0.0, lot.Adverse * qty + entryCommission));
}
