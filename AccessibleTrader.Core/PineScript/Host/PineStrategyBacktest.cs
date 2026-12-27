using System.Globalization;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.PineScript.Host;

/// <summary>
/// One backtest of a Pine strategy. <see cref="Problems"/> is filled, and <see cref="Report"/> null,
/// when the script cannot run; <see cref="Message"/> is the sentence to show and say either way.
/// </summary>
public sealed record PineBacktestOutcome(string Message, IReadOnlyList<string> Problems, PineBacktestReport? Report)
{
    public bool Ok => Report is not null;
}

/// <summary>
/// What a Pine backtest found. <see cref="Metrics"/> counts positions, as the Builder's backtest does.
/// Its drawdown is one number per run: under the terminal's rules, taken on equity marked at every bar
/// close, so an open loss counts; under TradingView's rules, TradingView's own
/// (<c>strategy.max_drawdown_percent</c>, from the peak with the open loss at every point of the bar's
/// path), with <see cref="MaxDrawdownAmount"/> its money figure (<c>strategy.max_drawdown</c>; NaN under the
/// terminal's rules). <see cref="Mintick"/> is NaN when the chart's prices gave no step.
/// </summary>
public sealed record PineBacktestReport(
    StrategyMetrics Metrics, IReadOnlyList<BacktestTrade> Trades, IReadOnlyList<string> Notes,
    double ProfitFactor, int BarsUsed, double Mintick, FillRules RulesUsed, string Summary,
    double MaxDrawdownAmount = double.NaN);

/// <summary>
/// Runs a Pine strategy over the chart's bars as the Strategy Lab's <c>pine-strategy</c> command does:
/// the script's own <c>strategy()</c> line sets the capital, the size and the costs. The terminal has no
/// tick size for a symbol, so the tick is the smallest price step in the bars. The chart's symbol, when
/// given, is what <c>syminfo</c> reads, as on the chart.
/// </summary>
public static class PineStrategyBacktest
{
    // A tick finer than this is a float's noise, not a price step.
    private const int MaxTickDecimals = 10;

    public static PineBacktestOutcome Run(
        string source, IReadOnlyList<Ohlcv> bars, string? timeframe, FillRules rules,
        IPineLibrarySource? libraries = null, CancellationToken cancellationToken = default, string? symbol = null)
    {
        if (bars.Count < 2) return Refused("Load chart data first.");

        double mintick = EstimateMintick(bars);
        var (multiplier, period) = PineIndicatorProvider.TimeframePeriod(timeframe) ?? (60, "60");
        var options = new PineRuntimeOptions
        {
            MinTick = mintick,
            TimeframeMultiplier = multiplier,
            TimeframePeriod = period,
            SymbolInfo = PineIndicatorProvider.ChartSymbol(symbol),
            CancellationToken = cancellationToken,
        };

        var created = PineStrategy.Create(source, options, rules, libraries);
        if (created.Strategy is not { } strategy)
        {
            int n = created.Problems.Count;
            return new PineBacktestOutcome(
                n == 1 ? "The strategy cannot run: 1 problem found." : $"The strategy cannot run: {n} problems found.",
                created.Problems, null);
        }

        var props = created.Properties ?? new StrategyProperties();
        var broker = new SimulatedBroker(props, new CarryTerms(0, 8, 0), FillModels.For(props), bars, strategy.DayZone);
        var runner = new StrategyRunner(strategy, broker, new RunnerOptions());
        for (int i = 0; i < bars.Count - 1; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            runner.OnBar(bars[i], new StrategyMarket(bars[i], new Prefix(bars, i + 1), WorkspaceState.Initial, i));
        }
        runner.Finish(bars[^1]);
        var run = runner.Result(props);

        var m = run.Metrics;
        // Under TradingView's rules the drawdown is TradingView's (Cody, 2026-12-27): one number per run.
        double drawdownAmount = double.NaN;
        if (run.RulesUsed == FillRules.TradingView)
        {
            var stats = broker.Statistics;
            m = m with { MaxDrawdown = stats.MaxDrawdownPercent / 100.0 };
            drawdownAmount = stats.MaxDrawdown;
        }
        double profitFactor = m.GrossLoss > 0 ? m.GrossProfit / m.GrossLoss : double.NaN;
        var notes = run.Notes.Concat(strategy.Notes).Distinct().ToList();
        string summary = Summary(m, run.RulesUsed);
        // Notes are listed, not spoken: the count tells a listener there is something about this run to
        // read below. The note every run carries, about live orders, is not counted.
        int aboutRun = notes.Count(n => n != StrategyRunner.LiveOrdersNote);
        string noted = aboutRun switch { 0 => "", 1 => " 1 note.", _ => $" {aboutRun.ToString(CultureInfo.InvariantCulture)} notes." };
        // A script that stopped part way gave results for part of the data: said first, so the numbers are
        // heard as partial.
        string opening = strategy.StoppedOnBar is int stopped
            ? (stopped >= 0 ? $"Backtest stopped early on bar {stopped.ToString("N0", CultureInfo.InvariantCulture)}. " : "Backtest stopped early. ")
            : "Backtest complete. ";
        return new PineBacktestOutcome(opening + summary + noted, Array.Empty<string>(),
            new PineBacktestReport(m, run.Trades.Select(RunnerMetrics.ToBacktestTrade).ToList(), notes,
                profitFactor, bars.Count, mintick, run.RulesUsed, summary, drawdownAmount));
    }

