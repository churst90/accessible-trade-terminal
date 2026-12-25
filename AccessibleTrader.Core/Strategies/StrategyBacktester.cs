using System.Collections.Immutable;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.Strategies;

/// <summary>
/// Replays historical OHLCV data through a strategy bar-by-bar and returns a full backtest result.
/// Simulates fills at the next bar's open price, moved against the trader by slippage and half
/// the quoted spread, and accrues the carry costs of holding — perpetual funding on either side
/// and borrow on a short. Tracks equity curve and key performance metrics.
/// </summary>
public class StrategyBacktester : IStrategyBacktester
{
    private readonly Services.IProfileService? _profileService;
    private readonly Services.Strategies.IBacktestProfileCache? _profileCache;
    private readonly Services.Strategies.IMultiTimeframeDataService? _mtf;
    private readonly Services.IStrategyIndicatorCache? _indicatorCache;
    private readonly Services.IIndicatorService? _indicators;

    /// <param name="indicators">Computes the series a strategy reads on the bars it reads them
    /// on (<see cref="Services.Strategies.StrategyCandles"/>): the real ones when the chart handed
    /// in shows Heikin-Ashi, the Heikin-Ashi ones for a strategy that reads its signals there.
    /// Without it a backtest reads the chart's series as they are, and a Heikin-Ashi-signal
    /// strategy on a candle chart is refused with a reason.</param>
    public StrategyBacktester(
        Services.IProfileService? profileService = null,
        Services.Strategies.IBacktestProfileCache? profileCache = null,
        Services.Strategies.IMultiTimeframeDataService? mtf = null,
        Services.IStrategyIndicatorCache? indicatorCache = null,
        Services.IIndicatorService? indicators = null)
    {
        _profileService = profileService;
        _profileCache   = profileCache;
        _mtf            = mtf;
        _indicatorCache = indicatorCache;
        _indicators     = indicators;
    }

    /// <summary>
    /// Net P&amp;L per POSITION: exit rows sharing a <c>PositionId</c> are summed.
    ///
    /// <para>Rows with <c>PositionId == 0</c> are unattributed — a hand-built row, or a result
    /// from before the field existed — and each counts as its own position, which is exactly
    /// the pre-2026-08-27 behaviour. Attributing them all to one position instead would score
    /// an old result as a single enormous trade.</para>
    /// </summary>
    internal static List<double> PositionPnLs(IReadOnlyList<BacktestTrade> trades)
    {
        var byPosition = new Dictionary<int, double>();
        var unattributed = new List<double>();

        foreach (var t in trades)
        {
            double pnl = t.PnL.GetValueOrDefault();
            if (t.PositionId == 0) unattributed.Add(pnl);
            else byPosition[t.PositionId] = byPosition.GetValueOrDefault(t.PositionId) + pnl;
        }

        var result = new List<double>(byPosition.Count + unattributed.Count);
        result.AddRange(byPosition.Values);
        result.AddRange(unattributed);
        return result;
    }

    /// <summary>
    /// A fill price moved against the trader by <paramref name="adverseFraction"/> — slippage
    /// plus half the quoted spread, as resolved by <see cref="PerSideAdverseFraction"/>.
    ///
    /// <para>An ENTRY pays up to buy and down to sell.</para>
    /// </summary>
    private static double WithSlippage(double price, OrderSide side, double adverseFraction)
    {
        double slip = price * adverseFraction;
        return side == OrderSide.Buy ? price + slip : price - slip;
    }

    /// <summary>
    /// The adverse price fraction paid on ONE side of a round trip: slippage plus half the
    /// quoted bid-ask spread.
    ///
    /// <para>Half, because OHLCV bars are a single price series. A buyer crossing to the ask
    /// pays half the spread above that series and a seller hitting the bid receives half of it
    /// below, so the full quoted spread is paid across a completed round trip and not on each
    /// leg. The two terms are separate inputs because they model different things — slippage is
    /// the market moving while the order is in flight, spread is the cost of crossing at all —
    /// but they compose into one adverse fraction at every fill site.</para>
    /// </summary>
    internal static double PerSideAdverseFraction(BacktestConfig config)
        => config.SlippagePercent + config.SpreadPercent / 2.0;

