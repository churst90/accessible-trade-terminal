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
    string? ExitId = null, string? EntryComment = null, string? ExitComment = null)
{
    // Init properties, not constructor parameters: a parameter added to the record would remove the
    // constructor plugins built against an earlier SDK call (see ReleasedSignatures.cs).

    /// <summary>The entry's commission for this trade's quantity (part of <see cref="Commission"/>).</summary>
    public double EntryCommission { get; init; }

    /// <summary>
    /// The most the trade gained along the way, in money, after the entry's commission (never below zero).
    /// Open trades: as of the last bar marked.
    /// </summary>
    public double MaxRunup { get; init; }

    /// <summary>The most the trade lost along the way, in money, with the entry's commission.</summary>
    public double MaxDrawdown { get; init; }
}

/// <summary>One fill. <see cref="IsEntry"/> is false for every exit, rung, stop and close.</summary>
public sealed record FillInfo(
    string OrderId, string EntryId, OrderSide Side, double Quantity, double Price, DateTime Time,
    bool IsEntry, string Reason, double Commission,
    bool PositionClosed = false, double? RealizedPnl = null, double? PositionPnl = null,
    bool StopFill = false, bool TargetFill = false);

/// <summary>Which account-wide limit a <see cref="RiskLimit"/> is.</summary>
public enum RiskLimitKind
{
    /// <summary>
    /// The most the account may lose inside one calendar day (the day of the broker's day zone). The loss is
    /// measured from the equity at the first bar's open of the day, open profit included. When it is reached
    /// everything is closed and nothing trades for the rest of that day.
    /// </summary>
    MaxIntradayLoss,

    /// <summary>
    /// The most the closed-trade equity may fall below its highest value so far. When it is reached everything
    /// is closed and nothing trades for the rest of the run.
    /// </summary>
    MaxDrawdown,
}

/// <summary>How a <see cref="RiskLimit"/> value is read.</summary>
public enum RiskLimitUnit
{
    /// <summary>The value is an amount of money.</summary>
    Cash,

    /// <summary>
    /// The value is a percent of the equity the limit is measured from: the equity at the start of the day for
    /// <see cref="RiskLimitKind.MaxIntradayLoss"/>, the highest closed equity for <see cref="RiskLimitKind.MaxDrawdown"/>.
    /// </summary>
    PercentOfEquity,
}

/// <summary>
/// One account-wide limit, as TradingView's <c>strategy.risk.max_intraday_loss</c> and <c>max_drawdown</c> are.
/// A strategy gives it with <see cref="IStrategyContext.SetRiskLimit"/>; the latest limit of each kind wins.
/// </summary>
/// <param name="Value">Above zero: a sum of money, or a percent.</param>
/// <param name="AlertMessage">What the strategy asked to be sent when the limit fires. Kept; nothing sends alerts yet.</param>
/// <param name="DayZone">
/// For <see cref="RiskLimitKind.MaxIntradayLoss"/>: the clock whose calendar day the limit counts (a Pine script's
/// symbol zone; a built strategy's market clock). Null keeps the broker's own, which is UTC unless the host set it.
/// </param>
public sealed record RiskLimit(RiskLimitKind Kind, double Value, RiskLimitUnit Unit, string? AlertMessage = null,
    TimeZoneInfo? DayZone = null);

public interface IStrategyContext
{
    // Doing
    void Entry(EntryOrder order);
    void Exit(ExitOrder order);
    void Close(CloseOrder order);
    void Cancel(CancelOrder order);
    void CloseAll(string? comment = null);

    /// <summary>
    /// Sets an account-wide limit. A script that sets it on every bar, as a Pine script does, is fine: the latest
    /// call of each <see cref="RiskLimitKind"/> replaces the one before. A value that is not above zero removes it.
    /// </summary>
    void SetRiskLimit(RiskLimit limit);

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
