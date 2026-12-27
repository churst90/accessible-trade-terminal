using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

public sealed record PineSymbolInfo
{
    public string? TickerId { get; init; }
    public string? MainTickerId { get; init; }
    public string? Prefix { get; init; }
    public string? Ticker { get; init; }
    public string? Description { get; init; }
    public string? Type { get; init; }
    public string? Currency { get; init; }
    public string? BaseCurrency { get; init; }
    public string? Timezone { get; init; }
    public string? Session { get; init; }
    public double? Mintick { get; init; }
    public double? Mincontract { get; init; }
    public double? Minmove { get; init; }
    public double? PointValue { get; init; }
    public double? Pricescale { get; init; }
    public string? Country { get; init; }
    public string? CurrentContract { get; init; }
    public double? Employees { get; init; }
    public double? ExpirationDate { get; init; }
    public string? Industry { get; init; }
    public string? Isin { get; init; }
    public string? Root { get; init; }
    public string? Sector { get; init; }
    public double? Shareholders { get; init; }
    public double? SharesOutstandingFloat { get; init; }
    public double? SharesOutstandingTotal { get; init; }
    public double? RecommendationsBuy { get; init; }
    public double? RecommendationsBuyStrong { get; init; }
    public double? RecommendationsDate { get; init; }
    public double? RecommendationsHold { get; init; }
    public double? RecommendationsSell { get; init; }
    public double? RecommendationsSellStrong { get; init; }
    public double? RecommendationsTotal { get; init; }
    public double? TargetPriceAverage { get; init; }
    public double? TargetPriceDate { get; init; }
    public double? TargetPriceEstimates { get; init; }
    public double? TargetPriceHigh { get; init; }
    public double? TargetPriceLow { get; init; }
    public double? TargetPriceMedian { get; init; }
    public string? VolumeType { get; init; }
}

public sealed class PineChartOptions
{
    public uint? BackgroundColor { get; init; }
    public uint? ForegroundColor { get; init; }
    public bool IsStandard { get; init; } = true;
    public bool IsHeikinAshi { get; init; }
    public bool IsRenko { get; init; }
    public bool IsKagi { get; init; }
    public bool IsLineBreak { get; init; }
    public bool IsPointAndFigure { get; init; }
    public bool IsRange { get; init; }
    public long? LeftVisibleBarTime { get; init; }
    public long? RightVisibleBarTime { get; init; }
}

// A record so request.security can copy the chart's options with another timeframe (`with`).
public sealed record PineRuntimeOptions
{
    public int TimeframeMultiplier { get; init; } = 60;
    public string TimeframePeriod { get; init; } = "60";
    public double MinTick { get; init; } = double.NaN;

    /// <summary>
    /// The tick size the script works in: <see cref="MinTick"/> when it is given, else the
    /// symbol's. Arguments given in ticks and <c>syminfo.mintick</c> both read this one, so a
    /// distance written as <c>x / syminfo.mintick</c> comes back as <c>x</c>.
    /// </summary>
    internal double? KnownMinTick =>
        Usable(MinTick) ? MinTick : SymbolInfo?.Mintick is double s && Usable(s) ? s : null;

    private static bool Usable(double tick) => tick > 0 && !double.IsNaN(tick) && !double.IsInfinity(tick);