    /// <summary>
    /// The number of funding settlements strictly after <paramref name="from"/> and at or
    /// before <paramref name="to"/>.
    ///
    /// <para>Boundaries are absolute UTC wall-clock times, not an offset from the entry: with
    /// an 8-hour interval they land on 00:00, 08:00 and 16:00, which is what the major perp
    /// venues actually charge at. Counting them per bar interval rather than per bar is what
    /// makes the cost independent of timeframe — a daily bar crosses three settlements and an
    /// hourly bar crosses one in three, and a position held a week pays the same either way.</para>
    ///
    /// <para>The half-open convention (exclusive of <paramref name="from"/>, inclusive of
    /// <paramref name="to"/>) is what stops a settlement landing exactly on a bar boundary from
    /// being charged twice, once by the bar that ends there and again by the bar that starts
    /// there.</para>
    /// </summary>
    internal static int FundingEventsBetween(DateTime from, DateTime to, double intervalHours)
    {
        if (intervalHours <= 0 || to <= from) return 0;

        long interval = (long)Math.Round(intervalHours * TimeSpan.TicksPerHour);
        if (interval <= 0) return 0;

        // DateTime.Ticks counts from 0001-01-01 00:00, which is itself a midnight, so any
        // interval that divides a day evenly aligns to UTC midnight without an epoch offset.
        // Ticks are never negative, so plain integer division floors correctly.
        return (int)(to.Ticks / interval - from.Ticks / interval);
    }

    /// <summary>
    /// Carry paid (positive) or received (negative) on an open position over one bar interval:
    /// perpetual funding plus, for a short, the borrow.
    ///
    /// <para>Both accrue against <paramref name="markPrice"/> — the bar's close — rather than
    /// the entry price, because that is what the venue charges on. Funding follows the exchange
    /// sign convention: a POSITIVE rate means longs pay shorts. Borrow is charged to shorts
    /// only and on calendar time, so a position held over a weekend costs the same whether the
    /// data is hourly or daily.</para>
    /// </summary>
    internal static double CarryCostForInterval(
        DateTime from, DateTime to, double markPrice, double quantity,
        OrderSide side, BacktestConfig config)
        => CarryCostForInterval(from, to, markPrice, quantity, side,
            new CarryTerms(config.FundingRatePerInterval, config.FundingIntervalHours, config.BorrowRateAnnual));

    internal static double CarryCostForInterval(
        DateTime from, DateTime to, double markPrice, double quantity,
        OrderSide side, CarryTerms config)
    {
        if (quantity <= 0 || markPrice <= 0 || to <= from) return 0.0;

        double notional = markPrice * quantity;
        double cost = 0.0;

        if (config.FundingRatePerInterval != 0.0)
        {
            int settlements = FundingEventsBetween(from, to, config.FundingIntervalHours);
            if (settlements > 0)
                cost += (side == OrderSide.Buy ? 1.0 : -1.0)
                        * config.FundingRatePerInterval * notional * settlements;
        }

        if (side == OrderSide.Sell && config.BorrowRateAnnual != 0.0)
            cost += config.BorrowRateAnnual * notional * ((to - from).TotalDays / 365.25);

        return cost;
    }

    /// <summary>
    /// The same, for an EXIT of a position held on <paramref name="heldSide"/>.
    ///
    /// <para>Closing a long is a SELL, so it fills lower; closing a short is a BUY, so it fills
    /// higher. Slippage is a cost in both directions and at both ends — that is the whole
    /// point of the sign flip here relative to <see cref="WithSlippage"/>.</para>
    ///
    /// <para>Slippage used to be applied to entries ONLY: <c>BarFill.StopExit</c>,
    /// <c>BarFill.TargetExit</c> and the end-of-data <c>lastBar.Close</c> all filled at the
    /// exact modelled price. The asymmetry is systematically flattering and worst exactly where
    /// real slippage is worst — a stop firing into a fast move — and it meant the default
    /// <c>SlippagePercent</c> of 0.0005 covered only half the round trip.</para>
    /// </summary>
    private static double ExitWithSlippage(double price, OrderSide heldSide, double adverseFraction)
    {
        double slip = price * adverseFraction;
        return heldSide == OrderSide.Buy ? price - slip : price + slip;
    }

