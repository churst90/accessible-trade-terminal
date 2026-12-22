namespace AccessibleTrader.Core.PineScript.Runtime;

// Pine's display.* flags, with TradingView's own values (probe o5, 2026-12-22): a script may add and
// subtract them, so "display.all - display.status_line" is all but the status line.
[Flags]
public enum PineDisplay : uint
{
    None = 0,
    Pane = 1,
    DataWindow = 2,
    PriceScale = 4,
    StatusLine = 8,
    PineScreener = 16,
    All = 0xFFFFFFFF,
}

// What a plot()/hline() call returns, so fill() knows its two sides.
public enum PineOutputHandleKind
{
    Plot,
    Level,
}

public sealed record PineOutputHandle(PineOutputHandleKind Kind, int Id);

// The look a script asked for, read from the first call of each output. Colours are ARGB; null means
// the script did not say (TradingView then uses its own default, see PineOutputDefaults). Style names
// are the Pine constant without its prefix: "histogram" for plot.style_histogram, "triangleup" for
// shape.triangleup, "abovebar" for location.abovebar.
public sealed record PineOutputStyle
{
    public int Line { get; init; }
    public string? PlotStyle { get; init; }
    public int LineWidth { get; init; } = 1;
    public string? LineStyle { get; init; }
    public PineDisplay Display { get; init; } = PineDisplay.All;
    public int Offset { get; init; }
    public bool TrackPrice { get; init; }
    public double HistBase { get; init; }
    public bool Join { get; init; }
    public int? ShowLast { get; init; }
    public string? Shape { get; init; }
    public string? Location { get; init; }
    public string? Size { get; init; }
    public string? Text { get; init; }
    public string? Char { get; init; }
    public uint? TextColour { get; init; }
    public uint? ColourUp { get; init; }
    public uint? ColourDown { get; init; }
    public int? MinHeight { get; init; }
    public int? MaxHeight { get; init; }
    public uint? WickColour { get; init; }
    public uint? BorderColour { get; init; }
    public string? Format { get; init; }
    public int? Precision { get; init; }
    public bool ForceOverlay { get; init; }
}

public sealed class PineFill
{
    internal readonly List<uint?> InternalColours = new();
    internal readonly List<double> InternalTopValues = new();
    internal readonly List<double> InternalBottomValues = new();
    internal readonly List<uint?> InternalTopColours = new();
    internal readonly List<uint?> InternalBottomColours = new();

    public string Title { get; internal set; } = string.Empty;
    public bool HasTitle { get; internal set; }
    public PineOutputHandle? First { get; internal set; }
    public PineOutputHandle? Second { get; internal set; }
    public bool IsGradient { get; internal set; }
    public bool HasColour { get; internal set; }
    public PineDisplay Display { get; internal set; } = PineDisplay.All;
    public bool FillGaps { get; internal set; }
    public int Line { get; internal set; }
    internal bool Captured;

    // One entry per bar; null is na (nothing painted). Empty when the script gave no colour.
    public IReadOnlyList<uint?> Colours => InternalColours;
    // The gradient form: the values and colours at the top and bottom of the band, per bar.
    public IReadOnlyList<double> TopValues => InternalTopValues;
    public IReadOnlyList<double> BottomValues => InternalBottomValues;
    public IReadOnlyList<uint?> TopColours => InternalTopColours;
    public IReadOnlyList<uint?> BottomColours => InternalBottomColours;
}

public sealed record PineIndicatorInfo
{
    public string? Title { get; init; }
    public string? ShortTitle { get; init; }
    public bool Overlay { get; init; }
    public string? Format { get; init; }
    public int? Precision { get; init; }
}

// TradingView's names and looks for outputs the script left unnamed or unstyled, captured on
// TradingView (probes o1 to o5, 2026-12-22). Two untitled plots are both "Plot" there; the chart
// numbers them for the ear, the runtime keeps TradingView's name.
public static class PineOutputDefaults
{
    public const string PlotTitle = "Plot";
    public const string ShapeTitle = "Shapes";
    public const string CharTitle = "Chars";
    public const string ArrowTitle = "Arrows";
    public const string AlertTitle = "Alert";
    public const string AlertMessage = "Alert Fired!";
    public const string BarColourTitle = "Bar Color";
    public const string BackgroundTitle = "Background Color";
    public const string LevelTitle = "Level";
    public const string PlotFillTitle = "Plots Background";
    public const string LevelFillTitle = "Hlines Background";
    public const string CandleTitle = "PlotCandle";
    public const string OhlcBarTitle = "PlotBar";

    public const string Char = "★";
    public const string ShapeStyle = "xcross";
    public const string ShapeLocation = "abovebar";
    public const string LevelLineStyle = "dashed";
    public const uint FillColour = 0xFF2962FF;
    public const uint ArrowUpColour = 0xFF00FF00;
    public const uint ArrowDownColour = 0xFFFF0000;
    public const uint CandleBorderColour = 0xFF000000;
    public const uint CandleWickColour = 0xFF737375;
    public const int ArrowMinHeight = 5;
    public const int ArrowMaxHeight = 100;

    public static string TitleFor(PinePlotKind kind) => kind switch
    {
        PinePlotKind.Shape => ShapeTitle,
        PinePlotKind.Character => CharTitle,
        PinePlotKind.Arrow => ArrowTitle,
        PinePlotKind.AlertCondition => AlertTitle,
        PinePlotKind.Background => BackgroundTitle,
        PinePlotKind.BarColour => BarColourTitle,
        PinePlotKind.Candle => CandleTitle,
        PinePlotKind.OhlcBar => OhlcBarTitle,
        _ => PlotTitle,
    };
}
