using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Indicators
{
    public interface IIndicatorEngine
    {
        Task<Dictionary<string, double[]>> CalculateAsync(string code, IReadOnlyList<Ohlcv> data, Dictionary<string, object> parameters, CancellationToken ct);
        Task<Dictionary<string, double>> CalculateIncrementalAsync(string code, IReadOnlyList<Ohlcv> data, Dictionary<string, object> parameters, Dictionary<string, double[]> previousResults, CancellationToken ct);
        /// <summary>
        /// Returns the registered IIndicatorProvider whose metadata contains <paramref name="indicatorCode"/>.
        /// Returns null when not found (e.g. core series like candles have no provider).
        /// </summary>
        IIndicatorProvider? GetProvider(string indicatorCode);

        /// <summary>
        /// Whether <paramref name="indicatorCode"/> is an indicator built into the app: one of the
        /// providers registered at startup, not a Pine or C# script, a plugin's runtime indicator
        /// or a compiled custom one. A shared chart carries only these (<c>LinkedTabForm.Crosses</c>).
        /// </summary>
        bool IsBuiltIn(string indicatorCode) => false;

        /// <summary>
        /// Where an indicator came from, for a share: the app's own, a Pine script, a C# script, a
        /// plugin's, or the person's own data. The default says plugin (the cautious answer: it is
        /// warned about), so an engine that cannot tell never calls something built in.
        /// </summary>
        Sharing.IndicatorOrigin OriginOf(string indicatorCode) =>
            IsBuiltIn(indicatorCode) ? Sharing.IndicatorOrigin.BuiltIn : Sharing.IndicatorOrigin.Plugin;

        /// <summary>
        /// Full calculation that also surfaces dynamic zone bands written by the provider via
        /// <see cref="IIndicatorResultBuffer.WriteZoneBands"/>. The second element of the tuple is
        /// empty when the provider wrote no zone bands (most providers).
        /// </summary>
        Task<(Dictionary<string, double[]> Results, IReadOnlyList<ZoneBandConfig> ZoneBands)>
            CalculateWithBandsAsync(string code, IReadOnlyList<Ohlcv> data,
                Dictionary<string, object> parameters, CancellationToken ct);
    }

    public class IndicatorEngine : IIndicatorEngine
    {
        private readonly IIndicatorService _indicatorService;
        private readonly ICustomIndicatorRegistry _customRegistry;
        private readonly IRuntimeIndicatorRegistry? _runtimeIndicators;
        // Keep direct provider list for GetProvider lookup — IIndicatorService wraps them but doesn't expose them.
        private readonly List<IIndicatorProvider> _providers;

        public IndicatorEngine(IIndicatorService indicatorService, ICustomIndicatorRegistry customRegistry,
            IEnumerable<IIndicatorProvider> providers, IRuntimeIndicatorRegistry? runtimeIndicators = null)
        {
            _indicatorService = indicatorService;
            _customRegistry = customRegistry;
            _providers = providers.ToList();
            _runtimeIndicators = runtimeIndicators;
        }

        public IIndicatorProvider? GetProvider(string indicatorCode)
        {
            if (string.IsNullOrEmpty(indicatorCode)) return null;
            if (Sharing.Feed.SharedFeedSeriesProvider.IsFeedCode(indicatorCode))
                return _providers.OfType<Sharing.Feed.SharedFeedSeriesProvider>().FirstOrDefault();
            if (_runtimeIndicators != null && _runtimeIndicators.TryGet(indicatorCode, out var added) && added != null)
                return added;
            return _providers.FirstOrDefault(p =>
                p.GetIndicators().Any(m => m.Code.Equals(indicatorCode, StringComparison.OrdinalIgnoreCase)));
        }

        public bool IsBuiltIn(string indicatorCode)
        {
            if (string.IsNullOrEmpty(indicatorCode)) return false;
            if (_customRegistry.TryGet(indicatorCode, out _)) return false;
            if (_runtimeIndicators != null && _runtimeIndicators.TryGet(indicatorCode, out _)) return false;
            // The app's own providers, less the four that run what a person brought: their Pine
            // scripts, their C# scripts and their own data. A plugin's provider is in its own assembly.
            return _providers.Any(p => p.GetType().Assembly == typeof(IndicatorEngine).Assembly
                && p is not PineScript.Host.PineIndicatorProvider
                    and not CSharpIndicatorProvider
                    and not MyDataSeriesProvider
                    and not MyDataEventsProvider
                    and not Sharing.Feed.SharedFeedSeriesProvider
                && p.GetIndicators().Any(m => m.Code.Equals(indicatorCode, StringComparison.OrdinalIgnoreCase)));
        }

        public Sharing.IndicatorOrigin OriginOf(string indicatorCode)
        {
            if (string.IsNullOrEmpty(indicatorCode)) return Sharing.IndicatorOrigin.Plugin;
            if (indicatorCode.StartsWith(PineScript.Host.PineIndicatorProvider.CodePrefix, StringComparison.OrdinalIgnoreCase))
                return Sharing.IndicatorOrigin.Pine;
            if (indicatorCode.StartsWith("MYDATA_", StringComparison.OrdinalIgnoreCase))
                return Sharing.IndicatorOrigin.MyData;
            if (_customRegistry.TryGet(indicatorCode, out _)) return Sharing.IndicatorOrigin.CSharp;
            if (_runtimeIndicators != null && _runtimeIndicators.TryGet(indicatorCode, out _)) return Sharing.IndicatorOrigin.Plugin;
            return IsBuiltIn(indicatorCode) ? Sharing.IndicatorOrigin.BuiltIn : Sharing.IndicatorOrigin.Plugin;
        }

        public async Task<Dictionary<string, double[]>> CalculateAsync(string code, IReadOnlyList<Ohlcv> data, Dictionary<string, object> parameters, CancellationToken ct)
        {
            var (results, _) = await CalculateWithBandsAsync(code, data, parameters, ct).ConfigureAwait(false);
            return results;
        }

        public async Task<(Dictionary<string, double[]> Results, IReadOnlyList<ZoneBandConfig> ZoneBands)>
            CalculateWithBandsAsync(string code, IReadOnlyList<Ohlcv> data,
                Dictionary<string, object> parameters, CancellationToken ct)
        {
            // ── Custom (Roslyn/Pine-compiled) indicators take priority ────────────
            if (_customRegistry.TryGet(code, out var custom) && custom != null)
            {
                var results = await Task.Run(() =>
                    CalculateCustom(custom, (data as Ohlcv[] ?? data.ToArray()).AsSpan(), parameters), ct).ConfigureAwait(false);
                return (results, Array.Empty<ZoneBandConfig>());
            }

            // On the website a Pine script waits for its turn on the shared server before it starts.
            using var turn = await TakeTurnAsync(code, data, parameters, update: false, ct).ConfigureAwait(false);
            return await Task.Run(() =>
            {
                var dict = new Dictionary<string, double[]>();
                var buffer = new IndicatorResultBuffer(dict, data.Count);
                _indicatorService.CalculateIndicator(code, data.ToArray(), parameters, buffer);
                // Seal the buffer after full Calculate() so any subsequent GetComponentSpan/SetValue
                // calls with unrecognised names throw ArgumentException instead of silently producing
                // NaN arrays.  This catches typos in provider component name constants at runtime.
                buffer.Seal();
                var zoneBands = buffer.ReadZoneBands(code);
                return (buffer.GetResults(), zoneBands);
            }, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// A custom (Roslyn/Pine-compiled) indicator's components over <paramref name="data"/>, by
        /// component name. On a Heikin-Ashi chart, or for a strategy reading its signals there
        /// (<see cref="IndicatorCandles.HeikinAshiKey"/> stamped), it reads Heikin-Ashi candles, as
        /// on TradingView. The chart and the strategy path (<see cref="IndicatorService"/>) both
        /// compute it here, so a strategy reads what the chart drew.
        /// </summary>
        public static Dictionary<string, double[]> CalculateCustom(ICustomIndicator custom, ReadOnlySpan<Ohlcv> data,
            Dictionary<string, object> parameters)
        {
            var span = IndicatorCandles.For(null, data, parameters).AsSpan();
            var p = parameters.ToDictionary(
                kv => kv.Key,
                kv => kv.Value is double d ? d : double.TryParse(kv.Value?.ToString(), out double pv) ? pv : 0.0);
            var arrays = custom.Calculate(span, p);
            var result = new Dictionary<string, double[]>();
            for (int i = 0; i < custom.ComponentNames.Length && i < arrays.Length; i++)
                result[custom.ComponentNames[i]] = arrays[i];
            return result;
        }

        private Task<IDisposable?> TakeTurnAsync(string code, IReadOnlyList<Ohlcv> data,
            Dictionary<string, object> parameters, bool update, CancellationToken ct) =>
            GetProvider(code) is ITurnTakingProvider taker
                ? taker.TakeTurnAsync(code, data, parameters, update, ct)
                : Task.FromResult<IDisposable?>(null);

        public async Task<Dictionary<string, double>> CalculateIncrementalAsync(string code, IReadOnlyList<Ohlcv> data, Dictionary<string, object> parameters, Dictionary<string, double[]> previousResults, CancellationToken ct)
        {
            // Custom indicators: recalculate last bar via full Calculate and take final values.
            if (_customRegistry.TryGet(code, out var custom) && custom != null)
            {
                return await Task.Run(() =>
                {
                    // A custom compiled indicator on a Heikin-Ashi chart reads Heikin-Ashi, as on TradingView.
                    var span = IndicatorCandles.For(null, data, parameters).AsSpan();
                    var p = parameters.ToDictionary(
                        kv => kv.Key,
                        kv => kv.Value is double d ? d : double.TryParse(kv.Value?.ToString(), out double pv) ? pv : 0.0);
                    var arrays = custom.Calculate(span, p);
                    var lastValues = new Dictionary<string, double>();
                    for (int i = 0; i < custom.ComponentNames.Length && i < arrays.Length; i++)
                    {
                        var arr = arrays[i];
                        if (arr.Length > 0) lastValues[custom.ComponentNames[i]] = arr[^1];
                    }
                    return lastValues;
                }, ct).ConfigureAwait(false);
            }

            using var turn = await TakeTurnAsync(code, data, parameters, update: true, ct).ConfigureAwait(false);
            return await Task.Run(() =>
            {
                // We use a temp buffer for just the last value.
                var resultsDict = new Dictionary<string, double[]>();
                var buffer = new IndicatorResultBuffer(resultsDict, data.Count);

                // Copy previous data if possible for the provider's context.
                // All component names are registered here — seal the buffer afterwards so that
                // UpdateLast() calling SetValue with a typo'd name throws instead of silently
                // producing a disconnected NaN array.
                foreach (var kvp in previousResults)
                {
                    var span = buffer.GetComponentSpan(kvp.Key);
                    if (kvp.Value.Length < span.Length)
                        Array.Copy(kvp.Value, 0, resultsDict[kvp.Key], 0, kvp.Value.Length);
                }
                buffer.Seal();

                _indicatorService.UpdateLast(code, data.ToArray(), parameters, buffer);

                var lastValues = new Dictionary<string, double>();
                foreach (var kvp in resultsDict)
                {
                    if (kvp.Value.Length > 0)
                        lastValues[kvp.Key] = kvp.Value[^1];
                }
                return lastValues;
            }, ct).ConfigureAwait(false);
        }
    }
}