    public Task<BacktestResult> RunAsync(
        ITradingStrategy strategy,
        IReadOnlyList<Ohlcv> data,
        BacktestConfig config,
        WorkspaceState? state = null)
    {
        var result = Run(strategy, data, config, state ?? WorkspaceState.Initial);
        return Task.FromResult(result);
    }

    private BacktestResult Run(
        ITradingStrategy strategy,
        IReadOnlyList<Ohlcv> data,
        BacktestConfig config,
        WorkspaceState state)
    {
        // The MultiTimeframeDataService cache is keyed by (provider, symbol, TF) and populated
        // once per strategy Initialize. Its prewarm skips when an entry already has data, which is
        // right live and wrong for back-to-back backtests: a second-half run would read the first
        // run's higher-timeframe values. Clearing at the start of every run makes the next prewarm
        // compute against this run's date range.
        _mtf?.Clear();
        _profileCache?.Clear();

        // The candles the strategy reads: the same state the live engine hands it
        // (StrategyCandles). Built over the whole history handed in, before the date filter,
        // because the chart's series are aligned with it.
        bool heikinAshiSignals = Services.Strategies.StrategyCandles.WantsHeikinAshi(strategy);
        bool brickChart = state.ChartStyle.IsBrickStyle();
        if (_indicators != null && Services.Strategies.StrategyCandles.NeedsRebuild(state, heikinAshiSignals))
            state = Services.Strategies.StrategyCandles.For(_indicators, state, data as Ohlcv[] ?? data.ToArray(), heikinAshiSignals);
        else if (heikinAshiSignals && !state.IsHeikinAshi)
            return new BacktestResult(new StrategyMetrics(0, 0, 0, 0, 0, 0), Array.Empty<BacktestTrade>(),
                Array.Empty<(DateTime, double)>(),
                "This strategy reads its signals on Heikin-Ashi candles, and this backtest has no indicator service to compute them.", 0, 0);
        else if (brickChart)
            return new BacktestResult(new StrategyMetrics(0, 0, 0, 0, 0, 0), Array.Empty<BacktestTrade>(),
                Array.Empty<(DateTime, double)>(),
                "This chart draws bricks, and this backtest has no indicator service to compute the indicators on the market's own bars.", 0, 0);

        // Optional date-range filter for walk-forward testing. Slicing here, before any other
        // work, means warmup, indicator buffers and the strategy lifecycle all see the narrower
        // window. featureCaptureOffset maps a loop index back to the workspace's full-history
        // component arrays.
        int featureCaptureOffset = 0;
        if (config.StartDate.HasValue || config.EndDate.HasValue)
        {
            DateTime lo = config.StartDate ?? DateTime.MinValue;
            DateTime hi = config.EndDate   ?? DateTime.MaxValue;
            var filtered = new List<Ohlcv>(data.Count);
            bool foundStart = false;
            for (int idx = 0; idx < data.Count; idx++)
            {
                var bar = data[idx];
                if (bar.Date >= lo && bar.Date <= hi)
                {
                    if (!foundStart) { featureCaptureOffset = idx; foundStart = true; }
                    filtered.Add(bar);
                }
            }
            data = filtered;
        }

        if (data.Count < 2)
        {
            var empty = new StrategyMetrics(0, 0, 0, 0, 0, 0);
            return new BacktestResult(empty, Array.Empty<BacktestTrade>(),
                Array.Empty<(DateTime, double)>(), "Insufficient data for backtest.", 0, 0);
        }

        // Warmup gate: the strategy still receives every bar (so its indicators settle) but
        // signals before bar index >= warmupBars are dropped. Clamped so at least 2 bars are evaluated.
        int warmupBars = Math.Max(0, Math.Min(config.WarmupBars, data.Count - 2));

        var sizer = config.PositionSizer ?? new FixedSizePositionSizer();

        // IsBacktesting=true so event-publishing strategies stay silent during the replay. The
        // workspace's indicator buffers are re-aligned with the date-filtered window: every
        // consumer locates "the strategy's current bar" by indexing the component array with the
        // history Count, which only holds when array index == history index.
        var liveState = state with { IsBacktesting = true };
        if (featureCaptureOffset > 0)
            liveState = liveState with
            {
                ActiveSeries = SliceSeriesFrom(liveState.ActiveSeries, featureCaptureOffset),
                HeikinAshiSeries = liveState.HeikinAshiSeries is { } ha ? SliceSeriesFrom(ha, featureCaptureOffset) : null,
            };

        var historyBuffer = ImmutableList<Ohlcv>.Empty;
        if (strategy is Outline.IOutlineRunHost outlineHost)
            outlineHost.UseRunSettings(config.AllowReverseOnSignal, config.SameSideSignal);
        strategy.Initialize(historyBuffer, liveState, new Dictionary<string, object>());

        // Profile indicator series are replayed per bar; the codes are looked up once.
        var profileCodes = config.ReplayProfiles && _profileService != null && _profileCache != null
            ? liveState.ActiveSeries
                .Where(s => ProfileAnchoring.IsProfileCode(s.IndicatorCode))
                .GroupBy(s => s.IndicatorCode!.ToUpperInvariant())
                .Select(g => (Code: g.Key, Parameters: (IReadOnlyDictionary<string, double>?)g.First().Config?.Parameters))
                .ToList()
            : new List<(string Code, IReadOnlyDictionary<string, double>? Parameters)>();

        // A strategy that places its own orders (a script class implementing IRunnableStrategy) is
        // handed to the runner as it is, with the properties it states; the engine's capital and
        // cost settings fill in what it left at the defaults. Every other strategy goes through the
        // signal adapter, as before.
        var props = new StrategyProperties(
            Capital: config.StartingCapital, SizeMode: SizeMode.FixedQuantity, SizeValue: 1.0,
            CommissionRate: config.CommissionRate, SlippagePercent: config.SlippagePercent,
            SpreadPercent: config.SpreadPercent, PyramidingLimit: 1);
        IRunnableStrategy runnable;
        if (strategy is IRunnableStrategy own)
        {
            props = own.Properties with
            {
                Capital = config.StartingCapital, CommissionRate = config.CommissionRate,
                SlippagePercent = config.SlippagePercent, SpreadPercent = config.SpreadPercent,
            };
            runnable = own;
        }
        else
        {
            runnable = new SignalStrategyAdapter(strategy, props, sizer, config.AllowReverseOnSignal,
                config.SameSideSignal, restingEntries: RestingLimitEntries, notifyFills: NotifyStrategyOfFills);
        }
        var carry = new CarryTerms(config.FundingRatePerInterval, config.FundingIntervalHours, config.BorrowRateAnnual);
        var broker = new SimulatedBroker(props, carry, null, data);
        var runner = new StrategyRunner(runnable, broker, new RunnerOptions(
            warmupBars, config.WaitBarsAfterLoss, config.MaxTradesPerDay, config.SameSideSignal,
            idx => CaptureFeatureSnapshot(liveState, idx)));

        try
        {
            for (int i = 0; i < data.Count - 1; i++)
            {
                historyBuffer = historyBuffer.Add(data[i]);

                // Advance the indicator cache to this bar, or a value cached at an earlier bar
                // leaks into this one. Passing the identity also keeps the replay from reading, or
                // poisoning, a live evaluation of another symbol at the same bar count.
                _indicatorCache?.BeginSeries(state.Identity, historyBuffer.Count);

                // Per-bar profile replay: bins from history[0..i], not the workspace's final state.
                if (profileCodes.Count > 0)
                {
                    foreach (var (code, parameters) in profileCodes)
                    {
                        var window = ProfileAnchoring.Slice(code, historyBuffer, parameters, 0, historyBuffer.Count);
                        var bins = ProfileAnchoring.CountsTime(code)
                            ? _profileService!.CalculateMarketProfile(window)
                            : _profileService!.CalculateVolumeProfile(window);
                        _profileCache!.Set(code, bins);
                    }
                }

                runner.OnBar(data[i], new StrategyMarket(data[i], historyBuffer, liveState, i));
            }

            runner.Finish(data[^1]);

            var run = runner.Result(props);
            var trades = run.Trades.Select(RunnerMetrics.ToBacktestTrade).ToList();
            var equityCurve = run.Equity.Select(e => (e.Date, e.Equity)).ToList();
            double equity = equityCurve[^1].Item2;

            if (config.DiagnosticCsvDirectory is { } diagnosticCsvDirectory)
                TryWriteDiagnosticCsv(trades, diagnosticCsvDirectory);

            var metrics = run.Metrics;
            double totalReturn = config.StartingCapital > 0 ? metrics.TotalPnL / config.StartingCapital * 100.0 : 0.0;
            int evaluatedBars = Math.Max(0, data.Count - 1 - warmupBars);

            // R-multiples: one per POSITION (the list the bootstrap CI resamples).
            var rMultiples = Services.Strategies.BootstrapCi.ExtractRs(trades);
            double avgR       = rMultiples.Count > 0 ? rMultiples.Average() : double.NaN;
            double expectancy = avgR;
            double profitFactor = metrics.GrossLoss > 0 ? metrics.GrossProfit / metrics.GrossLoss : double.NaN;
            double avgBars = trades.Count > 0 ? trades.Average(t => (double)t.BarsInTrade) : 0.0;

            int curStreak = 0, longestStreak = 0;
            foreach (var t in trades)
            {
                if (t.PnL.GetValueOrDefault() < 0)
                {
                    curStreak++;
                    if (curStreak > longestStreak) longestStreak = curStreak;
                }
                else curStreak = 0;
            }

            string rText = double.IsNaN(avgR) ? "" : $" Average R: {avgR:F2}.";
            string speech = $"{metrics.TotalSignals} trades, {metrics.WinRate * 100.0:F1} percent win rate, " +
                            $"maximum drawdown {metrics.MaxDrawdown * 100.0:F1} percent, " +
                            $"total return {totalReturn:F1} percent." + rText + " " +
                            $"{warmupBars} warmup bars, {evaluatedBars} bars evaluated.";

            return new BacktestResult(
                metrics, trades, equityCurve, speech, warmupBars, evaluatedBars,
                AverageR: avgR,
                Expectancy: expectancy,
                ProfitFactor: profitFactor,
                AverageBarsInTrade: avgBars,
                LongestLosingStreak: longestStreak,
                SameSideSignalUsed: run.SameSideSignalUsed,
                Notes: strategy is Outline.IOutlineRunHost host && host.RunNotes.Count > 0
                    ? (run.Notes ?? Array.Empty<string>()).Concat(host.RunNotes).ToList()
                    : run.Notes);
        }
        finally
        {
            // Both caches are cleared when the run ends so a later live evaluation does not read
            // a stale final-bar profile or stale higher-timeframe values.
            _profileCache?.Clear();
            _mtf?.Clear();
        }
    }

