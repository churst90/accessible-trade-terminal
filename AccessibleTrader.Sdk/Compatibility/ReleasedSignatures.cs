// Constructors and deconstructions that released versions of the SDK had and the current one
// changed. A plugin is compiled against the SDK of its time and calls these by their exact
// parameter list: adding a parameter to a positional record, even one with a default, removes the
// old list, and a plugin that calls it fails with MissingMethodException when the method using it
// first runs (the AssetFeed plugin's render hints, 2026-12-24: every chart of it failed to load).
// SdkReleasedSurfaceTests holds each release's list and fails when one of them goes missing; a
// change it reports is put back here, never taken out of the list.

using System.Collections.Immutable;
using System.ComponentModel;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Sdk.Models
{
    public partial record LevelDescriptor
    {
        /// <summary>The constructor of 2.18.0, for plugins built against it. New code uses the one with Role.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public LevelDescriptor(
            string Name,
            double Value,
            string ColorHex,
            DashStyle Dash,
            bool PlayEarcon,
            float EarconVolume,
            float ZoneNoiseAmount,
            string ZoneNoiseType,
            string? AboveLabel,
            string? BelowLabel,
            bool IsDrawn,
            float Thickness,
            string? ValueParameter)
            : this(Name: Name, Value: Value, ColorHex: ColorHex, Dash: Dash, PlayEarcon: PlayEarcon, EarconVolume: EarconVolume, ZoneNoiseAmount: ZoneNoiseAmount, ZoneNoiseType: ZoneNoiseType, AboveLabel: AboveLabel, BelowLabel: BelowLabel, IsDrawn: IsDrawn, Thickness: Thickness, ValueParameter: ValueParameter, Role: LevelRole.Auto) { }

        /// <summary>The deconstruction of 2.18.0, for plugins built against it.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public void Deconstruct(
            out string Name,
            out double Value,
            out string ColorHex,
            out DashStyle Dash,
            out bool PlayEarcon,
            out float EarconVolume,
            out float ZoneNoiseAmount,
            out string ZoneNoiseType,
            out string? AboveLabel,
            out string? BelowLabel,
            out bool IsDrawn,
            out float Thickness,
            out string? ValueParameter)
        {
            Name = this.Name;
            Value = this.Value;
            ColorHex = this.ColorHex;
            Dash = this.Dash;
            PlayEarcon = this.PlayEarcon;
            EarconVolume = this.EarconVolume;
            ZoneNoiseAmount = this.ZoneNoiseAmount;
            ZoneNoiseType = this.ZoneNoiseType;
            AboveLabel = this.AboveLabel;
            BelowLabel = this.BelowLabel;
            IsDrawn = this.IsDrawn;
            Thickness = this.Thickness;
            ValueParameter = this.ValueParameter;
        }
    }

    public partial record WorkspaceState
    {
        /// <summary>The constructor of 2.18.0, for plugins built against it. New code uses the one with SayEmojiNamesInScripts.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public WorkspaceState(
            ChartIdentity Identity,
            TimeSeriesBuffer<Ohlcv> Data,
            ImmutableList<ChartSeries> ActiveSeries,
            int FocusedSeriesIndex,
            string? FocusedSeriesId,
            int FocusedComponentIndex,
            int FocusedBinIndex,
            int CurrentDataIndex,
            int ViewportStartIndex,
            int ViewportLength,
            (double Min, double Max) ViewportRange,
            ImmutableDictionary<string, (double Min, double Max)> PaneRanges,
            float ChartVolume,
            float PlaybackSpeed,
            int PanningGranularity,
            InteractionContext LastInteractionContext,
            bool IsHeikinAshi,
            bool IsLogScale,
            string BackgroundColor,
            bool SpeakTimestamps,
            string TimestampReadLocation,
            bool ReadColumnHeaders,
            string SpeechOrder,
            bool AnnounceNewBars,
            bool DescribeChartPatterns,
            bool DescribeCandlePatterns,
            int RightMarginBars,
            bool IsSpeechEnabled,
            bool IsSonificationEnabled,
            bool IsEventSpeechEnabled,
            bool IsEarconsEnabled,
            TerminalMode Mode,
            MarketType SelectedMarketType,
            bool IsPlaying,
            bool IsPaused,
            PlaybackScope PlaybackScope,
            string ReadXAxisHeaders,
            int WasapiLatency,
            InitializationStatus InitStatus,
            DataStatus DataStatus,
            DateTime? LastTickUtc,
            ImmutableDictionary<string, float>? PaneHeightRatios,
            bool IsCoordinateEntryMode,
            DrawingType? PendingDrawingTool,
            int CoordinateEntryAnchorCount,
            int CoordinateEntryAnchor1Index,
            ImmutableList<TabSnapshot>? TabSnapshots,
            int ActiveTabIndex,
            bool IsBacktesting,
            string PrimarySeriesId,
            ProviderDataShape CurrentDataShape,
            string SymbolDisplayName,
            bool IsReplaying,
            bool NarrateSignalsOnBarClose,
            bool NarrateDuringPlayback,
            bool SpeakPlaybackLandmarks,
            bool SpeakDateOnEveryBar,
            bool DescribeSignalLooks,
            string MarketEventsLevel,
            bool MarketEventsEconomy,
            bool MarketEventsFed,
            bool MarketEventsExpiries,
            bool MarketEventsHolidays,
            bool MarketEventsHalvings,
            bool MarketEventsSoundOnEventBars,
            string MarketEventsCountdowns,
            IReadOnlyList<string>? MarketEventsWatched,
            string MarketPulseCryptoStart,
            bool ChangeLogOfferOnReturn,
            string HeadlinesLevel,
            bool HeadlinesNewsWire,
            bool MarketEventsEarnings,
            RestoredTabLoad? RestoredLoad)
            : this(Identity: Identity, Data: Data, ActiveSeries: ActiveSeries, FocusedSeriesIndex: FocusedSeriesIndex, FocusedSeriesId: FocusedSeriesId, FocusedComponentIndex: FocusedComponentIndex, FocusedBinIndex: FocusedBinIndex, CurrentDataIndex: CurrentDataIndex, ViewportStartIndex: ViewportStartIndex, ViewportLength: ViewportLength, ViewportRange: ViewportRange, PaneRanges: PaneRanges, ChartVolume: ChartVolume, PlaybackSpeed: PlaybackSpeed, PanningGranularity: PanningGranularity, LastInteractionContext: LastInteractionContext, IsHeikinAshi: IsHeikinAshi, IsLogScale: IsLogScale, BackgroundColor: BackgroundColor, SpeakTimestamps: SpeakTimestamps, TimestampReadLocation: TimestampReadLocation, ReadColumnHeaders: ReadColumnHeaders, SpeechOrder: SpeechOrder, AnnounceNewBars: AnnounceNewBars, DescribeChartPatterns: DescribeChartPatterns, DescribeCandlePatterns: DescribeCandlePatterns, RightMarginBars: RightMarginBars, IsSpeechEnabled: IsSpeechEnabled, IsSonificationEnabled: IsSonificationEnabled, IsEventSpeechEnabled: IsEventSpeechEnabled, IsEarconsEnabled: IsEarconsEnabled, Mode: Mode, SelectedMarketType: SelectedMarketType, IsPlaying: IsPlaying, IsPaused: IsPaused, PlaybackScope: PlaybackScope, ReadXAxisHeaders: ReadXAxisHeaders, WasapiLatency: WasapiLatency, InitStatus: InitStatus, DataStatus: DataStatus, LastTickUtc: LastTickUtc, PaneHeightRatios: PaneHeightRatios, IsCoordinateEntryMode: IsCoordinateEntryMode, PendingDrawingTool: PendingDrawingTool, CoordinateEntryAnchorCount: CoordinateEntryAnchorCount, CoordinateEntryAnchor1Index: CoordinateEntryAnchor1Index, TabSnapshots: TabSnapshots, ActiveTabIndex: ActiveTabIndex, IsBacktesting: IsBacktesting, PrimarySeriesId: PrimarySeriesId, CurrentDataShape: CurrentDataShape, SymbolDisplayName: SymbolDisplayName, IsReplaying: IsReplaying, NarrateSignalsOnBarClose: NarrateSignalsOnBarClose, NarrateDuringPlayback: NarrateDuringPlayback, SpeakPlaybackLandmarks: SpeakPlaybackLandmarks, SpeakDateOnEveryBar: SpeakDateOnEveryBar, DescribeSignalLooks: DescribeSignalLooks, MarketEventsLevel: MarketEventsLevel, MarketEventsEconomy: MarketEventsEconomy, MarketEventsFed: MarketEventsFed, MarketEventsExpiries: MarketEventsExpiries, MarketEventsHolidays: MarketEventsHolidays, MarketEventsHalvings: MarketEventsHalvings, MarketEventsSoundOnEventBars: MarketEventsSoundOnEventBars, MarketEventsCountdowns: MarketEventsCountdowns, MarketEventsWatched: MarketEventsWatched, MarketPulseCryptoStart: MarketPulseCryptoStart, ChangeLogOfferOnReturn: ChangeLogOfferOnReturn, HeadlinesLevel: HeadlinesLevel, HeadlinesNewsWire: HeadlinesNewsWire, MarketEventsEarnings: MarketEventsEarnings, RestoredLoad: RestoredLoad, SayEmojiNamesInScripts: true) { }

        /// <summary>The deconstruction of 2.18.0, for plugins built against it.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public void Deconstruct(
            out ChartIdentity Identity,
            out TimeSeriesBuffer<Ohlcv> Data,
            out ImmutableList<ChartSeries> ActiveSeries,
            out int FocusedSeriesIndex,
            out string? FocusedSeriesId,
            out int FocusedComponentIndex,
            out int FocusedBinIndex,
            out int CurrentDataIndex,
            out int ViewportStartIndex,
            out int ViewportLength,
            out (double Min, double Max) ViewportRange,
            out ImmutableDictionary<string, (double Min, double Max)> PaneRanges,
            out float ChartVolume,
            out float PlaybackSpeed,
            out int PanningGranularity,
            out InteractionContext LastInteractionContext,
            out bool IsHeikinAshi,
            out bool IsLogScale,
            out string BackgroundColor,
            out bool SpeakTimestamps,
            out string TimestampReadLocation,
            out bool ReadColumnHeaders,
            out string SpeechOrder,
            out bool AnnounceNewBars,
            out bool DescribeChartPatterns,
            out bool DescribeCandlePatterns,
            out int RightMarginBars,
            out bool IsSpeechEnabled,
            out bool IsSonificationEnabled,
            out bool IsEventSpeechEnabled,
            out bool IsEarconsEnabled,
            out TerminalMode Mode,
            out MarketType SelectedMarketType,
            out bool IsPlaying,
            out bool IsPaused,
            out PlaybackScope PlaybackScope,
            out string ReadXAxisHeaders,
            out int WasapiLatency,
            out InitializationStatus InitStatus,
            out DataStatus DataStatus,
            out DateTime? LastTickUtc,
            out ImmutableDictionary<string, float>? PaneHeightRatios,
            out bool IsCoordinateEntryMode,
            out DrawingType? PendingDrawingTool,
            out int CoordinateEntryAnchorCount,
            out int CoordinateEntryAnchor1Index,
            out ImmutableList<TabSnapshot>? TabSnapshots,
            out int ActiveTabIndex,
            out bool IsBacktesting,
            out string PrimarySeriesId,
            out ProviderDataShape CurrentDataShape,
            out string SymbolDisplayName,
            out bool IsReplaying,
            out bool NarrateSignalsOnBarClose,
            out bool NarrateDuringPlayback,
            out bool SpeakPlaybackLandmarks,
            out bool SpeakDateOnEveryBar,
            out bool DescribeSignalLooks,
            out string MarketEventsLevel,
            out bool MarketEventsEconomy,
            out bool MarketEventsFed,
            out bool MarketEventsExpiries,
            out bool MarketEventsHolidays,
            out bool MarketEventsHalvings,
            out bool MarketEventsSoundOnEventBars,
            out string MarketEventsCountdowns,
            out IReadOnlyList<string>? MarketEventsWatched,
            out string MarketPulseCryptoStart,
            out bool ChangeLogOfferOnReturn,
            out string HeadlinesLevel,
            out bool HeadlinesNewsWire,
            out bool MarketEventsEarnings,
            out RestoredTabLoad? RestoredLoad)
        {
            Identity = this.Identity;
            Data = this.Data;
            ActiveSeries = this.ActiveSeries;
            FocusedSeriesIndex = this.FocusedSeriesIndex;
            FocusedSeriesId = this.FocusedSeriesId;
            FocusedComponentIndex = this.FocusedComponentIndex;
            FocusedBinIndex = this.FocusedBinIndex;
            CurrentDataIndex = this.CurrentDataIndex;
            ViewportStartIndex = this.ViewportStartIndex;
            ViewportLength = this.ViewportLength;
            ViewportRange = this.ViewportRange;
            PaneRanges = this.PaneRanges;
            ChartVolume = this.ChartVolume;
            PlaybackSpeed = this.PlaybackSpeed;
            PanningGranularity = this.PanningGranularity;
            LastInteractionContext = this.LastInteractionContext;
            IsHeikinAshi = this.IsHeikinAshi;
            IsLogScale = this.IsLogScale;
            BackgroundColor = this.BackgroundColor;
            SpeakTimestamps = this.SpeakTimestamps;
            TimestampReadLocation = this.TimestampReadLocation;
            ReadColumnHeaders = this.ReadColumnHeaders;
            SpeechOrder = this.SpeechOrder;
            AnnounceNewBars = this.AnnounceNewBars;
            DescribeChartPatterns = this.DescribeChartPatterns;
            DescribeCandlePatterns = this.DescribeCandlePatterns;
            RightMarginBars = this.RightMarginBars;
            IsSpeechEnabled = this.IsSpeechEnabled;
            IsSonificationEnabled = this.IsSonificationEnabled;
            IsEventSpeechEnabled = this.IsEventSpeechEnabled;
            IsEarconsEnabled = this.IsEarconsEnabled;
            Mode = this.Mode;
            SelectedMarketType = this.SelectedMarketType;
            IsPlaying = this.IsPlaying;
            IsPaused = this.IsPaused;
            PlaybackScope = this.PlaybackScope;
            ReadXAxisHeaders = this.ReadXAxisHeaders;
            WasapiLatency = this.WasapiLatency;
            InitStatus = this.InitStatus;
            DataStatus = this.DataStatus;
            LastTickUtc = this.LastTickUtc;
            PaneHeightRatios = this.PaneHeightRatios;
            IsCoordinateEntryMode = this.IsCoordinateEntryMode;
            PendingDrawingTool = this.PendingDrawingTool;
            CoordinateEntryAnchorCount = this.CoordinateEntryAnchorCount;
            CoordinateEntryAnchor1Index = this.CoordinateEntryAnchor1Index;
            TabSnapshots = this.TabSnapshots;
            ActiveTabIndex = this.ActiveTabIndex;
            IsBacktesting = this.IsBacktesting;
            PrimarySeriesId = this.PrimarySeriesId;
            CurrentDataShape = this.CurrentDataShape;
            SymbolDisplayName = this.SymbolDisplayName;
            IsReplaying = this.IsReplaying;
            NarrateSignalsOnBarClose = this.NarrateSignalsOnBarClose;
            NarrateDuringPlayback = this.NarrateDuringPlayback;
            SpeakPlaybackLandmarks = this.SpeakPlaybackLandmarks;
            SpeakDateOnEveryBar = this.SpeakDateOnEveryBar;
            DescribeSignalLooks = this.DescribeSignalLooks;
            MarketEventsLevel = this.MarketEventsLevel;
            MarketEventsEconomy = this.MarketEventsEconomy;
            MarketEventsFed = this.MarketEventsFed;
            MarketEventsExpiries = this.MarketEventsExpiries;
            MarketEventsHolidays = this.MarketEventsHolidays;
            MarketEventsHalvings = this.MarketEventsHalvings;
            MarketEventsSoundOnEventBars = this.MarketEventsSoundOnEventBars;
            MarketEventsCountdowns = this.MarketEventsCountdowns;
            MarketEventsWatched = this.MarketEventsWatched;
            MarketPulseCryptoStart = this.MarketPulseCryptoStart;
            ChangeLogOfferOnReturn = this.ChangeLogOfferOnReturn;
            HeadlinesLevel = this.HeadlinesLevel;
            HeadlinesNewsWire = this.HeadlinesNewsWire;
            MarketEventsEarnings = this.MarketEventsEarnings;
            RestoredLoad = this.RestoredLoad;
        }
    }
}

