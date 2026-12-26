using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <param name="WarmupBars">Bars at the start of the run during which orders are dropped.</param>
/// <param name="WaitBarsAfterLoss">After a position closes at a loss, new entries are refused for this many bars. 0 is off.</param>
/// <param name="MaxTradesPerDay">New entries filled on one UTC calendar day, at most. 0 is off.</param>
/// <param name="FeatureSnapshot">Called with the decision bar's index when an entry is given; the result rides on the trade rows.</param>
internal sealed record RunnerOptions(
    int WarmupBars = 0,
    int WaitBarsAfterLoss = 0,
    int MaxTradesPerDay = 0,
    SameSideSignal SameSideSignal = SameSideSignal.CloseAndReopen,
    Func<int, IReadOnlyDictionary<string, double>?>? FeatureSnapshot = null);

/// <summary>The account's extremes so far, for a strategy that reports them (Pine's strategy.max_drawdown and the rest).</summary>
internal interface IStrategyStatisticsSource
{
    StrategyStatistics Statistics { get; }
}

/// <summary>What the adapter asks before it turns a signal into orders.</summary>
internal interface IEntryGate
{
    /// <summary>True when a new entry may be given now. When false, <paramref name="why"/> says why and the runner has noted it.</summary>
    bool AdmitsEntry(string entryId, out string why);
}

/// <summary>
/// One loop for a replay and for live bars: the broker processes the bar (fills, exits, carry),
/// the runner marks equity, the strategy's <c>OnBar</c> runs and gives orders, the broker queues
/// them. An order given on bar N is eligible to fill from bar N+1.
///
/// <para>The two gates (wait after a loss, max trades a day) live here, so a backtest and a live
/// run share them. In step 3 only the backtest drives a runner; live keeps its own path and has
/// no gates yet.</para>
/// </summary>
internal sealed class StrategyRunner
{
    private readonly IRunnableStrategy _strategy;
    private readonly IStrategyBroker _broker;
    private readonly RunnerOptions _options;
    private readonly Context _context;
    private readonly List<string> _notes = new();
    private readonly Dictionary<DateTime, int> _entriesByDay = new();

    private int _index = -1;
    private Ohlcv? _previous;
    private int? _lastLossBar;
    private int _currentIndex;
    private Ohlcv _currentBar = default!;

    public StrategyRunner(IRunnableStrategy strategy, IStrategyBroker broker, RunnerOptions options)
    {
        _strategy = strategy;
        _broker = broker;
        _options = options;
        _context = new Context(this);
    }

    /// <summary>Feed one closed bar. The bar's own index in the run is counted here.</summary>
    public void OnBar(Ohlcv bar, StrategyMarket market)
    {
        _index++;
        _currentIndex = _index;
        _currentBar = bar;
        bool warmup = _index < _options.WarmupBars;

        var fills = _broker.ProcessBar(_index, bar, _previous, lastBar: false);
        Notify(fills);

        _broker.MarkToMarket(_index, bar);

        _strategy.OnBar(_context, market with { Index = _index, InWarmup = warmup });

        // FillOnBarClose: what the strategy just ordered fills at this bar's close.
        var closeFills = _broker.FillAtBarClose(_index, bar);
        if (closeFills.Count > 0)
        {
            Notify(closeFills);
            _broker.MarkToMarket(_index, bar);
        }
        _previous = bar;
    }

    /// <summary>
    /// The last bar. Orders given on the bar before it fill at its open, and whatever is open then
    /// closes at its close. No exit is checked on it and the strategy is not asked about it.
    /// </summary>
    public void Finish(Ohlcv lastBar)
    {
        _index++;
        _currentIndex = _index;
        _currentBar = lastBar;
        Notify(_broker.ProcessBar(_index, lastBar, _previous, lastBar: true));
        Notify(_broker.EndOfData(_index, lastBar, _previous));
    }

