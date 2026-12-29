using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Enums;

namespace AccessibleTrader.Core.Models
{
    /// <summary>
    /// Serializable configuration for a single chart tab within a workspace profile.
    /// Contains only static configuration — computed data arrays are never persisted.
    /// </summary>
    public class TabConfiguration
    {
        public string Market { get; set; } = "";
        public string Provider { get; set; } = "";
        public string Symbol { get; set; } = "";
        public string Timeframe { get; set; } = "";
        public int ViewportStartIndex { get; set; }
        public int ViewportLength { get; set; }
        public bool IsHeikinAshi { get; set; }
        /// <summary>How the price bars are drawn: Candles (0 and the default for every file
        /// saved before this field existed), Line or Area.</summary>
        public PriceChartStyle ChartStyle { get; set; } = PriceChartStyle.Candles;
        /// <summary>What the price axis measures: Regular (0 and the default for every file
        /// saved before this field existed), Percent or Indexed to 100. Logarithmic is still
        /// <see cref="IsLogScale"/>.</summary>
        public PriceScaleMode ScaleMode { get; set; } = PriceScaleMode.Regular;
        public bool IsLogScale { get; set; }
        /// <summary>The price pane drawn upside down (the <c>I</c> key). False, upright, for
        /// every file saved before this field existed.</summary>
        public bool IsPriceInverted { get; set; }
        /// <summary>The tab's Renko box settings. Defaults (ATR 14) for every file saved before
        /// this field existed.</summary>
        public RenkoSettings Renko { get; set; } = new();
        /// <summary>The box the tab's bricks were actually drawn at, saved so a restore redraws
        /// the same bricks instead of resolving a new ATR box. Zero for an old file or when the
        /// choice is made before the first data arrives; the first load then resolves it.</summary>
        public double BrickBoxSize { get; set; }
        public List<SeriesConfig> Series { get; set; } = new();
        public Dictionary<string, float> PaneHeightRatios { get; set; } = new();

        /// <summary>
        /// The date of the first bar the tab held when it was saved, so it reopens with the
        /// history it had rather than a fresh chart's 200 bars (Cody, 2026-10-22). A DATE and
        /// not a bar count: the count grows with every live bar, which would rewrite the
        /// autosave each bar, while the first bar only moves when older history is loaded.
        /// Null in workspaces saved before this existed, and for a tab with no data; those
        /// open with 200 bars, or back to their earliest drawing.
        /// </summary>
        public DateTime? EarliestBarDate { get; set; }

        /// <summary>
        /// The share this tab sends to, when its owner shares it (docs/SHARED_CHARTS_DESIGN.md):
        /// the link belongs to the tab, so a reload brings it back on the same tab. Null for
        /// every other tab. Never crosses: <see cref="Services.Sharing.LinkedTabForm"/> drops it.
        /// </summary>
        public string? SharedChartId { get; set; }
    }

    /// <summary>
    /// One active strategy captured at save time. WORKSPACE-level (not per-tab)
    /// because the engine is global with per-symbol bindings — a strategy bound
    /// to "BTC/USD" restores against whichever tab shows that symbol, exactly
    /// how the engine routes it live. Only library-backed strategies (SpecId set)
    /// can be persisted; ad-hoc compiled scripts are session-only.
    /// </summary>
    public class SavedActiveStrategy
    {
        public string SpecId { get; set; } = "";
        public string? Symbol { get; set; }
        // The chart it runs on (ActiveStrategy.Chart). All three null in a save from before
        // 2026-11-05, which restores bound by Symbol alone.
        public string? ChartProvider { get; set; }
        public string? ChartSymbol { get; set; }
        public string? ChartTimeframe { get; set; }
        public string? ChartMarket { get; set; }
        public string ExecutionMode { get; set; } = "Suggestion";
        public bool IsPaused { get; set; }
    }

    /// <summary>
    /// Named workspace profile that captures the full restorable state of the application,
    /// including all open tabs and their configurations.
    /// </summary>
    public class WorkspaceConfiguration
    {
        public TerminalMode Mode { get; set; } = TerminalMode.Trading;
        public MarketType SelectedMarketType { get; set; } = MarketType.Crypto;
        /// <summary>Index of the tab that was active when the workspace was saved.</summary>
        public int ActiveTabIndex { get; set; }
        /// <summary>
        /// All tabs in the workspace. Each tab stores its own chart identity,
        /// series configurations, viewport state, and display toggles.
        /// </summary>
        public List<TabConfiguration> Tabs { get; set; } = new();

        /// <summary>Active strategies at save time (workspace-level; see
        /// <see cref="SavedActiveStrategy"/> for why not per-tab). Restored by
        /// WorkspaceInitializer after tabs are rebuilt.</summary>
        public List<SavedActiveStrategy> ActiveStrategies { get; set; } = new();

        // ── Legacy flat fields (kept for backward compatibility with old default.json) ──
        public string Symbol { get; set; } = "";
        public string Timeframe { get; set; } = "1h";
        public string Market { get; set; } = "Spot";
        public string Provider { get; set; } = "Bitstamp";
        public int ViewportStartIndex { get; set; }
        public int ViewportLength { get; set; }
        /// <summary>
        /// Persisted series configurations (layout, colors, levels, parameters).
        /// SeriesConfig is used here instead of ChartSeries so that computed data
        /// arrays (SeriesDataBuffer) are never written to disk.
        /// </summary>
        public List<SeriesConfig> Series { get; set; } = new();
        /// <summary>
        /// Per-pane height ratios saved from the last session.
        /// Key = pane name; value = fraction of totalPaneHeight (0.05–0.60).
        /// Absent key means auto-layout for that pane.
        /// </summary>
        public Dictionary<string, float> PaneHeightRatios { get; set; } = new();

        /// <summary>
        /// Returns true if this config uses the new multi-tab format (Tabs list populated).
        /// False means it's a legacy single-tab config using the flat fields.
        /// </summary>
        public bool IsMultiTab => Tabs?.Count > 0;
    }
}
