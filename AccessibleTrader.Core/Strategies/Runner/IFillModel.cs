using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Core.Services.Trading;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// The rules that turn a bar and an order into a fill price. Section 7 of docs/STRATEGY_DESIGN.md
/// lists them; <see cref="TerminalFillModel"/> is the default and matches today's backtester.
/// </summary>
internal interface IFillModel
{
    FillRules Rules { get; }

    /// <summary>A market order at <paramref name="price"/>, moved against the trader.</summary>
    double MarketEntry(double price, OrderSide side, StrategyProperties props);

    /// <summary>An exit of a position held on <paramref name="heldSide"/>, moved against the trader.</summary>
    double Exit(double price, OrderSide heldSide, StrategyProperties props);

    /// <summary>
    /// Whether a RESTING entry is touched by <paramref name="bar"/>, and the price it fills at.
    /// Null when it is not reached. The price already carries whatever costs the rules put on
    /// that kind of fill.
    /// </summary>
    double? TryFillResting(EntryOrder order, Ohlcv bar, StrategyProperties props);

    /// <summary>Commission on one fill.</summary>
    double Commission(double price, double quantity, StrategyProperties props);
}