    public string TimeZone { get; init; } = "Etc/UTC";
    public PineSymbolInfo? SymbolInfo { get; init; }
    public PineChartOptions? Chart { get; init; }
    public IReadOnlyDictionary<string, object?>? InputOverrides { get; init; }
    public CancellationToken CancellationToken { get; init; }
    public int MaxStepsPerBar { get; init; } = 2_000_000;
    public int MaxCollectionElements { get; init; } = 100_000;
    public int MaxHistory { get; init; } = 5_000;
    public TimeSpan HistoryTimeBudget { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan UpdateTimeBudget { get; init; } = TimeSpan.FromMilliseconds(100);
    /// <summary>
    /// The processor time one bar may take, TradingView's loop limit (500 ms). The run's limits above bound
    /// the whole history and each live update; this stops one runaway bar early, as TradingView does.
    /// </summary>
    public TimeSpan BarTimeBudget { get; init; } = TimeSpan.FromMilliseconds(500);
    /// <summary>
    /// TradingView's limit on different request.* calls a script makes (40; 64 on its top plan). A call made
    /// again with the same arguments is the same request.
    /// </summary>
    public int MaxUniqueRequests { get; init; } = 40;
    /// <summary>
    /// TradingView's plot count limit (64). See <see cref="PinePlotRecorder.CountPlots"/> for what each output
    /// counts.
    /// </summary>
    public int MaxPlotCount { get; init; } = 64;
    /// <summary>
    /// How much a script may keep from bar to bar: its variables, their history, its collections, text and
    /// drawings, measured by <see cref="PineMemory"/>. TradingView stops a script that keeps too much too
    /// ("Memory limits exceeded") but does not say at what size.
    /// </summary>
    public long MaxMemoryBytes { get; init; } = 128L << 20;
    // Tests only: the wall-clock backstop in place of four times the run's limit and a second.
    internal TimeSpan? WallLimitOverride { get; init; }
    public long? Now { get; init; }
    // Tests only: lower every built-in through the registry, so the fast paths can be checked against it.
    internal bool DisableFastPaths { get; init; }
    /// <summary>
    /// The chart symbol's bars at a timeframe below the chart's, by Pine timeframe ("1", "5", "30S"),
    /// oldest first; the last may still be forming. They answer request.security_lower_tf and
    /// request.security at a lower timeframe. The lookup gives null while the host is still fetching
    /// them: those requests give na and empty arrays meanwhile, and the runner lists the timeframe in
    /// <see cref="PineRunner.MissingTimeframes"/>. With no lookup at all, such a request stops the script.
    /// </summary>
    public Func<string, IReadOnlyList<PineBar>?>? LowerBars { get; init; }
    /// <summary>
    /// The chart symbol's bars at a daily or longer timeframe above the chart's, by Pine timeframe
    /// ("D", "1W", "M"), oldest first; the last may still be forming. As on TradingView, request.security
    /// at such a timeframe reaches back before the chart's first bar: the bars before the period the
    /// chart starts in are run first, so the requested expression is warm when the chart begins, and a
    /// chart that starts part way through a period gets that period's opening, high, low and volume
    /// from them too. Null, or a lookup that gives null (still fetching), starts the request at the
    /// chart's first bar. Intraday higher timeframes start at the chart's first bar on TradingView too.
    /// </summary>
    public Func<string, IReadOnlyList<PineBar>?>? HigherBars { get; init; }
    /// <summary>
    /// Another symbol's bars, for request.security and request.security_lower_tf: by the symbol as the
    /// script wrote it ("NASDAQ:AAPL", "BINANCE:ETHUSDT") and a Pine timeframe ("60", "D"), oldest first;
    /// the last may still be forming. <see cref="PineSymbolStatus.Pending"/> while the host looks for a
    /// venue or fetches: those requests give na meanwhile and the runner lists the symbol in
    /// <see cref="PineRunner.MissingSymbols"/>. <see cref="PineSymbolStatus.NotListed"/> stops the script
    /// with the answer's message. With no lookup at all, another symbol stops the script.
    /// </summary>
    public Func<string, string, PineSymbolAnswer>? SymbolBars { get; init; }
    /// <summary>
    /// Whether a TradingView prefix ("BINANCE") names a venue other than the chart's. The chart's symbol
    /// carries no prefix, so without this <c>BINANCE:BTCUSDT</c> on a MEXC BTC_USDT chart is the chart's
    /// own symbol; with it, that request is another symbol, answered by Binance when it is connected.
    /// </summary>
    public Func<string, bool>? NamesOtherVenue { get; init; }
    // Set on the runner that answers a request.security call: the timeframe it runs at. Its plots,
    // alerts and logs are never read, and its strategy orders do nothing.
    internal PineRequestTarget? Request { get; init; }
    // The probe's runs: a request.security call the chart could not answer (another symbol, a lower
    // timeframe) works out its expression on the chart instead, so the probe still sees the plots.
    internal bool RequestsInline { get; init; }
}

internal sealed record PineRequestTarget(string Timeframe);

/// <summary>Where the host is with another symbol a script asked for.</summary>
public enum PineSymbolStatus
{
    Pending,
    Found,
    NotListed,
}

/// <summary>
/// The host's answer for another symbol (<see cref="PineRuntimeOptions.SymbolBars"/>): its bars when
/// found, what <c>syminfo</c> says on them (<see cref="Info"/>; the symbol's own name when null), the
/// venue they came from and its spelling of the symbol, or why no venue lists it (the runtime puts what
/// asked for it first).
/// </summary>
public sealed record PineSymbolAnswer(
    PineSymbolStatus Status,
    IReadOnlyList<PineBar>? Bars = null,
    PineSymbolInfo? Info = null,
    string? Venue = null,
    string? Message = null,
    string? VenueSymbol = null)
{
    public static readonly PineSymbolAnswer Pending = new(PineSymbolStatus.Pending);
}

/// <summary>Another symbol a script read: as the script wrote it, the venue, and the venue's spelling.</summary>
public sealed record PineSymbolRead(string Requested, string Venue, string VenueSymbol);

/// <summary>
/// A currency a script converts into, and the one it converts from when known (an other symbol's quote);
/// null from is the chart's own currency.
/// </summary>
public sealed record PineCurrencyNeed(string? From, string To);

public static class PineErrorCodes
{
    public const string ArrayIndexOutOfRange = "PINE3001";
    public const string ArrayIndexNa = "PINE3002";
    public const string MatrixIndexOutOfRange = "PINE3003";
    public const string CollectionTooLarge = "PINE3004";
    public const string HistoryTooDeep = "PINE3005";
    public const string ScriptError = "PINE3006";
    public const string StepBudget = "PINE3007";
    public const string TimeBudget = "PINE3008";
    public const string Cancelled = "PINE3009";
    public const string NaObjectField = "PINE3010";
    public const string NaCollection = "PINE3011";
    public const string MatrixSizeNegative = "PINE3012";
    public const string MatrixSingular = "PINE3013";
    public const string DrawingTooFarAhead = "PINE3014";
    public const string DrawingTooFarBack = "PINE3015";
    public const string LinePriceNeedsBarIndex = "PINE3016";
    public const string TableCellOutOfRange = "PINE3017";
    public const string BarTimeBudget = "PINE3018";
    public const string ServerBusy = "PINE3019";
    public const string TooManyRequests = "PINE3020";
    public const string TooManyPlots = "PINE3021";
    public const string MemoryLimit = "PINE3022";
    public const string TextTooLong = "PINE3023";
    public const string PatternTooSlow = "PINE3024";
}

public sealed class PineRuntimeException : Exception
{
    private readonly string _baseMessage;

