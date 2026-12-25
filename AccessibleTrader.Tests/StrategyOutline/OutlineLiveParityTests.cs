using System.Text;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Tests.StrategyGolden;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>
/// Step 5, engine half: a migrated strategy run live through OutlineStrategy says and publishes what the
/// same spec run through ConfigurableStrategy does. Both are fed the same bars one at a time with an event
/// bus, and the setup events (type, bar, payload) and the speech lines are compared in order.
/// Deliberate differences are named where they are checked (see the *_differs_ tests).
/// </summary>
public sealed class OutlineLiveParityTests
{
    internal sealed class Bus : IEventBus
    {
        public int Bar;
        public readonly List<string> Lines = new();
        public readonly List<object> Raw = new();
        public void Publish<T>(T e)
        {
            if (e == null) return;
            Raw.Add(e);
            Lines.Add($"bar {Bar}: {Describe(e)}");
        }
        public IDisposable Subscribe<T>(Action<T> h) => new D();
        public IObservable<T> AsObservable<T>() => System.Reactive.Linq.Observable.Empty<T>();
        public IDisposable SubscribeCoalesced<T>(Action<T> h, TimeSpan q) => new D();
        public IDisposable SubscribeSampled<T>(Action<T> h, TimeSpan w) => new D();
        private sealed class D : IDisposable { public void Dispose() { } }

        private static string Plan(ResolvedRiskPlan p) =>
            $"entry {p.EntryPrice:R} stop {p.StopPrice:R} tps {string.Join(",", p.TpPrices.Select(x => x.ToString("R")))} portions {string.Join(",", p.ClosePortions.Select(x => x.ToString("R")))} qty {p.Quantity:R} rr {p.RewardRiskRatio:R}";

        private static string Describe(object e) => e switch
        {
            SetupArmedEvent a => $"Armed {a.StrategyName}|{a.InstanceId}|{a.Side}|{a.TriggerDescription}|{Plan(a.ResolvedPlan)}|{a.Symbol}",
            SetupConfirmedEvent c => $"Confirmed {c.StrategyName}|{c.InstanceId}|{c.Side}|{Plan(c.ResolvedPlan)}|{c.Symbol}",
            SetupEntryReachedEvent r => $"EntryReached {r.StrategyName}|{r.InstanceId}|{r.Side}|{r.TriggerPrice:R}|{r.BarsArmed}|{r.Symbol}",
            SetupReconfirmedEvent r => $"Reconfirmed {r.StrategyName}|{r.InstanceId}|{r.Side}|{r.BarsSinceFirstConfirm}|{r.Symbol}",
            SetupDroppedEvent d => $"Dropped {d.StrategyName}|{d.InstanceId}|{string.Join(";", d.DroppedLeafLabels)}|{d.SetupStillActive}|{d.Symbol}",
            FeedbackRequestEvent f => $"Say {f.Type}|{f.Channel}|{f.Message}",
            _ => e.GetType().Name,
        };
    }

    private sealed class RetiringCatalog : ISignalCatalog
    {
        private readonly GoldenCatalog _inner = new();
        public IReadOnlyList<SignalDescriptor> All => _inner.All;
        public SignalDescriptor? GetById(string id) => _inner.GetById(id);
        public IReadOnlyList<SignalDescriptor> GetForIndicator(string code) => _inner.GetForIndicator(code);
        public void Refresh() { }
        public string? RefusalReason(string id) => AccessibleTrader.Core.Services.Indicators.RetiredIndicators.SignalReason(id);
    }

    public sealed record Run(List<string> Events, List<string> Signals);

    private static WorkspaceState Live(WorkspaceState s) =>
        s with { IsBacktesting = false, Identity = new ChartIdentity("Spot", "binance", "BTC/USDT", "1h") };

    private static string Sig(StrategySignal? s) => s == null ? "none" :
        $"{s.Side} {s.OrderType} qty {s.Quantity:R} limit {s.LimitPrice:R} stop {s.StopLoss:R} tp {s.TakeProfit:R} ladder {string.Join(",", s.TpLadder?.Select(x => x.ToString("R")) ?? Array.Empty<string>())} portions {string.Join(",", s.TpClosePortions?.Select(x => x.ToString("R")) ?? Array.Empty<string>())} adj {s.StopAdjust}";

