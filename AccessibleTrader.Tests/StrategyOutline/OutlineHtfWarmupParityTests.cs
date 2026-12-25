using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Tests.StrategyGolden;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>
/// Higher-timeframe warm-up through OutlineStrategy behaves as through ConfigurableStrategy: the same
/// prewarm calls, no signal until the data is in, one sentence while it is not, and an open gate when
/// there is nothing to wait for. Both paths are driven with the same fake data service.
/// </summary>
public sealed class OutlineHtfWarmupParityTests
{
    private sealed class HeldMtf : IMultiTimeframeDataService
    {
        public readonly List<string> Prewarms = new();
        public readonly List<string> Bars = new();
        public bool Hold;
        private readonly List<TaskCompletionSource<bool>> _held = new();
        private readonly List<Task> _tasks = new();

        public Task<IReadOnlyList<Ohlcv>> GetBarsAsync(string market, string provider, string symbol, string timeframe, int count)
        {
            Bars.Add($"{market}|{provider}|{symbol}|{timeframe}|{count}");
            return Task.FromResult((IReadOnlyList<Ohlcv>)Array.Empty<Ohlcv>());
        }
        public IReadOnlyList<Ohlcv> GetCachedBars(string provider, string symbol, string timeframe) => Array.Empty<Ohlcv>();
        public void Clear() { }
        public Task PrewarmIndicatorAsync(string market, string provider, string symbol, string timeframe,
            string indicatorCode, Dictionary<string, object> parameters, int count)
        {
            Prewarms.Add($"{market}|{provider}|{symbol}|{timeframe}|{indicatorCode}|{string.Join(",", parameters.OrderBy(k => k.Key).Select(k => $"{k.Key}={k.Value}"))}|{count}");
            if (!Hold) return Task.CompletedTask;
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _held.Add(tcs);
            _tasks.Add(tcs.Task);
            return tcs.Task;
        }
        public Dictionary<string, double[]>? GetCachedIndicator(string provider, string symbol, string timeframe, string indicatorCode) => null;
        public async Task ReleaseAsync()
        {
            foreach (var t in _held) t.TrySetResult(true);
            await Task.WhenAll(_tasks);
        }
    }

    private static StrategySpec HtfSpec(ConditionNode? cond = null)
    {
        var c = StrategyGoldenCases.All().First();
        GoldenStrategy.TryOrigin(c.MakeStrategy(GoldenFixtures.Data(c.Csv)), out var s, out _);
        cond ??= new ConditionGroup("root", LogicOperator.And, new List<ConditionNode>
        {
            new ConditionLeaf("a", "GOLDEN_OSC.value", LeafOperator.GreaterThan, 0, Timeframe: "1h"),
            new ConditionLeaf("b", "GOLDEN_OSC.value", LeafOperator.GreaterThan, -1, Timeframe: "1h"),
            new ConditionLeaf("c", "GOLDEN_FAST.value", LeafOperator.GreaterThan, 0, Timeframe: "4h"),
            new ConditionLeaf("d", "GOLDEN_FAST.value", LeafOperator.CrossesAboveLine, SecondSignalDescriptorId: "GOLDEN_SLOW.value",
                Timeframe: "1d", SecondTimeframe: "1w", Parameters: new Dictionary<string, double> { ["lookbackPeriods"] = 50 }),
        });
        return s with { Id = "htf", Name = "Htf", Conditions = cond };
    }

    private static (ConfigurableStrategy Old, OutlineStrategy New, HeldMtf OldMtf, HeldMtf NewMtf, OutlineLiveParityTests.Bus OldBus, OutlineLiveParityTests.Bus NewBus)
        Pair(StrategySpec spec, bool hold)
    {
        var om = new HeldMtf { Hold = hold };
        var nm = new HeldMtf { Hold = hold };
        var ob = new OutlineLiveParityTests.Bus();
        var nb = new OutlineLiveParityTests.Bus();
        var old = new ConfigurableStrategy(spec, new ConditionEvaluator(new GoldenCatalog(), mtf: null),
            new RiskPlanResolver(null), new GoldenCatalog(), ob, instanceId: "i", mtf: om);
        var neu = new OutlineStrategy(new OutlineMigrator().Migrate(spec),
            new OutlineConditionEvaluator(new ConditionEvaluator(new GoldenCatalog(), mtf: null)),
            new RiskPlanResolver(null), nb, "i", nm, new GoldenCatalog(), 0);
        return (old, neu, om, nm, ob, nb);
    }

