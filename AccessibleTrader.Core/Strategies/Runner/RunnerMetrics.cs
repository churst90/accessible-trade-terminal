using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// The headline numbers of a run, per POSITION: exit rows sharing a position id are summed
/// first, so a three-rung ladder is one win or one loss, as <see cref="StrategyBacktester"/> has
/// always scored it.
/// </summary>
internal static class RunnerMetrics
{
    public static BacktestTrade ToBacktestTrade(TradeRecord t) => new(
        t.EntryTime, t.EntryPrice, t.Side, t.Quantity, t.ExitTime, t.ExitPrice, t.Pnl, t.ExitReason,
        StopPrice: t.StopPrice, BarsInTrade: t.BarsInTrade, FeatureSnapshot: t.FeatureSnapshot,
        PositionId: t.PositionId);

    public static StrategyMetrics Compute(
        IReadOnlyList<TradeRecord> trades, IReadOnlyList<EquityPoint> curve, double maxDrawdown, double startingCapital)
    {
        var positions = StrategyBacktester.PositionPnLs(trades.Select(ToBacktestTrade).ToList());

        int totalTrades = positions.Count;
        int winners = positions.Count(p => p > 0);
        double winRate = totalTrades > 0 ? (double)winners / totalTrades : 0.0;
        double finalEquity = curve.Count > 0 ? curve[^1].Equity : startingCapital;
        double totalPnL = finalEquity - startingCapital;
        double sharpe = StrategyBacktester.ComputeSharpe(curve.Select(c => (c.Date, c.Equity)).ToList());
        double grossProfit = positions.Where(p => p > 0).Sum();
        double grossLoss = positions.Where(p => p < 0).Sum(p => -p);

        return new StrategyMetrics(
            TotalSignals: totalTrades, WinningTrades: winners, WinRate: winRate,
            MaxDrawdown: maxDrawdown, TotalPnL: totalPnL, SharpeRatio: sharpe,
            GrossProfit: grossProfit, GrossLoss: grossLoss);
    }
}
