using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>What a strategy may read about the account at the bar being processed.</summary>
internal sealed record BrokerSnapshot(
    double Equity, double PositionSize, double AveragePrice,
    IReadOnlyList<TradeInfo> OpenTrades, IReadOnlyList<TradeInfo> ClosedTrades,
    double OpenProfit = 0);

/// <summary>
/// The account's extremes so far, as Pine's strategy.max_drawdown, max_runup and max_contracts_held_*
/// report them. Money for the drawdown and run-up, percent for their percents, contracts for the rest.
/// </summary>
internal sealed record StrategyStatistics(
    double MaxDrawdown, double MaxDrawdownPercent, double MaxRunup, double MaxRunupPercent,
    double MaxHeldAll, double MaxHeldLong, double MaxHeldShort);

/// <summary>
/// Where orders go. <see cref="SimulatedBroker"/> is pure and deterministic; the live broker
/// (step 6) talks to the order service. Strategy authors never see this.
/// </summary>
internal interface IStrategyBroker
{
    void Submit(EntryOrder order, IReadOnlyDictionary<string, double>? featureSnapshot = null);
    void Submit(ExitOrder order);
    void Submit(CloseOrder order);
    void Cancel(string id);
    void CloseAll(string? comment = null);

    /// <summary>Sets a risk limit; the latest of each kind wins (section 7.2 items 21 to 23).</summary>
    void SetRiskLimit(RiskLimit limit);

    /// <summary>
    /// Called by the runner once per bar, in the fixed order of section 7.1: orders given on the
    /// previous bar fill, carry accrues, exits are checked. With <paramref name="lastBar"/> only
    /// the fills happen, because the last bar is reserved for closing what is left.
    /// </summary>
    IReadOnlyList<FillInfo> ProcessBar(int index, Ohlcv bar, Ohlcv? previous, bool lastBar);

    /// <summary>
    /// With <see cref="StrategyProperties.FillOnBarClose"/>, fills the market orders given on this
    /// bar at its close. Called by the runner after the strategy has run. Otherwise nothing.
    /// </summary>
    IReadOnlyList<FillInfo> FillAtBarClose(int index, Ohlcv bar);

    /// <summary>The fill rules this broker runs under.</summary>
    FillRules Rules { get; }

    /// <summary>Marks equity at the bar's close, for drawdown and the equity curve.</summary>
    void MarkToMarket(int index, Ohlcv bar);

    /// <summary>Closes what is left at the last close, reason "End of data", and finishes the curve.</summary>
    IReadOnlyList<FillInfo> EndOfData(int index, Ohlcv lastBar, Ohlcv? previous);

    BrokerSnapshot Snapshot { get; }
    StrategyStatistics Statistics { get; }
    double MaxDrawdown { get; }
    IReadOnlyList<TradeRecord> Trades { get; }
    IReadOnlyList<EquityPoint> EquityCurve { get; }
    IReadOnlyList<string> Notes { get; }
}
