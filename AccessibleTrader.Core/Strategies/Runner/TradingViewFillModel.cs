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

    internal static double Slip(double price, StrategyProperties p) =>
        p.SlippageUnit == SlippageUnit.PriceUnits ? p.SlippagePercent : price * p.SlippagePercent;

    /// <summary>
    /// A fill price rounded to the symbol's tick (zero tick: unchanged). Market fills, stop fills
    /// and limit prices round to the NEAREST tick, a half up; a trailing stop rounds against the
    /// trader (down for a long, up for a short). Worked out from a TradingView trade list.
    /// </summary>
    public static double ToTick(double price, double tick, TickRounding how = TickRounding.Nearest)
    {
        if (!(tick > 0) || !double.IsFinite(price)) return price;
        double ticks = price / tick;
        // 1e-9 of a tick keeps 77176.5 / 1 style values from landing on the wrong side through
        // binary representation (a price a hair under .5 of a tick is still .5).
        double rounded = how switch
        {
            TickRounding.Down => Math.Floor(OnFloatTick(price, tick) ?? ticks + 1e-9),
            TickRounding.Up => Math.Ceiling(OnFloatTick(price, tick) ?? ticks - 1e-9),
            _ => Math.Floor(ticks + 0.5 + 1e-9),
        };
        return rounded * tick;
    }

    /// <summary>
    /// TradingView keeps prices as 32-bit floats, and a stop that lands within that precision of a
    /// whole tick sits ON the tick rather than one below (or above) it: a long trailing 1 tick under
    /// a 69438.99 high (69438.9921875 as a float) exits at 69438, under a 61969.99 high
    /// (61969.98828125) at 61968. The tick count when the price is that close to one, else null.
    /// Worked out from 2,256 of 2,257 same-bar trailing exits on BITSTAMP:BTCUSD 4h (tick 1);
    /// whether the closeness is relative (as here) or a fixed part of a tick was not separable
    /// there.
    /// </summary>
    private static double? OnFloatTick(double price, double tick)
    {
        double ticks = (float)price / tick;
        double nearest = Math.Round(ticks);
        return Math.Abs(ticks - nearest) <= Math.Abs(nearest) * FloatEpsilon ? nearest : null;
    }

    /// <summary>The gap between 1 and the next 32-bit float (2^-23).</summary>
    private const double FloatEpsilon = 1.1920928955078125e-7;

    public double MarketEntry(double price, OrderSide side, StrategyProperties props)
    {
        double slip = Slip(price, props);
        return ToTick(side == OrderSide.Buy ? price + slip : price - slip, props.Mintick);
    }

    public double Exit(double price, OrderSide heldSide, StrategyProperties props)
    {
        double slip = Slip(price, props);
        return ToTick(heldSide == OrderSide.Buy ? price - slip : price + slip, props.Mintick);
    }

    public double Commission(double price, double quantity, StrategyProperties props) =>
        FillModels.Commission(price, quantity, props);
}

internal enum TickRounding { Nearest, Down, Up }
