using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AccessibleTrader.Sdk.Models
{
    /// <summary>
    /// Holds user-controlled configuration for a series.
    /// This is the Single Source of Truth for visual/audio preferences.
    /// </summary>
    public partial class SeriesConfig : ObservableObject
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string Name { get; set; } = "";
        [ObservableProperty] private string _friendlyName = "";
        public string IndicatorCode { get; set; } = "";
        public string Pane { get; set; } = "Main";

        /// <summary>
        /// True when the user moved this series to a pane by hand. The provider's own
        /// <c>DefaultPane</c> is re-derived on every workspace load for indicators (see
        /// <c>WorkspaceInitializer.MigrateSeriesConfig</c>); this flag is what keeps a deliberate
        /// "Move to a new pane" from being silently undone by the next load.
        /// </summary>
        public bool PanePinned { get; set; }

        public Dictionary<string, double> Parameters { get; set; } = new();

        /// <summary>
        /// Parameter values that are not numbers. Providers declare these with
        /// <c>DataType = typeof(string)</c> — a comparison symbol, an MA type, a pivot
        /// period, a threshold mode — and receive them through the same
        /// <c>Dictionary&lt;string, object&gt;</c> that carries <see cref="Parameters"/>.
        ///
        /// <para>
        /// Kept as a second dictionary rather than widening <see cref="Parameters"/> to
        /// <c>object</c>: the numeric dictionary is read by name in a few hundred places and
        /// persisted in every saved workspace, and boxing all of it to move four indicators
        /// forward is the wrong trade. Before this existed, <c>IndicatorModelFactory</c> ran
        /// every value through <c>double.TryParse</c> and dropped whatever failed on the
        /// floor with no error — so <c>COMPARE</c> and <c>COMPARE_RATIO</c> rendered blank
        /// forever, Cipher B's Percentile threshold mode and its four feeding parameters were
        /// unreachable, MA Cloud's MA-type selector did nothing, and Pivot Levels ignored its
        /// period. What the UI offered, the provider could never receive.
        /// </para>
        /// </summary>
        public Dictionary<string, string> StringParameters { get; set; } = new();

        [ObservableProperty] private bool _isMuted;
        [ObservableProperty] private float _volume = 1.0f;
        [ObservableProperty] private bool _isVisible = true;
        [ObservableProperty] private bool _isAutoNarrated;
        [ObservableProperty] private bool _speakHeaderFirst = true;
        [ObservableProperty] private bool _includeTimestamp = false;

        /// <summary>
        /// Whether this series' marker signals are spoken while focus is on a DIFFERENT series.
        ///
        /// <para>
        /// The distinction the setting exists for: some indicators produce points of interest that
        /// are worth knowing about wherever you are on the chart — a support zone, a break of
        /// structure, a Cipher B divergence — while others produce output that only means something
        /// inside their own context. Reading the latter while the user is navigating an unrelated
        /// oscillator is noise, and noise is what makes people switch narration off entirely.
        /// </para>
        ///
        /// <para>
        /// Default true, because the common case is a sparse marker that a trader would want called
        /// out anywhere. Turn it off for a busy indicator whose signals are only meaningful when you
        /// are reading that indicator. Either way the series always speaks its own signals when it
        /// IS the focused one — this governs the cross-series case only.
        /// </para>
        /// </summary>
        [ObservableProperty] private bool _announceAcrossSeries = true;

        public ObservableCollection<ComponentConfig> Components { get; set; } = new();

        /// <summary>
        /// The parts of this indicator the user has left out (Properties → Parts → Include), or
        /// that the indicator leaves out until included (<c>DefaultIsEnabled = false</c>). Kept
        /// here, not in <see cref="Components"/>, so nothing that draws, sounds, speaks, narrates or
        /// navigates ever meets them — as if the indicator had no such part (Cody, 2026-10-23: "those
        /// components just won't be added"). Saved with the chart, settings intact, so including one
        /// again brings it back as it was. Their values are still computed: alerts and strategies
        /// read results by name.
        /// </summary>
        public ObservableCollection<ComponentConfig> ExcludedComponents { get; set; } = new();

        /// <summary>
        /// The main price series' candle parts (upper wick, body, lower wick), kept here while the
        /// chart type draws that series as something else: one close line on Line and Area, one
        /// brick part on Renko. <see cref="Components"/> then holds that one part, so everything
        /// that draws, sounds, speaks or navigates meets what is on screen and nothing else.
        /// Choosing Candles or Heikin Ashi puts these back with their settings intact. Empty on
        /// every other series, and on the price series while it is candles. A saved workspace
        /// stores the candle shape (<c>PriceSeriesShape.Canonical</c>), so this is normally empty
        /// on disk too. Cody, 2026-11-19: "if a line is drawn then the candles series should be
        /// replaced with a line series and same for the bricks".
        /// </summary>
        public ObservableCollection<ComponentConfig> CandleParts { get; set; } = new();

        /// <summary>True when <paramref name="componentName"/> is one of <see cref="ExcludedComponents"/>.</summary>
        public bool IsExcluded(string componentName)
        {
            foreach (var c in ExcludedComponents)
                if (string.Equals(c.Name, componentName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        public ObservableCollection<LevelConfig> Levels { get; set; } = new();
        /// <summary>Cloud fills between pairs of components. Visual-only — not navigable or audible.</summary>
        public List<CloudFillConfig> CloudFills { get; set; } = new();
        /// <summary>Horizontal zone bands centred on a carry-forward level value. Visual-only — not navigable or audible.</summary>
        public List<ZoneBandConfig> ZoneBands { get; set; } = new();

        // ── Per-series pane range bounds ─────────────────────────────────────────
        /// <summary>
        /// Lower bound for this series's pane axis. Two sources: an analytics load writes
        /// <c>SymbolRenderHints.RangeMin</c> onto the price series (and on the Main pane the
        /// calculator treats the pair as hard bounds, so FNG shows 0–100 even when the data is
        /// 10–90); the model factory copies <c>IndicatorMetadata.RangeMin</c> onto every indicator
        /// series that declares its natural bounds (RSI 0–100), and on an indicator pane the
        /// calculator makes the axis cover AT LEAST the pair, with no buffer, so a value always
        /// sits — and sounds — at the same place whatever the zoom. Null = data-driven auto-fit.
        /// </summary>
        public double? RangeMin { get; set; }

        /// <summary>
        /// Hard upper bound for this series's pane auto-scale. See <see cref="RangeMin"/>.
        /// </summary>
        public double? RangeMax { get; set; }

        /// <summary>
        /// For drawing series (trendlines, channels, fibs, labels): the anchor
        /// data. Runtime lives on <c>ChartSeries.Drawing</c>; this copy exists so
        /// workspace saves round-trip drawings — synced in at capture time and
        /// rehydrated onto the series on restore, after which the indicator
        /// orchestrator recomputes the component arrays against loaded data.
        /// </summary>
        public DrawingData? Drawing { get; set; }

        public SeriesConfig Clone()
        {
            var c = new SeriesConfig
            {
                Id = Id, Name = Name, FriendlyName = FriendlyName, IndicatorCode = IndicatorCode,
                Pane = Pane, PanePinned = PanePinned,
                IsMuted = IsMuted, Volume = Volume, IsVisible = IsVisible,
                IsAutoNarrated = IsAutoNarrated,
                SpeakHeaderFirst = SpeakHeaderFirst, IncludeTimestamp = IncludeTimestamp,
                AnnounceAcrossSeries = AnnounceAcrossSeries,
                RangeMin = RangeMin, RangeMax = RangeMax,
                Drawing = Drawing
            };
            foreach (var comp in Components) c.Components.Add(comp.Clone());
            foreach (var comp in ExcludedComponents) c.ExcludedComponents.Add(comp.Clone());
            foreach (var comp in CandleParts) c.CandleParts.Add(comp.Clone());
            foreach (var level in Levels) c.Levels.Add(level.Clone());
            foreach (var fill in CloudFills) c.CloudFills.Add(fill.Clone());
            foreach (var band in ZoneBands) c.ZoneBands.Add(band.Clone());
            foreach (var p in Parameters) c.Parameters[p.Key] = p.Value;
            // The string half of the parameter set — a comparison symbol, an MA type, a pivot
            // period, a threshold mode. It was missing here, and this clone is what
            // ChartSeries.Clone() calls, so undoing a chart edit with Ctrl+Z reset those four
            // indicators' string parameters to their metadata defaults. Found by
            // CloneCompletenessTests rather than by a user, which is the point of that test.
            foreach (var p in StringParameters) c.StringParameters[p.Key] = p.Value;
            return c;
        }    }

    /// <summary>
    /// Holds calculator-generated data for a series.
    /// Decoupled from configuration to prevent UI-state clobbering during async updates.
    /// </summary>
    public class SeriesDataBuffer
    {
        public string SeriesId { get; init; } = "";

        /// <summary>
        /// The date of the bar these arrays start at — index 0 — or <c>null</c> when the buffer
        /// was built somewhere that does not know (an empty buffer from
        /// <c>SeriesManagementService</c>, a restored workspace, the backtester).
        ///
        /// <para>
        /// It exists because array LENGTHS cannot tell an append from a prepend. Three values
        /// against six bars is the same arithmetic whether the three new bars arrived at the end
        /// (a live tick, where the old values are still on their own bars) or at the front (a
        /// scrollback fetch, where every old value has moved right by three). The incremental
        /// update path grew the array with <c>Array.Copy</c> either way, so a scrollback left the
        /// previous history's values smeared onto the wrong bars, NaN across the middle, and one
        /// fresh value at the right edge — which is what a user sees as "only the latest bar on
        /// the indicators is populated".
        /// </para>
        /// </summary>
        public DateTime? FirstBarDate { get; set; }

        /// <summary>Runtime only: the script stopped and must not be retried until a new Calculate.</summary>
        [JsonIgnore] public bool ScriptStopped { get; set; }
        [JsonIgnore] public string? ScriptStopReason { get; set; }
        [JsonIgnore] public int ScriptStopBarIndex { get; set; } = -1;
        /// <summary>Runtime only: the series' script is not loaded at all, so it has no value on
        /// any bar. Set together with <see cref="ScriptStopped"/>, which keeps it out of narration.</summary>
        [JsonIgnore] public bool ScriptNotRunning { get; set; }

        // Component data arrays (parallel to SeriesConfig.Components)
        public Dictionary<string, double[]> ComponentData { get; set; } = new();
        
        // Specialized distribution data
        public List<ProfileBin> ProfileBins { get; set; } = new();
        public List<List<ProfileBin>> HeatmapData { get; set; } = new();

        public SeriesDataBuffer Clone()
        {
            return new SeriesDataBuffer
            {
                SeriesId = SeriesId,
                FirstBarDate = FirstBarDate,
                ScriptStopped = ScriptStopped,
                ScriptStopReason = ScriptStopReason,
                ScriptStopBarIndex = ScriptStopBarIndex,
                ScriptNotRunning = ScriptNotRunning,
                ComponentData = ComponentData.ToDictionary(k => k.Key, v => (double[])v.Value.Clone()),
                ProfileBins = ProfileBins.ToList(),
                HeatmapData = HeatmapData.Select(l => l.ToList()).ToList()
            };
        }
    }
}
