using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Tests.StrategyGolden;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>
/// Piece 2 of step 5: an outline migrated from a golden spec, run as orders by OutlineStrategy,
/// gives the same trades as the spec run through ConfigurableStrategy and the signal adapter.
/// </summary>
public sealed class OutlineStrategyEquivalenceTests
{
    private static OutlineStrategy Rebuild(StrategyGolden.GoldenCase c, IReadOnlyList<AccessibleTrader.Sdk.Models.Ohlcv> data, out string? skipReason)
    {
        skipReason = null;
        var original = c.MakeStrategy(data);
        if (!GoldenStrategy.TryOrigin(original, out var spec, out var levels))
        {
            skipReason = "not a spec case";
            return null!;
        }
        var outline = new OutlineMigrator().Migrate(spec);
        return new OutlineStrategy(
            outline,
            new OutlineConditionEvaluator(new ConditionEvaluator(new GoldenCatalog(), mtf: null, levels: levels)),
            new RiskPlanResolver(levels));
    }

    public static IEnumerable<object[]> CaseNames() =>
        StrategyGoldenCases.All().Select(c => new object[] { c.Name });

    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task An_outline_gives_the_same_trades_as_its_spec(string name)
    {
        var c = StrategyGoldenCases.All().Single(x => x.Name == name);
        var data = GoldenFixtures.Data(c.Csv);
        var outlineStrategy = Rebuild(c, data, out var skip);
        if (skip != null) return;   // plugin and scheduled cases have no spec to migrate

        var viaSpec = await new StrategyBacktester(indicators: c.MakeIndicators?.Invoke())
            .RunAsync(c.MakeStrategy(data), data, c.MakeConfig(), c.MakeState(data));
        var viaOutline = await new StrategyBacktester(indicators: c.MakeIndicators?.Invoke())
            .RunAsync(outlineStrategy, data, c.MakeConfig(), c.MakeState(data));

        Assert.True(viaSpec.Trades.Count == viaOutline.Trades.Count,
            $"{name}: {viaSpec.Trades.Count} trades through the spec, {viaOutline.Trades.Count} through the outline. Notes: {string.Join(" | ", viaOutline.Notes ?? new List<string>())}");
        for (int i = 0; i < viaSpec.Trades.Count; i++)
        {
            var a = viaSpec.Trades[i];
            var b = viaOutline.Trades[i];
            Assert.True(
                a.EntryTime == b.EntryTime && a.EntryPrice == b.EntryPrice && a.Side == b.Side && a.Quantity == b.Quantity
                && a.ExitTime == b.ExitTime && a.ExitPrice == b.ExitPrice && a.PnL == b.PnL && a.ExitReason == b.ExitReason
                && a.StopPrice == b.StopPrice && a.BarsInTrade == b.BarsInTrade && a.PositionId == b.PositionId
                && FeaturesEqual(a.FeatureSnapshot, b.FeatureSnapshot),
                $"{name} trade {i}: spec {a.EntryTime:u} {a.EntryPrice} {a.ExitTime:u} {a.ExitPrice} {a.ExitReason} but outline {b.EntryTime:u} {b.EntryPrice} {b.ExitTime:u} {b.ExitPrice} {b.ExitReason}. Notes: {string.Join(" | ", viaOutline.Notes ?? new List<string>())}");
        }
        Assert.Equal(
            GoldenRecorder.Record(name, viaSpec),
            GoldenRecorder.Record(name, viaOutline));
    }

    /// <summary>
    /// A backtest sizes against the plan's own notional equity, never the live account's balance:
    /// the old path read the account even in the app's backtest (a connected account changed a
    /// risk-percent backtest's sizes). Given a huge account, every golden spec case trades the same.
    /// </summary>
    [Theory]
    [MemberData(nameof(CaseNames))]
    public async Task A_backtest_does_not_size_from_the_live_account(string name)
    {
        var c = StrategyGoldenCases.All().Single(x => x.Name == name);
        var data = GoldenFixtures.Data(c.Csv);
        var plain = Rebuild(c, data, out var skip);
        if (skip != null) return;
        GoldenStrategy.TryOrigin(c.MakeStrategy(data), out var spec, out var levels);
        var rich = new OutlineStrategy(
            new OutlineMigrator().Migrate(spec),
            new OutlineConditionEvaluator(new ConditionEvaluator(new GoldenCatalog(), mtf: null, levels: levels)),
            new RiskPlanResolver(levels),
            accountEquity: () => 1_000_000_000.0);

        var a = await new StrategyBacktester(indicators: c.MakeIndicators?.Invoke())
            .RunAsync(plain, data, c.MakeConfig(), c.MakeState(data));
        var b = await new StrategyBacktester(indicators: c.MakeIndicators?.Invoke())
            .RunAsync(rich, data, c.MakeConfig(), c.MakeState(data));

        Assert.Equal(GoldenRecorder.Record(name, a), GoldenRecorder.Record(name, b));
    }

    private static bool FeaturesEqual(IReadOnlyDictionary<string, double>? a, IReadOnlyDictionary<string, double>? b) =>
        a == null || b == null
            ? a == null && b == null
            : a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var v) && v.Equals(kv.Value));

    [Fact]
    public void Some_golden_cases_are_spec_cases()
    {
        int specCases = 0;
        foreach (var c in StrategyGoldenCases.All())
            if (GoldenStrategy.TryOrigin(c.MakeStrategy(GoldenFixtures.Data(c.Csv)), out _, out _)) specCases++;
        Assert.True(specCases == 18, $"only {specCases} spec cases found");
    }
}
