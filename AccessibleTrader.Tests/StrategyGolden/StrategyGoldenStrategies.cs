using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Sdk.Trading;

namespace AccessibleTrader.Tests.StrategyGolden;

internal sealed class NullEventBus : IEventBus
{
    public IDisposable Subscribe<T>(Action<T> handler) => NullDisposable.Instance;
    public void Publish<T>(T eventData) { }
    public IObservable<T> AsObservable<T>() => new NeverObservable<T>();
    public IDisposable SubscribeCoalesced<T>(Action<T> handler, TimeSpan quietWindow) => NullDisposable.Instance;
    public IDisposable SubscribeSampled<T>(Action<T> handler, TimeSpan window) => NullDisposable.Instance;

    private sealed class NeverObservable<T> : IObservable<T>
    {
        public IDisposable Subscribe(IObserver<T> observer) => NullDisposable.Instance;
    }

    private sealed class NullDisposable : IDisposable
    {
        public static readonly NullDisposable Instance = new();
        public void Dispose() { }
    }
}

internal static class GoldenStrategy
{
    /// <summary>The spec and levels each ConfigurableStrategy was built from, so the outline equivalence test can rebuild the same case as an outline.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ConfigurableStrategy, Tuple<StrategySpec, ILevelService?>> Origins = new();

    public static bool TryOrigin(ITradingStrategy strategy, out StrategySpec spec, out ILevelService? levels)
    {
        if (strategy is ConfigurableStrategy c && Origins.TryGetValue(c, out var o))
        {
            spec = o.Item1;
            levels = o.Item2;
            return true;
        }
        spec = null!;
        levels = null;
        return false;
    }

    public static ConfigurableStrategy Configurable(StrategySpec spec, ILevelService? levels = null)
    {
        var made = MakeConfigurable(spec, levels);
        Origins.Add(made, Tuple.Create(spec, levels));
        return made;
    }

    private static ConfigurableStrategy MakeConfigurable(StrategySpec spec, ILevelService? levels)
    {
        var catalog = new GoldenCatalog();
        return new ConfigurableStrategy(
            spec,
            new ConditionEvaluator(catalog, mtf: null, levels: levels),
            new RiskPlanResolver(levels),
            new GoldenCatalog(),
            new NullEventBus(),
            instanceId: "golden-" + spec.Id);
    }

    public static StrategySpec Spec(string id, OrderSide side, ConditionNode conditions, RiskPlan risk, bool signalsOnHeikinAshi = false) =>
        new(id, id, "golden case", side, conditions, risk, SignalsOnHeikinAshi: signalsOnHeikinAshi);

    public static ConditionLeaf Leaf(string id, string descriptor, LeafOperator op, double value = 0, double? value2 = null,
        int within = 1, string? second = null) =>
        new(id, descriptor, op, Value: value, Value2: value2, WithinNBars: within, SecondSignalDescriptorId: second);
}

internal abstract class GoldenScheduledStrategy : ITradingStrategy
{
    private int _index;
    private readonly StrategyMetrics _metrics;

    protected GoldenScheduledStrategy(StrategyMetrics? metrics = null) => _metrics = metrics ?? new StrategyMetrics(0, 0, 0, 0, 0, 0);

    public virtual string Id => "GOLDEN_SCHEDULED";
    public virtual string Name => "Golden scheduled";
    public virtual string Description => "fixed signals on chosen bars";
    public StrategyComplexityLevel Complexity => StrategyComplexityLevel.Simple;
    public IReadOnlyList<StrategyParameter> Parameters => Array.Empty<StrategyParameter>();

    public void Initialize(IReadOnlyList<Ohlcv> history, WorkspaceState state, IDictionary<string, object> parameterValues) => _index = 0;
    public StrategySignal? OnBar(Ohlcv newBar, IReadOnlyList<Ohlcv> history, WorkspaceState state) => Emit(_index++, newBar);
    protected abstract StrategySignal? Emit(int barIndex, Ohlcv bar);
    public void OnOrderFilled(OrderUpdate fill) { }
    public void OnStop() { }
    public StrategyMetrics GetMetrics() => _metrics;
}

internal sealed class MarketLongThenShortStrategy : GoldenScheduledStrategy
{
    private readonly int[] _buyBars;
    private readonly int[] _sellBars;

    public MarketLongThenShortStrategy(int[]? buyBars = null, int[]? sellBars = null)
    {
        _buyBars = buyBars ?? new[] { 5, 105, 205, 305, 405 };
        _sellBars = sellBars ?? new[] { 55, 155, 255, 355, 455 };
    }

