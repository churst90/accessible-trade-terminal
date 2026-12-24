using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// The TradingView rules (docs/STRATEGY_DESIGN.md section 7.2). Inside one bar the price goes from
/// the open to whichever of the high and the low is nearer the open, then to the other one, then to
/// the close; the broker tests resting orders along that path. Slippage is a number of price units
/// when <see cref="StrategyProperties.SlippageUnit"/> says so (the setting a Pine import makes),
/// and it is charged on market and stop fills only, never on a limit. There is no spread. The
/// broker also charges no funding or borrow under these rules.
/// </summary>
internal sealed class TradingViewFillModel : IPathFillModel
{
    public FillRules Rules => FillRules.TradingView;

    public IReadOnlyList<double> Path(Ohlcv bar)
    {
        // Section 7.2 item 1: open closer to the high gives open, high, low, close; otherwise
        // open, low, high, close. An exact tie is "otherwise" (the low first), as the text reads.
        bool highFirst = Math.Abs(bar.High - bar.Open) < Math.Abs(bar.Open - bar.Low);
        return highFirst
            ? new[] { bar.Open, bar.High, bar.Low, bar.Close }
            : new[] { bar.Open, bar.Low, bar.High, bar.Close };
    }

    private static double Slip(double price, StrategyProperties p) =>
        p.SlippageUnit == SlippageUnit.PriceUnits ? p.SlippagePercent : price * p.SlippagePercent;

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

    public double Commission(double price, double quantity, StrategyProperties props) =>
        FillModels.Commission(price, quantity, props);
}
