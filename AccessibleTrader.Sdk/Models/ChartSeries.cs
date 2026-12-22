using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AccessibleTrader.Sdk.Models
{
    /// <summary>
    /// Where a marker component is drawn vertically.
    ///
    /// <para>
    /// Markers that mean "something happened at this bar" should anchor to the BAR, not to an
    /// absolute price the indicator computed. Indicators run on RAW OHLCV while the main pane may
    /// be drawing Heikin-Ashi candles, whose highs and lows differ — so a price-anchored marker
    /// drifts away from the candle it is describing the moment the user switches chart type. It
    /// also disagrees with the speech and sonification layers, which already follow the transform.
    /// </para>
    /// </summary>
    public enum MarkerAnchor
    {
        /// <summary>Draw at the component's own value, mapped through the price axis. The default,
        /// and correct for anything whose value IS a price (levels, moving averages).</summary>
        Value,
        /// <summary>Draw just under the displayed bar's low. For bullish / support markers.</summary>
        BelowBar,
        /// <summary>Draw just above the displayed bar's high. For bearish / resistance markers.</summary>
        AboveBar,
        /// <summary>Draw at the top of the pane (Pine location.top).</summary>
        TopOfPane,
        /// <summary>Draw at the bottom of the pane (Pine location.bottom).</summary>
        BottomOfPane
    }

    /// <summary>
    /// Specifies how a component is visually rendered on the chart.
    /// </summary>
    /// <summary>
    /// How a component is drawn.
    ///
    /// <para>
    /// <b>THIS ENUM IS APPEND-ONLY.</b> Saved workspaces store the ORDINAL, not the name — a
    /// <c>__last-session__</c> file on this machine carries <c>"DisplayType": 21</c> for a Square
    /// and <c>22</c> for a Cross. Removing a member from the middle renumbers every member after
    /// it, so a chart saved yesterday comes back with its markers silently turned into other
    /// markers. Add at the end; deprecate in place; never delete.
    /// </para>
    ///
    /// <para>
    /// <b>Area, Gradient and ZeroArea have no declarer.</b> Not one provider in the tree sets any
    /// of the three (checked 2026-09-12). <c>ZeroArea</c> was written for Cipher B's Money Flow
    /// Wave, which is declared as a <c>Histogram</c> now — the comment above that declaration
    /// still describes the filled wave the type used to draw. A filled component is asked for with
    /// <see cref="ComponentConfig.IsAreaFill"/> on a Line or Oscillator instead; these three stay
    /// for the reason above and because an old workspace may carry one.
    /// </para>
    /// </summary>
    public enum ComponentDisplayType
    {
        Line,
        Bar,
        Histogram,
        Oscillator,
        Wick,
        Candle,
        Area,
        Level,
        Profile,
        Heatmap,
        Distribution,
        /// <summary>Small filled dot/circle at each bar's value Y position. Size driven by Thickness.</summary>
        Dot,
        /// <summary>Up or down triangle arrow anchored at value Y. Direction: positive = up, negative = down.</summary>
        Arrow,
        /// <summary>Stepped line: horizontal segment at current value, then vertical drop to next value.</summary>
        StepLine,
        /// <summary>Filled region between two named components in the same series (cloud/ribbon).
        /// Set UpperComponentName and LowerComponentName on this ComponentConfig.</summary>
        Cloud,
        /// <summary>Line with a gradient fill from the line down to the pane bottom (area chart style).</summary>
        Gradient,
        /// <summary>Small filled dot/circle rendered at the zero-line Y position, colored by value sign
        /// (green = value &gt;= 0, red = value &lt; 0). Used for Money Flow in Cipher B.</summary>
        ZeroDot,
        /// <summary>Continuous wave line with zero-crossing area fill: green fill above zero, red below.
        /// Used for Money Flow Wave in Cipher B — visually distinct from bars and single-color areas.</summary>
        ZeroArea,
        /// <summary>Upward-pointing triangle anchored at value Y. Fixed direction — independent of value sign.
        /// Use for bullish continuation signals where the indicator pre-determines direction.</summary>
        TriangleUp,
        /// <summary>Downward-pointing triangle anchored at value Y. Fixed direction — independent of value sign.
        /// Use for bearish continuation signals where the indicator pre-determines direction.</summary>
        TriangleDown,
        /// <summary>Rotated 45° square (diamond shape) at value Y. Visually distinct from Dot; ideal for divergence markers.</summary>
        Diamond,
        /// <summary>Axis-aligned filled square at value Y. Useful for POC/profile markers and discrete event flags.</summary>
        Square,
        /// <summary>X-shaped cross marker at value Y. Useful for invalidation signals or point-of-interest flags.</summary>
        Cross,
        /// <summary>
        /// Small filled dot at the component's Y value, color-graded by a companion "_color" data array.
        /// The main component array holds the Y position (e.g. close price). A second array named
        /// ComponentName + "_color" holds the raw oscillator value used to interpolate the dot color
        /// along a teal (negative) → gray (zero) → red (positive) gradient.
        /// Used for the WT Momentum ribbon on Cipher A — continuous color heat-map on every candle.
        /// </summary>
        GradientDot,
        /// <summary>
        /// Sentinel type for per-bar candle color overrides. The component data array holds a phase
        /// index (0–10) for each bar. The renderer maps this index to a sentiment phase color and
        /// uses it to paint the candle body, suppressing the default bullish/bearish coloring and
        /// hiding wicks. When no active series carries a CandleColor component, candles render
        /// normally. Adding or removing the indicator instantly reverts candle appearance.
        /// Only meaningful when hosted on a series with DefaultPane = "Main".
        /// </summary>
        CandleColor,
        /// <summary>
        /// The value printed as TEXT at each bar — a number on the candle, the way Market Cipher
        /// DBSI prints its bull and bear scores. Added 2026-10-17 at ordinal 25; later shape
        /// values are appended after it because the ordinal is what a saved workspace stores
        /// (this enum is append-only).
        ///
        /// <para>Where: <see cref="MarkerAnchor.AboveBar"/> centres the text above the drawn bar's
        /// high, <see cref="MarkerAnchor.BelowBar"/> below its low (both a few pixels clear, on the
        /// candle as drawn — Heikin-Ashi when the chart is); <see cref="MarkerAnchor.Value"/> centres
        /// it on the value through the pane's axis. A bar-anchored label's value is not a position,
        /// so it never stretches the axis. <see cref="ComponentConfig.MarkerText"/> appends a
        /// visual-only suffix directly after the number (for example, <c>49D</c>).</para>
        ///
        /// <para>Colour: <see cref="ComponentConfig.ColorHex"/>, made legible on the theme (4.5:1
        /// on a backing plate). With <see cref="ComponentConfig.ColorAboveComponent"/> naming a
        /// sibling, the NEWEST bar's label is drawn in <see cref="ComponentConfig.ColorHexSecondary"/>
        /// when this value is above the sibling's there — DBSI's yellow for the side winning the
        /// candle that is still forming. Every other bar keeps the primary colour.</para>
        ///
        /// <para>How many: every bar, unless the series has a parameter named
        /// <c>labelBars</c> greater than zero, in which case only the newest that many bars of the
        /// series (TradingView's label limit, which is why DBSI labels 25). Labels are left out
        /// altogether when a bar's slot is too narrow for the widest one at the smallest legible
        /// size — numbers printed over each other read as neither.</para>
        ///
        /// <para>It has a reading (the status line and Alt+Shift+D print and say the number; the
        /// optional suffix is not spoken); it is not a marker, so the narrator does not announce it
        /// on every bar.</para>
        /// </summary>
        ValueLabel,
        /// <summary>Rounded filled square with a white check mark; used for confirmed events.</summary>
        CheckBox,
        /// <summary>Rounded filled square with white circular arrows; used for pending events.</summary>
        RefreshBox,
        /// <summary>Upward triangle with a lettered ring one marker-height beyond it.</summary>
        TriangleUpRing,
        /// <summary>
        /// A stretch of bars: a timing window, a session, any span that opens and closes.
        ///
        /// <para>
        /// Never drawn as a line and never on the value axis: its value is what is SAID on a bar
        /// (a cycle's day count, say), not a position. It is open on a bar where its
        /// <see cref="ComponentCompanions.Tint"/> companion is at or above the tint midline, or,
        /// with no such companion, wherever its value is not NaN. The open bars are shaded by
        /// default (<see cref="BackgroundTint.ThisPane"/> unless the provider declares otherwise;
        /// the user's choice in Properties → Appearance wins), and Ctrl+Left/Right stops where it
        /// opens and closes (or at its <see cref="ComponentCompanions.Stops"/>). Spoken as
        /// "window". It may carry a picture of its own, a <see cref="ComponentCompanions.Path"/>
        /// (Cipher C's cycle arc). Cody, 2026-10-22: "if a component type is window then windows
        /// usually have a shading right?"
        /// </para>
        /// </summary>
        Window,
        /// <summary>
        /// A Renko brick: the main price series' one part on a brick chart, in place of the
        /// candle's body and wicks (a brick has no wicks; every brick is one box tall). Drawn as
        /// the bricks, heard as a short knock pitched by direction (up high, down low), spoken
        /// as "brick". Appended, never inserted: a saved workspace stores the number.
        /// Cody, 2026-11-19: "shouldn't there be a component/sonification type for these bricks?"
        /// </summary>
        Brick,
        /// <summary>Pine bgcolor(): a full-height column in the script's pane on each bar the
        /// script colours, painted behind the data from the component's _argb companion.</summary>
        BackgroundColor,
        /// <summary>Pine barcolor(): a colour painted over the price candles on each bar whose
        /// _argb companion is not NaN.</summary>
        BarColor,
        /// <summary>Pine plotbar(): an open-high-low-close bar in the script's pane from the
        /// component's value (close) and _open, _high, _low companions.</summary>
        OhlcBar,
    }
    
    /// <summary>
    /// Specifies the dash pattern for a component's visual line.
    /// </summary>
    public enum DashStyle { Solid, Dash, Dot, DashDot }
    
    /// <summary>
    /// Defines the semantic meaning of the component within the context of an indicator or price action.
    /// </summary>
    public enum ComponentRole { None, PriceAction, Body, Wick, Median, UpperBand, LowerBand, Level, Signal, Histogram, Volume, Boundary }
    
    /// <summary>
    /// Determines how the amplitude (volume/intensity) of a sonified component is mapped to its data values.
    /// </summary>
    public enum AmplitudeMapping { None, Absolute, DeltaFromPrice, Size, ReferenceDeviation }
    
    /// <summary>
    /// Determines how the pitch (frequency) of a sonified component is mapped to its data values.
    ///
    /// <para>
    /// <c>Price</c> maps the component's absolute price position within the viewport to pitch
    /// (200–1000 Hz). <c>PriceDirection</c> ignores the component's base frequency entirely and
    /// substitutes the Bullish/Bearish pair — see the caution in <c>SonificationProfileProvider</c>.
    /// </para>
    /// </summary>
    public enum PitchMapping { None, Value, Direction, PriceDirection, Price }
    
    /// <summary>
    /// Determines the source logic used to select the component's color.
    /// </summary>
    public enum ColorSource { Value, PriceAction }

    /// <summary>
    /// Represents the different types of chart drawings available.
    /// </summary>
    public enum DrawingType
    {
        None,
        HorizontalLine,
        VerticalLine,
        TrendLine,
        Channel,
        FibRetracement,
        FibExtension,
        Rectangle,
        TextLabel,
        GannFan,
        RiskReward,
        AnchoredVwap,
        MeasureTool,
        GannBox,
        AndrewsPitchfork,
        AngleFib,
        // 2026-11-01 (Cody: "incorporate the additional drawing pattern recognition tools").
        // Appended, never inserted: a saved workspace stores the number.
        FibTimeZone,
        AbcdPattern,
        XabcdPattern,
        HeadAndShoulders,
        TrianglePattern,
        ElliottImpulse
    }

    /// <summary>
    /// Represents a full data series on the chart.
    /// BRIDGING CLASS: Connects user configuration (SeriesConfig) with calculator data (SeriesDataBuffer).
    /// </summary>
    public partial class ChartSeries : ObservableObject
    {
        // ── Config (SSOT for UI) ───────────────────────────────────────────
        public string Id => Config.Id;
        public string Name => Config.Name;
        public string FriendlyName => Config.FriendlyName;
        public string IndicatorCode => Config.IndicatorCode;
        public string Pane => Config.Pane;
        public Dictionary<string, double> Parameters => Config.Parameters;
        /// <summary>Non-numeric parameter values. See <see cref="SeriesConfig.StringParameters"/>.</summary>
        public Dictionary<string, string> StringParameters => Config.StringParameters;

        /// <summary>
        /// The parameter map handed to <c>IIndicatorProvider.Calculate</c>: the numeric and
        /// string dictionaries merged into the single object-keyed dictionary the provider
        /// contract has always expected. Callers stamp their own hidden <c>__</c>-prefixed
        /// hints (<c>__symbol</c>, <c>__provider</c>, <c>__timeframe</c>) onto the result.
        ///
        /// <para>
        /// Every call path that computes an indicator must build its map through here.
        /// Four sites used to spell out <c>Parameters.ToDictionary(k =&gt; k.Key, v =&gt;
        /// (object)v.Value)</c> by hand, and a string parameter added to only three of them
        /// is the same silent-drop bug in a new place.
        /// </para>
        /// </summary>
        public Dictionary<string, object> BuildParameterMap()
        {
            var map = new Dictionary<string, object>(Parameters.Count + StringParameters.Count);
            foreach (var kv in Parameters) map[kv.Key] = kv.Value;
            foreach (var kv in StringParameters) map[kv.Key] = kv.Value;
            return map;
        }


        public bool IsMuted { get => Config.IsMuted; set => Config.IsMuted = value; }
        public float Volume { get => Config.Volume; set => Config.Volume = value; }
        public bool IsVisible { get => Config.IsVisible; set => Config.IsVisible = value; }
        public bool IsAutoNarrated { get => Config.IsAutoNarrated; set => Config.IsAutoNarrated = value; }

        /// <summary>
        /// Whether this series' marker signals are spoken while focus is on a different series.
        /// See <see cref="SeriesConfig.AnnounceAcrossSeries"/> for what the distinction is for.
        /// </summary>
        public bool AnnounceAcrossSeries { get => Config.AnnounceAcrossSeries; set => Config.AnnounceAcrossSeries = value; }
        
        public ObservableCollection<ComponentConfig> Components => Config.Components;
        public ObservableCollection<LevelConfig> Levels => Config.Levels;
        public System.Collections.Generic.List<CloudFillConfig> CloudFills => Config.CloudFills;
        public System.Collections.Generic.List<ZoneBandConfig> ZoneBands => Config.ZoneBands;

        // ── Data (SSOT for Orchestrators) ──────────────────────────────────
        [JsonIgnore] public List<ProfileBin> ProfileBins { get => Data.ProfileBins; set => Data.ProfileBins = value; }
        [JsonIgnore] public List<List<ProfileBin>> HeatmapData { get => Data.HeatmapData; set => Data.HeatmapData = value; }

        public SeriesConfig Config { get; init; }
        public SeriesDataBuffer Data { get; init; }

        // ── Logic ──────────────────────────────────────────────────────────
        public bool IsDrawing => Drawing != null && Drawing.Type != DrawingType.None;
        public bool IsScriptStopped => Data.ScriptStopped;
        public string? ScriptStopReason => Data.ScriptStopReason;
        public int ScriptStopBarIndex => Data.ScriptStopBarIndex;
        public bool IsScriptNotRunning => Data.ScriptNotRunning;
        [ObservableProperty] private DrawingData? _drawing;
        [ObservableProperty] private bool _isProfile;
        [ObservableProperty] private int _focusedBinIndex = -1;
        public bool RequiresFullRecalcOnTick { get; set; } = false;

        public ChartSeries(SeriesConfig config, SeriesDataBuffer data)
        {
            Config = config;
            Data = data;
        }

        public ChartSeries() 
        {
            Config = new SeriesConfig();
            Data = new SeriesDataBuffer { SeriesId = Config.Id };
        }

        public ChartSeries Clone()
        {
            return new ChartSeries(Config.Clone(), Data.Clone())
            {
                Drawing = Drawing?.Clone(),
                IsProfile = IsProfile,
                FocusedBinIndex = FocusedBinIndex,
                RequiresFullRecalcOnTick = RequiresFullRecalcOnTick
            };
        }

        /// <summary>
        /// Creates a new series instance using the CURRENT configuration but NEW data.
        /// This is the primary method for Orchestrators to update results without clobbering UI state.
        ///
        /// EVERY non-Config field must be carried across. This method runs on the very first
        /// calculation of a series (UpdateSeriesDataAction → SeriesReducer), so anything dropped
        /// here is dropped permanently — the store never sees the factory-built instance again.
        /// <see cref="RequiresFullRecalcOnTick"/> used to be omitted, which silently downgraded
        /// the pivot-based indicators (Market Structure, Value Deviation) to the scalar
        /// incremental path forever: their historical bars kept whatever was computed the first
        /// time, so a symbol change left the PREVIOUS asset's swings on the chart until the user
        /// removed and re-added the indicator.
        /// </summary>
        public ChartSeries WithData(SeriesDataBuffer newData)
        {
            return new ChartSeries(Config, newData)
            {
                Drawing = Drawing,
                IsProfile = IsProfile,
                FocusedBinIndex = FocusedBinIndex,
                RequiresFullRecalcOnTick = RequiresFullRecalcOnTick
            };
        }

        /// <summary>
        /// Safely retrieves data for a specific component.
        /// </summary>
        public double[] GetComponentData(string componentName)
        {
            if (Data.ComponentData.TryGetValue(componentName, out var arr)) return arr;
            return Array.Empty<double>();
        }
    }

    /// <summary>
    /// Holds the data required to render a user-defined chart drawing.
    /// </summary>
    public partial class DrawingData : ObservableObject
    {
        [ObservableProperty] private DrawingType _type;
        [ObservableProperty] private DateTime? _anchorDate1;
        [ObservableProperty] private double? _anchorPrice1;
        [ObservableProperty] private DateTime? _anchorDate2;
        [ObservableProperty] private double? _anchorPrice2;
        [ObservableProperty] private DateTime? _anchorDate3;
        [ObservableProperty] private double? _anchorPrice3;
        // Slots 4 to 6 are for the pattern tools: an ABCD has four points, an XABCD and a head
        // and shoulders five, an Elliott impulse six (0 to 5). Nothing older reads them.
        [ObservableProperty] private DateTime? _anchorDate4;
        [ObservableProperty] private double? _anchorPrice4;
        [ObservableProperty] private DateTime? _anchorDate5;
        [ObservableProperty] private double? _anchorPrice5;
        [ObservableProperty] private DateTime? _anchorDate6;
        [ObservableProperty] private double? _anchorPrice6;
        [ObservableProperty] private string _text = string.Empty;
        [ObservableProperty] private double _channelWidth;
        [ObservableProperty] private bool _isLocked;
        [ObservableProperty] private bool _extendLeft;
        [ObservableProperty] private bool _extendRight;

        /// <summary>A fib's own levels, as ratios (0.618, not 61.8). Null means the tool's
        /// defaults, which are TradingView's; set from Properties.</summary>
        [ObservableProperty] private List<double>? _fibLevels;

        // Tool-specific metadata
        [ObservableProperty] private double _stopLoss;
        [ObservableProperty] private double _takeProfit;
        [ObservableProperty] private double _riskRewardRatio;
        [ObservableProperty] private string _measureResult = string.Empty;

        /// <summary>The highest anchor slot any drawing type has.</summary>
        public const int MaxAnchors = 6;

        /// <summary>The date in anchor <paramref name="slot"/> (1 to <see cref="MaxAnchors"/>), or null.</summary>
        public DateTime? GetAnchorDate(int slot) => slot switch
        {
            1 => AnchorDate1, 2 => AnchorDate2, 3 => AnchorDate3,
            4 => AnchorDate4, 5 => AnchorDate5, 6 => AnchorDate6, _ => null,
        };

        /// <summary>The price in anchor <paramref name="slot"/> (1 to <see cref="MaxAnchors"/>), or null.</summary>
        public double? GetAnchorPrice(int slot) => slot switch
        {
            1 => AnchorPrice1, 2 => AnchorPrice2, 3 => AnchorPrice3,
            4 => AnchorPrice4, 5 => AnchorPrice5, 6 => AnchorPrice6, _ => null,
        };

        public void SetAnchorDate(int slot, DateTime? value)
        {
            switch (slot)
            {
                case 1: AnchorDate1 = value; break;
                case 2: AnchorDate2 = value; break;
                case 3: AnchorDate3 = value; break;
                case 4: AnchorDate4 = value; break;
                case 5: AnchorDate5 = value; break;
                case 6: AnchorDate6 = value; break;
            }
        }

        public void SetAnchorPrice(int slot, double? value)
        {
            switch (slot)
            {
                case 1: AnchorPrice1 = value; break;
                case 2: AnchorPrice2 = value; break;
                case 3: AnchorPrice3 = value; break;
                case 4: AnchorPrice4 = value; break;
                case 5: AnchorPrice5 = value; break;
                case 6: AnchorPrice6 = value; break;
            }
        }

        public DrawingData Clone()
        {
            var c = new DrawingData();
            c.CopyFrom(this);
            return c;
        }

        /// <summary>Every field of <paramref name="other"/> onto this one, in place — what undo
        /// restores, and what <see cref="Clone"/> is built on, so a new field cannot be copied by
        /// one and forgotten by the other.</summary>
        public void CopyFrom(DrawingData other)
        {
            Type = other.Type;
            for (int slot = 1; slot <= MaxAnchors; slot++)
            {
                SetAnchorDate(slot, other.GetAnchorDate(slot));
                SetAnchorPrice(slot, other.GetAnchorPrice(slot));
            }
            Text = other.Text; ChannelWidth = other.ChannelWidth; IsLocked = other.IsLocked;
            ExtendLeft = other.ExtendLeft; ExtendRight = other.ExtendRight;
            FibLevels = other.FibLevels == null ? null : new List<double>(other.FibLevels);
            StopLoss = other.StopLoss; TakeProfit = other.TakeProfit;
            RiskRewardRatio = other.RiskRewardRatio; MeasureResult = other.MeasureResult;
        }
    }

    /// <summary>
    /// Represents a single bin in a volume or time profile distribution.
    /// </summary>
    public record ProfileBin
    {
        public required double PriceLow { get; init; }
        public required double PriceHigh { get; init; }
        public double PriceMid => (PriceLow + PriceHigh) / 2.0;
        public double Price => PriceMid;
        public required double TotalVolume { get; init; }
        /// <summary>Of <see cref="TotalVolume"/>, the part traded by bars that closed above their
        /// open (or, for a doji, above the previous close). A split by bar direction, not by
        /// trade: real buy/sell volume needs lower-timeframe or tick data. Zero on a TPO row.
        /// <see cref="BuyVolume"/> + <see cref="SellVolume"/> equals <see cref="TotalVolume"/>
        /// on every volume-profile bin.</summary>
        public double BuyVolume { get; init; }
        /// <summary>The selling part of <see cref="TotalVolume"/>; see <see cref="BuyVolume"/>.</summary>
        public double SellVolume { get; init; }
        public double Density => TotalVolume;
        public required double TpoPeriodCount { get; init; }
        public required bool IsPOC { get; init; }
        public required bool IsValueArea { get; init; }
        public char? TpoLetter { get; init; }
        public int TpoBinIndex { get; init; }
        public bool IsSinglePrint { get; init; }
        public System.Collections.Immutable.ImmutableList<char> TpoLetters { get; init; }
            = System.Collections.Immutable.ImmutableList<char>.Empty;
    }
}