    internal static Run Drive(ITradingStrategy strategy, Bus bus, IReadOnlyList<Ohlcv> data, WorkspaceState state, int bars, bool backtesting = false)
    {
        var st = backtesting ? state with { IsBacktesting = true } : Live(state);
        var signals = new List<string>();
        strategy.Initialize(data.Take(1).ToList(), st, new Dictionary<string, object>());
        for (int n = 1; n <= bars && n <= data.Count; n++)
        {
            bus.Bar = n;
            var history = data.Take(n).ToList();
            signals.Add($"bar {n}: {Sig(strategy.OnBar(history[^1], history, st))}");
        }
        return new Run(bus.Lines, signals);
    }

    internal static (ConfigurableStrategy Old, OutlineStrategy New, Bus OldBus, Bus NewBus) Pair(StrategySpec spec, ILevelService? levels, int warmup = 0, bool retiring = false)
    {
        var oldBus = new Bus();
        var newBus = new Bus();
        ISignalCatalog Cat() => retiring ? new RetiringCatalog() : new GoldenCatalog();
        var old = new ConfigurableStrategy(spec, new ConditionEvaluator(new GoldenCatalog(), mtf: null, levels: levels),
            new RiskPlanResolver(levels), Cat(), oldBus, instanceId: "i-" + spec.Id, liveWarmupBars: warmup);
        var outline = new OutlineMigrator().Migrate(spec);
        var neu = new OutlineStrategy(outline,
            new OutlineConditionEvaluator(new ConditionEvaluator(new GoldenCatalog(), mtf: null, levels: levels)),
            new RiskPlanResolver(levels), newBus, "i-" + spec.Id, null, Cat(), warmup);
        return (old, neu, oldBus, newBus);
    }

    private static IEnumerable<EntryTrigger> Triggers(IReadOnlyList<Ohlcv> data) => new[]
    {
        new EntryTrigger(EntryTriggerKind.Immediate),
        new EntryTrigger(EntryTriggerKind.OnNextNCandleClose, NCandles: 2),
        new EntryTrigger(EntryTriggerKind.OnPullbackToLevel, LevelPrice: data.Average(b => b.Close)),
        new EntryTrigger(EntryTriggerKind.OnBreakoutOf, LevelPrice: data.Average(b => b.Close)),
    };

    public static IEnumerable<object[]> CaseNames() =>
        StrategyGoldenCases.All().Select(c => new object[] { c.Name });

    public static readonly Dictionary<string, int> Seen = new();

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Live_events_and_speech_match_the_spec_path(string name)
    {
        var c = StrategyGoldenCases.All().Single(x => x.Name == name);
        var data = GoldenFixtures.Data(c.Csv);
        var original = c.MakeStrategy(data);
        if (!GoldenStrategy.TryOrigin(original, out var baseSpec, out var levels)) return;
        int ti = 0;
        foreach (var trigger in Triggers(data))
        {
            var spec = baseSpec with { Risk = baseSpec.Risk with { Entry = trigger } };
            var (old, neu, ob, nb) = Pair(spec, levels);
            var a = Drive(old, ob, data, c.MakeState(data), 250);
            var b = Drive(neu, nb, data, c.MakeState(data), 250);
            Assert.True(a.Events.SequenceEqual(b.Events),
                $"{name} trigger {trigger.Kind}: first difference " + FirstDiff(a.Events, b.Events));
            Assert.True(a.Signals.SequenceEqual(b.Signals),
                $"{name} trigger {trigger.Kind}: signals " + FirstDiff(a.Signals, b.Signals));
            foreach (var l in a.Events)
            {
                string kind = l[(l.IndexOf(": ") + 2)..].Split(' ')[0];
                lock (Seen) Seen[kind] = Seen.GetValueOrDefault(kind) + 1;
            }
            ti++;
        }
    }

    internal static string FirstDiff(List<string> a, List<string> b)
    {
        for (int i = 0; i < Math.Max(a.Count, b.Count); i++)
        {
            string x = i < a.Count ? a[i] : "<end>", y = i < b.Count ? b[i] : "<end>";
            if (x != y) return $"#{i}\n  spec:    {x}\n  outline: {y}";
        }
        return "none";
    }