    internal static string Summary(StrategyMetrics m, FillRules rules = FillRules.Terminal)
    {
        var c = CultureInfo.InvariantCulture;
        string trades = m.TotalSignals == 1 ? "1 trade" : $"{m.TotalSignals.ToString(c)} trades";
        string profitable = m.TotalSignals == 0 ? "" : $", {(m.WinRate * 100).ToString("F1", c)} percent profitable";
        string net = m.TotalPnL < 0
            ? $"net loss {(-m.TotalPnL).ToString("F2", c)}"
            : $"net profit {m.TotalPnL.ToString("F2", c)}";
        string measure = rules == FillRules.TradingView ? ", as TradingView measures it" : " including open trades";
        return $"{trades}{profitable}, {net}, maximum drawdown {(m.MaxDrawdown * 100).ToString("F1", c)} percent{measure}.";
    }

    /// <summary>
    /// The smallest price step the bars show: ten to the minus the most decimals any open, high, low or
    /// close of the last 500 bars needs. NaN when there are none (every price a whole number of
    /// thousands, say, still gives 1).
    /// </summary>
    internal static double EstimateMintick(IReadOnlyList<Ohlcv> bars)
    {
        int most = -1;
        for (int i = Math.Max(0, bars.Count - 500); i < bars.Count; i++)
        {
            var b = bars[i];
            most = Math.Max(most, Math.Max(Math.Max(Decimals(b.Open), Decimals(b.High)), Math.Max(Decimals(b.Low), Decimals(b.Close))));
        }
        return most < 0 ? double.NaN : Math.Pow(10, -most);
    }

    private static int Decimals(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) return -1;
        decimal d;
        try { d = (decimal)value; } catch (OverflowException) { return -1; }
        // (decimal)double keeps 15 significant digits; dividing by 1.000... drops trailing zeros.
        d /= 1.000000000000000000000000000000000m;
        int scale = (decimal.GetBits(d)[3] >> 16) & 0xFF;
        return Math.Min(scale, MaxTickDecimals);
    }

    private static PineBacktestOutcome Refused(string message) => new(message, Array.Empty<string>(), null);

    /// <summary>The first <c>count</c> bars, without copying them on every bar.</summary>
    private sealed class Prefix(IReadOnlyList<Ohlcv> bars, int count) : IReadOnlyList<Ohlcv>
    {
        public Ohlcv this[int index] => (uint)index < (uint)count ? bars[index] : throw new ArgumentOutOfRangeException(nameof(index));
        public int Count => count;
        public IEnumerator<Ohlcv> GetEnumerator()
        {
            for (int i = 0; i < count; i++) yield return bars[i];
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
