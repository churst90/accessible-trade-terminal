using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Tests.StrategyGolden;

public sealed class StrategyGoldenTests
{
    private const string RegenerateVariable = "ATT_REGENERATE_STRATEGY_GOLDEN";

    private static async Task<BacktestResult> RunCaseAsync(GoldenCase c)
    {
        var data = GoldenFixtures.Data(c.Csv);
        var config = c.MakeConfig();
        var state = c.MakeState(data);
        var strategy = c.MakeStrategy(data);
        var indicators = c.MakeIndicators?.Invoke();
        var backtester = new StrategyBacktester(indicators: indicators);
        return await backtester.RunAsync(strategy, data, config, state);
    }

    private static string GoldenPath(string caseName) => Path.Combine(GoldenFixtures.GoldenDir, caseName + ".json");

    [Fact]
    public async Task Every_case_matches_its_golden_file()
    {
        var cases = StrategyGoldenCases.All();

        if (Environment.GetEnvironmentVariable(RegenerateVariable) == "1")
        {
            Directory.CreateDirectory(GoldenFixtures.GoldenDir);
            int written = 0;
            foreach (var c in cases)
            {
                var result = await RunCaseAsync(c);
                File.WriteAllText(GoldenPath(c.Name), GoldenRecorder.Record(c.Name, result));
                written++;
            }
            Assert.Fail($"Regenerated {written} golden files; unset the variable and run again.");
        }

        // Every case is run and every difference is listed, so a change meant to move trades shows
        // the whole list of cases it moves in one run, not just the first.
        var diffs = new List<string>();
        foreach (var c in cases)
        {
            string path = GoldenPath(c.Name);
            if (!File.Exists(path))
            {
                diffs.Add($"No golden file for {c.Name}. Regenerate with ATT_REGENERATE_STRATEGY_GOLDEN=1.");
                continue;
            }

            var result = await RunCaseAsync(c);
            string actual = GoldenRecorder.Record(c.Name, result);
            string expected = File.ReadAllText(path);
            string? diff = GoldenRecorder.FirstDifference(c.Name, expected, actual);
            if (diff != null) diffs.Add(diff);
        }
        if (diffs.Count > 0)
            Assert.Fail($"{diffs.Count} of {cases.Count} golden cases differ:\n" + string.Join("\n", diffs));
    }

    [Fact]
    public async Task Every_case_is_deterministic()
    {
        foreach (var c in StrategyGoldenCases.All())
        {
            var first = GoldenRecorder.Record(c.Name, await RunCaseAsync(c));
            var second = GoldenRecorder.Record(c.Name, await RunCaseAsync(c));
            string? diff = GoldenRecorder.FirstDifference(c.Name, first, second);
            if (diff != null)
                Assert.Fail($"case {c.Name}: two runs in one process differ: {diff}");
        }
    }

    [Fact]
    public async Task The_cases_cover_every_risk_option()
    {
        var cases = StrategyGoldenCases.All();
        var stops = new HashSet<StopSourceKind>();
        var targets = new HashSet<TargetSourceKind>();
        var sizings = new HashSet<SizingMode>();
        var adjusts = new HashSet<StopAdjustOnTp1>();
        var leaves = new HashSet<LeafOperator>();
        var tooFew = new List<string>();

        foreach (var c in cases)
        {
            var result = await RunCaseAsync(c);
            if (!c.IsNoTrade && result.Trades.Count < 3)
                tooFew.Add($"{c.Name} ({result.Trades.Count} trades)");
            if (result.Trades.Count == 0) continue;
            foreach (var v in c.Used.Stops) stops.Add(v);
            foreach (var v in c.Used.Targets) targets.Add(v);
            foreach (var v in c.Used.Sizings) sizings.Add(v);
            foreach (var v in c.Used.Adjusts) adjusts.Add(v);
            foreach (var v in c.Used.Leaves) leaves.Add(v);
        }

        Assert.True(tooFew.Count == 0,
            "Cases that are not named no_trades recorded fewer than 3 trades: " + string.Join(", ", tooFew));

        var missing = new List<string>();
        foreach (var v in Enum.GetValues<StopSourceKind>())
            if (!stops.Contains(v)) missing.Add($"StopSourceKind.{v}");
        foreach (var v in Enum.GetValues<TargetSourceKind>())
            if (!targets.Contains(v)) missing.Add($"TargetSourceKind.{v}");
        foreach (var v in Enum.GetValues<SizingMode>())
            if (!sizings.Contains(v)) missing.Add($"SizingMode.{v}");
        foreach (var v in Enum.GetValues<StopAdjustOnTp1>())
            if (!adjusts.Contains(v)) missing.Add($"StopAdjustOnTp1.{v}");
        foreach (var v in Enum.GetValues<LeafOperator>())
            if (!leaves.Contains(v)) missing.Add($"LeafOperator.{v}");

        Assert.True(missing.Count == 0,
            "Values used by no case that makes at least one trade: " + string.Join(", ", missing));
    }

    [Fact]
    public void Every_golden_file_has_a_case()
    {
        var caseNames = StrategyGoldenCases.All().Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        if (!Directory.Exists(GoldenFixtures.GoldenDir)) return;
        var orphans = Directory.EnumerateFiles(GoldenFixtures.GoldenDir, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => n != null && !caseNames.Contains(n!))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        Assert.True(orphans.Count == 0,
            "Golden files with no case: " + string.Join(", ", orphans));
    }
}