    /// <summary>
    /// A limit signal rests until the market reaches its price (gap A of docs/STRATEGY_DESIGN.md).
    /// On since the gap A commit of step 3: a limit fills on touch, at its price or better.
    /// </summary>
    private const bool RestingLimitEntries = true;

    /// <summary>The strategy's <c>OnOrderFilled</c> is told about each replay fill (gap B).</summary>
    private const bool NotifyStrategyOfFills = true;

    // Internal for test access (Sharpe annualisation pins in StrategyBacktesterTests).
    internal static double ComputeSharpe(List<(DateTime Date, double EquityValue)> curve)
    {
        if (curve.Count < 2) return 0.0;

        var returns = new List<double>();
        for (int i = 1; i < curve.Count; i++)
        {
            double prev = curve[i - 1].EquityValue;
            if (prev == 0) continue;
            returns.Add((curve[i].EquityValue - prev) / prev);
        }

        if (returns.Count < 2) return 0.0;

        double mean = returns.Average();
        double variance = returns.Select(r => (r - mean) * (r - mean)).Average();
        double stdDev = Math.Sqrt(variance);

        if (stdDev == 0) return 0.0;

        // Annualise by the OBSERVED sampling frequency. The curve now has one point per bar,
        // so annualisation is by bars per year; the bar interval varies by timeframe — the old
        // hardcoded √252 understated intraday Sharpe by ~20× on 1m charts and overstated
        // weekly ones. periodsPerYear = how many bars actually occurred
        // per year of backtest span; √(that) is the correct annualisation for the
        // return series we actually measured.
        // The risk-free rate is assumed to be zero.
        double years = (curve[^1].Date - curve[0].Date).TotalDays / 365.25;
        if (years <= 0) return 0.0;
        double periodsPerYear = returns.Count / years;

        return mean / stdDev * Math.Sqrt(periodsPerYear);
    }

