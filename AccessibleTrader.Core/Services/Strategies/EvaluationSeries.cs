using System.Collections.Immutable;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Strategies
{
    /// <summary>
    /// A chart's series with every indicator recomputed on given bars, for evaluation only:
    /// never dispatched, never drawn. Two callers. A background tab's monitor builds the tab's
    /// indicators from its polled bars. And <see cref="StrategyCandles"/> builds the series a
    /// strategy reads: on the REAL bars for every strategy (stops, targets, and the conditions of
    /// one that has not asked otherwise), and on Heikin-Ashi candles beside them for a strategy
    /// that reads its signals there (<c>StrategySpec.SignalsOnHeikinAshi</c>) — the same in the
    /// live engine, a background tab and the backtester, so a strategy trades what was tested.
    /// </summary>
    public static class EvaluationSeries
    {
        /// <summary>
        /// <paramref name="series"/> with each indicator (a series with an indicator code)
        /// computed on <paramref name="bars"/>; the candles, close line and volume series pass
        /// through as they are, since the evaluators read those off the bars. A series whose
        /// indicator throws is kept as it was and reported through <paramref name="failed"/>; its
        /// leaves then evaluate false.
        /// </summary>
        /// <param name="heikinAshi">Compute on Heikin-Ashi candles of the bars, as a Heikin-Ashi
        /// chart does, or as a strategy that reads its signals on Heikin-Ashi does.</param>
        public static ImmutableList<ChartSeries> Compute(
            IIndicatorService indicators,
            IEnumerable<ChartSeries> series,
            Ohlcv[] bars,
            string? symbol,
            bool heikinAshi,
            Action<ChartSeries, Exception>? failed = null,
            ChartIdentity? identity = null,
            bool liveAlerts = false)
        {
            var computed = ImmutableList.CreateBuilder<ChartSeries>();
            foreach (var s in series)
            {
                if (string.IsNullOrEmpty(s.Config.IndicatorCode))
                {
                    computed.Add(s);
                    continue;
                }

                try
                {
                    var parameters = s.BuildParameterMap();
                    if (!string.IsNullOrEmpty(symbol)) parameters["__symbol"] = symbol;
                    // The whole chart, for a caller that is a live chart (a background tab): a
                    // Pine script's alert() calls then name it and are heard. A backtest passes
                    // neither, so replaying history says nothing.
                    if (identity is { } id)
                    {
                        if (!string.IsNullOrEmpty(id.Provider)) parameters["__provider"] = id.Provider;
                        if (!string.IsNullOrEmpty(id.Timeframe)) parameters["__timeframe"] = id.Timeframe;
                        if (!string.IsNullOrEmpty(id.Market)) parameters["__market"] = id.Market;
                    }
                    if (liveAlerts) parameters[PineScript.Host.PineIndicatorProvider.LiveAlertsKey] = true;
                    IndicatorCandles.Stamp(parameters, heikinAshi);

                    var results = new Dictionary<string, double[]>();
                    var buffer = new IndicatorResultBuffer(results, bars.Length);
                    indicators.CalculateIndicator(s.Config.IndicatorCode, bars, parameters, buffer);

                    computed.Add(s.WithData(new SeriesDataBuffer
                    {
                        SeriesId = s.Id,
                        ComponentData = results,
                    }));
                }
                catch (Exception ex)
                {
                    failed?.Invoke(s, ex);
                    computed.Add(s);
                }
            }
            return computed.ToImmutable();
        }
    }
}
