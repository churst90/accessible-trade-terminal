using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Core.Services.Trading;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// The costs and rules that turn an order into a fill price. Section 7 of docs/STRATEGY_DESIGN.md
/// lists them. <see cref="TerminalFillModel"/> is the default and matches today's backtester;
/// <see cref="TradingViewFillModel"/> follows the Strategy Tester. A model that also implements
/// <see cref="IRestingFillModel"/> is tested bar by bar; one that implements
/// <see cref="IPathFillModel"/> is tested along the path the price takes inside the bar.
/// </summary>
internal interface IFillModel
{
    FillRules Rules { get; }

    /// <summary>A market order at <paramref name="price"/>, moved against the trader.</summary>
    double MarketEntry(double price, OrderSide side, StrategyProperties props);

    /// <summary>An exit of a position held on <paramref name="heldSide"/>, moved against the trader.</summary>
    double Exit(double price, OrderSide heldSide, StrategyProperties props);

    /// <summary>Commission on one fill.</summary>
    double Commission(double price, double quantity, StrategyProperties props);
}

/// <summary>Bar-level testing of resting entries, as the Terminal rules do it (section 7.1).</summary>
internal interface IRestingFillModel : IFillModel
{
    /// <summary>
    /// Whether a RESTING entry is touched by <paramref name="bar"/>, and the price it fills at.
    /// Null when it is not reached. The price already carries whatever costs the rules put on
    /// that kind of fill. For a stop-limit, <paramref name="stopTriggered"/> says the stop fired
    /// on an earlier bar, and <paramref name="triggeredNow"/> says it fires on this one.
    /// </summary>
    double? TryFillResting(EntryOrder order, bool stopTriggered, Ohlcv bar, StrategyProperties props,
        out bool triggeredNow);
}

/// <summary>Testing along the path the price takes inside the bar, as TradingView does it (section 7.2).</summary>
internal interface IPathFillModel : IFillModel
{
    /// <summary>The prices in order: open, the nearer of high and low to the open, the other, close.</summary>
    IReadOnlyList<double> Path(Ohlcv bar);
}

internal static class FillModels
{
    public static IFillModel For(StrategyProperties props) =>
        props.FillRules == FillRules.TradingView ? new TradingViewFillModel() : new TerminalFillModel();

    public static double Commission(double price, double quantity, StrategyProperties props) =>
        props.CommissionKind switch
        {
            CommissionKind.PerOrder => props.CommissionRate,
            CommissionKind.PerUnit => quantity * props.CommissionRate,
            _ => price * quantity * props.CommissionRate,
        };
}