    /// <summary>
    /// Returns a copy of <paramref name="series"/> whose per-bar component buffers start at
    /// absolute bar <paramref name="offset"/>, so that array index 0 is the first bar of a
    /// date-filtered backtest window.
    ///
    /// <para>
    /// The whole strategy stack locates the current bar as <c>history.Count - 1</c> against a
    /// component array. That is only the right bar when the array starts where the history
    /// starts. Re-basing the arrays once, here, restores that identity for every consumer at
    /// once — the condition evaluator's leaf reads, the Cipher SR and Ichimoku level providers,
    /// and the feature snapshot — instead of asking each of them to remember an offset.
    /// </para>
    ///
    /// <para>
    /// Nothing the caller owns is mutated: each entry becomes a new <see cref="ChartSeries"/>
    /// over a new <see cref="SeriesDataBuffer"/>, keeping the same <c>Config</c> (so component
    /// metadata, ids and visibility survive) and the same profile bins. An array with fewer
    /// than <paramref name="offset"/> entries slices to empty, which every consumer already
    /// treats as "no data for this component".
    /// </para>
    /// </summary>
    private static ImmutableList<ChartSeries> SliceSeriesFrom(
        ImmutableList<ChartSeries> series, int offset)
    {
        if (series == null || series.Count == 0 || offset <= 0) return series ?? ImmutableList<ChartSeries>.Empty;

        var builder = ImmutableList.CreateBuilder<ChartSeries>();
        foreach (var s in series)
        {
            var buffer = new SeriesDataBuffer
            {
                SeriesId    = s.Data?.SeriesId ?? "",
                ProfileBins = s.Data?.ProfileBins ?? new List<ProfileBin>(),
                HeatmapData = s.Data?.HeatmapData ?? new List<List<ProfileBin>>()
            };

            if (s.Data?.ComponentData != null)
            {
                foreach (var kv in s.Data.ComponentData)
                {
                    var arr = kv.Value;
                    buffer.ComponentData[kv.Key] = (arr == null || arr.Length <= offset)
                        ? Array.Empty<double>()
                        : arr[offset..];
                }
            }

            builder.Add(s.WithData(buffer));
        }
        return builder.ToImmutable();
    }