    private void Notify(IReadOnlyList<FillInfo> fills)
    {
        foreach (var fill in fills)
        {
            if (fill.IsEntry)
                _entriesByDay[fill.Time.Date] = _entriesByDay.GetValueOrDefault(fill.Time.Date) + 1;
            if (fill.PositionClosed && fill.PositionPnl is < 0)
                _lastLossBar = _index;
            _strategy.OnFill(_context, fill);
        }
    }

    private bool Admits(string entryId, out string why)
    {
        why = "";
        if (_currentIndex < _options.WarmupBars)
        {
            why = $"Entry {entryId} was dropped: the run is still warming up.";
        }
        else if (_options.WaitBarsAfterLoss > 0 && _lastLossBar is int lossBar
                 && _currentIndex - lossBar < _options.WaitBarsAfterLoss)
        {
            why = $"Entry {entryId} was skipped: waiting {_options.WaitBarsAfterLoss} "
                + $"{(_options.WaitBarsAfterLoss == 1 ? "bar" : "bars")} after a loss.";
        }
        else if (_options.MaxTradesPerDay > 0
                 && _entriesByDay.GetValueOrDefault(_currentBar.Date.Date) >= _options.MaxTradesPerDay)
        {
            why = $"Entry {entryId} was skipped: {_options.MaxTradesPerDay} "
                + $"{(_options.MaxTradesPerDay == 1 ? "trade" : "trades")} already made today.";
        }
        else return true;

        _notes.Add(why);
        return false;
    }

    /// <summary>The note every result carries: it is about live trading, not about this run.</summary>
    public const string LiveOrdersNote =
        "Live stops and targets are sent as market orders at bar close, not left resting at the venue. "
        + "A live fill can come later or worse than this replay shows.";

    public StrategyResult Result(StrategyProperties props)
    {
        var trades = _broker.Trades;
        var curve = _broker.EquityCurve;
        var notes = new List<string>(_broker.Notes);
        notes.AddRange(_notes);
        notes.Add(LiveOrdersNote);

        return new StrategyResult(
            _broker.Rules, props, trades, curve,
            RunnerMetrics.Compute(trades, curve, _broker.MaxDrawdown, props.Capital),
            notes, _options.SameSideSignal);
    }

    private sealed class Context : IStrategyContext, IEntryGate, IStrategyStatisticsSource
    {
        private readonly StrategyRunner _r;
        public Context(StrategyRunner r) { _r = r; }

        public void Entry(EntryOrder order)
        {
            if (!_r.Admits(order.Id, out _)) return;
            _r._broker.Submit(order, _r._options.FeatureSnapshot?.Invoke(_r._currentIndex));
        }

        public bool AdmitsEntry(string entryId, out string why) => _r.Admits(entryId, out why);

        public void Exit(ExitOrder order) => _r._broker.Submit(order);
        public void Close(CloseOrder order) => _r._broker.Submit(order);
        public void Cancel(CancelOrder order) => _r._broker.Cancel(order.Id);
        public void CloseAll(string? comment = null) => _r._broker.CloseAll(comment);
        public void SetRiskLimit(RiskLimit limit) => _r._broker.SetRiskLimit(limit);

        public double PositionSize => _r._broker.Snapshot.PositionSize;
        public double AveragePrice => _r._broker.Snapshot.AveragePrice;
        public double Equity => _r._broker.Snapshot.Equity;
        public double OpenProfit => _r._broker.Snapshot.OpenProfit;
        public int OpenTradeCount => _r._broker.Snapshot.OpenTrades.Count;
        public IReadOnlyList<TradeInfo> OpenTrades => _r._broker.Snapshot.OpenTrades;
        public IReadOnlyList<TradeInfo> ClosedTrades => _r._broker.Snapshot.ClosedTrades;
        public StrategyProperties Properties => _r._strategy.Properties;
        public StrategyStatistics Statistics => _r._broker.Statistics;
    }
}
