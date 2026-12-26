using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Accessibility;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services
{
    public interface IIndicatorOrchestrator
    {
        Task RecalculateAllAsync(IReadOnlyList<Ohlcv> data, IEnumerable<ChartSeries> series, CancellationToken ct, List<(List<OrderBookEntry> Bids, List<OrderBookEntry> Asks)>? historicalBooks = null);
        Task RecalculateLastAsync(IReadOnlyList<Ohlcv> data, IEnumerable<ChartSeries> series, CancellationToken ct, List<OrderBookEntry>? lastBids = null, List<OrderBookEntry>? lastAsks = null);

        /// <summary>The next full recalculation of this series that finishes says "{name}
        /// recalculated." on the Interface channel, or, if a Pine Script stopped, its stop
        /// sentence again even if it was heard before. Once.</summary>
        void AnnounceWhenRecalculated(string seriesId, string name) { }
    }

    /// <summary>
    /// Computes technical indicators and specialized series (Heatmap, Profiles).
    /// SURGICAL: Dispatches UpdateSeriesDataAction to update data buffers without touching UI config.
    /// </summary>
    public class IndicatorOrchestrator : IIndicatorOrchestrator
    {
        private readonly IIndicatorEngine _engine;
        private readonly IIndicatorStateMapper _mapper;
        private readonly IIndicatorModelFactory? _modelFactory;
        private readonly IDrawingService _drawingService;
        private readonly IProfileService _profileService;
        private readonly IHeatmapService _heatmapService;
        private readonly IWorkspaceStore _store;
        private readonly INotificationHub _notificationHub;
        private readonly ILogger<IndicatorOrchestrator> _logger;
        // Null on a head without imported scripts (the lab) and in tests that need none.
        private readonly PineScript.Host.PineScriptLibrary? _pineLibrary;
        private readonly CSharpIndicatorLibrary? _csharpLibrary;
        private readonly IEventBus? _eventBus;
        // Series whose next finished full recalculation is announced, by id. A class, so a run takes
        // away only the request it started with: an Apply pressed during the run waits for the next.
        private sealed class Announcement(string name) { public string Name { get; } = name; }
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Announcement> _announce = new();

        public IndicatorOrchestrator(
            IIndicatorEngine engine,
            IIndicatorStateMapper mapper,
            IDrawingService drawingService,
            IProfileService profileService,
            IHeatmapService heatmapService,
            IWorkspaceStore store,
            INotificationHub notificationHub,
            ILogger<IndicatorOrchestrator> logger,
            IIndicatorModelFactory? modelFactory = null,
            IEventBus? eventBus = null,
            PineScript.Host.PineScriptLibrary? pineLibrary = null,
            CSharpIndicatorLibrary? csharpLibrary = null)
        {
            _eventBus = eventBus;
            _pineLibrary = pineLibrary;
            _csharpLibrary = csharpLibrary;
            _modelFactory = modelFactory;
            _engine = engine;
            _mapper = mapper;
            _drawingService = drawingService;
            _profileService = profileService;
            _heatmapService = heatmapService;
            _store = store;
            _notificationHub = notificationHub;
            _logger = logger;
        }

        public void AnnounceWhenRecalculated(string seriesId, string name) => _announce[seriesId] = new Announcement(name);

        public async Task RecalculateAllAsync(IReadOnlyList<Ohlcv> data, IEnumerable<ChartSeries> series, CancellationToken ct, List<(List<OrderBookEntry> Bids, List<OrderBookEntry> Asks)>? historicalBooks = null)
        {
            bool hasData = data != null && data.Any();
            var state = _store.State;
            // On a Heikin-Ashi chart the indicators compute on Heikin-Ashi candles, as on
            // TradingView: the stamp below tells the indicator service. See IndicatorCandles.
            bool heikinAshi = state.IsHeikinAshi;

            foreach (var s in series)
            {
                if (ct.IsCancellationRequested) return;
                
                SeriesDataBuffer buffer = new SeriesDataBuffer { SeriesId = s.Id };
                string codeUpper = (s.IndicatorCode ?? "").ToUpperInvariant();

                if (!hasData || data == null)
                {
                    // Dispatch empty buffer
                    _store.Dispatch(new UpdateSeriesDataAction(s.Id, buffer));
                    continue;
                }

                // Identify indicator type by component display type or model flags
                bool isHeatmap = s.Components.Any(c => c.DisplayType == ComponentDisplayType.Heatmap);
                bool isProfile = s.IsProfile || s.Components.Any(c => c.DisplayType == ComponentDisplayType.Profile || c.DisplayType == ComponentDisplayType.Distribution);

                // 1. HEATMAP
                if (isHeatmap)
                {
                    // PHASE 4: Ensure historical order books are used if available
                    buffer.HeatmapData = _heatmapService.GenerateHeatmap(data, historicalBooks ?? new(), 50.0);
                }
                // 2. PROFILE (VPVR, VPFR, TPO)
                else if (isProfile)
                {
                    // ── Which bars does this profile cover? ──────────────────────────
                    //
                    // The gate here used to read `!codeUpper.Contains("FIXED")`, and "VPFR" does not
                    // contain the string "FIXED" — so the Fixed Range profile was sliced to the
                    // viewport exactly like the Visible Range one. The two indicators were the same
                    // indicator with different names, and nothing said so.
                    //
                    // Named explicitly now. A guess about a code string is not a policy.
                    //
                    // Four windows now (visible, fixed, session, anchored), and ProfileAnchoring
                    // is the one place that knows which bars each covers — the backtester slices
                    // through the same call, so a window means the same thing in both.
                    var profileData = ProfileAnchoring.Slice(codeUpper, data, s.Config?.Parameters,
                        state.ViewportStartIndex, state.ViewportLength);
                    
                    if (profileData.Any())
                    {
                        // Null-coalesce: some profile providers return null on edge-case inputs.
                        // An empty list is safe; the speech formatter and renderer both check Count.
                        // Warn-log on null so a regression in the profile service doesn't silently
                        // convert a real calculation failure into "no profile bars" forever.
                        var calculated = ProfileAnchoring.CountsTime(codeUpper)
                            ? _profileService.CalculateMarketProfile(profileData)
                            : _profileService.CalculateVolumeProfile(profileData);
                        if (calculated == null)
                        {
                            _logger.LogWarning(
                                "ProfileService returned null for series '{SeriesId}' ({Code}) with {BarCount} bars. " +
                                "Falling back to empty ProfileBins — indicator pane will render blank.",
                                s.Id, codeUpper, profileData.Count);
                        }
                        buffer.ProfileBins = calculated ?? new List<ProfileBin>();
                    }
                }
                // 3. DRAWINGS
                else if (s.IsDrawing && s.Drawing != null)
                {
                    var drawingData = _drawingService.CalculateDrawingData(s.Drawing, data);
                    Drawing.DrawingComponents.Sync(s.Config, s.Drawing.Type, drawingData.Keys, _modelFactory);
                    buffer.ComponentData = drawingData;
                }
                // 4. INTERNAL MAPPING (CANDLES/VOLUME)
                else if (s.Components.Any(c => !string.IsNullOrEmpty(c.DataMapping)))
                {
                    buffer = _mapper.MapInternalDataToBuffer(s, data);
                }
                // 5. EXTERNAL INDICATORS (SKENDER)
                else if (!string.IsNullOrEmpty(s.IndicatorCode))
                {
                    try
                    {
                        var parameters = s.BuildParameterMap();

                        // Stamp the active chart's symbol onto every Calculate call as a hidden
                        // (`__`-prefixed so the parameter UI ignores it) hint. Cross-series
                        // providers (FundingRate, OpenInterest, CrowdingIndex) read this to
                        // route their remote fetch per asset instead of hard-coding "BTCUSDT".
                        // Providers that don't care simply ignore the key.
                        if (!string.IsNullOrEmpty(state.Identity.Symbol))
                            parameters["__symbol"] = state.Identity.Symbol;
                        if (!string.IsNullOrEmpty(state.Identity.Provider))
                            parameters["__provider"] = state.Identity.Provider;
                        if (!string.IsNullOrEmpty(state.Identity.Timeframe))
                            parameters["__timeframe"] = state.Identity.Timeframe;
                        if (!string.IsNullOrEmpty(state.Identity.Market))
                            parameters["__market"] = state.Identity.Market;
                        IndicatorCandles.Stamp(parameters, heikinAshi);
                        // This is the live chart: a Pine script's alert() calls on it are heard.
                        parameters[PineScript.Host.PineIndicatorProvider.LiveAlertsKey] = true;
                        parameters[PineScript.Host.PineIndicatorProvider.FocusedChartKey] = true;
                        // The user asked for this run (Apply), so a stop is said again even if an
                        // earlier run on these settings already said it.
                        _announce.TryGetValue(s.Id, out var announce);
                        if (announce is not null) parameters[PineScript.Host.PineIndicatorProvider.UserRunKey] = true;

                        // ── Adaptive parameter detection ─────────────────────────────────────
                        // IAdaptiveIndicatorProvider (e.g. Cipher S) may inspect the loaded data
                        // and return better parameter values — e.g. auto-detected cycle window.
                        // Only fires on full historical recalculations (RecalculateAllAsync),
                        // never on tick updates (RecalculateLastAsync / RecalculateSeriesFullAsync).
                        var adaptiveProvider = _engine.GetProvider(s.IndicatorCode);
                        if (adaptiveProvider is IAdaptiveIndicatorProvider adaptive)
                        {
                            var suggested = adaptive.SuggestParameters(
                                IndicatorCandles.For(adaptiveProvider, data, parameters).AsSpan(),
                                state.Identity.Symbol,
                                parameters,
                                out string? message);

                            if (suggested != null)
                            {
                                // Apply to local dict so this calculation uses the detected values.
                                foreach (var kv in suggested)
                                    parameters[kv.Key] = kv.Value;

                                // Persist to store so the parameter panel reflects the new values.
                                // Numeric suggestions only: UpdateSeriesParametersAction writes
                                // into the double dictionary, and a provider that echoes back a
                                // string parameter it was handed would otherwise take
                                // Convert.ToDouble through a FormatException and lose the whole
                                // recalculation.
                                var doubleUpdates = suggested
                                    .Where(kv => kv.Value is double or float or int or long or decimal or short or byte)
                                    .ToDictionary(kv => kv.Key, kv => Convert.ToDouble(kv.Value));
                                _store.Dispatch(new UpdateSeriesParametersAction(s.Id, doubleUpdates));

                                // Announce only when the provider flagged it as a significant change.
                                if (message != null)
                                    _notificationHub.NotifyInfo(message, interrupt: false);
                            }
                        }

                        var (results, zoneBands) = await _engine.CalculateWithBandsAsync(s.IndicatorCode, data, parameters, ct).ConfigureAwait(false);
                        buffer = _mapper.MapResultsToBuffer(s, results, data.Count);
                        ApplyScriptStopState(s, buffer, parameters);
                        // Apply dynamic zone bands if the provider wrote any via buffer.WriteZoneBands().
                        if (zoneBands.Count > 0)
                            _store.Dispatch(new UpdateSeriesZoneBandsAction(s.Id, zoneBands));
                        // GAP 2: Validate that every written buffer key matches a declared component Name.
                        // A mismatch means the provider used a typo key — its data will be silently ignored.
                        ValidateBufferKeys(s, results, _engine.GetProvider(s.IndicatorCode));
                        // A stopped script has just said why (the provider); otherwise say it is done.
                        if (announce is not null
                            && _announce.TryRemove(KeyValuePair.Create(s.Id, announce)) && !buffer.ScriptStopped)
                            _eventBus?.Publish(new FeedbackRequestEvent(FeedbackType.StateChange,
                                $"{announce.Name} recalculated.", Interrupt: false, Channel: SpeechChannel.Interface));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Failed to calculate indicator {Code}", s.IndicatorCode);
                        buffer = _mapper.MapResultsToBuffer(s, null!, data.Count);
                        // A cancelled run is not a failure: the next run says it.
                        if (!(ex is OperationCanceledException && ct.IsCancellationRequested)
                            && _announce.TryRemove(s.Id, out var failed))
                            _eventBus?.Publish(new FeedbackRequestEvent(FeedbackType.Error,
                                $"{failed.Name} could not be recalculated.", Interrupt: false, Channel: SpeechChannel.Interface));
                    }
                }

                // Stamp the bar this buffer's index 0 belongs to. See SeriesDataBuffer.FirstBarDate:
                // it is what lets the incremental path tell an appended bar from a prepended one.
                buffer.FirstBarDate = data[0].Date;
                _store.Dispatch(new UpdateSeriesDataAction(s.Id, buffer));
            }
            PineScript.Host.PineStopBatch.Flush();
        }

        public async Task RecalculateLastAsync(IReadOnlyList<Ohlcv> data, IEnumerable<ChartSeries> series, CancellationToken ct, List<OrderBookEntry>? lastBids = null, List<OrderBookEntry>? lastAsks = null)
        {
            if (data == null || !data.Any()) return;
            bool heikinAshi = _store.State.IsHeikinAshi;

            foreach (var s in series)
            {
                if (ct.IsCancellationRequested) return;
                string codeUpper = (s.IndicatorCode ?? "").ToUpperInvariant();

                // Clone existing buffer for incremental update
                var buffer = s.Data.Clone();

                bool isHeatmap = s.Components.Any(c => c.DisplayType == ComponentDisplayType.Heatmap);
                bool isProfile = s.IsProfile || s.Components.Any(c => c.DisplayType == ComponentDisplayType.Profile || c.DisplayType == ComponentDisplayType.Distribution);

                if (isHeatmap)
                {
                    var lastBarBins = _heatmapService.GenerateBarHeatmap(data[^1], lastBids ?? new(), lastAsks ?? new(), 50.0);
                    if (data.Count > buffer.HeatmapData.Count)
                    {
                        // New bar added — always append (even if empty, as a placeholder).
                        buffer.HeatmapData.Add(lastBarBins);
                    }
                    else if (buffer.HeatmapData.Count > 0 && lastBarBins.Count > 0)
                    {
                        // Only overwrite the last bar if we actually have new order-book data.
                        // An empty lastBarBins means GetOrderBookAsync returned nothing this tick;
                        // keep the existing (non-empty) snapshot rather than resetting it to empty.
                        buffer.HeatmapData[^1] = lastBarBins;
                    }

                    buffer.FirstBarDate = data[0].Date;
                    _store.Dispatch(new UpdateSeriesDataAction(s.Id, buffer));
                    continue;
                }

                // Profiles are genuinely expensive to rebuild — a volume distribution over every
                // loaded bar — and their anchoring rules mean a tick cannot update one
                // incrementally. They are skipped, as before.
                if (isProfile) continue;

                // DRAWINGS ARE NOT. Until 2026-09-03 they were skipped by the same clause, under
                // the same "for performance" comment, and the consequence was that a drawing's
                // component array stayed frozen at whatever bar count it was born with:
                //
                //   place a trend line on a 100-bar chart, and bar 100 onward reads "no data"
                //
                // — and the live edge is exactly where a trader stands. Reported from real use as
                // a trend line that says "no data" when you arrow onto the newest bars.
                //
                // The performance argument does not transfer. A profile bins every bar's volume;
                // a drawing is linear arithmetic between two anchors, O(bars) in doubles, and it
                // only runs on the ticks where the buffer has actually gone stale (below).
                //
                // The stale test is the same question the indicator branch asks a few lines down,
                // and it catches BOTH ways a buffer stops describing these bars: a bar appended at
                // the right (length grows) and a scrollback fetch prepended at the left (index 0
                // now means a different bar). The second one mattered here too and was invisible:
                // the prepend-realignment check below sits UNDER this clause, so a drawing's
                // values were silently shifted against the bars after every backfill.
                if (s.IsDrawing)
                {
                    if (!DrawingBufferIsStale(s, data)) continue;
                    RecalculateDrawing(s, data);
                    continue;
                }

                // ── Does this buffer still describe THESE bars? ──────────────────────────
                //
                // Every incremental step below assumes index i means the same bar it meant
                // last time. A scrollback fetch breaks that assumption without changing
                // anything the old code looked at: the array grows by the same rule as a new
                // live bar, `Array.Copy` puts the old values back at 0..n-1, and every one of
                // them is now sitting on a bar it was not computed from. Reported from real
                // use as "zoom out, pan, and only the latest bar on the indicators has a
                // value" — the rest is the previous history shifted left, and NaN.
                //
                // Nothing incremental can repair that, so the whole series is recomputed.
                // A null stamp means "built somewhere that does not stamp" and is treated as
                // aligned: the alternative is a full recalculation on the first tick after
                // every workspace restore, and an unstamped buffer is either empty — which
                // the caller already routes to a full recalculation — or was built from this
                // same data.
                //
                // Deliberately below the heatmap and profile branches. Their data is not a
                // per-bar component array this method can rebuild — RecalculateSeriesFullAsync
                // would hand back an empty buffer and DELETE a heatmap that only
                // RecalculateAllAsync knows how to regenerate, which is a worse outcome than
                // the misalignment. The heatmap's own prepend behaviour is filed separately.
                if (s.Data.FirstBarDate.HasValue && s.Data.FirstBarDate.Value != data[0].Date)
                {
                    await RecalculateSeriesFullAsync(s, data, ct).ConfigureAwait(false);
                    continue;
                }

                // Pivot-based indicators that write to historical bar indices need a full
                // recalculation rather than the scalar incremental update.
                if (s.RequiresFullRecalcOnTick)
                {
                    await RecalculateSeriesFullAsync(s, data, ct).ConfigureAwait(false);
                    continue;
                }

                // INTERNAL MAPPING (CANDLES/VOLUME/PRICE) — core series whose components
                // declare a DataMapping (e.g. "close", "volume") read directly from the OHLCV
                // buffer. This mirrors the RecalculateAllAsync branch and avoids routing
                // through the indicator engine, which returns empty results for core series
                // (CoreIndicatorProvider.UpdateLast is a no-op) and would overwrite the last
                // bar's value with 0.0, making the Price line invisible.
                if (s.Components.Any(c => !string.IsNullOrEmpty(c.DataMapping)))
                {
                    var mapped = _mapper.MapInternalDataToBuffer(s, data);
                    mapped.FirstBarDate = data[0].Date;
                    _store.Dispatch(new UpdateSeriesDataAction(s.Id, mapped));
                    continue;
                }

                if (!string.IsNullOrEmpty(s.IndicatorCode))
                {
                    try
                    {
                        var parameters = s.BuildParameterMap();

                        // Same symbol-hint stamping as the full-recalc branch — cross-series
                        // providers need the active asset on tick-updates too so live funding /
                        // OI for ETH don't get replaced by the first bar's BTC values.
                        var curState = _store.State;
                        if (!string.IsNullOrEmpty(curState.Identity.Symbol))
                            parameters["__symbol"] = curState.Identity.Symbol;
                        if (!string.IsNullOrEmpty(curState.Identity.Provider))
                            parameters["__provider"] = curState.Identity.Provider;
                        if (!string.IsNullOrEmpty(curState.Identity.Timeframe))
                            parameters["__timeframe"] = curState.Identity.Timeframe;
                        if (!string.IsNullOrEmpty(curState.Identity.Market))
                            parameters["__market"] = curState.Identity.Market;
                        IndicatorCandles.Stamp(parameters, heikinAshi);
                        parameters[PineScript.Host.PineIndicatorProvider.LiveAlertsKey] = true;
                        parameters[PineScript.Host.PineIndicatorProvider.FocusedChartKey] = true;

                        // A NEW BAR: settle the one that just closed first. A tick only rewrites the
                        // last bar, so the closed bar held whatever its last processed tick gave it,
                        // and the ticks that finished it (folded into this same pass while the last
                        // one ran, or the exchange's final candle) were never computed. Cody
                        // 2026-11-23: the DBSI values sat still while the timestamps moved, and a tab
                        // switch (a full recompute) then read "different/shifted" bars. One more
                        // last-bar pass over the bars up to the closed one, once per bar, fixes it
                        // without making every tick a recompute.
                        int had = buffer.ComponentData.Values.Select(a => a.Length).DefaultIfEmpty(0).Max();
                        if (had > 0 && data.Count > had + 1)
                        {
                            // Bars were skipped (a slow feed, a sleeping laptop): there is no last
                            // value to carry, only a hole that a tab switch would fill. Fill it now.
                            await RecalculateSeriesFullAsync(s, data, ct).ConfigureAwait(false);
                            continue;
                        }
                        if (had > 0 && data.Count == had + 1)
                        {
                            var closedBars = new ArraySegment<Ohlcv>(data.Take(had).ToArray());
                            var settled = await _engine.CalculateIncrementalAsync(s.IndicatorCode, closedBars, parameters, buffer.ComponentData, ct).ConfigureAwait(false);
                            foreach (var kvp in settled)
                                if (buffer.ComponentData.TryGetValue(kvp.Key, out var arr) && arr.Length == had)
                                    arr[^1] = kvp.Value;
                        }

                        var results = await _engine.CalculateIncrementalAsync(s.IndicatorCode, data, parameters, buffer.ComponentData, ct).ConfigureAwait(false);

                        foreach (var kvp in results)
                        {
                            if (buffer.ComponentData.TryGetValue(kvp.Key, out var arr))
                            {
                                if (data.Count > arr.Length)
                                {
                                    var newArr = new double[data.Count];
                                    Array.Fill(newArr, double.NaN);  // NaN = no data; prevents zero-valued slots from firing signals
                                    Array.Copy(arr, newArr, arr.Length);
                                    newArr[^1] = kvp.Value;
                                    buffer.ComponentData[kvp.Key] = newArr;
                                }
                                else
                                {
                                    arr[^1] = kvp.Value;
                                }
                            }
                        }
                        ApplyScriptStopState(s, buffer, parameters);
                        // Re-stamp rather than relying on the clone: a buffer that arrived
                        // unstamped becomes stamped after its first tick, so the alignment
                        // check above has something to work with from then on.
                        buffer.FirstBarDate = data[0].Date;
                        _store.Dispatch(new UpdateSeriesDataAction(s.Id, buffer));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Incremental calculation failed for {Code}", s.IndicatorCode);
                    }
                }
            }
        }

        /// <summary>
        /// Validates that every key written to the buffer by a provider has a matching component Name.
        /// Companion array keys (suffixed with "_color", "_touches", "_replaced" or "_since", or any
        /// "{component}_{suffix}" key — <see cref="ComponentCompanions"/>) are intentionally undeclared and
        /// are skipped. A warning is logged for any other unmatched key so plugin authors catch typos early.
        /// </summary>
        private void ValidateBufferKeys(ChartSeries series, Dictionary<string, double[]> results, IIndicatorProvider? provider)
        {
            // Runs in Release too. A mismatched buffer key silently blanks a component
            // — there's no UI feedback, the user just hears nothing. Catching this at
            // runtime (at Warning level) is the difference between a confused bug
            // report and a one-line fix for a plugin author.
            if (provider == null || results == null || provider is IWritesItsLibrarysWholeResult) return;
            foreach (var key in UnknownBufferKeys(series, results.Keys, provider.Name))
                _logger.LogWarning(
                    "[{Provider}] wrote buffer key '{Key}' for indicator '{Code}' but no component with that Name exists in the series. " +
                    "Data will be silently ignored. Check that buffer.Write() key matches the component Name in metadata.",
                    provider.Name, key, series.IndicatorCode);
        }

        /// <summary>The keys of <paramref name="keys"/> that name no part of <paramref name="series"/>
        /// and no companion of one — what <see cref="ValidateBufferKeys"/> warns about.</summary>
        internal static List<string> UnknownBufferKeys(ChartSeries series, IEnumerable<string> keys, string providerName)
        {
            // A part the user (or the provider's default) LEFT OUT is still computed — the speech
            // and the parts that read it need its values — so its key is known, not a typo. Only
            // the included parts used to be counted, and every left-out part warned on every
            // recalculation (Cody's terminal, 2026-11-08: DBSI's Control and Trend Source, Cipher
            // A's Ribbon 9 and pivots, Market Structure's state and last swings).
            var knownNames = new HashSet<string>(
                series.Components.Concat(series.Config.ExcludedComponents).Select(c => c.Name), StringComparer.Ordinal);
            var unknown = new List<string>();
            foreach (var key in keys)
            {
                // Skip intentional companion arrays: GradientDot color arrays and touch-count arrays.
                if (key.EndsWith("_color", StringComparison.Ordinal) ||
                    key.EndsWith("_touches", StringComparison.Ordinal) ||
                    key.EndsWith("_replaced", StringComparison.Ordinal) ||
                    key.EndsWith("_since", StringComparison.Ordinal) ||
                    key.StartsWith("__", StringComparison.Ordinal) ||
                    knownNames.Contains(key) ||
                    ComponentCompanions.IsCompanionOf(key, knownNames) ||
                    // "{indicator}_{suffix}": a companion of the indicator as a whole (Cipher A's
                    // "Cipher A_wt1"), read by its speech, not a component.
                    ComponentCompanions.IsCompanionOf(key, new[] { providerName }))
                    continue;
                unknown.Add(key);
            }
            return unknown;
        }

        /// <summary>
        /// Does this drawing's buffer still describe <paramref name="data"/>?
        ///
        /// <para>
        /// Three ways it can stop, and all three are the same defect from the user's side — the
        /// number they hear does not belong to the bar they are standing on:
        /// </para>
        /// <list type="number">
        ///   <item>a component array shorter (or longer) than the bar count — a bar was appended
        ///         or the chart was truncated, so the tail reads "no data";</item>
        ///   <item>index 0 no longer belongs to the same bar — a scrollback fetch prepended
        ///         history and every value is now sitting on a bar it was not computed from;</item>
        ///   <item>no component arrays at all, while the series still declares components — a
        ///         workspace restore that handed over an empty buffer. That reads "no data" at
        ///         EVERY bar, which is the shape the user first reported.</item>
        /// </list>
        ///
        /// <para>
        /// A null <c>FirstBarDate</c> is NOT treated as aligned here, unlike the indicator path.
        /// There the alternative was a full recalculation of every indicator on the first tick
        /// after a workspace restore; a drawing costs a subtraction per bar, so the cheap and
        /// honest answer is to rebuild it and be certain.
        /// </para>
        /// </summary>
        private static bool DrawingBufferIsStale(ChartSeries s, IReadOnlyList<Ohlcv> data)
        {
            if (s.Drawing == null) return false;          // nothing to rebuild it from
            if (data.Count == 0) return false;            // RecalculateLastAsync already returned

            var arrays = s.Data.ComponentData;

            // (3) declared components with no data behind them.
            if (arrays.Count == 0) return s.Components.Count > 0;

            // (2) index 0 means a different bar now — or we cannot prove it does not.
            if (s.Data.FirstBarDate != data[0].Date) return true;

            // (1) any array that is not one value per bar.
            foreach (var arr in arrays.Values)
                if (arr.Length != data.Count) return true;

            // (4) a part with no line behind it: a saved fib whose levels have since changed.
            foreach (var c in s.Components)
                if (!arrays.ContainsKey(c.Name)) return true;

            return false;
        }

        /// <summary>
        /// Rebuilds a drawing's per-bar values from its anchors.
        ///
        /// <para>
        /// Deliberately NOT routed through <see cref="RecalculateSeriesFullAsync"/>: that method
        /// returns immediately when <c>IndicatorCode</c> is empty, and a drawing has none — so
        /// sending drawings there would have looked like a fix and done nothing at all.
        /// </para>
        ///
        /// <para>
        /// A fresh buffer, matching what <see cref="RecalculateAllAsync"/>'s drawing branch
        /// dispatches. A drawing's buffer holds nothing but its component arrays, so there is no
        /// heatmap or profile state to carry across, and cloning the stale one would risk keeping
        /// an array for a component the calculator no longer returns.
        /// </para>
        /// </summary>
        private void RecalculateDrawing(ChartSeries s, IReadOnlyList<Ohlcv> data)
        {
            if (s.Drawing == null) return;
            try
            {
                var buffer = new SeriesDataBuffer { SeriesId = s.Id };
                buffer.ComponentData = _drawingService.CalculateDrawingData(s.Drawing, data);
                Drawing.DrawingComponents.Sync(s.Config, s.Drawing.Type, buffer.ComponentData.Keys, _modelFactory);
                buffer.FirstBarDate = data[0].Date;
                _store.Dispatch(new UpdateSeriesDataAction(s.Id, buffer));
            }
            catch (Exception ex)
            {
                // Same posture as the indicator path: a drawing that cannot be recomputed keeps
                // its previous values rather than blanking the series. It is logged because a
                // drawing silently freezing is the defect this method exists to fix.
                _logger.LogError(ex, "Drawing recalculation failed for series {SeriesId}", s.Id);
            }
        }

        private void ApplyScriptStopState(ChartSeries s, SeriesDataBuffer buffer, Dictionary<string, object> parameters)
        {
            // A script's lines, labels, boxes and tables ride with the buffer (the chart paints them, speech
            // reads them); none when it is not a Pine script, is not loaded or has stopped.
            if (_engine.GetProvider(s.IndicatorCode) is PineScript.Host.PineIndicatorProvider drawer
                && drawer.TryGetDrawings(s.IndicatorCode, parameters, out var closedDrawings, out var currentDrawings))
                PineScript.Host.ScriptDrawingStamp.Set(buffer, closedDrawings, currentDrawings);
            else
                PineScript.Host.ScriptDrawingStamp.Clear(buffer);
            // D7: a series whose script is not loaded (it failed after an update, was deleted, or
            // came in a layout from elsewhere) stays on the chart and says it is not running,
            // where before it computed nothing and said nothing.
            if (PineScript.Host.PineSpeech.IsPineCode(s.IndicatorCode) && _engine.GetProvider(s.IndicatorCode) is null)
            {
                string notLoaded = "the script is not loaded";
                if (_pineLibrary is not null && _pineLibrary.TryGetNotRunning(s.IndicatorCode, out var why))
                    notLoaded = why;
                buffer.ScriptStopped = true;
                buffer.ScriptNotRunning = true;
                buffer.ScriptStopReason = notLoaded;
                buffer.ScriptStopBarIndex = 0;
                return;
            }
            if (_csharpLibrary is not null && _engine.GetProvider(s.IndicatorCode) is null
                && _csharpLibrary.TryGetNotRunning(s.IndicatorCode, out var csWhy))
            {
                buffer.ScriptStopped = true;
                buffer.ScriptNotRunning = true;
                buffer.ScriptStopReason = csWhy;
                buffer.ScriptStopBarIndex = 0;
                return;
            }
            // Loaded again (pasted back, or its file fixed): a tick's cloned buffer must not keep
            // saying it is not running.
            if (buffer.ScriptNotRunning)
            {
                buffer.ScriptNotRunning = false;
                buffer.ScriptStopped = false;
                buffer.ScriptStopReason = null;
                buffer.ScriptStopBarIndex = -1;
            }
            if (_engine.GetProvider(s.IndicatorCode) is PineScript.Host.PineIndicatorProvider pine
                && pine.TryGetStopped(s.IndicatorCode, parameters, out var reason, out int barIndex))
            {
                buffer.ScriptStopped = true;
                buffer.ScriptStopReason = reason;
                buffer.ScriptStopBarIndex = barIndex;
            }
        }

        private async Task RecalculateSeriesFullAsync(ChartSeries s, IReadOnlyList<Ohlcv> data, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(s.IndicatorCode)) return;
            try
            {
                var parameters = s.BuildParameterMap();
                // The same hints the full recalculation stamps. This path (a prepend, or an
                // indicator that rewrites history every tick) used to send none, so a per-asset
                // provider recomputed here fetched for no symbol.
                var state = _store.State;
                if (!string.IsNullOrEmpty(state.Identity.Symbol)) parameters["__symbol"] = state.Identity.Symbol;
                if (!string.IsNullOrEmpty(state.Identity.Provider)) parameters["__provider"] = state.Identity.Provider;
                if (!string.IsNullOrEmpty(state.Identity.Timeframe)) parameters["__timeframe"] = state.Identity.Timeframe;
                if (!string.IsNullOrEmpty(state.Identity.Market)) parameters["__market"] = state.Identity.Market;
                IndicatorCandles.Stamp(parameters, state.IsHeikinAshi);
                parameters[PineScript.Host.PineIndicatorProvider.LiveAlertsKey] = true;
                parameters[PineScript.Host.PineIndicatorProvider.FocusedChartKey] = true;
                var (results, zoneBands) = await _engine.CalculateWithBandsAsync(s.IndicatorCode, data, parameters, ct).ConfigureAwait(false);
                var buffer = _mapper.MapResultsToBuffer(s, results, data.Count);
                ApplyScriptStopState(s, buffer, parameters);
                if (data.Count > 0) buffer.FirstBarDate = data[0].Date;
                _store.Dispatch(new UpdateSeriesDataAction(s.Id, buffer));
                // Apply dynamic zone bands if the provider wrote any via buffer.WriteZoneBands().
                if (zoneBands.Count > 0)
                    _store.Dispatch(new UpdateSeriesZoneBandsAction(s.Id, zoneBands));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Full recalculation failed for {Code}", s.IndicatorCode);
            }
        }
    }
}
