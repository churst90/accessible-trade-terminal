using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;

namespace AccessibleTrader.Sdk.Strategies;

/// <summary>What a strategy is shown for the bar being processed. Nothing here is ahead of that bar.</summary>
/// <param name="Bar">The bar that just closed.</param>
/// <param name="History">Every bar up to and including <paramref name="Bar"/>.</param>
/// <param name="State">The workspace the strategy reads indicators from.</param>
/// <param name="Index">Zero-based position of <paramref name="Bar"/> in the run.</param>
/// <param name="InWarmup">True while the run is still warming up: orders given now are dropped.</param>
public sealed record StrategyMarket(
    Ohlcv Bar, IReadOnlyList<Ohlcv> History, WorkspaceState State, int Index, bool InWarmup = false);

/// <summary>
/// One trade as the strategy sees it. An OPEN trade is one named entry and what is left of it.
/// A CLOSED trade is one exit fill and the part of its entry it closed, so an entry closed in three
/// rungs is three closed trades (TradingView counts them the same way).
/// </summary>
/// <param name="Quantity">Always positive; <paramref name="Side"/> gives the direction.</param>
/// <param name="Commission">Paid on this trade so far: the entry's share, and the exit's when closed.</param>
/// <param name="Pnl">Closed trades: the result after costs. Open trades: null.</param>
public sealed record TradeInfo(
    string EntryId, OrderSide Side, double Quantity, double EntryPrice, DateTime EntryTime,
    double? ExitPrice = null, DateTime? ExitTime = null, double? Pnl = null,
    double Commission = 0, int EntryBarIndex = -1, int? ExitBarIndex = null,
    string? ExitId = null, string? EntryComment = null, string? ExitComment = null);

/// <summary>One fill. <see cref="IsEntry"/> is false for every exit, rung, stop and close.</summary>
public sealed record FillInfo(
    string OrderId, string EntryId, OrderSide Side, double Quantity, double Price, DateTime Time,
    bool IsEntry, string Reason, double Commission,
    bool PositionClosed = false, double? RealizedPnl = null, double? PositionPnl = null,
    bool StopFill = false, bool TargetFill = false);

public interface IStrategyContext
{
    // Doing
    void Entry(EntryOrder order);
    void Exit(ExitOrder order);
    void Close(CloseOrder order);
    void Cancel(CancelOrder order);
    void CloseAll(string? comment = null);

    // Reading (values are as of the bar being processed; never ahead)
    double PositionSize { get; }          // signed, + long, - short
    double AveragePrice { get; }
    double Equity { get; }                // realised: the starting capital plus closed results
    double OpenProfit { get; }            // what the open entries would make at this bar's close, after carry
    int OpenTradeCount { get; }
    IReadOnlyList<TradeInfo> OpenTrades { get; }
    IReadOnlyList<TradeInfo> ClosedTrades { get; }
    StrategyProperties Properties { get; }
}

public interface IRunnableStrategy
{
    StrategyProperties Properties { get; }
    void OnBar(IStrategyContext context, StrategyMarket market);
    void OnFill(IStrategyContext context, FillInfo fill);   // replaces OnOrderFilled
}