    public override string Id => "GOLDEN_MARKET_REVERSE";

    protected override StrategySignal? Emit(int barIndex, Ohlcv bar)
    {
        if (_buyBars.Contains(barIndex))
            return new StrategySignal(OrderSide.Buy, OrderType.Market, 1, null, null, null, $"long at {barIndex}", 1);
        if (_sellBars.Contains(barIndex))
            return new StrategySignal(OrderSide.Sell, OrderType.Market, 1, null, null, null, $"short at {barIndex}", 1);
        return null;
    }
}

internal sealed class LimitOrderStrategy : GoldenScheduledStrategy
{
    private readonly int[] _bars;
    private readonly double? _quantity;
    private readonly double _stopPct;

    public LimitOrderStrategy(double? quantity = 1, StrategyMetrics? metrics = null, int[]? bars = null, double stopPct = 5.0)
        : base(metrics)
    {
        _quantity = quantity;
        _bars = bars ?? new[] { 5, 55, 105, 155, 205, 255, 305, 355, 405 };
        _stopPct = stopPct;
    }

    public override string Id => "GOLDEN_LIMIT";

    protected override StrategySignal? Emit(int barIndex, Ohlcv bar)
    {
        int pos = Array.IndexOf(_bars, barIndex);
        if (pos < 0) return null;
        var side = pos % 2 == 0 ? OrderSide.Buy : OrderSide.Sell;
        double limit = bar.Close * 0.999;
        double stop = side == OrderSide.Buy ? bar.Close * (1 - _stopPct / 100.0) : bar.Close * (1 + _stopPct / 100.0);
        return new StrategySignal(side, OrderType.Limit, _quantity, limit, stop, null, $"limit order at {barIndex}", 1);
    }
}

internal sealed class TpLadderTrailStrategy : GoldenScheduledStrategy
{
    private readonly int[] _bars;

    public TpLadderTrailStrategy(int[]? bars = null) => _bars = bars ?? new[] { 5, 90, 175, 260, 345, 430 };

    public override string Id => "GOLDEN_LADDER_TRAIL";

    protected override StrategySignal? Emit(int barIndex, Ohlcv bar)
    {
        if (!_bars.Contains(barIndex)) return null;
        double c = bar.Close;
        return new StrategySignal(
            Side: OrderSide.Buy,
            OrderType: OrderType.Market,
            Quantity: 1,
            LimitPrice: null,
            StopLoss: c * 0.99,
            TakeProfit: c * 1.005,
            Rationale: $"ladder trail at {barIndex}",
            Confidence: 1,
            TpLadder: new[] { c * 1.005, c * 1.010, c * 1.015 },
            TpClosePortions: new[] { 0.3, 0.3, 0.2 },
            StopAdjust: StopAdjustOnTp1.TrailByAtr,
            TrailAtrPeriod: 5,
            TrailAtrMultiple: 1.5);
    }
}

internal sealed class SameSideSignalStrategy : GoldenScheduledStrategy
{
    private readonly int[] _bars;
    private readonly double _stopPct;
    private readonly double _tpPct;

    public SameSideSignalStrategy(int[]? bars = null, double stopPct = 0.2, double tpPct = 0.5)
    {
        _bars = bars ?? new[] { 5, 45, 85, 125, 165, 205, 245, 285, 325, 365, 405, 445, 485, 525 };
        _stopPct = stopPct;
        _tpPct = tpPct;
    }

    public override string Id => "GOLDEN_SAME_SIDE";

    protected override StrategySignal? Emit(int barIndex, Ohlcv bar)
    {
        if (!_bars.Contains(barIndex)) return null;
        double c = bar.Close;
        return new StrategySignal(
            OrderSide.Buy, OrderType.Market, 1, null,
            c * (1 - _stopPct / 100.0), c * (1 + _tpPct / 100.0),
            $"same-side buy at {barIndex}", 1,
            StopAdjust: StopAdjustOnTp1.None);
    }
}

internal sealed class WarmupBoundaryStrategy : GoldenScheduledStrategy
{
    private readonly int[] _bars = { 199, 250, 300, 350 };

    public override string Id => "GOLDEN_WARMUP_BOUNDARY";

    protected override StrategySignal? Emit(int barIndex, Ohlcv bar)
    {
        int pos = Array.IndexOf(_bars, barIndex);
        if (pos < 0) return null;
        var side = pos % 2 == 0 ? OrderSide.Buy : OrderSide.Sell;
        return new StrategySignal(side, OrderType.Market, 1, null, null, null, $"boundary {barIndex}", 1);
    }
}