namespace AccessibleTrader.Sdk.Strategies
{
    public partial record BacktestConfig
    {
        /// <summary>The constructor of 2.18.0, for plugins built against it. New code uses the one with WaitBarsAfterLoss, MaxTradesPerDay, SameSideSignal.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public BacktestConfig(
            double StartingCapital,
            double CommissionRate,
            double SlippagePercent,
            int WarmupBars,
            bool ReplayProfiles,
            IPositionSizer? PositionSizer,
            DateTime? StartDate,
            DateTime? EndDate,
            bool AllowReverseOnSignal,
            double SpreadPercent,
            double FundingRatePerInterval,
            double FundingIntervalHours,
            double BorrowRateAnnual,
            string? DiagnosticCsvDirectory)
            : this(StartingCapital: StartingCapital, CommissionRate: CommissionRate, SlippagePercent: SlippagePercent, WarmupBars: WarmupBars, ReplayProfiles: ReplayProfiles, PositionSizer: PositionSizer, StartDate: StartDate, EndDate: EndDate, AllowReverseOnSignal: AllowReverseOnSignal, SpreadPercent: SpreadPercent, FundingRatePerInterval: FundingRatePerInterval, FundingIntervalHours: FundingIntervalHours, BorrowRateAnnual: BorrowRateAnnual, DiagnosticCsvDirectory: DiagnosticCsvDirectory, WaitBarsAfterLoss: 0, MaxTradesPerDay: 0, SameSideSignal: SameSideSignal.CloseAndReopen) { }