    private static readonly Func<WorkspaceState> LiveState = () =>
    {
        var c = StrategyGoldenCases.All().First();
        return c.MakeState(GoldenFixtures.Data(c.Csv)) with { IsBacktesting = false, Identity = new ChartIdentity("Spot", "binance", "BTC/USDT", "1h") };
    };

    [Fact]
    public void The_same_prewarm_calls_are_made()
    {
        var (old, neu, om, nm, _, _) = Pair(HtfSpec(), hold: false);
        var data = GoldenFixtures.Data(StrategyGoldenCases.All().First().Csv);
        old.Initialize(data.Take(5).ToList(), LiveState(), new Dictionary<string, object>());
        neu.Initialize(data.Take(5).ToList(), LiveState(), new Dictionary<string, object>());
        Assert.NotEmpty(om.Prewarms);
        Assert.NotEmpty(om.Bars);
        Assert.Equal(om.Prewarms.OrderBy(x => x), nm.Prewarms.OrderBy(x => x));
        Assert.Equal(om.Bars.OrderBy(x => x), nm.Bars.OrderBy(x => x));
    }

    [Fact]
    public async Task No_signal_until_warm_one_sentence_while_waiting_and_then_the_gate_opens()
    {
        var (old, neu, om, nm, ob, nb) = Pair(HtfSpec(), hold: true);
        var c = StrategyGoldenCases.All().First();
        var data = GoldenFixtures.Data(c.Csv);
        var state = LiveState();
        old.Initialize(data.Take(1).ToList(), state, new Dictionary<string, object>());
        neu.Initialize(data.Take(1).ToList(), state, new Dictionary<string, object>());
        Assert.False(old.IsPrewarmComplete);
        Assert.False(neu.IsPrewarmComplete);

        for (int n = 1; n <= 10; n++)
        {
            var h = data.Take(n).ToList();
            Assert.Null(old.OnBar(h[^1], h, state));
            Assert.Null(neu.OnBar(h[^1], h, state));
        }
        Assert.Equal(ob.Lines.Select(l => l[(l.IndexOf(": ") + 2)..]), nb.Lines.Select(l => l[(l.IndexOf(": ") + 2)..]));
        Assert.Single(nb.Lines);
        Assert.Contains("higher-timeframe data still warming up", nb.Lines[0]);

        await om.ReleaseAsync();
        await nm.ReleaseAsync();
        Assert.True(old.IsPrewarmComplete);
        Assert.True(neu.IsPrewarmComplete);
        // Past the gate both go on to evaluate, and say nothing more about warming.
        var hh = data.Take(11).ToList();
        old.OnBar(hh[^1], hh, state);
        neu.OnBar(hh[^1], hh, state);
        Assert.Single(nb.Lines, l => l.Contains("warming up"));
    }

    [Fact]
    public void With_no_higher_timeframe_leaf_the_gate_is_open_and_nothing_is_prewarmed()
    {
        var spec = HtfSpec(new ConditionLeaf("a", "GOLDEN_OSC.value", LeafOperator.GreaterThan, 0));
        var (old, neu, om, nm, _, nb) = Pair(spec, hold: true);
        var data = GoldenFixtures.Data(StrategyGoldenCases.All().First().Csv);
        old.Initialize(data.Take(1).ToList(), LiveState(), new Dictionary<string, object>());
        neu.Initialize(data.Take(1).ToList(), LiveState(), new Dictionary<string, object>());
        Assert.Empty(om.Prewarms);
        Assert.Empty(nm.Prewarms);
        Assert.True(neu.IsPrewarmComplete);
        Assert.DoesNotContain(nb.Lines, l => l.Contains("warming up"));
    }

    [Fact]
    public void A_backtest_is_not_held_back_by_the_gate()
    {
        var (old, neu, _, _, ob, nb) = Pair(HtfSpec(), hold: true);
        var data = GoldenFixtures.Data(StrategyGoldenCases.All().First().Csv);
        var state = LiveState() with { IsBacktesting = true };
        old.Initialize(data.Take(1).ToList(), state, new Dictionary<string, object>());
        neu.Initialize(data.Take(1).ToList(), state, new Dictionary<string, object>());
        for (int n = 1; n <= 5; n++)
        {
            var h = data.Take(n).ToList();
            old.OnBar(h[^1], h, state);
            neu.OnBar(h[^1], h, state);
        }
        Assert.Equal(ob.Lines.Count, nb.Lines.Count);
        Assert.Empty(nb.Lines);
    }
}