    public PineRuntimeException(string code, string message) : base(message)
    {
        Code = code;
        _baseMessage = message;
    }

    public string Code { get; }
    public int BarIndex { get; internal set; } = -1;
    public int Line { get; internal set; } = -1;
    public int Column { get; internal set; } = -1;

    public override string Message
    {
        get
        {
            if (BarIndex < 0) return _baseMessage;
            string text = _baseMessage.TrimEnd('.');
            return $"{text}, on bar {BarIndex.ToString("N0", CultureInfo.InvariantCulture)}.";
        }
    }

    internal void Locate(int barIndex, int line, int column)
    {
        if (BarIndex < 0) BarIndex = barIndex;
        if (Line < 0) Line = line;
        if (Column < 0) Column = column;
    }
}

public sealed record PineRuntimeError(string Code, string Message, int BarIndex, int Line, int Column);

public sealed class PineUnsupported
{
    public PineUnsupported(string name, Syntax.SourceSpan span, string? message = null)
    {
        Name = name;
        Span = span;
        Message = message ?? $"{name} is not available in the terminal yet.";
    }

    public string Name { get; }
    public Syntax.SourceSpan Span { get; }
    public string Message { get; }
}

public sealed class PineLoweringResult
{
    internal PineLoweringResult(PineProgram? program, IReadOnlyList<PineUnsupported> unsupported)
    {
        Program = program;
        Unsupported = unsupported;
    }