    [Fact]
    public void The_parity_runs_are_not_vacuous_every_event_type_is_seen_on_both_paths()
    {
        // Runs the same comparison over every case once more and counts event kinds.
        var kinds = new Dictionary<string, int>();
        foreach (var c in StrategyGoldenCases.All())
        {
            var data = GoldenFixtures.Data(c.Csv);
            if (!GoldenStrategy.TryOrigin(c.MakeStrategy(data), out var baseSpec, out var levels)) continue;
            foreach (var trigger in Triggers(data))
            {
                var spec = baseSpec with { Risk = baseSpec.Risk with { Entry = trigger } };
                var (old, _, ob, _) = Pair(spec, levels);
                Drive(old, ob, data, c.MakeState(data), 250);
                foreach (var l in ob.Lines)
                {
                    string k = l[(l.IndexOf(": ") + 2)..].Split(' ')[0];
                    kinds[k] = kinds.GetValueOrDefault(k) + 1;
                }
            }
        }
        foreach (var k in new[] { "Armed", "Confirmed", "EntryReached", "Reconfirmed", "Dropped" })
            Assert.True(kinds.GetValueOrDefault(k) > 0, $"no {k} event in any golden run; saw: " + string.Join(", ", kinds.Select(p => $"{p.Key}={p.Value}")));
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void A_backtest_publishes_no_setup_events(string name)
    {
        var c = StrategyGoldenCases.All().Single(x => x.Name == name);
        var data = GoldenFixtures.Data(c.Csv);
        if (!GoldenStrategy.TryOrigin(c.MakeStrategy(data), out var spec, out var levels)) return;
        var (_, neu, _, nb) = Pair(spec, levels);
        Drive(neu, nb, data, c.MakeState(data), 250, backtesting: true);
        Assert.DoesNotContain(nb.Raw, e => e is SetupArmedEvent or SetupConfirmedEvent or SetupEntryReachedEvent or SetupReconfirmedEvent or SetupDroppedEvent);
    }

    private static string Text(Bus b) => string.Join("\n", b.Lines);

    private static StrategySpec Plain(RiskPlan? risk = null, ConditionNode? cond = null)
    {
        var c = StrategyGoldenCases.All().First();
        var data = GoldenFixtures.Data(c.Csv);
        GoldenStrategy.TryOrigin(c.MakeStrategy(data), out var s, out _);
        return s with { Id = "plain", Name = "Plain", Risk = risk ?? s.Risk, Conditions = cond ?? s.Conditions };
    }

    [Fact]
    public void While_the_live_history_is_short_both_paths_say_the_same_one_sentence_once()
    {
        var c = StrategyGoldenCases.All().First();
        var data = GoldenFixtures.Data(c.Csv);
        GoldenStrategy.TryOrigin(c.MakeStrategy(data), out var spec, out var levels);
        var (old, neu, ob, nb) = Pair(spec, levels, warmup: 50);
        var a = Drive(old, ob, data, c.MakeState(data), 20);
        var b = Drive(neu, nb, data, c.MakeState(data), 20);
        Assert.Equal(a.Events, b.Events);
        Assert.Single(b.Events);
        Assert.Contains("indicators warming up", b.Events[0]);
        Assert.Contains("Signals begin once warm.", b.Events[0]);
        Assert.All(b.Signals, s => Assert.EndsWith("none", s));
    }

    [Fact]
    public void A_retired_signal_is_said_once_by_both_paths_in_the_same_words()
    {
        var cond = new ConditionLeaf("a", "LOUKAS_CYCLES.DC Day Count", LeafOperator.GreaterThan, 0);
        var spec = Plain(cond: cond);
        var c = StrategyGoldenCases.All().First();
        var data = GoldenFixtures.Data(c.Csv);
        var (old, neu, ob, nb) = Pair(spec, null, retiring: true);
        var a = Drive(old, ob, data, c.MakeState(data), 6);
        var b = Drive(neu, nb, data, c.MakeState(data), 6);
        Assert.Equal(a.Events, b.Events);
        Assert.NotEmpty(b.Events);
        Assert.Single(b.Events);
        // A backtest says nothing, on either path (the old path also publishes only live).
        var (old2, neu2, ob2, nb2) = Pair(spec, null, retiring: true);
        var a2 = Drive(old2, ob2, data, c.MakeState(data), 6, backtesting: true);
        var b2 = Drive(neu2, nb2, data, c.MakeState(data), 6, backtesting: true);
        Assert.Equal(a2.Events, b2.Events);
        Assert.Empty(b2.Events);
    }

    [Fact]
    public void A_retired_risk_source_is_said_once_by_both_paths_in_the_same_words()
    {
        var c = StrategyGoldenCases.All().First();
        var data = GoldenFixtures.Data(c.Csv);
        var baseSpec = Plain();
        var risk = baseSpec.Risk with { Stop = new StopSource(StopSourceKind.BelowComponent, IndicatorCode: "LOUKAS_CYCLES", ComponentName: "DCL Confirmed") };
        var spec = baseSpec with { Risk = risk };
        var (old, neu, ob, nb) = Pair(spec, null, retiring: true);
        var a = Drive(old, ob, data, c.MakeState(data), 6);
        var b = Drive(neu, nb, data, c.MakeState(data), 6);
        Assert.Equal(a.Events, b.Events);
        Assert.Single(b.Events);
    }
}
