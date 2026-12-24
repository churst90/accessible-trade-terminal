using System.Collections.Immutable;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Sdk.Trading;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// A compiled script class that implements <see cref="IRunnableStrategy"/> (it places its own
/// orders), dressed as an <see cref="ITradingStrategy"/> so it travels through the engine and the
/// library the way every other strategy does. The signal side is inert: the backtester sees that
/// this object is also an <see cref="IRunnableStrategy"/> and hands it to the runner as it is,
/// instead of putting a signal adapter in front of it.
/// </summary>
public sealed class RunnableScriptStrategy : ITradingStrategy, IRunnableStrategy
{
    private readonly IRunnableStrategy _inner;

    public RunnableScriptStrategy(IRunnableStrategy inner)
    {
        _inner = inner;
        Name = inner.GetType().Name;
        Id = "script-" + Name.ToLowerInvariant();
    }

    public string Id { get; }
    public string Name { get; }
    public string Description => "A C# strategy that places its own orders.";
    public StrategyComplexityLevel Complexity => StrategyComplexityLevel.Advanced;
    public IReadOnlyList<StrategyParameter> Parameters => Array.Empty<StrategyParameter>();

    public void Initialize(IReadOnlyList<Ohlcv> history, WorkspaceState state, IDictionary<string, object> parameterValues) { }
    public StrategySignal? OnBar(Ohlcv newBar, IReadOnlyList<Ohlcv> history, WorkspaceState state) => null;
    public void OnOrderFilled(OrderUpdate fill) { }
    public void OnStop() { }
    public StrategyMetrics GetMetrics() => new(0, 0, 0, 0, 0, 0);

    public StrategyProperties Properties => _inner.Properties;
    public void OnBar(IStrategyContext context, StrategyMarket market) => _inner.OnBar(context, market);
    public void OnFill(IStrategyContext context, FillInfo fill) => _inner.OnFill(context, fill);
}