    /// <summary>
    /// v11 diagnostic: snapshot every numeric indicator component value at a specific bar
    /// from the workspace's active series. Returns a flat dictionary keyed by
    /// "{IndicatorCode}.{ComponentName}" for use in trade-level CSV export. NaN values are
    /// preserved (they're meaningful — the indicator hadn't computed at this bar). Returns
    /// null when no active series exist so the trade carries no snapshot rather than an
    /// empty dictionary.
    /// </summary>
    private static IReadOnlyDictionary<string, double>? CaptureFeatureSnapshot(
        WorkspaceState state, int barIndex)
    {
        if (state.ActiveSeries == null || state.ActiveSeries.Count == 0) return null;
        if (barIndex < 0) return null;

        var snap = new Dictionary<string, double>();
        foreach (var series in state.ActiveSeries)
        {
            if (series.IndicatorCode == null) continue;
            // ChartSeries exposes its component buffers via GetComponentData(name); the
            // available component names live on Data.ComponentData. Iterate that dictionary
            // directly so we don't need to know the component vocabulary up front.
            if (series.Data?.ComponentData == null) continue;
            foreach (var kv in series.Data.ComponentData)
            {
                var arr = kv.Value;
                if (arr == null || arr.Length == 0) continue;
                int idx = Math.Min(barIndex, arr.Length - 1);
                if (idx < 0) continue;
                string key = $"{series.IndicatorCode}.{kv.Key}";
                snap[key] = arr[idx];
            }
        }
        return snap.Count > 0 ? snap : null;
    }

