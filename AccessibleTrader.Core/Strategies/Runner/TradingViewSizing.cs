using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// Percent-of-equity size under the TradingView rules (STRATEGY_DESIGN 7.2 item 15), in one place
/// so the broker (Pine and signal strategies) and <c>OutlineStrategy</c> size the same way.
/// </summary>
internal static class TradingViewSizing
{
    /// <summary>
    /// Equity (realised result plus open profit with every open lot marked at the signal close on the
    /// tick) times the percent, less a cash-per-order commission, divided by that close on the tick
    /// (grown by a percent commission, so the entry's commission fits in the cash too), then rounded
    /// down to six decimals. The fill price plays no part. Given the order's side, the close first
    /// moves by the slippage against the trader, up for a buy and down for a sell (probes p8a, p8b,
    /// p8d: 1309 sizes each, 2026-12-26).
    /// </summary>
    /// <param name="realisedEquity">Capital plus realised result, entry commissions paid.</param>
    /// <param name="percent">The share of equity to put in, 0 to 100.</param>
    /// <param name="openLots">Each open lot's side, entry price and quantity still open.</param>
    public static double PercentOfEquityQuantity(
        double realisedEquity, IEnumerable<(OrderSide Side, double EntryPrice, double Remaining)> openLots,
        double signalClose, double percent, StrategyProperties props, OrderSide? side = null)
    {
        if (!(signalClose > 0)) return 0.0;
        // TradingView sizes from the signal close on the symbol's tick (63558.21 sizes as 63558).
        signalClose = TradingViewFillModel.ToTick(signalClose, props.Mintick);
        double equity = realisedEquity;
        foreach (var lot in openLots)
            equity += (lot.Side == OrderSide.Buy ? signalClose - lot.EntryPrice : lot.EntryPrice - signalClose) * lot.Remaining;
        double price = side switch
        {
            OrderSide.Buy => signalClose + TradingViewFillModel.Slip(signalClose, props),
            OrderSide.Sell => signalClose - TradingViewFillModel.Slip(signalClose, props),
            _ => signalClose,
        };
        return QuantityFromEquity(equity, price, percent, props);
    }

    /// <summary>
    /// The quantity a percent of an equity buys at a price on the tick: also Pine's
    /// strategy.default_entry_qty, which takes strategy.equity as it stands (probe s2, every bar, at
    /// the open and at the close). A cash-per-contract commission is paid on every unit, so it adds to
    /// the price (probes p8c and p8e; default_entry_qty takes no slippage, having no side).
    /// </summary>
    public static double QuantityFromEquity(double equity, double price, double percent, StrategyProperties props)
    {
        if (!(price > 0)) return 0.0;
        double cash = equity * percent / 100.0;
        if (props.CommissionKind == CommissionKind.PerOrder) cash -= props.CommissionRate;
        // 30% of 100000 at 42335 with 0.05% commission buys 0.708279, not 0.708633 (probe s2).
        double unitCost = props.CommissionKind switch
        {
            CommissionKind.Percent => price * (1.0 + props.CommissionRate),
            CommissionKind.PerUnit => price + props.CommissionRate,
            _ => price,
        };
        double q = cash / unitCost;
        return Math.Floor(q * 1e6 + 1e-7) / 1e6;
    }
}