        /// <summary>The deconstruction of 2.18.0, for plugins built against it.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public void Deconstruct(
            out double StartingCapital,
            out double CommissionRate,
            out double SlippagePercent,
            out int WarmupBars,
            out bool ReplayProfiles,
            out IPositionSizer? PositionSizer,
            out DateTime? StartDate,
            out DateTime? EndDate,
            out bool AllowReverseOnSignal,
            out double SpreadPercent,
            out double FundingRatePerInterval,
            out double FundingIntervalHours,
            out double BorrowRateAnnual,
            out string? DiagnosticCsvDirectory)
        {
            StartingCapital = this.StartingCapital;
            CommissionRate = this.CommissionRate;
            SlippagePercent = this.SlippagePercent;
            WarmupBars = this.WarmupBars;
            ReplayProfiles = this.ReplayProfiles;
            PositionSizer = this.PositionSizer;
            StartDate = this.StartDate;
            EndDate = this.EndDate;
            AllowReverseOnSignal = this.AllowReverseOnSignal;
            SpreadPercent = this.SpreadPercent;
            FundingRatePerInterval = this.FundingRatePerInterval;
            FundingIntervalHours = this.FundingIntervalHours;
            BorrowRateAnnual = this.BorrowRateAnnual;
            DiagnosticCsvDirectory = this.DiagnosticCsvDirectory;
        }
    }

    public partial record BacktestResult
    {
        /// <summary>The constructor of 2.18.0, for plugins built against it. New code uses the one with SameSideSignalUsed, Notes.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public BacktestResult(
            StrategyMetrics Metrics,
            IReadOnlyList<BacktestTrade> Trades,
            IReadOnlyList<(DateTime Date, double EquityValue)> EquityCurve,
            string SpeechSummary,
            int WarmupBars,
            int EvaluatedBars,
            double AverageR,
            double Expectancy,
            double ProfitFactor,
            double AverageBarsInTrade,
            int LongestLosingStreak)
            : this(Metrics: Metrics, Trades: Trades, EquityCurve: EquityCurve, SpeechSummary: SpeechSummary, WarmupBars: WarmupBars, EvaluatedBars: EvaluatedBars, AverageR: AverageR, Expectancy: Expectancy, ProfitFactor: ProfitFactor, AverageBarsInTrade: AverageBarsInTrade, LongestLosingStreak: LongestLosingStreak, SameSideSignalUsed: SameSideSignal.CloseAndReopen, Notes: null) { }

        /// <summary>The deconstruction of 2.18.0, for plugins built against it.</summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        public void Deconstruct(
            out StrategyMetrics Metrics,
            out IReadOnlyList<BacktestTrade> Trades,
            out IReadOnlyList<(DateTime Date, double EquityValue)> EquityCurve,
            out string SpeechSummary,
            out int WarmupBars,
            out int EvaluatedBars,
            out double AverageR,
            out double Expectancy,
            out double ProfitFactor,
            out double AverageBarsInTrade,
            out int LongestLosingStreak)
        {
            Metrics = this.Metrics;
            Trades = this.Trades;
            EquityCurve = this.EquityCurve;
            SpeechSummary = this.SpeechSummary;
            WarmupBars = this.WarmupBars;
            EvaluatedBars = this.EvaluatedBars;
            AverageR = this.AverageR;
            Expectancy = this.Expectancy;
            ProfitFactor = this.ProfitFactor;
            AverageBarsInTrade = this.AverageBarsInTrade;
            LongestLosingStreak = this.LongestLosingStreak;
        }
    }
}
