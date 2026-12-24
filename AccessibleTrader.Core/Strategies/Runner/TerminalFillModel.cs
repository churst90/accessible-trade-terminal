using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// The Terminal rules (docs/STRATEGY_DESIGN.md section 7.1). A market or stop fill pays slippage
/// plus half the quoted spread; a limit fill pays commission only; a limit that is touched fills.
/// </summary>
internal sealed class TerminalFillModel : IFillModel
{
    public FillRules Rules => FillRules.Terminal;

    /// <summary>
    /// Slippage plus half the quoted spread, as one fraction. Half, because OHLCV bars are one
    /// price series: a buyer pays half the spread above it and a seller receives half of it below.
    /// </summary>
    private static double Adverse(StrategyProperties p) => p.SlippagePercent + p.SpreadPercent / 2.0;

    private static double Slip(double price, StrategyProperties p) =>
        p.SlippageUnit == SlippageUnit.PriceUnits
            ? p.SlippagePercent + price * (p.SpreadPercent / 2.0)
            : price * Adverse(p);

    public double MarketEntry(double price, OrderSide side, StrategyProperties props)
    {
        double slip = Slip(price, props);
        return side == OrderSide.Buy ? price + slip : price - slip;
    }

    public double Exit(double price, OrderSide heldSide, StrategyProperties props)
    {
        double slip = Slip(price, props);
        return heldSide == OrderSide.Buy ? price - slip : price + slip;
    }

    public double? TryFillResting(EntryOrder order, Ohlcv bar, StrategyProperties props)
    {
        switch (order.Kind)
        {
            case OrderKind.Limit:
            {
                double limit = order.Limit!.Value;
                // Touch fills: a bar whose low only reaches the limit exactly does fill (question 4).
                bool reached = order.Side == OrderSide.Buy ? bar.Low <= limit : bar.High >= limit;
                if (!reached) return null;
                // A gap through the limit fills at the open, which is the better price. Otherwise at
                // the limit. No slippage and no spread: a limit is a price promise (question 5).
                return BarFill.Price(limit, bar.Open, order.Side, stopLike: false);
            }
            case OrderKind.Stop:
            {
                double stop = order.Stop!.Value;
                bool reached = order.Side == OrderSide.Buy ? bar.High >= stop : bar.Low <= stop;
                if (!reached) return null;
                // A stop becomes a market order: it pays slippage and the half spread, and a bar
                // that opens through it fills at the open.
                return MarketEntry(BarFill.Price(stop, bar.Open, order.Side, stopLike: true), order.Side, props);
            }
            default:
                return null;   // market orders fill at the open; stop-limit arrives in step 4
        }
    }

    public double Commission(double price, double quantity, StrategyProperties props) => props.CommissionKind switch
    {
        CommissionKind.PerOrder => props.CommissionRate,
        CommissionKind.PerUnit => quantity * props.CommissionRate,
        _ => price * quantity * props.CommissionRate,
    };
}
