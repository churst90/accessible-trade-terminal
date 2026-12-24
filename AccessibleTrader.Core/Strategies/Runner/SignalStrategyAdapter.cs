using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using AccessibleTrader.Sdk.Trading;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// Runs today's <see cref="ITradingStrategy"/> on the runner by turning each signal into orders
/// (docs/STRATEGY_DESIGN.md section 5). Every existing strategy, built-in or script, goes through
/// here unchanged.
/// </summary>
internal sealed class SignalStrategyAdapter : IRunnableStrategy
{
    public const string EntryId = "signal";

    private readonly ITradingStrategy _strategy;
    private readonly IPositionSizer _sizer;
    private readonly bool _allowReverse;
    private readonly SameSideSignal _sameSide;
    private readonly bool _restingEntries;
    private readonly bool _notifyFills;

    /// <param name="restingEntries">True: a limit signal waits for the market to reach its price. False: it fills as a market order, the way it did before gap A was fixed.</param>
    /// <param name="notifyFills">True: the strategy's <c>OnOrderFilled</c> is told about each fill.</param>
    public SignalStrategyAdapter(
        ITradingStrategy strategy, StrategyProperties props, IPositionSizer sizer,
        bool allowReverse, SameSideSignal sameSide, bool restingEntries, bool notifyFills)
    {
        _strategy = strategy;
        Properties = props;
        _sizer = sizer;
        _allowReverse = allowReverse;
        _sameSide = sameSide;
        _restingEntries = restingEntries;
        _notifyFills = notifyFills;
    }

    public StrategyProperties Properties { get; }

    public void OnBar(IStrategyContext ctx, StrategyMarket market)
    {
        var signal = _strategy.OnBar(market.Bar, market.History, market.State);

        // Signals returned while indicators are still settling are dropped; the strategy still
        // saw the bar.
        if (market.InWarmup) signal = null;

        // Reverse-on-signal opt-out: with it off, signals while a position is open are dropped so
        // the position rides to its stop, target or the end of the data.
        bool open = ctx.PositionSize != 0;
        if (signal != null && open && !_allowReverse) signal = null;
        if (signal == null) return;

        var metrics = _strategy.GetMetrics();
        double qty = signal.Quantity ?? _sizer.CalculateSize(signal, ctx.Equity, metrics);

        var heldSide = ctx.PositionSize > 0 ? OrderSide.Buy : OrderSide.Sell;
        bool sameSide = open && signal.Side == heldSide;

        if (sameSide && _sameSide == SameSideSignal.RearmOnly)
        {
            // Nothing is added. The stop and targets take the new signal's levels.
            SubmitExits(ctx, signal);
            return;
        }

        // The gates ask before anything is given, so a refused reversal does not close the
        // position it could not replace.
        if (ctx is IEntryGate gate && !gate.AdmitsEntry(EntryId, out _)) return;

        if (open)
            ctx.Close(new CloseOrder("signal-close", 1.0, $"Reversed by {signal.Rationale}"));

        double? limit = _restingEntries && signal.OrderType == OrderType.Limit ? signal.LimitPrice : null;
        ctx.Entry(new EntryOrder(EntryId, signal.Side, qty, limit, null, Comment: signal.Rationale));
        SubmitExits(ctx, signal);
    }

    private int _mostRungs;

    private void SubmitExits(IStrategyContext ctx, StrategySignal signal)
    {
        var (prices, portions) = ManagedExitRules.BuildLadder(signal);
        var rungPrices = prices.ToArray();
        var rungPortions = portions.ToArray();

        if (signal.StopLoss.HasValue || rungPrices.Length > 0)
        {
            var trail = signal.StopAdjust == StopAdjustOnTp1.TrailByAtr
                ? new TrailSpec(null, null, signal.TrailAtrMultiple, signal.TrailAtrPeriod)
                : null;
            ctx.Exit(new ExitOrder("stop", EntryId, null, signal.StopLoss, trail,
                AfterFirstTarget: signal.StopAdjust));
        }

        for (int i = 0; i < rungPrices.Length; i++)
            ctx.Exit(new ExitOrder($"tp{i + 1}", EntryId, rungPrices[i], null, null, rungPortions[i]));

        // A new signal replaces the whole set of exits. Exits are replaced by id, so a rung the
        // new signal does not have is cancelled.
        for (int i = rungPrices.Length; i < _mostRungs; i++) ctx.Cancel(new CancelOrder($"tp{i + 1}"));
        _mostRungs = Math.Max(_mostRungs, rungPrices.Length);
    }

    public void OnFill(IStrategyContext ctx, FillInfo fill)
    {
        if (!_notifyFills) return;
        _strategy.OnOrderFilled(new OrderUpdate(
            fill.OrderId, "", fill.Side, fill.Quantity, fill.Price, 0.0, OrderStatus.Filled,
            fill.StopFill, fill.TargetFill, fill.Time, fill.RealizedPnl));
    }
}
