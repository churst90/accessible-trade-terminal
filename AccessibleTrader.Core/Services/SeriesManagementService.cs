using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services
{
    public interface ISeriesManagementService
    {
        void RegisterSeries(string id, string n, List<string> c, Dictionary<string, double>? parameters = null);
        /// <summary>
        /// Registers a series from full metadata, preserving CloudFills and component styling.
        /// Prefer this over <see cref="RegisterSeries"/> when adding indicators from the UI.
        /// </summary>
        // Parameters are now object-typed so the modal can pass strings (provider names,
        // symbol selections) for cross-series indicators. The implementation formats each
        // value via FormatParam below — doubles use invariant "G", ints use plain text,
        // strings pass through unchanged. Existing callers that pass null continue to work.
        // On the website, a Pine script past the visitor's limit is refused with a PineLimitException
        // whose message is the sentence to say.
        void RegisterSeriesFromMetadata(IndicatorMetadata meta, Dictionary<string, object>? parameters = null);
        /// <summary>
        /// Restores a series from a previously-saved <see cref="SeriesConfig"/> (e.g. loaded
        /// from a workspace profile). The config is used as-is so user-customised colors,
        /// levels, and parameters are preserved exactly as they were when saved.
        /// </summary>
        void RegisterSeriesFromConfig(SeriesConfig config);
        /// <summary>
        /// Smart workspace restore: rebuilds the series through <see cref="IIndicatorModelFactory"/>
        /// so current metadata defaults (waveforms, colors, envelope types) are always applied,
        /// with the saved config supplying only the lightweight Layer-2 user-state overrides
        /// (visibility, mute, volume, freq multiplier). Falls back to <see cref="RegisterSeriesFromConfig"/>
        /// for core series (Candles/Volume/Price/Heatmap) and any indicator whose code is not
        /// found in the current metadata catalogue.
        /// </summary>
        void RestoreSeriesFromSaved(SeriesConfig config, IndicatorMetadata? meta);

        /// <summary>
        /// The series <see cref="RestoreSeriesFromSaved"/> would add, without adding it: the
        /// linked-tab apply builds the whole new list in the sender's order and dispatches it once.
        /// <paramref name="siblings"/> are the parameter sets of the other instances of the same
        /// indicator, for its name.
        /// </summary>
        ChartSeries Materialize(SeriesConfig config, IndicatorMetadata? meta,
            IReadOnlyList<IReadOnlyDictionary<string, object>> siblings) => SeriesManagementService.MaterializeVerbatim(config);
        /// <summary>Saves the current series layout to the default workspace profile.</summary>
        void PersistWorkspace();

        /// <summary>
        /// Registers a compiled <see cref="ICustomIndicator"/> as a new chart series.
        /// The indicator's <see cref="ICustomIndicator.Id"/> becomes the series <c>IndicatorCode</c>.
        /// </summary>
        void AddCustomIndicator(ICustomIndicator indicator, WorkspaceState state);
        /// <summary>
        /// Clears all levels on the series and re-injects fresh provider defaults.
        /// Does NOT apply saved IndicatorPreferencesService overrides — call
        /// <see cref="IIndicatorPreferencesService.ClearPreferences"/> first if you
        /// want pure provider defaults with no type-default overrides.
        /// </summary>
        void ResetLevelsToProviderDefaults(ChartSeries series);
        /// <summary>
        /// Properties → Reset to Defaults: puts <paramref name="series"/> back to what
        /// <paramref name="meta"/> ships with — parameters, parts, colours, sound, fills, bands,
        /// levels — clears the indicator's saved preferences, puts the series into the store in
        /// place of the one with its id, and re-names its cohort. Keeps its id, pane, the levels the
        /// user placed, a fixed-range profile's anchor, and the mute / hide / narrate switches.
        /// </summary>
        void ResetToIndicatorDefaults(ChartSeries series, IndicatorMetadata meta);

        /// <summary>
        /// Moves a series to <paramref name="pane"/> ("Main" = the price pane), or to a fresh
        /// pane of its own when null/blank. Returns the pane name used. Marks the choice pinned so
        /// a workspace load keeps it, and drops a stale saved-height ratio for a pane left empty.
        /// </summary>
        string MoveSeriesToPane(string seriesId, string? pane = null);

        /// <summary>
        /// Rebuilds every series of <paramref name="indicatorCode"/> on the active chart against the
        /// provider now registered for it, then recalculates. For an imported Pine script after an
        /// edit or a delete. Every open tab's series are rebuilt, not only the active chart's.
        /// Returns how many open charts carry the script.
        /// </summary>
        int RebuildSeriesOf(string indicatorCode);
    }

    public class SeriesManagementService : ISeriesManagementService
    {
        private readonly IWorkspaceStore _store;
        private readonly IEventBus _eventBus;
        private readonly IIndicatorModelFactory _modelFactory;
        private readonly IStylingService _stylingService;
        private readonly IWorkspaceLibraryService _library;
        private readonly AccessibleTrader.Core.Services.Indicators.ICustomIndicatorRegistry _customRegistry;
        private readonly Indicators.IIndicatorEngine _indicatorEngine;
        private readonly IIndicatorPreferencesService _indicatorPrefs;
        private readonly AccessibleTrader.Core.PineScript.Host.PineAccountLimits? _pineLimits;

        private const string DefaultProfileName = "default";

        public SeriesManagementService(
            IWorkspaceStore store,
            IEventBus eventBus,
            IIndicatorModelFactory modelFactory,
            IStylingService stylingService,
            IWorkspaceLibraryService library,
            AccessibleTrader.Core.Services.Indicators.ICustomIndicatorRegistry customRegistry,
            Indicators.IIndicatorEngine indicatorEngine,
            IIndicatorPreferencesService indicatorPrefs,
            AccessibleTrader.Core.PineScript.Host.PineAccountLimits? pineLimits = null)
        {
            // How many Pine scripts a website visitor runs at once (null on the desktop).
            _pineLimits = pineLimits;
            _store = store;
            _eventBus = eventBus;
            _modelFactory = modelFactory;
            _stylingService = stylingService;
            _library = library;
            _customRegistry = customRegistry;
            _indicatorEngine = indicatorEngine;
            _indicatorPrefs = indicatorPrefs;
        }

        public void RegisterSeries(string id, string n, List<string> c, Dictionary<string, double>? parameters = null)
        {
            string indicatorCode = string.IsNullOrEmpty(id) ? n : id;
            string codeUp = indicatorCode.ToUpperInvariant();

            // Core series use fixed well-known IDs so they remain singletons.
            // All other indicator instances get a GUID — this allows multiple EMA, RSI etc. with different parameters.
            string seriesId;
            if      (codeUp == "PRICE")   seriesId = CoreSeriesIds.Price;
            else if (codeUp == "CANDLES") seriesId = CoreSeriesIds.Candles;
            else if (codeUp == "VOLUME")  seriesId = CoreSeriesIds.Volume;
            else if (codeUp == "HEATMAP") seriesId = CoreSeriesIds.Heatmap;
            else                           seriesId = Guid.NewGuid().ToString();

            // Check if series already exists
            var existingSeries = _store.State.ActiveSeries.FirstOrDefault(s => s.Id.Equals(seriesId, StringComparison.OrdinalIgnoreCase));
            if (existingSeries != null)
            {
                _store.Dispatch(new SelectSeriesAction(existingSeries.Id));
                if (!existingSeries.IsVisible) _store.Dispatch(new ToggleHideAction(existingSeries.Id, null));
                return;
            }

            var config = new SeriesConfig
            {
                Id = seriesId,
                Name = n,
                FriendlyName = n,
                IndicatorCode = indicatorCode,
                Pane = _stylingService.GetPane(indicatorCode)
            };

            if (parameters != null)
            {
                foreach (var p in parameters) config.Parameters[p.Key] = p.Value;

                // The metadata-free path: no declared parameters, so no order to name them in and
                // no defaults to fall back to. It gets the one reduction that needs neither —
                // values only when there IS a sibling to be told apart from — and then a length
                // cap, because without knowing which values are the indicator's own, dropping one
                // could drop the only thing distinguishing two instances.
                if (SiblingParameterSets(indicatorCode, exceptSeriesId: null).Count > 0)
                {
                    config.FriendlyName = IndicatorInstanceName.ForValues(
                        n, parameters.Values.Select(v => v.ToString("G", System.Globalization.CultureInfo.InvariantCulture)));
                }
            }

            // Ensure components are populated. Uses the new snake_case machine names
            // introduced in Phase 2; also accepts legacy names ("Upper Wick", etc.) in
            // the DataMapping fallback below so old SeriesConfig payloads still resolve.
            if (codeUp == "CANDLES" && !c.Any()) c = new List<string> { "upper_wick", "body", "lower_wick" };
            if (codeUp == "PRICE"   && !c.Any()) c = new List<string> { "line" };
            if (codeUp == "VOLUME"  && !c.Any()) c = new List<string> { "Volume" };
            if (!c.Any()) c = new List<string> { "Default" };

            foreach (var componentName in c)
            {
                var comp = _modelFactory.CreateComponentConfig(indicatorCode, componentName);
                if (seriesId == CoreSeriesIds.Price || seriesId == CoreSeriesIds.Candles)
                {
                    // New machine names first, then legacy names for backwards compat
                    // with workspaces saved before the Phase 2 rename.
                    if      (componentName == "upper_wick" || componentName == "Upper Wick") comp.DataMapping = "high";
                    else if (componentName == "lower_wick" || componentName == "Lower Wick") comp.DataMapping = "low";
                    else if (componentName == "body" || componentName == "line"
                          || componentName == "Candle Body" || componentName == "Close")    comp.DataMapping = "close";
                }
                if (seriesId == CoreSeriesIds.Volume && (componentName == "Volume" || componentName == "Bars")) comp.DataMapping = "volume";
                
                config.Components.Add(comp);
            }

            bool isProfile = ProfileAnchoring.IsProfileCode(codeUp);
            bool isHeatmap = codeUp == "HEATMAP";

            if (isProfile || isHeatmap)
            {
                foreach (var comp in config.Components) comp.DisplayType = isHeatmap ? ComponentDisplayType.Heatmap : ComponentDisplayType.Distribution;
            }

            // A fixed-range profile has to record WHICH range, and the only moment that information
            // exists is now — the viewport the user was looking at when they added it. Recorded as
            // timestamps so that loading older history later cannot slide the profile onto a
            // different stretch of chart, which bar indices would.
            //
            // An ANCHORED profile records only where it starts — the bar the cursor is on —
            // and runs to the newest bar from then on.
            if (isProfile && !ProfileAnchoring.FollowsViewport(codeUp))
            {
                config.Parameters ??= new();
                if (!config.Parameters.ContainsKey(ProfileAnchoring.AnchorStartParam))
                {
                    var st = _store.State;
                    if (st.Data != null && st.Data.Count > 0)
                    {
                        if (ProfileAnchoring.WindowOf(codeUp) == ProfileWindow.Anchored)
                            ProfileAnchoring.CaptureAnchorStart(config.Parameters, st.Data.ToList(),
                                st.CurrentDataIndex);
                        else
                            ProfileAnchoring.CaptureAnchor(config.Parameters, st.Data.ToList(),
                                st.ViewportStartIndex, st.ViewportLength);
                    }
                }
            }

            var series = new ChartSeries(config, new SeriesDataBuffer { SeriesId = seriesId })
            {
                IsProfile = isProfile || isHeatmap
            };

            // Auto-inject reference levels so oscillators and zero-line indicators
            // display threshold lines immediately without user having to add them manually.
            InjectDefaultLevels(series, codeUp, config.Parameters ?? new());

            _store.Dispatch(new AddSeriesAction(series));

            if (codeUp != "CANDLES" && codeUp != "PRICE" && codeUp != "VOLUME")
            {
                _eventBus.Publish(new IndicatorUpdatedEvent(seriesId));
            }
        }

        public void RegisterSeriesFromMetadata(IndicatorMetadata meta, Dictionary<string, object>? parameters = null)
        {
            if (_pineLimits is { } limits && IsPine(meta.Code)
                && limits.RefuseRunning(PineOnCharts()) is { } full)
                throw new AccessibleTrader.Core.PineScript.Host.PineLimitException(full);
            string indicatorCode = meta.Code;
            string codeUp = indicatorCode.ToUpperInvariant();

            // Core series use fixed well-known IDs; all others get a GUID.
            string? restoreId;
            if      (codeUp == "PRICE")   restoreId = CoreSeriesIds.Price;
            else if (codeUp == "CANDLES") restoreId = CoreSeriesIds.Candles;
            else if (codeUp == "VOLUME")  restoreId = CoreSeriesIds.Volume;
            else if (codeUp == "HEATMAP") restoreId = CoreSeriesIds.Heatmap;
            else                           restoreId = null; // factory generates GUID

            // Determine the actual series ID for duplicate checks.
            string seriesId = restoreId ?? Guid.NewGuid().ToString();
            // For non-core (GUID) we must check after factory call; for core, check now.
            if (restoreId != null)
            {
                var existingSeries = _store.State.ActiveSeries.FirstOrDefault(s => s.Id.Equals(restoreId, StringComparison.OrdinalIgnoreCase));
                if (existingSeries != null)
                {
                    _store.Dispatch(new SelectSeriesAction(existingSeries.Id));
                    if (!existingSeries.IsVisible) _store.Dispatch(new ToggleHideAction(existingSeries.Id, null));
                    return;
                }
            }

            // Convert parameters dictionary to factory tuple list. FormatParam handles the
            // object → string conversion for each supported parameter type.
            var paramList = parameters?.Select(kvp => (kvp.Key, FormatParam(kvp.Value))).ToList()
                            ?? new List<(string, string)>();

            // Build the instance name from what ELSE of this indicator is already on the chart.
            // Alone it is called what it is called; with siblings the suffix is the parameters
            // the cohort disagrees on. See IndicatorInstanceName for the rule and the two reports
            // behind it.
            var siblings = SiblingParameterSets(indicatorCode, exceptSeriesId: restoreId);
            string instanceName = IndicatorInstanceName.For(meta, parameters, siblings);

            // ONE authority for the pane. This line used to read
            // `meta.DefaultPane ?? _stylingService.GetPane(indicatorCode)`, and the fallback never
            // fired — DefaultPane is a non-nullable string defaulting to "Main" — so thirty
            // indicators declaring "Oscillator" all landed in one pane with one range, and RSI
            // went pitch-flat beside MACD. See PaneAssignmentService.PaneFor.
            string pane = PaneAssignmentService.PaneFor(meta);

            // Use the CORRECT factory path — CreateSeriesFromMetadata applies all Default* metadata
            // fields (colors, waveforms, envelope types, thicknesses) via CreateComponentConfigFromMeta.
            var series = _modelFactory.CreateSeriesFromMetadata(
                meta,
                instanceName,
                pane,
                paramList,
                componentOverrides: null,
                restoreId: restoreId);

            // InjectDefaultLevels is the service layer's responsibility — the factory has no access to
            // the user's saved level preferences — so it is called here, after factory creation.
            InjectDefaultLevels(series, codeUp, series.Config.Parameters ?? new());

            _store.Dispatch(new AddSeriesAction(series));

            // A distinguishing suffix on ONE of a pair does not distinguish. The first EMA was
            // named "EMA" while it was alone and has to become "EMA 20" the moment a second
            // arrives, so the whole cohort is re-named together after the add — including the
            // one just added, whose siblings list did not yet contain the others' final names.
            RenameCohort(indicatorCode, meta);

            // Clear any stale saved ratio for a newly-added non-main pane so it starts at
            // equal-weight height rather than inheriting a previous drag value.
            if (series.Config.Pane != "Main")
            {
                var currentRatios = _store.State.PaneHeightRatios;
                if (currentRatios != null && currentRatios.ContainsKey(series.Config.Pane))
                    _store.Dispatch(new SetPaneHeightRatiosAction(currentRatios.Remove(series.Config.Pane)));
            }

            if (codeUp != "CANDLES" && codeUp != "PRICE" && codeUp != "VOLUME")
                _eventBus.Publish(new IndicatorUpdatedEvent(series.Config.Id));
        }

        // ── COHORT NAMING ────────────────────────────────────────────────────────────────
        //
        // "Cohort" is every series on the chart running the same indicator. A name only has to
        // distinguish within one, so the cohort is what the name is computed against and the
        // cohort is what gets renamed when it changes size.

        /// <summary>
        /// The parameter sets of the other instances of <paramref name="indicatorCode"/> already
        /// on the chart. <paramref name="exceptSeriesId"/> excludes a series being RESTORED into
        /// its own id — without it a workspace reload would see each series as its own sibling.
        /// </summary>
        private IReadOnlyList<IReadOnlyDictionary<string, object>> SiblingParameterSets(
            string indicatorCode, string? exceptSeriesId)
            => _store.State.ActiveSeries
                .Where(s => !s.IsDrawing
                         && string.Equals(s.Config.IndicatorCode, indicatorCode, StringComparison.OrdinalIgnoreCase)
                         && (exceptSeriesId == null || !string.Equals(s.Id, exceptSeriesId, StringComparison.OrdinalIgnoreCase)))
                .Select(s => ParameterSetOf(s.Config))
                .ToList();

        /// <summary>
        /// One series' parameters as the <c>object</c> dictionary the namer compares.
        ///
        /// <para>
        /// BOTH halves, and that is the whole reason this is a method. A SeriesConfig splits its
        /// parameters into a numeric <c>Parameters</c> and a <c>StringParameters</c> beside it —
        /// the same split that once reset every string parameter to its default on a workspace
        /// reload, because a caller took the numeric half for the whole set. Two Moving Averages
        /// that differ only in MA type differ in the STRING half; reading the numeric half alone
        /// would find nothing to disagree about and name them both by ordinal.
        /// </para>
        /// </summary>
        public static IReadOnlyDictionary<string, object> ParameterSetOf(SeriesConfig config)
        {
            var merged = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in config.Parameters) merged[kv.Key] = kv.Value;
            foreach (var kv in config.StringParameters) merged[kv.Key] = kv.Value;
            return merged;
        }

        /// <summary>
        /// Re-derives the name of every instance of one indicator, each against the others.
        ///
        /// <para>
        /// Run after an ADD, which is the direction that creates ambiguity: adding a second EMA
        /// has to turn the first from "EMA" into "EMA 20", or the suffix distinguishes one of a
        /// pair from nothing.
        /// </para>
        ///
        /// <para>
        /// <b>Deliberately NOT run after a remove.</b> Deleting the second EMA leaves the first
        /// called "EMA 20" — one word longer than it needs to be, but still correct, still
        /// unique, and still the name the user has been hearing for that object all session.
        /// The alternative costs more than it saves: removal has eight call sites, several of
        /// them bulk (workspace load clears the chart series by series), and a rename firing per
        /// removal during a load would rename a cohort repeatedly against a shrinking set. The
        /// name is re-derived the next time the cohort grows.
        /// </para>
        ///
        /// <para>
        /// Mutates the configs in place and dispatches one <c>UpdateSeriesAction</c>, the pattern
        /// <c>WorkspaceInitializer</c> already uses to push a config edit through the store.
        /// </para>
        /// </summary>
        private void RenameCohort(string indicatorCode, IndicatorMetadata meta)
        {
            var cohort = _store.State.ActiveSeries
                .Where(s => !s.IsDrawing
                         && string.Equals(s.Config.IndicatorCode, indicatorCode, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (cohort.Count == 0) return;
            if (NameCohort(cohort, meta)) _store.Dispatch(new UpdateSeriesAction(_store.State.ActiveSeries));
        }

        // Names each instance against the others, in place. True when a name changed.
        private static bool NameCohort(IReadOnlyList<ChartSeries> cohort, IndicatorMetadata meta)
        {
            bool changed = false;
            for (int i = 0; i < cohort.Count; i++)
            {
                var s = cohort[i];
                var siblings = cohort.Where(o => o != s).Select(o => ParameterSetOf(o.Config)).ToList();

                // The ordinal is this instance's POSITION, not the cohort's size. The first
                // version passed nothing and the namer fell back to siblings + 1 — which for a
                // pair of identically-tuned indicators named BOTH of them "2".
                string name = IndicatorInstanceName.For(meta, ParameterSetOf(s.Config), siblings, ordinal: i + 1);
                if (string.Equals(s.Config.FriendlyName, name, StringComparison.Ordinal)) continue;
                s.Config.FriendlyName = name;
                changed = true;
            }
            return changed;
        }

        public void RegisterSeriesFromConfig(SeriesConfig config)
        {
            var series = MaterializeVerbatim(config);
            _store.Dispatch(new AddSeriesAction(series));
            // No PersistWorkspace here — restoring from a saved profile must not overwrite it.

            string codeUp = config.IndicatorCode.ToUpperInvariant();
            if (codeUp != "CANDLES" && codeUp != "PRICE" && codeUp != "VOLUME")
            {
                _eventBus.Publish(new IndicatorUpdatedEvent(config.Id));
            }
        }

        public void RestoreSeriesFromSaved(SeriesConfig config, IndicatorMetadata? meta)
        {
            // Core series and unknown indicators fall back to direct restore.
            // Core series have no provider metadata and must use their pre-built configs verbatim.
            if (meta == null || IsCoreCode(config.IndicatorCode))
            {
                RegisterSeriesFromConfig(config);
                return;
            }

            var siblings = SiblingParameterSets(config.IndicatorCode, exceptSeriesId: config.Id);
            var freshSeries = MaterializeSaved(config, meta, _modelFactory, siblings, _indicatorEngine, _indicatorPrefs);

            _store.Dispatch(new AddSeriesAction(freshSeries));

            // Same as an add: the cohort is re-named against its new size, so the EMA restored
            // first — alone at the time, called "EMA" — becomes "EMA 20" when the second one
            // lands. A load restores series one at a time, so this runs once per series of the
            // cohort; RenameCohort dispatches only when a name actually changed.
            RenameCohort(config.IndicatorCode, meta);

            // No PersistWorkspace — restoring must not overwrite the saved profile.
            _eventBus.Publish(new IndicatorUpdatedEvent(config.Id));
        }

        public ChartSeries Materialize(SeriesConfig config, IndicatorMetadata? meta,
            IReadOnlyList<IReadOnlyDictionary<string, object>> siblings) =>
            meta == null || IsCoreCode(config.IndicatorCode)
                ? MaterializeVerbatim(config)
                : MaterializeSaved(config, meta, _modelFactory, siblings, _indicatorEngine, _indicatorPrefs);

        /// <summary>
        /// <b>An imported script was edited or deleted: the series on every open chart follow it.</b>
        ///
        /// <para>The series were built from the old script's plots and levels. An edit can add,
        /// drop or rename plots and hlines, so each series is rebuilt through
        /// <see cref="MaterializeSaved"/> against the new metadata, as a restart would: the id, pane,
        /// parameters, the five switches, colours and sound the user set on a plot that is still
        /// there, and the levels the user placed are kept. A level the old script declared and the
        /// new one does not is dropped; a plot that is gone goes with its settings.</para>
        ///
        /// <para>The other open tabs are rebuilt too (<see cref="ReplaceTabSeriesAction"/>): a tab
        /// switch puts a tab's kept series back as they were, without rebuilding them, so a tab left
        /// alone would show the new script's values under the old script's parts.</para>
        ///
        /// <para>With no provider registered (the script was deleted, or its edit no longer runs)
        /// nothing is rebuilt: the series stay as they are and the recalculation marks them not
        /// running (<see cref="IndicatorOrchestrator"/>), so nothing the user set is lost.</para>
        /// </summary>
        public int RebuildSeriesOf(string indicatorCode)
        {
            bool Uses(ImmutableList<ChartSeries> list) => list.Any(s => IsInstance(s, indicatorCode));
            var tabs = (_store.State.TabSnapshots ?? ImmutableList<TabSnapshot>.Empty)
                .Where(t => Uses(t.ActiveSeries)).ToList();
            bool onActive = Uses(_store.State.ActiveSeries);
            int charts = tabs.Count + (onActive ? 1 : 0);
            if (charts == 0) return 0;

            var provider = _indicatorEngine.GetProvider(indicatorCode);
            var meta = provider?.GetIndicators()
                .FirstOrDefault(m => string.Equals(m.Code, indicatorCode, StringComparison.OrdinalIgnoreCase));
            if (provider != null && meta != null)
            {
                var declared = provider.GetDefaultLevels(indicatorCode.ToUpperInvariant())
                    .Select(d => d.Name).ToHashSet(StringComparer.Ordinal);
                foreach (var tab in tabs)
                    _store.Dispatch(new ReplaceTabSeriesAction(tab.TabIndex,
                        Rebuilt(tab.ActiveSeries, indicatorCode, meta, declared)));

                if (onActive)
                {
                    _store.Dispatch(new UpdateSeriesAction(Rebuilt(_store.State.ActiveSeries, indicatorCode, meta, declared)));
                    var state = _store.State;
                    var focused = state.ActiveSeries.FirstOrDefault(s => s.Id == state.FocusedSeriesId);
                    if (focused != null && IsInstance(focused, indicatorCode)
                        && focused.ClampComponent(state.FocusedComponentIndex) != state.FocusedComponentIndex)
                        _store.Dispatch(new SelectComponentAction(focused.ClampComponent(state.FocusedComponentIndex)));
                }
                PersistWorkspace();
            }

            if (onActive)
                _eventBus.Publish(new IndicatorUpdatedEvent(
                    _store.State.ActiveSeries.First(s => IsInstance(s, indicatorCode)).Id));
            return charts;
        }

        private static bool IsPine(string? code) =>
            code != null && code.StartsWith(AccessibleTrader.Core.PineScript.Host.PineIndicatorProvider.CodePrefix, StringComparison.OrdinalIgnoreCase);

        // Every Pine script on the visitor's charts: the active tab's and each other tab's. Two of the same
        // script are two runs.
        private int PineOnCharts()
        {
            static int Count(ImmutableList<ChartSeries> list) => list.Count(s => !s.IsDrawing && IsPine(s.Config.IndicatorCode));
            var state = _store.State;
            return Count(state.ActiveSeries) + (state.TabSnapshots ?? ImmutableList<TabSnapshot>.Empty).Sum(t => Count(t.ActiveSeries));
        }

        private static bool IsInstance(ChartSeries s, string indicatorCode) =>
            !s.IsDrawing && string.Equals(s.Config.IndicatorCode, indicatorCode, StringComparison.OrdinalIgnoreCase);

        // One chart's series with every instance of the script rebuilt and the cohort renamed
        // against each other, as RenameCohort does for the active chart.
        private ImmutableList<ChartSeries> Rebuilt(ImmutableList<ChartSeries> list, string indicatorCode,
            IndicatorMetadata meta, HashSet<string> declared)
        {
            var rebuilt = list.Select(s =>
            {
                if (!IsInstance(s, indicatorCode)) return s;
                // No siblings: NameCohort names the whole cohort below.
                var fresh = MaterializeSaved(FollowingEdit(s.Config), meta, _modelFactory,
                    Array.Empty<IReadOnlyDictionary<string, object>>(), _indicatorEngine, _indicatorPrefs);
                foreach (var gone in fresh.Config.Levels
                             .Where(l => !l.IsUserDefined && l.ProviderDefaults != null && !declared.Contains(l.Name)).ToList())
                    fresh.Config.Levels.Remove(gone);
                return fresh;
            }).ToImmutableList();
            NameCohort(rebuilt.Where(s => IsInstance(s, indicatorCode)).ToList(), meta);
            return rebuilt;
        }

        /// <summary>
        /// The config an edited script's series is rebuilt from: fills and bands are left to the new
        /// script, since an edit can change them and the user's fill colours are not kept across
        /// one. <see cref="MaterializeSaved"/> matches the parts by title.
        /// </summary>
        internal static SeriesConfig FollowingEdit(SeriesConfig config)
        {
            var copy = config.Clone();
            copy.CloudFills.Clear();
            copy.ZoneBands.Clear();
            return copy;
        }

        /// <summary>
        /// A Pine part is keyed by its position (<c>p0</c>, <c>p1</c>), so an edit that inserts or
        /// removes a plot shifts every key after it; matched by key, the user's settings would land
        /// on another plot. Each saved part takes the key of the part with the same title in
        /// <paramref name="meta"/>; a part whose title is gone is dropped with its settings (a
        /// renamed plot is a new plot). Returns true when anything moved or went.
        /// </summary>
        internal static bool MatchPinePartsByTitle(SeriesConfig config, IndicatorMetadata meta)
        {
            var keyByTitle = meta.Components
                .Where(m => !string.IsNullOrEmpty(m.DisplayName))
                .GroupBy(m => m.DisplayName!, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First().Name, StringComparer.Ordinal);
            bool changed = false;
            foreach (var parts in new[] { config.Components, config.ExcludedComponents })
            {
                foreach (var c in parts.ToList())
                {
                    if (!keyByTitle.TryGetValue(c.DisplayName ?? "", out var key)) { parts.Remove(c); changed = true; }
                    else if (c.Name != key) { c.Name = key; changed = true; }
                }
            }
            return changed;
        }

        /// <summary>
        /// A saved config as a series, EXACTLY as saved: colours, levels, parameters, anchors.
        /// The component arrays start empty; whoever owns the data recomputes them.
        /// </summary>
        public static ChartSeries MaterializeVerbatim(SeriesConfig config)
        {
            // Drawing rehydrates from the persisted anchors; the component arrays
            // start empty and IndicatorOrchestrator recomputes them from the
            // anchors as soon as chart data is available (its IsDrawing branch).
            return new ChartSeries(config, new SeriesDataBuffer { SeriesId = config.Id })
            {
                IsProfile = ProfileAnchoring.IsProfileCode(config.IndicatorCode),
                Drawing = config.Drawing
            };
        }

        /// <summary>
        /// <b>The series a saved indicator config restores to, with no store involved.</b>
        ///
        /// <para>This is the body of <see cref="RestoreSeriesFromSaved"/> minus the dispatch:
        /// the three-layer rebuild through the factory, the derived name, the five user
        /// switches, the levels. It is static and store-free because the background monitor
        /// restores a saved tab's series WITH THE BROWSER CLOSED (<c>HeadlessChart</c>)
        /// and there is no store there to dispatch into — and because a second hand-written copy
        /// of this list is exactly how narration, mute and "announce across series" each got lost
        /// across a restart before (see the comment on the five switches below). One list, two
        /// callers.</para>
        /// </summary>
        /// <param name="siblings">The parameter sets of the OTHER instances of the same indicator
        /// on the chart, for the derived name. Empty when this one is alone.</param>
        /// <param name="ordinal">This instance's 1-based position in its cohort, used only when the
        /// name falls back to an ordinal. Zero means "the one just added".</param>
        public static ChartSeries MaterializeSaved(
            SeriesConfig config,
            IndicatorMetadata meta,
            IIndicatorModelFactory modelFactory,
            IReadOnlyList<IReadOnlyDictionary<string, object>> siblings,
            Indicators.IIndicatorEngine indicatorEngine,
            IIndicatorPreferencesService indicatorPrefs,
            int ordinal = 0)
        {
            // A Pine script edited since this was saved (another tab, the background monitor, a
            // restart before the workspace was written): its parts are matched by title, and if any
            // moved, the saved fills and bands name the old keys and give way to the script's own.
            if (config.IndicatorCode.StartsWith(PineScript.Host.PineIndicatorProvider.CodePrefix, StringComparison.OrdinalIgnoreCase))
            {
                config = config.Clone();
                if (MatchPinePartsByTitle(config, meta))
                {
                    config.CloudFills.Clear();
                    config.ZoneBands.Clear();
                }
            }

            // Convert saved parameters to the factory's tuple list format. Both dictionaries:
            // restoring only the numeric half would silently reset every string parameter
            // (comparison symbol, MA type, pivot period, threshold mode) to its metadata
            // default on the next workspace load, which is the drop this fix exists to stop.
            var parameters = config.Parameters
                .Select(kvp => (kvp.Key, kvp.Value.ToString("G")))
                .Concat(config.StringParameters.Select(kvp => (kvp.Key, kvp.Value)))
                .ToList();

            // THE NAME IS DERIVED, NOT RESTORED.
            //
            // Until 2026-09-05 this pinned the saved Name and FriendlyName back onto the fresh
            // series ("ensure the exact saved name is preserved"), and that is how the parameter
            // recitation the nineteenth pass removed came back the next morning: Cody, 2026-09-05,
            // "when I move through series, I now hear AGAIN all of the parameters in a huge list".
            // His workspaces were saved when the namer joined every value onto the name —
            // "Cipher SR 5 20 1.2 0.2 1 14 1", "Value Deviation (scale-in tiers) 480 5 2 0 0" —
            // and the restore path handed those strings straight back to navigation, so the fix
            // was invisible on every chart that already existed. A workspace does not own an
            // indicator's name; it owns the parameters the name is computed from. An indicator's
            // name is never user-typed (the Properties rename box is for drawings, which take the
            // meta == null path above), so there is nothing here to preserve.
            string instanceName = IndicatorInstanceName.For(meta, ParameterSetOf(config), siblings, ordinal);

            // Build fresh series through the factory (3-layer merge):
            //   Layer 1: current provider metadata defaults (waveforms, colors, envelope types)
            //   Layer 2: saved component state (visibility/mute/volume/FreqMultiplier only)
            //   Layer 3: IIndicatorPreferencesService preferences (applied inside factory)
            // Pass the saved ID so pane ratios and other ID-keyed state remain valid.
            var freshSeries = modelFactory.CreateSeriesFromMetadata(
                meta,
                instanceName,
                config.Pane,
                parameters,
                // Both lists: a part the user left out is restored left out, with its settings.
                config.Components.Concat(config.ExcludedComponents).ToList(),
                restoreId: config.Id);

            // Restore user-saved CloudFills (MigrateSeriesConfig already merged any new defaults into them).
            if (config.CloudFills.Count > 0)
            {
                freshSeries.Config.CloudFills.Clear();
                foreach (var fill in config.CloudFills)
                    freshSeries.Config.CloudFills.Add(fill.Clone());
            }

            // Restore user-saved ZoneBands.
            if (config.ZoneBands.Count > 0)
            {
                freshSeries.Config.ZoneBands.Clear();
                foreach (var band in config.ZoneBands)
                    freshSeries.Config.ZoneBands.Add(band.Clone());
            }

            // Restore series-level mute/volume/visibility from the saved config — and narration.
            //
            // Narration was the one switch of the four that did not come back. N writes
            // IsAutoNarrated onto the SeriesConfig, the workspace file serialises the whole
            // config, and this line copied everything except it; the factory's per-component
            // merge did the same for the component flag. Cody, 2026-09-05: "Workspaces also do
            // not persist narration per component when the terminal is restarted." The flags
            // were on disk the whole time. Core series never had the defect (they restore their
            // config verbatim), so it was every indicator — the ones N is pressed on.
            freshSeries.Config.IsMuted        = config.IsMuted;
            freshSeries.Config.Volume         = config.Volume;
            freshSeries.Config.IsVisible      = config.IsVisible;
            freshSeries.Config.IsAutoNarrated = config.IsAutoNarrated;
            // The fifth switch, found by the completeness guard rather than by a user report:
            // Properties offers "announce across series" as a checkbox (PropertiesModal.razor:144),
            // the workspace file carries it, and this list never read it back. Same class as the
            // narration flag above — set it, restart, it is gone.
            freshSeries.Config.AnnounceAcrossSeries = config.AnnounceAcrossSeries;
            freshSeries.Config.PanePinned = config.PanePinned;

            // Restore levels from workspace-saved config when available (per-instance source of
            // truth).  This prevents global IndicatorPreferencesService type-defaults from
            // silencing zone noise that the user set independently on each indicator instance.
            // Fall back to InjectDefaultLevels only for old saves that predated level persistence.
            if (config.Levels.Count > 0)
            {
                freshSeries.Config.Levels.Clear();
                foreach (var l in config.Levels) freshSeries.Config.Levels.Add(l.Clone());
                HealSavedLevels(freshSeries, config.IndicatorCode.ToUpperInvariant(), indicatorEngine);
            }
            else
            {
                // Backward-compat: old workspace save with no Levels → inject provider defaults
                // and apply any global type-defaults from IndicatorPreferencesService.
                InjectDefaultLevels(freshSeries, config.IndicatorCode.ToUpperInvariant(),
                    freshSeries.Config.Parameters ?? new(), indicatorEngine, indicatorPrefs);
            }

            return freshSeries;
        }

        public static bool IsCoreCode(string code) =>
            code.ToUpperInvariant() is "CANDLES" or "PRICE" or "VOLUME" or "HEATMAP";

        /// <summary>
        /// Format a parameter value for the factory tuple list. Numeric values use invariant
        /// "G" formatting, strings pass through unchanged. Used by the modal-driven add path
        /// since the introduction of string-typed parameters for cross-series indicators.
        /// </summary>
        private static string FormatParam(object? v) => v switch
        {
            null     => string.Empty,
            string s => s,
            double d => d.ToString("G", System.Globalization.CultureInfo.InvariantCulture),
            float f  => f.ToString("G", System.Globalization.CultureInfo.InvariantCulture),
            int i    => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            long l   => l.ToString(System.Globalization.CultureInfo.InvariantCulture),
            bool b   => b ? "true" : "false",
            IConvertible c => c.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _        => v.ToString() ?? string.Empty
        };

        public void PersistWorkspace()
        {
            var state = _store.State;
            var cfg = new WorkspaceConfiguration
            {
                Series = state.ActiveSeries.Select(s => Charts.PriceSeriesShape.Canonical(s.Config)).ToList(),
                PaneHeightRatios = state.PaneHeightRatios != null
                    ? new Dictionary<string, float>(state.PaneHeightRatios)
                    : new()
            };
            _library.SaveProfile(DefaultProfileName, cfg);
        }

        /// <summary>
        /// Adds reference level lines to a newly created indicator series.
        ///
        /// <para>
        /// Two tiers, in order: the provider's own <c>GetDefaultLevels(code)</c>, then the user's
        /// saved per-indicator level preferences on top. User-supplied threshold parameters (custom
        /// overbought/oversold values) override the defaults for bounded oscillators.
        /// </para>
        ///
        /// <para>
        /// <b>A default level must be in the units of the pane the indicator lands on</b>, and pane
        /// assignment is decided by <see cref="PaneAssignmentService.PaneFor"/> from the provider's
        /// own <c>DefaultPane</c>. (Until 2026-09-11 this paragraph claimed the opposite — that
        /// the code-based <c>GetPane</c> decided and <c>DefaultPane</c> did not — and the guard
        /// built on that claim was scanning a pane the series never landed on.) A fixed constant
        /// can never be a price, so no indicator that resolves to the "Main" pane may declare one;
        /// <c>MainPaneLevelUnitsTests</c> enforces that across every provider, through the same
        /// resolver production uses. The consequence of getting it wrong is not cosmetic — the
        /// viewport expands the price range to reach any visible main-pane level.
        /// </para>
        /// </summary>
        /// <summary>A provider's level as a chart level, with its declaration kept as the baseline.</summary>
        internal static LevelConfig FromDescriptor(LevelDescriptor desc, double value) => new()
        {
            Name            = desc.Name,
            Value           = value,
            ColorHex        = desc.ColorHex,
            DashStyle       = desc.Dash,
            Thickness       = desc.Thickness,
            ValueParameter  = desc.ValueParameter,
            IsVisible       = true,
            IsDrawn         = desc.IsDrawn,
            Role            = desc.Role,
            PlayEarcon      = desc.PlayEarcon,
            EarconVolume    = desc.EarconVolume,
            ZoneNoiseAmount = desc.ZoneNoiseAmount,
            ZoneNoiseType   = desc.ZoneNoiseType,
            AboveLabel      = desc.AboveLabel,
            BelowLabel      = desc.BelowLabel,
            ProviderDefaults = LevelDefaults.From(desc),
        };

        /// <summary>
        /// Brings a restored chart's levels up to the indicator's CURRENT declaration without
        /// undoing the user's own edits.
        ///
        /// <para>Saved levels are restored as saved — they are per-instance and Properties edits
        /// every field — so until 2026-10-17 nothing an indicator later changed about its levels
        /// reached a chart that already existed. Cody restored a Cipher B saved that afternoon:
        /// its RSI and Stochastic subscribed to the new undrawn 80/20 levels, which his chart did
        /// not have (no texture, and Ctrl+Left/Right fell back to midline crossings), and its ±53 /
        /// ±60 still carried the old 0.10 / 0.20 texture the waves drown out.</para>
        ///
        /// <para>Now: a level the indicator declares that the chart lacks is ADDED; whether a level
        /// is drawn always comes from the indicator (no dialog edits it); and every other field
        /// still equal to the baseline the level last saw (<see cref="LevelConfig.ProviderDefaults"/>)
        /// takes the indicator's current value, while a field the user changed is kept. A level
        /// saved before the baseline existed knows only the zone textures listed in
        /// <see cref="RetiredTextures.ZoneNoise"/> — anything else on it is treated as the user's.</para>
        /// </summary>
        internal static void HealSavedLevels(ChartSeries series, string codeUp, Indicators.IIndicatorEngine? engine)
        {
            var provider = engine?.GetProvider(codeUp);
            if (provider == null) return;

            foreach (var desc in provider.GetDefaultLevels(codeUp))
            {
                var lvl = series.Levels.FirstOrDefault(l => !l.IsUserDefined && l.Name == desc.Name);
                if (lvl == null) { series.Levels.Add(FromDescriptor(desc, desc.Value)); continue; }

                // No baseline (saved before 2026-10-17): only a texture KNOWN to have been a default
                // is the indicator's (RetiredTextures); everything else on the level is the user's.
                if (lvl.ProviderDefaults == null
                    && RetiredTextures.IsRetiredZoneNoise(codeUp, desc.Name, lvl.ZoneNoiseAmount, lvl.ZoneNoiseType))
                {
                    lvl.ZoneNoiseAmount = desc.ZoneNoiseAmount;
                    lvl.ZoneNoiseType   = desc.ZoneNoiseType;
                }
                var was = lvl.ProviderDefaults ?? new LevelDefaults();
                if (was.Value is double v && Math.Abs(lvl.Value - v) < 1e-9) lvl.Value = desc.Value;
                if (was.ColorHex is { } c && string.Equals(lvl.ColorHex, c, StringComparison.OrdinalIgnoreCase)) lvl.ColorHex = desc.ColorHex;
                if (was.Dash is { } d && lvl.DashStyle == d) lvl.DashStyle = desc.Dash;
                if (was.PlayEarcon is { } pe && lvl.PlayEarcon == pe) lvl.PlayEarcon = desc.PlayEarcon;
                if (was.EarconVolume is { } ev && Math.Abs(lvl.EarconVolume - ev) < 1e-6) lvl.EarconVolume = desc.EarconVolume;
                if (was.ZoneNoiseAmount is { } zn && Math.Abs(lvl.ZoneNoiseAmount - zn) < 1e-6) lvl.ZoneNoiseAmount = desc.ZoneNoiseAmount;
                if (was.ZoneNoiseType is { } zt && string.Equals(lvl.ZoneNoiseType, zt, StringComparison.OrdinalIgnoreCase)) lvl.ZoneNoiseType = desc.ZoneNoiseType;
                if (was.LabelsKnown && lvl.AboveLabel == was.AboveLabel) lvl.AboveLabel = desc.AboveLabel;
                if (was.LabelsKnown && lvl.BelowLabel == was.BelowLabel) lvl.BelowLabel = desc.BelowLabel;
                // A baseline from before levels declared a width (2026-10-31) was drawn 1 pixel wide.
                float? wasThick = was.Thickness ?? (lvl.ProviderDefaults != null ? 1f : null);
                if (wasThick is { } th && Math.Abs(lvl.Thickness - th) < 1e-6) lvl.Thickness = desc.Thickness;
                lvl.IsDrawn = desc.IsDrawn;
                lvl.Role = desc.Role;
                lvl.ValueParameter = desc.ValueParameter;
                lvl.ProviderDefaults = LevelDefaults.From(desc);
            }
            ParameterBinding.Apply(series.Config);
        }

        private void InjectDefaultLevels(ChartSeries series, string codeUp, Dictionary<string, double> parameters)
            => InjectDefaultLevels(series, codeUp, parameters, _indicatorEngine, _indicatorPrefs);

        private static void InjectDefaultLevels(ChartSeries series, string codeUp, Dictionary<string, double> parameters,
            Indicators.IIndicatorEngine indicatorEngine, IIndicatorPreferencesService indicatorPrefs)
        {
            var provider = indicatorEngine.GetProvider(codeUp);
            IReadOnlyList<LevelDescriptor> defaults =
                provider != null ? provider.GetDefaultLevels(codeUp) : System.Array.Empty<LevelDescriptor>();

            if (defaults.Count == 0) return;

            // Layer 1: provider defaults.
            foreach (var desc in defaults)
            {
                // Allow user-supplied parameters to override OB/OS thresholds.
                double finalValue = desc.Value;
                if (desc.Name == "Overbought" && parameters.TryGetValue("Overbought", out double ub)) finalValue = ub;
                if (desc.Name == "Oversold"   && parameters.TryGetValue("Oversold",   out double lb)) finalValue = lb;

                series.Levels.Add(FromDescriptor(desc, finalValue));
            }

            // Layer 3: apply saved level preferences (user overrides) on top of provider defaults.
            var savedLevelPrefs = indicatorPrefs.GetLevelPreferences(codeUp);
            foreach (var lp in savedLevelPrefs)
            {
                var target = series.Levels.FirstOrDefault(l => l.Name == lp.Name);
                if (target == null) continue;
                if (lp.Value.HasValue)           target.Value           = lp.Value.Value;
                if (lp.IsVisible.HasValue)        target.IsVisible       = lp.IsVisible.Value;
                if (lp.PlayEarcon.HasValue)       target.PlayEarcon      = lp.PlayEarcon.Value;
                if (lp.EarconVolume.HasValue)     target.EarconVolume    = lp.EarconVolume.Value;
                // A zone texture saved as the default it then was is not a choice (RetiredTextures).
                bool retiredZone = lp.ZoneNoiseAmount is { } zna
                    && RetiredTextures.IsRetiredZoneNoise(codeUp, lp.Name, zna, lp.ZoneNoiseType);
                if (lp.ZoneNoiseAmount.HasValue && !retiredZone) target.ZoneNoiseAmount = lp.ZoneNoiseAmount.Value;
                if (lp.ZoneNoiseType != null && !retiredZone)    target.ZoneNoiseType   = lp.ZoneNoiseType;
                if (lp.ColorHex != null)          target.ColorHex        = lp.ColorHex;
                if (lp.Thickness.HasValue)        target.Thickness       = lp.Thickness.Value;
                if (lp.DashStyle.HasValue)        target.DashStyle       = lp.DashStyle.Value;
                if (lp.CrossDirection.HasValue)   target.CrossDirection  = lp.CrossDirection.Value;
            }

            // A level that IS a parameter (Cipher B's four) shows the parameter, whatever a saved
            // level preference said; so does a band placed by one.
            ParameterBinding.Apply(series.Config);
        }

        /// <summary>
        /// Restores the provider's own levels, <b>keeping any the user placed by hand</b>.
        ///
        /// <para>
        /// "Reset to defaults" means restore what the indicator ships with. A level someone marked on
        /// the chart is not part of the indicator's configuration — it is their annotation, it may be
        /// the price they are watching, and wiping it as collateral damage of resetting an unrelated
        /// colour would be indefensible. Provider levels are keyed by name, so a user level cannot be
        /// re-injected as a duplicate either.
        /// </para>
        /// </summary>
        /// <summary>
        /// Reset to Defaults resets EVERYTHING the indicator has a setting for (Cody, 2026-10-23).
        ///
        /// <para>
        /// Until then it rebuilt the parts and levels and KEPT the parameters, so a Cipher B
        /// switched to its legacy money flow, or an RSI set to 7, stayed that way after a reset —
        /// "reset to defaults" reset the look and left the indicator itself as it was. The
        /// parameters now come from the metadata, exactly as the Add Indicator dialog seeds them
        /// (<see cref="DefaultParameterList"/>).
        /// </para>
        ///
        /// <para>
        /// What it keeps is not a setting of the indicator: the series' id and pane (where it is),
        /// the levels the user placed (their annotation, see
        /// <see cref="ResetLevelsToProviderDefaults"/>), a fixed-range or anchored profile's anchor
        /// (which bars it covers — a placement, captured when it was added, never typed), and the
        /// mute, hide and narrate switches, which keys toggle on the chart.
        /// </para>
        /// </summary>
        public void ResetToIndicatorDefaults(ChartSeries series, IndicatorMetadata meta)
        {
            var config = series.Config;
            _indicatorPrefs.ClearPreferences(meta.Code);

            var anchor = config.Parameters
                .Where(kv => kv.Key == ProfileAnchoring.AnchorStartParam || kv.Key == ProfileAnchoring.AnchorEndParam)
                .ToList();

            var fresh = _modelFactory.CreateSeriesFromMetadata(
                meta, config.FriendlyName, config.Pane ?? "", DefaultParameterList(meta),
                componentOverrides: null).Config;

            config.Parameters.Clear();
            foreach (var kv in fresh.Parameters) config.Parameters[kv.Key] = kv.Value;
            foreach (var kv in anchor) config.Parameters[kv.Key] = kv.Value;
            config.StringParameters.Clear();
            foreach (var kv in fresh.StringParameters) config.StringParameters[kv.Key] = kv.Value;

            config.Components.Clear();
            foreach (var c in fresh.Components) config.Components.Add(c);
            config.ExcludedComponents.Clear();
            foreach (var c in fresh.ExcludedComponents) config.ExcludedComponents.Add(c);
            config.CloudFills.Clear();
            foreach (var f in fresh.CloudFills) config.CloudFills.Add(f);
            config.ZoneBands.Clear();
            foreach (var b in fresh.ZoneBands) config.ZoneBands.Add(b);

            // The two series-wide settings Properties offers (Sonification's volume, General's
            // "announce across series").
            config.Volume = fresh.Volume;
            config.AnnounceAcrossSeries = fresh.AnnounceAcrossSeries;

            // Levels last: an indicator's default levels can read its parameters.
            ResetLevelsToProviderDefaults(series);

            _store.Dispatch(new UpdateSeriesAction(_store.State.ActiveSeries
                .Select(s => s.Id == series.Id ? series : s)
                .ToImmutableList()));
            // The name is computed from the parameters (IndicatorInstanceName), and they changed.
            RenameCohort(meta.Code, meta);
        }

        /// <summary>
        /// Every parameter <paramref name="meta"/> declares, at its default, formatted as the
        /// factory reads it — the list the Add Indicator dialog builds when nothing is edited.
        /// </summary>
        public static List<(string Name, string Value)> DefaultParameterList(IndicatorMetadata meta) =>
            meta.Parameters
                .Select(p => (p.Name, FormatParam(p.DefaultValue ?? (p.DataType == typeof(string) ? "" : (object)0.0))))
                .ToList();

        public string MoveSeriesToPane(string seriesId, string? pane = null)
        {
            var series = _store.State.ActiveSeries.FirstOrDefault(s => s.Id == seriesId);
            if (series == null) return "";

            string target = string.IsNullOrWhiteSpace(pane)
                ? FreshPaneName(series)
                : pane!;

            if (string.Equals(series.Config.Pane, target, StringComparison.Ordinal))
                return target;

            string oldPane = series.Config.Pane;
            var moved = series.Clone();
            moved.Config.Pane = target;
            moved.Config.PanePinned = true;

            var updated = _store.State.ActiveSeries
                .Select(s => s.Id == seriesId ? moved : s)
                .ToImmutableList();
            _store.Dispatch(new UpdateSeriesAction(updated));

            // A saved height for a pane no longer on the chart would resize the NEXT series
            // that lands there; the target starts at equal weight instead of inheriting one.
            var ratios = _store.State.PaneHeightRatios;
            if (ratios != null)
            {
                bool oldStillUsed = updated.Any(s => string.Equals(s.Pane, oldPane, StringComparison.Ordinal));
                var cleaned = ratios;
                if (!string.Equals(target, "Main", StringComparison.Ordinal))
                    cleaned = cleaned.Remove(target);
                if (!oldStillUsed && !string.Equals(oldPane, "Main", StringComparison.Ordinal))
                    cleaned = cleaned.Remove(oldPane);
                if (cleaned.Count != ratios.Count)
                    _store.Dispatch(new SetPaneHeightRatiosAction(cleaned));
            }

            _eventBus.Publish(new RedrawEvent());
            _eventBus.Publish(new IndicatorUpdatedEvent(seriesId));
            return target;
        }

        private string FreshPaneName(ChartSeries series)
        {
            string stem = string.IsNullOrWhiteSpace(series.IndicatorCode)
                ? series.Name
                : series.IndicatorCode;
            string baseName = PaneAssignmentService.OwnPaneKey(stem);
            string candidate = baseName;
            int n = 2;
            while (_store.State.ActiveSeries.Any(s =>
                       s.Id != series.Id && string.Equals(s.Pane, candidate, StringComparison.Ordinal))
                   || string.Equals(series.Pane, candidate, StringComparison.Ordinal))
                candidate = $"{baseName}_{n++}";
            return candidate;
        }

        public void ResetLevelsToProviderDefaults(ChartSeries series)
        {
            var codeUp = series.Config?.IndicatorCode?.ToUpperInvariant() ?? "";
            var userLevels = series.Levels.Where(l => l.IsUserDefined).Select(l => l.Clone()).ToList();

            series.Levels.Clear();
            InjectDefaultLevels(series, codeUp, series.Config?.Parameters ?? new());

            foreach (var l in userLevels)
                if (!series.Levels.Any(x => string.Equals(x.Name, l.Name, StringComparison.OrdinalIgnoreCase)))
                    series.Levels.Add(l);
        }

        public void AddCustomIndicator(ICustomIndicator indicator, WorkspaceState state)
        {
            // Register in the runtime lookup table so IndicatorEngine.CalculateAsync
            // can route to indicator.Calculate() instead of IIndicatorService.
            _customRegistry.Register(indicator);

            RegisterSeries(
                indicator.Id,
                indicator.DisplayName,
                indicator.ComponentNames.ToList(),
                indicator.DefaultParameters);
        }
    }
}