    internal PineProgram? Program { get; }
    public IReadOnlyList<PineUnsupported> Unsupported { get; }
    public bool Succeeded => Unsupported.Count == 0 && Program is not null;
}

public enum PinePlotKind
{
    Line,
    Shape,
    Character,
    Arrow,
    AlertCondition,
    Background,
    BarColour,
    Candle,
    OhlcBar,
}

// An hline. HasTitle is false when the script gave none and Title is TradingView's "Level".
public sealed record PineLevel(string Title, double Price)
{
    public bool HasTitle { get; init; } = true;
    public uint? Colour { get; init; }
    public string LineStyle { get; init; } = PineOutputDefaults.LevelLineStyle;
    public int LineWidth { get; init; } = 1;
    public PineDisplay Display { get; init; } = PineDisplay.All;
    public int Line { get; init; }
    // The hline's place among the script's hlines, which is what fill() names it by.
    public int Id { get; init; }
}

public sealed class PinePlotSeries
{
    internal readonly List<double> InternalValues = new();
    internal readonly List<uint?> InternalColours = new();
    internal readonly List<double> InternalOpen = new();
    internal readonly List<double> InternalHigh = new();
    internal readonly List<double> InternalLow = new();

    public string Title { get; internal set; } = string.Empty;
    // False when the script gave no title and Title is TradingView's default ("Plot", "Shapes"...).
    public bool HasTitle { get; internal set; }
    public PinePlotKind Kind { get; internal set; } = PinePlotKind.Line;
    public PineOutputStyle Style { get; internal set; } = new();
    // True when the script passed a colour; Colours then has one entry per bar, null for na.
    public bool HasColour { get; internal set; }
    public string? AlertMessage { get; internal set; }
    internal bool StyleCaptured;
    internal PineValue Handle = PineValue.Na;
    // The close for plotcandle/plotbar; the plotted value for everything else; NaN for bgcolor and
    // barcolor, which carry only colours.
    public IReadOnlyList<double> Values => InternalValues;
    public IReadOnlyList<uint?> Colours => InternalColours;
    public IReadOnlyList<double> Open => InternalOpen;
    public IReadOnlyList<double> High => InternalHigh;
    public IReadOnlyList<double> Low => InternalLow;
}

public sealed class PinePlotRecorder
{
    private readonly List<PinePlotSeries> _series = new();
    private readonly List<PineFill> _fills = new();

    public IReadOnlyList<PinePlotSeries> Series => _series;
    public IReadOnlyList<PineFill> Fills => _fills;
    public int PlotCount => _series.Count;

    // TradingView's plot count (its limitations page, 2026-12-27), 64 a script: plot, plotshape, plotchar,
    // plotarrow, bgcolor, barcolor and alertcondition count 1 each, and plotcandle and plotbar 4; each colour
    // argument that changes from bar to bar (series) adds 1, and a fill counts 1 only through such a colour.
    // hline and drawings do not count. Each output counts once, on its first call; outputs cannot sit inside
    // a branch, so the first bar meets them all.
    internal int PlotCounts { get; private set; }

    internal void CountPlots(int counts, string name, int max)
    {
        PlotCounts += counts;
        if (PlotCounts <= max) return;
        throw new PineRuntimeException(PineErrorCodes.TooManyPlots,
            $"{name} brings the script to {PlotCounts} plot counts, over TradingView's limit of {max}. " +
            "A candle or bar counts 4, any other plot 1, and each colour that changes from bar to bar 1 more");
    }

    internal PinePlotSeries Record(int plotId, string? title, int barIndex, double value,
        PinePlotKind kind = PinePlotKind.Line)
    {
        while (_series.Count <= plotId)
            _series.Add(new PinePlotSeries { Title = PineOutputDefaults.TitleFor(kind), Kind = kind });
        var series = _series[plotId];
        if (series.Kind != kind)
        {
            series.Kind = kind;
            if (!series.HasTitle) series.Title = PineOutputDefaults.TitleFor(kind);
        }
        if (!series.HasTitle && !string.IsNullOrEmpty(title))
        {
            series.Title = title!;
            series.HasTitle = true;
        }
        Put(series.InternalValues, barIndex, value);
        return series;
    }

    internal static void Put(List<double> list, int barIndex, double value)
    {
        while (list.Count <= barIndex) list.Add(double.NaN);
        list[barIndex] = value;
    }

    internal static void Put(List<uint?> list, int barIndex, uint? value)
    {
        while (list.Count <= barIndex) list.Add(null);
        list[barIndex] = value;
    }

    internal PineFill Fill(int fillId)
    {
        while (_fills.Count <= fillId) _fills.Add(new PineFill());
        return _fills[fillId];
    }

    // log.info, log.warning and log.error: the newest MaxLogs messages of the run.
    internal const int MaxLogs = 500;
    private readonly List<PineLogMessage> _logs = new();

