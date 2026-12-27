using AccessibleTrader.Core.Services.Alerts;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// What a backtest sized its trades from. An entry that risks a percent of equity is sized from the
/// strategy's notional equity in a backtest, not from the backtest's starting capital, so the Results
/// say so: "Sized from notional equity 10,000." (Cody, 2026-12-27). A fixed size, a fixed cash risk and
/// a percent-of-equity position (sized from the run's own equity) need no such line.
/// </summary>
public static class BacktestSizing
{
    /// <summary>The notional equity the strategy's risk-percent entries were sized from, or null when none was.</summary>
    public static double? NotionalEquity(ITradingStrategy strategy) => strategy switch
    {
        OutlineStrategy o => o.Outline.Entries.Any(e => RisksPercent(o.Outline, e)) ? o.Outline.Properties.NotionalEquity : null,
        // A spec that does not run as its outline sizes from the account when one has reported a
        // balance (ConfigurableStrategy), and from the notional otherwise.
        ConfigurableStrategy c => c.SizesFromNotional ? c.Spec.Risk.NotionalEquity : null,
        _ => null,
    };

    /// <summary>The Results line: "Sized from notional equity 10,000.", the number as the outline writes it.</summary>
    public static string Line(double equity) => $"Sized from notional equity {AlertDescriptions.FormatForSpeech(equity)}.";

    private static bool RisksPercent(StrategyOutline outline, OutlineEntry entry) =>
        entry.PercentOfEquity == null
        && (entry.Size ?? outline.Properties.DefaultSizing)?.Mode == SizingMode.FixedRiskPercent;
}
