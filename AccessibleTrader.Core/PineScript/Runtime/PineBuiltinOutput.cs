using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

// The chart outputs. Each records its values and per-bar colours every bar, and its look (style,
// width, display, location...) once, from its first call. Arguments are found by parameter name,
// because named arguments and the v5/v6 overloads put them in different places.
public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryOutput()
    {
        Register("plot", (ctx, args) => RecordPlot(ctx, args));
        Register("plotshape", (ctx, args) => RecordShapeLike(ctx, args, PinePlotKind.Shape));
        Register("plotchar", (ctx, args) => RecordShapeLike(ctx, args, PinePlotKind.Character));
        Register("plotarrow", (ctx, args) => RecordArrow(ctx, args));
        Register("alertcondition", (ctx, args) => RecordAlertCondition(ctx, args));
        Register("alert", (ctx, args) => RecordAlertCall(ctx, args));
        Register("hline", (ctx, args) => RecordHline(ctx, args));
        Register("fill", (ctx, args) => RecordFill(ctx, args));
        Register("bgcolor", (ctx, args) => RecordColourOnly(ctx, args, PinePlotKind.Background));
        Register("barcolor", (ctx, args) => RecordColourOnly(ctx, args, PinePlotKind.BarColour));
        Register("plotcandle", (ctx, args) => RecordOhlc(ctx, args, PinePlotKind.Candle));
        Register("plotbar", (ctx, args) => RecordOhlc(ctx, args, PinePlotKind.OhlcBar));
    }

    private static bool Arg(in PineCallContext ctx, PineValue[] args, string name, int fallback,
        out PineValue value) => Present(args, ParameterIndex(ctx, name, fallback), out value);

    private static string? StringArg(in PineCallContext ctx, PineValue[] args, string name, int fallback) =>
        Arg(ctx, args, name, fallback, out var value) ? value.AsString : null;

    private static int? IntArg(in PineCallContext ctx, PineValue[] args, string name, int fallback)
    {
        if (!Arg(ctx, args, name, fallback, out var value) || double.IsNaN(value.Number)) return null;
        return (int)Math.Truncate(value.Number);
    }

    private static bool BoolArg(in PineCallContext ctx, PineValue[] args, string name, int fallback) =>
        Arg(ctx, args, name, fallback, out var value) && PineOps.Truthy(value);

    private static string? ConstantArg(in PineCallContext ctx, PineValue[] args, string name, int fallback,
        string prefix) =>
        Arg(ctx, args, name, fallback, out var value) ? ConstantSuffix(value, prefix) : null;

    // A colour argument: null when it is na or absent.
    internal static uint? ColourOf(PineValue value)
    {
        if (value.IsMissing || double.IsNaN(value.Number)) return null;
        return (uint)DecodeColour(value).ToArgb();
    }

    private static uint? ColourArg(in PineCallContext ctx, PineValue[] args, string name, int fallback) =>
        Arg(ctx, args, name, fallback, out var value) ? ColourOf(value) : null;

    // True when the call passes this argument at all (even when it is na on this bar).
    private static bool Given(in PineCallContext ctx, PineValue[] args, string name, int fallback)
    {
        int index = ParameterIndex(ctx, name, fallback);
        return index >= 0 && index < args.Length && !args[index].IsMissing;
    }

    private static PineDisplay DisplayArg(in PineCallContext ctx, PineValue[] args, int fallback)
    {
        if (!Arg(ctx, args, "display", fallback, out var value) || double.IsNaN(value.Number))
            return PineDisplay.All;
        double flags = Math.Truncate(value.Number);
        if (flags < 0 || flags > uint.MaxValue) return PineDisplay.All;
        return (PineDisplay)(uint)flags;
    }

    private static string? OutputTitle(in PineCallContext ctx, PineValue[] args) =>
        StringArg(ctx, args, "title", 1);

    private static double BoolPlotValue(PineValue value)
    {
        if (value.IsMissing || double.IsNaN(value.Number)) return 0;
        return value.Number != 0 ? 1 : 0;
    }

    // Records this bar's colour when the call passes one; the first call decides HasColour.
    private static void RecordColour(in PineCallContext ctx, PinePlotSeries series, PineValue[] args,
        string name, int fallback, bool first)
    {
        if (first) series.HasColour = Given(ctx, args, name, fallback);
        if (series.HasColour)
            PinePlotRecorder.Put(series.InternalColours, ctx.Run.BarIndex, ColourArg(ctx, args, name, fallback));
    }

    private static PinePlotSeries Begin(in PineCallContext ctx, PineValue[] args, double value,
        PinePlotKind kind, out bool first)
    {
        var series = ctx.Run.Plots.Record(ctx.PlotId, OutputTitle(ctx, args), ctx.Run.BarIndex, value, kind);
        first = !series.StyleCaptured;
        series.StyleCaptured = true;
        return series;
    }

    // Counts an output against TradingView's plot count on its first call: its own count, and 1 more for
    // each colour argument given as a series (one that can change from bar to bar).
    private static void CountPlots(in PineCallContext ctx, PineValue[] args, string name, int counts,
        params (string Name, int Fallback)[] colours)
    {
        foreach (var (colour, fallback) in colours)
            if (SeriesColour(ctx, args, colour, fallback)) counts++;
        ctx.Run.Plots.CountPlots(counts, name, ctx.Options.MaxPlotCount);
    }

    private static bool SeriesColour(in PineCallContext ctx, PineValue[] args, string name, int fallback) =>
        Given(ctx, args, name, fallback) && ArgType(ctx, ParameterIndex(ctx, name, fallback))?.Qualifier == PineQualifier.Series;

    private static PineValue RecordPlot(in PineCallContext ctx, PineValue[] args)
    {
        double value = Present(args, 0, out var input) ? input.Number : double.NaN;
        var series = Begin(ctx, args, value, PinePlotKind.Line, out bool first);
        if (first) CountPlots(ctx, args, "plot", 1, ("color", 2));
        RecordColour(ctx, series, args, "color", 2, first);
        if (first)
        {
            series.Style = new PineOutputStyle
            {
                Line = ctx.Run.SourceLine,
                PlotStyle = ConstantArg(ctx, args, "style", 4, "plot.style_") ?? "line",
                LineWidth = IntArg(ctx, args, "linewidth", 3) ?? 1,
                LineStyle = ConstantArg(ctx, args, "linestyle", 15, "plot.linestyle_") ?? "solid",
                TrackPrice = BoolArg(ctx, args, "trackprice", 5),
                HistBase = Arg(ctx, args, "histbase", 6, out var histbase) ? histbase.Number : 0,
                Offset = IntArg(ctx, args, "offset", 7) ?? 0,
                Join = BoolArg(ctx, args, "join", 8),
                ShowLast = IntArg(ctx, args, "show_last", 10),
                Display = DisplayArg(ctx, args, 11),
                Format = ConstantArg(ctx, args, "format", 12, "format."),
                Precision = IntArg(ctx, args, "precision", 13),
                ForceOverlay = BoolArg(ctx, args, "force_overlay", 14),
            };
            series.Handle = PineValue.ReferenceValue(new PineOutputHandle(PineOutputHandleKind.Plot, ctx.PlotId));
        }
        return series.Handle;
    }

    private static PineValue RecordShapeLike(in PineCallContext ctx, PineValue[] args, PinePlotKind kind)
    {
        double value;
        if (!Present(args, 0, out var input))
            value = 0;
        else if (ctx.ArgumentTypes.Length > 0 && ctx.ArgumentTypes[0]?.Kind == PineTypeKind.Bool)
            value = BoolPlotValue(input);
        else
            value = double.IsNaN(input.Number) ? double.NaN : input.Number;
        var series = Begin(ctx, args, value, kind, out bool first);
        if (first)
            CountPlots(ctx, args, kind == PinePlotKind.Shape ? "plotshape" : "plotchar", 1, ("color", 4), ("textcolor", 7));
        RecordColour(ctx, series, args, "color", 4, first);
        if (first)
        {
            bool shape = kind == PinePlotKind.Shape;
            series.Style = new PineOutputStyle
            {
                Line = ctx.Run.SourceLine,
                Shape = shape ? ConstantArg(ctx, args, "style", 2, "shape.") ?? PineOutputDefaults.ShapeStyle : null,
                Char = shape ? null : StringArg(ctx, args, "char", 2) ?? PineOutputDefaults.Char,
                Location = ConstantArg(ctx, args, "location", 3, "location.") ?? PineOutputDefaults.ShapeLocation,
                Offset = IntArg(ctx, args, "offset", 5) ?? 0,
                Text = StringArg(ctx, args, "text", 6),
                TextColour = ColourArg(ctx, args, "textcolor", 7),
                Size = ConstantArg(ctx, args, "size", 9, "size.") ?? "auto",
                ShowLast = IntArg(ctx, args, "show_last", 10),
                Display = DisplayArg(ctx, args, 11),
                Format = ConstantArg(ctx, args, "format", 12, "format."),
                Precision = IntArg(ctx, args, "precision", 13),
                ForceOverlay = BoolArg(ctx, args, "force_overlay", 14),
            };
        }
        return PineValue.Na;
    }

    // plotarrow's colour on a bar is colorup above zero and colordown below; the per-bar list holds
    // the one that applies (TradingView's default for a side the script left out), null at zero or na.
    private static PineValue RecordArrow(in PineCallContext ctx, PineValue[] args)
    {
        double value = NumberOrNa(args, 0);
        var series = Begin(ctx, args, value, PinePlotKind.Arrow, out bool first);
        if (first)
        {
            CountPlots(ctx, args, "plotarrow", 1, ("colorup", 2), ("colordown", 3));
            series.HasColour = Given(ctx, args, "colorup", 2) || Given(ctx, args, "colordown", 3);
            series.Style = new PineOutputStyle
            {
                Line = ctx.Run.SourceLine,
                ColourUp = ColourArg(ctx, args, "colorup", 2),
                ColourDown = ColourArg(ctx, args, "colordown", 3),
                Offset = IntArg(ctx, args, "offset", 4) ?? 0,
                MinHeight = IntArg(ctx, args, "minheight", 5) ?? PineOutputDefaults.ArrowMinHeight,
                MaxHeight = IntArg(ctx, args, "maxheight", 6) ?? PineOutputDefaults.ArrowMaxHeight,
                ShowLast = IntArg(ctx, args, "show_last", 8),
                Display = DisplayArg(ctx, args, 9),
                Format = ConstantArg(ctx, args, "format", 10, "format."),
                Precision = IntArg(ctx, args, "precision", 11),
                ForceOverlay = BoolArg(ctx, args, "force_overlay", 12),
            };
        }
        if (series.HasColour)
        {
            uint? colour = null;
            if (value > 0)
                colour = Given(ctx, args, "colorup", 2) ? ColourArg(ctx, args, "colorup", 2) : PineOutputDefaults.ArrowUpColour;
            else if (value < 0)
                colour = Given(ctx, args, "colordown", 3) ? ColourArg(ctx, args, "colordown", 3) : PineOutputDefaults.ArrowDownColour;
            PinePlotRecorder.Put(series.InternalColours, ctx.Run.BarIndex, colour);
        }
        return PineValue.Na;
    }

    // alert(message, freq): recorded for the host, which decides from the frequency and the run
    // (a tick, the bar's close, or history) whether anyone hears it. An na message says nothing.
    private static PineValue RecordAlertCall(in PineCallContext ctx, PineValue[] args)
    {
        string? message = StringArg(ctx, args, "message", 0);
        if (message is null) return PineValue.Na;
        var frequency = StringArg(ctx, args, "freq", 1) switch
        {
            "all" => PineAlertFrequency.All,
            "once_per_bar_close" => PineAlertFrequency.OncePerBarClose,
            _ => PineAlertFrequency.OncePerBar,
        };
        ctx.Run.Plots.AlertCall(ctx.BarIndex, ctx.Bar.Time, ctx.Run.SourceLine, frequency, message);
        return PineValue.Na;
    }

    private static PineValue RecordAlertCondition(in PineCallContext ctx, PineValue[] args)
    {
        double value = 0;
        if (Present(args, 0, out var condition))
            value = BoolPlotValue(condition);
        var series = Begin(ctx, args, value, PinePlotKind.AlertCondition, out bool first);
        if (first)
        {
            CountPlots(ctx, args, "alertcondition", 1);
            series.AlertMessage = StringArg(ctx, args, "message", 2) ?? PineOutputDefaults.AlertMessage;
            series.Style = new PineOutputStyle { Line = ctx.Run.SourceLine, Display = PineDisplay.None };
        }
        return PineValue.Na;
    }

    private static PineValue RecordHline(in PineCallContext ctx, PineValue[] args)
    {
        var runner = ctx.Run.Runner;
        if (!runner.HasLevel(ctx.LevelId))
        {
            string? title = OutputTitle(ctx, args);
            runner.RecordLevel(ctx.LevelId, new PineLevel(title ?? PineOutputDefaults.LevelTitle, NumberOrNa(args, 0))
            {
                HasTitle = title is not null,
                Colour = ColourArg(ctx, args, "color", 2),
                LineStyle = ConstantArg(ctx, args, "linestyle", 3, "hline.style_") ?? PineOutputDefaults.LevelLineStyle,
                LineWidth = IntArg(ctx, args, "linewidth", 4) ?? 1,
                Display = DisplayArg(ctx, args, 6),
                Line = ctx.Run.SourceLine,
                Id = ctx.LevelId,
            });
        }
        return runner.LevelHandle(ctx.LevelId);
    }

    // fill's three forms: two hlines, two plots with one colour, or two plots with a gradient between
    // a top and a bottom value. The id comes in LevelId (lowering numbers fills separately).
    private static PineValue RecordFill(in PineCallContext ctx, PineValue[] args)
    {
        if (ctx.LevelId < 0) return PineValue.Na;
        var fill = ctx.Run.Plots.Fill(ctx.LevelId);
        int bar = ctx.Run.BarIndex;
        if (!fill.Captured)
        {
            fill.Captured = true;
            bool isGradient = ctx.Overload?.Parameters.Any(p => p.Name == "top_value") == true;
            fill.IsGradient = isGradient;
            fill.Line = ctx.Run.SourceLine;
            fill.First = Present(args, 0, out var a) ? a.Reference as PineOutputHandle : null;
            fill.Second = Present(args, 1, out var b) ? b.Reference as PineOutputHandle : null;
            string? title = StringArg(ctx, args, "title", isGradient ? 6 : 3);
            fill.HasTitle = title is not null;
            bool levels = fill.First?.Kind == PineOutputHandleKind.Level && fill.Second?.Kind == PineOutputHandleKind.Level;
            fill.Title = title ?? (levels ? PineOutputDefaults.LevelFillTitle : PineOutputDefaults.PlotFillTitle);
            fill.HasColour = isGradient || Given(ctx, args, "color", 2);
            // A fill counts 1, and only when its colour changes from bar to bar.
            bool seriesColour = isGradient
                ? SeriesColour(ctx, args, "top_color", 4) || SeriesColour(ctx, args, "bottom_color", 5)
                : SeriesColour(ctx, args, "color", 2);
            if (seriesColour) ctx.Run.Plots.CountPlots(1, "fill", ctx.Options.MaxPlotCount);
            fill.Display = DisplayArg(ctx, args, isGradient ? 7 : 8);
            fill.FillGaps = BoolArg(ctx, args, "fillgaps", isGradient ? 8 : 7);
        }
        bool gradient = fill.IsGradient;
        if (gradient)
        {
            PinePlotRecorder.Put(fill.InternalTopValues, bar, NumberOrNa(args, ParameterIndex(ctx, "top_value", 2)));
            PinePlotRecorder.Put(fill.InternalBottomValues, bar, NumberOrNa(args, ParameterIndex(ctx, "bottom_value", 3)));
            PinePlotRecorder.Put(fill.InternalTopColours, bar, ColourArg(ctx, args, "top_color", 4));
            PinePlotRecorder.Put(fill.InternalBottomColours, bar, ColourArg(ctx, args, "bottom_color", 5));
        }
        else if (fill.HasColour)
        {
            PinePlotRecorder.Put(fill.InternalColours, bar, ColourArg(ctx, args, "color", 2));
        }
        return PineValue.Na;
    }

    // bgcolor and barcolor carry only a colour per bar; their value is NaN.
    private static PineValue RecordColourOnly(in PineCallContext ctx, PineValue[] args, PinePlotKind kind)
    {
        var series = Begin(ctx, args, double.NaN, kind, out bool first);
        // The colour is the output itself here, so it adds nothing.
        if (first) CountPlots(ctx, args, kind == PinePlotKind.Background ? "bgcolor" : "barcolor", 1);
        RecordColour(ctx, series, args, "color", 0, first);
        if (first)
        {
            series.Style = new PineOutputStyle
            {
                Line = ctx.Run.SourceLine,
                Offset = IntArg(ctx, args, "offset", 1) ?? 0,
                ShowLast = IntArg(ctx, args, "show_last", 3),
                Display = DisplayArg(ctx, args, 5),
                ForceOverlay = BoolArg(ctx, args, "force_overlay", 6),
            };
        }
        return PineValue.Na;
    }

    // plotcandle and plotbar: Values is the close, with Open/High/Low beside it. The wick and border
    // colours are read from the first bar only.
    private static PineValue RecordOhlc(in PineCallContext ctx, PineValue[] args, PinePlotKind kind)
    {
        int bar = ctx.Run.BarIndex;
        var series = ctx.Run.Plots.Record(ctx.PlotId, StringArg(ctx, args, "title", 4), bar, NumberOrNa(args, 3), kind);
        bool first = !series.StyleCaptured;
        series.StyleCaptured = true;
        if (first)
        {
            if (kind == PinePlotKind.Candle)
                CountPlots(ctx, args, "plotcandle", 4, ("color", 5), ("wickcolor", 6), ("bordercolor", 9));
            else
                CountPlots(ctx, args, "plotbar", 4, ("color", 5));
        }
        PinePlotRecorder.Put(series.InternalOpen, bar, NumberOrNa(args, 0));
        PinePlotRecorder.Put(series.InternalHigh, bar, NumberOrNa(args, 1));
        PinePlotRecorder.Put(series.InternalLow, bar, NumberOrNa(args, 2));
        RecordColour(ctx, series, args, "color", 5, first);
        if (first)
        {
            bool candle = kind == PinePlotKind.Candle;
            series.Style = new PineOutputStyle
            {
                Line = ctx.Run.SourceLine,
                WickColour = candle ? ColourArg(ctx, args, "wickcolor", 6) : null,
                BorderColour = candle ? ColourArg(ctx, args, "bordercolor", 9) : null,
                ShowLast = IntArg(ctx, args, "show_last", candle ? 8 : 7),
                Display = DisplayArg(ctx, args, candle ? 10 : 8),
                Format = ConstantArg(ctx, args, "format", candle ? 11 : 9, "format."),
                Precision = IntArg(ctx, args, "precision", candle ? 12 : 10),
                ForceOverlay = BoolArg(ctx, args, "force_overlay", candle ? 13 : 11),
            };
        }
        return PineValue.Na;
    }
}