    public IReadOnlyList<PineLogMessage> Logs =>
        _logs.Count <= MaxLogs ? _logs : _logs.GetRange(_logs.Count - MaxLogs, MaxLogs);

    internal void Log(int barIndex, long barTime, PineLogLevel level, string message)
    {
        _logs.Add(new PineLogMessage(barIndex, barTime, level, message));
        // Trimmed in steps, not one at a time: a script that logs every bar of a long history
        // would otherwise shift the whole list on every call.
        if (_logs.Count >= MaxLogs * 2) _logs.RemoveRange(0, _logs.Count - MaxLogs);
    }

    // A bar run again (each update of the forming bar, then its close) replaces what its earlier
    // runs logged, so the log holds one run's messages per bar and not one per tick.
    internal void DropLogsFrom(int barIndex)
    {
        int keep = _logs.Count;
        while (keep > 0 && _logs[keep - 1].BarIndex >= barIndex) keep--;
        if (keep < _logs.Count) _logs.RemoveRange(keep, _logs.Count - keep);
    }

    // alert() calls: what each bar's latest run called, until the host takes them. A host that
    // never takes them (a backtest) keeps only the newest MaxAlertCalls.
    internal const int MaxAlertCalls = 1000;
    private readonly List<PineAlertCall> _alertCalls = new();
    // 1 on a bar whose latest run called alert(), 0 on one that did not.
    private readonly List<double> _alertCallBars = new();

    public IReadOnlyList<double> AlertCallBars => _alertCallBars;

    internal void AlertCall(int barIndex, long barTime, int line, PineAlertFrequency frequency, string message)
    {
        _alertCalls.Add(new PineAlertCall(barIndex, barTime, line, frequency, message));
        if (_alertCalls.Count >= MaxAlertCalls * 2) _alertCalls.RemoveRange(0, _alertCalls.Count - MaxAlertCalls);
        while (_alertCallBars.Count <= barIndex) _alertCallBars.Add(0);
        _alertCallBars[barIndex] = 1;
    }

    /// <summary>The calls recorded since the last take, oldest first; the list is emptied.</summary>
    internal IReadOnlyList<PineAlertCall> TakeAlertCalls()
    {
        var taken = _alertCalls.ToList();
        _alertCalls.Clear();
        return taken;
    }

    // A bar run again forgets what its earlier run called, as the log does.
    internal void DropAlertCallsFrom(int barIndex)
    {
        int keep = _alertCalls.Count;
        while (keep > 0 && _alertCalls[keep - 1].BarIndex >= barIndex) keep--;
        if (keep < _alertCalls.Count) _alertCalls.RemoveRange(keep, _alertCalls.Count - keep);
        for (int i = barIndex; i < _alertCallBars.Count; i++) _alertCallBars[i] = 0;
    }
}

/// <summary>When an alert() call reaches the user (TradingView's alert.freq_* constants).</summary>
public enum PineAlertFrequency
{
    /// <summary>alert.freq_once_per_bar, the default: the first call during the bar.</summary>
    OncePerBar,
    /// <summary>alert.freq_all: every call, on every update of the bar.</summary>
    All,
    /// <summary>alert.freq_once_per_bar_close: only a call made by the bar's closing run.</summary>
    OncePerBarClose,
}

/// <summary>One alert() call: the bar it ran on, the script line it is on, its frequency and its
/// message.</summary>
public sealed record PineAlertCall(int BarIndex, long BarTime, int Line, PineAlertFrequency Frequency, string Message);

public enum PineLogLevel
{
    Info,
    Warning,
    Error,
}

/// <summary>One log.* call: the bar it ran on (index and opening time in Unix milliseconds), its
/// level and its text.</summary>
public sealed record PineLogMessage(int BarIndex, long BarTime, PineLogLevel Level, string Message);

internal static class PineTimeWords
{
    public static string Describe(TimeSpan span, bool history)
    {
        string what = history ? "The history run" : "The update";
        return $"{what} took more than {Amount(span)}";
    }

    public static string Amount(TimeSpan span) => span.TotalSeconds >= 1
        ? $"{(long)Math.Round(span.TotalSeconds)} seconds"
        : $"{(long)Math.Round(span.TotalMilliseconds)} milliseconds";
}