    /// <summary>
    /// Opt-in export for StrategyLab's <c>run</c> command: write the trade log and per-trade
    /// feature snapshots to the requested directory. Best-effort — exceptions are swallowed
    /// and reported to Debug and the console error stream so a disk failure does not prevent
    /// the backtest result from returning.
    ///
    /// CSV layout: a fixed prefix of trade columns (entry/exit/PnL/etc) followed by one
    /// column per unique feature key found across all trades' snapshots. Trades that
    /// don't have a feature key get an empty cell for it.
    /// </summary>
    private static void TryWriteDiagnosticCsv(IReadOnlyList<BacktestTrade> trades, string directory)
    {
        if (trades == null || trades.Count == 0) return;

        try
        {
            // Discover the union of feature keys across all snapshots so the CSV has a
            // stable column header even when individual trades have different features
            // (e.g. some bars have NaN-pruned components, etc).
            var featureKeys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var t in trades)
            {
                if (t.FeatureSnapshot == null) continue;
                foreach (var k in t.FeatureSnapshot.Keys) featureKeys.Add(k);
            }

            // UTC with explicit "Z" suffix keeps exported names comparable across timezones.
            string filename = $"accessible-trader-backtest-{DateTime.UtcNow:yyyyMMdd-HHmmss}Z.csv";
            System.IO.Directory.CreateDirectory(directory);

            string stem = System.IO.Path.GetFileNameWithoutExtension(filename);
            string path;
            System.IO.FileStream stream;
            for (int suffix = 1; ; suffix++)
            {
                string candidate = suffix == 1 ? filename : $"{stem}-{suffix}.csv";
                path = System.IO.Path.Combine(directory, candidate);
                try
                {
                    stream = new System.IO.FileStream(
                        path, System.IO.FileMode.CreateNew, System.IO.FileAccess.Write, System.IO.FileShare.None);
                    break;
                }
                catch (System.IO.IOException) when (System.IO.File.Exists(path))
                {
                    // Another run already owns this timestamp; try the next suffix.
                }
            }

            using var writer = new System.IO.StreamWriter(stream);

            // Header
            var header = new System.Text.StringBuilder();
            header.Append("EntryTime,EntryPrice,Side,Quantity,ExitTime,ExitPrice,PnL,R,BarsInTrade,ExitReason,StopPrice");
            foreach (var k in featureKeys)
            {
                header.Append(',');
                header.Append(EscapeCsv(k));
            }
            writer.WriteLine(header.ToString());

            // Rows
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var t in trades)
            {
                double r = double.NaN;
                if (t.StopPrice.HasValue && t.ExitPrice.HasValue)
                {
                    double riskPerUnit = t.Side == OrderSide.Buy
                        ? t.EntryPrice - t.StopPrice.Value
                        : t.StopPrice.Value - t.EntryPrice;
                    if (riskPerUnit > 0)
                    {
                        double rewardPerUnit = t.Side == OrderSide.Buy
                            ? t.ExitPrice.Value - t.EntryPrice
                            : t.EntryPrice - t.ExitPrice.Value;
                        r = rewardPerUnit / riskPerUnit;
                    }
                }

                var row = new System.Text.StringBuilder();
                row.Append(t.EntryTime.ToString("o", inv)); row.Append(',');
                row.Append(t.EntryPrice.ToString("R", inv)); row.Append(',');
                row.Append(t.Side); row.Append(',');
                row.Append(t.Quantity.ToString("R", inv)); row.Append(',');
                row.Append(t.ExitTime?.ToString("o", inv) ?? ""); row.Append(',');
                row.Append(t.ExitPrice?.ToString("R", inv) ?? ""); row.Append(',');
                row.Append(t.PnL?.ToString("R", inv) ?? ""); row.Append(',');
                row.Append(double.IsNaN(r) ? "" : r.ToString("R", inv)); row.Append(',');
                row.Append(t.BarsInTrade); row.Append(',');
                row.Append(EscapeCsv(t.ExitReason)); row.Append(',');
                row.Append(t.StopPrice?.ToString("R", inv) ?? "");

                foreach (var k in featureKeys)
                {
                    row.Append(',');
                    if (t.FeatureSnapshot != null && t.FeatureSnapshot.TryGetValue(k, out var v))
                        row.Append(double.IsNaN(v) ? "" : v.ToString("R", inv));
                }
                writer.WriteLine(row.ToString());
            }

            writer.Flush();
            System.Diagnostics.Debug.WriteLine($"[Backtest CSV] Wrote {trades.Count} trades to {path}");
        }
        catch (Exception ex)
        {
            string message = $"[Backtest CSV] Failed to write diagnostic CSV: {ex.Message}";
            System.Diagnostics.Debug.WriteLine(message);
            try { Console.Error.WriteLine(message); }
            catch { /* A broken error stream must not fail the backtest either. */ }
        }
    }

    /// <summary>RFC 4180 minimal CSV escape — wraps in quotes if the field contains comma,
    /// quote, or newline; doubles embedded quotes.</summary>
    private static string EscapeCsv(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0) return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
