using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

// Lines, labels, boxes, linefills, polylines, tables and chart points (design phase 10). What TradingView does was
// probed on 2026-12-25 (d1-d14): see PineDrawingStore for limits and trimming.
public static partial class PineBuiltinRegistry
{
    // TradingView: xloc.bar_index drawings reach 500 bars ahead and 5,000 back (RE10020, RE10026).
    internal const int DrawingBarsAhead = 500;
    internal const int DrawingBarsBack = 5000;

    private const string XlocTime = "bt";

    private static void RegisterLibraryDrawings()
    {
        RegisterChartPoints();
        RegisterLines();
        RegisterLabels();
        RegisterBoxes();
        RegisterLinefills();
        RegisterPolylines();
        RegisterTables();
        // line(x), label(na) and the other casts hand the value through.
        foreach (string cast in new[] { "line", "label", "box", "linefill", "polyline", "table" })
            Register(cast, (ctx, args) => Present(args, 0, out var value) ? value : PineValue.Na);
        Register("array.new_line", (ctx, args) => NewArray(ctx, args, null));
        Register("array.new_label", (ctx, args) => NewArray(ctx, args, null));
        Register("array.new_box", (ctx, args) => NewArray(ctx, args, null));
        Register("array.new_linefill", (ctx, args) => NewArray(ctx, args, null));
        Register("array.new_table", (ctx, args) => NewArray(ctx, args, null));
    }

    // indicator() and strategy() set these; a script that never names them gets 50 of each.
    // The declaration runs on every bar and its arguments are constants, so they are read on the first one only.
    internal static void ApplyDrawingLimits(in PineCallContext ctx, PineValue[] args)
    {
        var store = ctx.Run.Drawings;
        if (!store.TakeDeclaration()) return;
        if (IntArg(ctx, args, "max_lines_count", -1) is { } lines) store.SetLimit(PineDrawingKind.Line, lines);
        if (IntArg(ctx, args, "max_labels_count", -1) is { } labels) store.SetLimit(PineDrawingKind.Label, labels);
        if (IntArg(ctx, args, "max_boxes_count", -1) is { } boxes) store.SetLimit(PineDrawingKind.Box, boxes);
        if (IntArg(ctx, args, "max_polylines_count", -1) is { } polylines)
            store.SetLimit(PineDrawingKind.Polyline, polylines);
    }

    internal static PineValue AllDrawings(PineRunContext run, PineDrawingKind kind)
    {
        var items = new List<PineValue>();
        foreach (var drawing in run.Drawings.Live(kind)) items.Add(PineValue.ReferenceValue(drawing));
        return PineValue.ReferenceValue(new PineArray(items, run.Options.MaxCollectionElements));
    }

    // ---- chart.point ----

    // A chart.point is an object with the fields time, index and price (PineLowering registers the type).
    internal static PineValue NewPoint(double time, double index, double price) =>
        PineValue.ReferenceValue(new PineObject(new[]
        {
            PineValue.NumberValue(TruncateOrNa(time)),
            PineValue.NumberValue(TruncateOrNa(index)),
            PineValue.NumberValue(price),
        }));

    private static PineChartPoint? PointOf(PineValue value) =>
        value.Reference is PineObject { Fields.Length: 3 } point
            ? new PineChartPoint(point.Fields[0].Number, point.Fields[1].Number, point.Fields[2].Number)
            : null;

    private static void RegisterChartPoints()
    {
        Register("chart.point.new", (ctx, args) =>
            NewPoint(Number(ctx, args, "time", 0), Number(ctx, args, "index", 1), Number(ctx, args, "price", 2)));
        Register("chart.point.from_index", (ctx, args) =>
            NewPoint(double.NaN, Number(ctx, args, "index", 0), Number(ctx, args, "price", 1)));
        Register("chart.point.from_time", (ctx, args) =>
            NewPoint(Number(ctx, args, "time", 0), double.NaN, Number(ctx, args, "price", 1)));
        Register("chart.point.now", (ctx, args) =>
        {
            double price = Arg(ctx, args, "price", 0, out var given) ? given.Number : ctx.Run.CurrentBar.Close;
            return NewPoint(ctx.Run.CurrentBar.Time, ctx.Run.BarIndex, price);
        });
        Register("chart.point.copy", (ctx, args) =>
            Arg(ctx, args, "id", 0, out var id) && PointOf(id) is { } point
                ? NewPoint(point.Time, point.Index, point.Price)
                : PineValue.Na);
    }

    // ---- lines ----

    private static void RegisterLines()
    {
        Register("line.new", (ctx, args) =>
        {
            bool byTime = StringArg(ctx, args, "xloc", 4) == XlocTime;
            double x1, y1, x2, y2;
            string firstName = "x1", secondName = "x2";
            if (ParameterIndex(ctx, "first_point", -1) >= 0)
            {
                (x1, y1) = PointXy(ctx, args, "first_point", byTime);
                (x2, y2) = PointXy(ctx, args, "second_point", byTime);
                (firstName, secondName) = ("first_point", "second_point");
            }
            else
            {
                x1 = BarX(ctx, args, "x1", 0);
                y1 = Number(ctx, args, "y1", 1);
                x2 = BarX(ctx, args, "x2", 2);
                y2 = Number(ctx, args, "y2", 3);
            }
            CheckX(ctx, "line.new", firstName, x1, byTime);
            CheckX(ctx, "line.new", secondName, x2, byTime);
            var state = new PineLineState(x1, y1, x2, y2, byTime,
                StringArg(ctx, args, "extend", 5) ?? "n",
                ColourOrDefault(ctx, args, "color", 6, ConstantColour("color.blue")),
                StringArg(ctx, args, "style", 7) ?? "sol",
                IntArg(ctx, args, "width", 8) ?? 1);
            return AddDrawing(ctx, new PineLine(ctx.Run.Drawings.NextSerial(), ctx.Run.BarIndex, state));
        });
        Register("line.copy", (ctx, args) => CopyDrawing<PineLine>(ctx, args));
        Register("line.delete", (ctx, args) => DeleteDrawing<PineLine>(ctx, args));

        Register("line.get_x1", (ctx, args) => Get<PineLine>(args, l => l.State.X1));
        Register("line.get_x2", (ctx, args) => Get<PineLine>(args, l => l.State.X2));
        Register("line.get_y1", (ctx, args) => Get<PineLine>(args, l => l.State.Y1));
        Register("line.get_y2", (ctx, args) => Get<PineLine>(args, l => l.State.Y2));
        Register("line.get_price", (ctx, args) =>
        {
            if (DrawingOf<PineLine>(args, 0) is not { } line) return PineValue.Na;
            var s = line.State;
            if (s.ByTime)
                throw new PineRuntimeException(PineErrorCodes.LinePriceNeedsBarIndex,
                    "line.get_price only works on a line drawn with xloc.bar_index, and this one was drawn by time");
            double x = Number(ctx, args, "x", 1);
            // A vertical line has no single price; past the ends the line carries on, extended or not (probe d11).
            if (s.X1 == s.X2) return PineValue.Na;
            return PineValue.NumberValue(s.Y1 + (s.Y2 - s.Y1) * (x - s.X1) / (s.X2 - s.X1));
        });

        Register("line.set_x1", (ctx, args) => SetLineX(ctx, args, "line.set_x1", first: true));
        Register("line.set_x2", (ctx, args) => SetLineX(ctx, args, "line.set_x2", first: false));
        Register("line.set_y1", (ctx, args) =>
            Set<PineLine, PineLineState>(ctx, args, s => s with { Y1 = Number(ctx, args, "y", 1) }));
        Register("line.set_y2", (ctx, args) =>
            Set<PineLine, PineLineState>(ctx, args, s => s with { Y2 = Number(ctx, args, "y", 1) }));
        Register("line.set_xy1", (ctx, args) =>
        {
            if (DrawingOf<PineLine>(args, 0) is not { } line) return PineValue.Na;
            double x = BarX(ctx, args, "x", 1);
            CheckX(ctx, "line.set_xy1", "x", x, line.State.ByTime);
            double y = Number(ctx, args, "y", 2);
            line.Change(ctx.Run, s => s with { X1 = x, Y1 = y });
            return PineValue.Na;
        });
        Register("line.set_xy2", (ctx, args) =>
        {
            if (DrawingOf<PineLine>(args, 0) is not { } line) return PineValue.Na;
            double x = BarX(ctx, args, "x", 1);
            CheckX(ctx, "line.set_xy2", "x", x, line.State.ByTime);
            double y = Number(ctx, args, "y", 2);
            line.Change(ctx.Run, s => s with { X2 = x, Y2 = y });
            return PineValue.Na;
        });
        Register("line.set_xloc", (ctx, args) =>
        {
            if (DrawingOf<PineLine>(args, 0) is not { } line) return PineValue.Na;
            bool byTime = StringArg(ctx, args, "xloc", 3) == XlocTime;
            double x1 = BarX(ctx, args, "x1", 1), x2 = BarX(ctx, args, "x2", 2);
            CheckX(ctx, "line.set_xloc", "x1", x1, byTime);
            CheckX(ctx, "line.set_xloc", "x2", x2, byTime);
            line.Change(ctx.Run, s => s with { X1 = x1, X2 = x2, ByTime = byTime });
            return PineValue.Na;
        });
        Register("line.set_first_point", (ctx, args) => SetLinePoint(ctx, args, "line.set_first_point", first: true));
        Register("line.set_second_point", (ctx, args) => SetLinePoint(ctx, args, "line.set_second_point", first: false));
        Register("line.set_extend", (ctx, args) =>
            Set<PineLine, PineLineState>(ctx, args, s => s with { Extend = StringArg(ctx, args, "extend", 1) ?? "n" }));
        Register("line.set_color", (ctx, args) =>
            Set<PineLine, PineLineState>(ctx, args, s => s with { Color = ColourArg(ctx, args, "color", 1) }));
        Register("line.set_style", (ctx, args) =>
            Set<PineLine, PineLineState>(ctx, args, s => s with { Style = StringArg(ctx, args, "style", 1) ?? "sol" }));
        Register("line.set_width", (ctx, args) =>
            Set<PineLine, PineLineState>(ctx, args, s => s with { Width = IntArg(ctx, args, "width", 1) ?? 1 }));
    }

    private static PineValue SetLineX(in PineCallContext ctx, PineValue[] args, string method, bool first)
    {
        if (DrawingOf<PineLine>(args, 0) is not { } line) return PineValue.Na;
        double x = BarX(ctx, args, "x", 1);
        CheckX(ctx, method, "x", x, line.State.ByTime);
        line.Change(ctx.Run, s => first ? s with { X1 = x } : s with { X2 = x });
        return PineValue.Na;
    }

    private static PineValue SetLinePoint(in PineCallContext ctx, PineValue[] args, string method, bool first)
    {
        if (DrawingOf<PineLine>(args, 0) is not { } line) return PineValue.Na;
        var (x, y) = PointXy(ctx, args, "point", line.State.ByTime);
        CheckX(ctx, method, "point", x, line.State.ByTime);
        line.Change(ctx.Run, s => first ? s with { X1 = x, Y1 = y } : s with { X2 = x, Y2 = y });
        return PineValue.Na;
    }

    // ---- labels ----

    private static void RegisterLabels()
    {
        Register("label.new", (ctx, args) =>
        {
            bool byTime = StringArg(ctx, args, "xloc", 3) == XlocTime;
            double x, y;
            if (ParameterIndex(ctx, "point", -1) >= 0)
                (x, y) = PointXy(ctx, args, "point", byTime);
            else
            {
                x = BarX(ctx, args, "x", 0);
                y = Number(ctx, args, "y", 1);
            }
            CheckX(ctx, "label.new", ParameterIndex(ctx, "point", -1) >= 0 ? "point" : "x", x, byTime);
            // Label colours left out: TradingView's blue label; the text colour default is not probed.
            var state = new PineLabelState(x, y, byTime,
                StringArg(ctx, args, "yloc", 4) ?? "pr",
                StringArg(ctx, args, "text", 2) ?? string.Empty,
                ColourOrDefault(ctx, args, "color", 5, ConstantColour("color.blue")),
                StringArg(ctx, args, "style", 6) ?? "ldn",
                ColourOrDefault(ctx, args, "textcolor", 7, ConstantColour("color.white")),
                SizeText(ctx, args, "size", 8, "normal"),
                StringArg(ctx, args, "textalign", 9) ?? "center",
                StringArg(ctx, args, "tooltip", 10),
                StringArg(ctx, args, "text_font_family", 11) ?? "default");
            return AddDrawing(ctx, new PineLabel(ctx.Run.Drawings.NextSerial(), ctx.Run.BarIndex, state));
        });
        Register("label.copy", (ctx, args) => CopyDrawing<PineLabel>(ctx, args));
        Register("label.delete", (ctx, args) => DeleteDrawing<PineLabel>(ctx, args));

        Register("label.get_x", (ctx, args) => Get<PineLabel>(args, l => l.State.X));
        Register("label.get_y", (ctx, args) => Get<PineLabel>(args, l => l.State.Y));
        Register("label.get_text", (ctx, args) =>
            DrawingOf<PineLabel>(args, 0) is { } label ? PineValue.StringValue(label.State.Text) : PineValue.StringValue(null));

        Register("label.set_x", (ctx, args) =>
        {
            if (DrawingOf<PineLabel>(args, 0) is not { } label) return PineValue.Na;
            double x = BarX(ctx, args, "x", 1);
            CheckX(ctx, "label.set_x", "x", x, label.State.ByTime);
            label.Change(ctx.Run, s => s with { X = x });
            label.MarkMoved(ctx.Run);
            return PineValue.Na;
        });
        Register("label.set_y", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with { Y = Number(ctx, args, "y", 1) }));
        Register("label.set_xy", (ctx, args) =>
        {
            if (DrawingOf<PineLabel>(args, 0) is not { } label) return PineValue.Na;
            double x = BarX(ctx, args, "x", 1);
            CheckX(ctx, "label.set_xy", "x", x, label.State.ByTime);
            double y = Number(ctx, args, "y", 2);
            label.Change(ctx.Run, s => s with { X = x, Y = y });
            label.MarkMoved(ctx.Run);
            return PineValue.Na;
        });
        Register("label.set_xloc", (ctx, args) =>
        {
            if (DrawingOf<PineLabel>(args, 0) is not { } label) return PineValue.Na;
            bool byTime = StringArg(ctx, args, "xloc", 2) == XlocTime;
            double x = BarX(ctx, args, "x", 1);
            CheckX(ctx, "label.set_xloc", "x", x, byTime);
            label.Change(ctx.Run, s => s with { X = x, ByTime = byTime });
            label.MarkMoved(ctx.Run);
            return PineValue.Na;
        });
        Register("label.set_point", (ctx, args) =>
        {
            if (DrawingOf<PineLabel>(args, 0) is not { } label) return PineValue.Na;
            var (x, y) = PointXy(ctx, args, "point", label.State.ByTime);
            CheckX(ctx, "label.set_point", "point", x, label.State.ByTime);
            label.Change(ctx.Run, s => s with { X = x, Y = y });
            label.MarkMoved(ctx.Run);
            return PineValue.Na;
        });
        Register("label.set_yloc", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with { YLoc = StringArg(ctx, args, "yloc", 1) ?? "pr" }));
        Register("label.set_text", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with { Text = StringArg(ctx, args, "text", 1) ?? string.Empty }));
        Register("label.set_color", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with { Color = ColourArg(ctx, args, "color", 1) }));
        Register("label.set_textcolor", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with { TextColor = ColourArg(ctx, args, "textcolor", 1) }));
        Register("label.set_style", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with { Style = StringArg(ctx, args, "style", 1) ?? "ldn" }));
        Register("label.set_size", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with
            {
                Size = SizeText(ctx, args, "size", 1, ctx.Version == 5 ? "auto" : "normal"),
            }));
        Register("label.set_textalign", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with { TextAlign = StringArg(ctx, args, "textalign", 1) ?? "center" }));
        Register("label.set_tooltip", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with { Tooltip = StringArg(ctx, args, "tooltip", 1) }));
        Register("label.set_text_font_family", (ctx, args) =>
            Set<PineLabel, PineLabelState>(ctx, args, s => s with
            {
                FontFamily = StringArg(ctx, args, "text_font_family", 1) ?? "default",
            }));
    }

    // ---- boxes ----

    private static void RegisterBoxes()
    {
        Register("box.new", (ctx, args) =>
        {
            bool points = ParameterIndex(ctx, "top_left", -1) >= 0;
            // The point form has two arguments where the other has four.
            int shift = points ? -2 : 0;
            bool byTime = StringArg(ctx, args, "xloc", 8 + shift) == XlocTime;
            double left, top, right, bottom;
            if (points)
            {
                (left, top) = PointXy(ctx, args, "top_left", byTime);
                (right, bottom) = PointXy(ctx, args, "bottom_right", byTime);
            }
            else
            {
                left = BarX(ctx, args, "left", 0);
                top = Number(ctx, args, "top", 1);
                right = BarX(ctx, args, "right", 2);
                bottom = Number(ctx, args, "bottom", 3);
            }
            CheckX(ctx, "box.new", points ? "top_left" : "left", left, byTime);
            CheckX(ctx, "box.new", points ? "bottom_right" : "right", right, byTime);
            var state = new PineBoxState(left, top, right, bottom, byTime,
                ColourOrDefault(ctx, args, "border_color", 4 + shift, ConstantColour("color.blue")),
                IntArg(ctx, args, "border_width", 5 + shift) ?? 1,
                StringArg(ctx, args, "border_style", 6 + shift) ?? "sol",
                StringArg(ctx, args, "extend", 7 + shift) ?? "n",
                ColourOrDefault(ctx, args, "bgcolor", 9 + shift, ConstantColour("color.blue")),
                StringArg(ctx, args, "text", 10 + shift) ?? string.Empty,
                SizeText(ctx, args, "text_size", 11 + shift, "auto"),
                ColourOrDefault(ctx, args, "text_color", 12 + shift, ConstantColour("color.black")),
                StringArg(ctx, args, "text_halign", 13 + shift) ?? "center",
                StringArg(ctx, args, "text_valign", 14 + shift) ?? "center",
                StringArg(ctx, args, "text_wrap", 15 + shift) ?? "none",
                StringArg(ctx, args, "text_font_family", 16 + shift) ?? "default");
            return AddDrawing(ctx, new PineBox(ctx.Run.Drawings.NextSerial(), ctx.Run.BarIndex, state));
        });
        Register("box.copy", (ctx, args) => CopyDrawing<PineBox>(ctx, args));
        Register("box.delete", (ctx, args) => DeleteDrawing<PineBox>(ctx, args));

        Register("box.get_left", (ctx, args) => Get<PineBox>(args, b => b.State.Left));
        Register("box.get_top", (ctx, args) => Get<PineBox>(args, b => b.State.Top));
        Register("box.get_right", (ctx, args) => Get<PineBox>(args, b => b.State.Right));
        Register("box.get_bottom", (ctx, args) => Get<PineBox>(args, b => b.State.Bottom));

        Register("box.set_left", (ctx, args) => SetBoxX(ctx, args, "box.set_left", "left", left: true));
        Register("box.set_right", (ctx, args) => SetBoxX(ctx, args, "box.set_right", "right", left: false));
        Register("box.set_top", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { Top = Number(ctx, args, "top", 1) }));
        Register("box.set_bottom", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { Bottom = Number(ctx, args, "bottom", 1) }));
        Register("box.set_lefttop", (ctx, args) =>
        {
            if (DrawingOf<PineBox>(args, 0) is not { } box) return PineValue.Na;
            double x = BarX(ctx, args, "left", 1);
            CheckX(ctx, "box.set_lefttop", "left", x, box.State.ByTime);
            double y = Number(ctx, args, "top", 2);
            box.Change(ctx.Run, s => s with { Left = x, Top = y });
            return PineValue.Na;
        });
        Register("box.set_rightbottom", (ctx, args) =>
        {
            if (DrawingOf<PineBox>(args, 0) is not { } box) return PineValue.Na;
            double x = BarX(ctx, args, "right", 1);
            CheckX(ctx, "box.set_rightbottom", "right", x, box.State.ByTime);
            double y = Number(ctx, args, "bottom", 2);
            box.Change(ctx.Run, s => s with { Right = x, Bottom = y });
            return PineValue.Na;
        });
        Register("box.set_top_left_point", (ctx, args) =>
        {
            if (DrawingOf<PineBox>(args, 0) is not { } box) return PineValue.Na;
            var (x, y) = PointXy(ctx, args, "point", box.State.ByTime);
            CheckX(ctx, "box.set_top_left_point", "point", x, box.State.ByTime);
            box.Change(ctx.Run, s => s with { Left = x, Top = y });
            return PineValue.Na;
        });
        Register("box.set_bottom_right_point", (ctx, args) =>
        {
            if (DrawingOf<PineBox>(args, 0) is not { } box) return PineValue.Na;
            var (x, y) = PointXy(ctx, args, "point", box.State.ByTime);
            CheckX(ctx, "box.set_bottom_right_point", "point", x, box.State.ByTime);
            box.Change(ctx.Run, s => s with { Right = x, Bottom = y });
            return PineValue.Na;
        });
        Register("box.set_xloc", (ctx, args) =>
        {
            if (DrawingOf<PineBox>(args, 0) is not { } box) return PineValue.Na;
            bool byTime = StringArg(ctx, args, "xloc", 3) == XlocTime;
            double left = BarX(ctx, args, "left", 1), right = BarX(ctx, args, "right", 2);
            CheckX(ctx, "box.set_xloc", "left", left, byTime);
            CheckX(ctx, "box.set_xloc", "right", right, byTime);
            box.Change(ctx.Run, s => s with { Left = left, Right = right, ByTime = byTime });
            return PineValue.Na;
        });
        Register("box.set_border_color", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { BorderColor = ColourArg(ctx, args, "color", 1) }));
        Register("box.set_border_width", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { BorderWidth = IntArg(ctx, args, "width", 1) ?? 1 }));
        Register("box.set_border_style", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { BorderStyle = StringArg(ctx, args, "style", 1) ?? "sol" }));
        Register("box.set_extend", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { Extend = StringArg(ctx, args, "extend", 1) ?? "n" }));
        Register("box.set_bgcolor", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { BackgroundColor = ColourArg(ctx, args, "color", 1) }));
        Register("box.set_text", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { Text = StringArg(ctx, args, "text", 1) ?? string.Empty }));
        Register("box.set_text_size", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { TextSize = SizeText(ctx, args, "text_size", 1, "auto") }));
        Register("box.set_text_color", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { TextColor = ColourArg(ctx, args, "text_color", 1) }));
        Register("box.set_text_halign", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { TextHAlign = StringArg(ctx, args, "text_halign", 1) ?? "center" }));
        Register("box.set_text_valign", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { TextVAlign = StringArg(ctx, args, "text_valign", 1) ?? "center" }));
        Register("box.set_text_wrap", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with { TextWrap = StringArg(ctx, args, "text_wrap", 1) ?? "none" }));
        Register("box.set_text_font_family", (ctx, args) =>
            Set<PineBox, PineBoxState>(ctx, args, s => s with
            {
                FontFamily = StringArg(ctx, args, "text_font_family", 1) ?? "default",
            }));
    }

    private static PineValue SetBoxX(in PineCallContext ctx, PineValue[] args, string method, string name, bool left)
    {
        if (DrawingOf<PineBox>(args, 0) is not { } box) return PineValue.Na;
        double x = BarX(ctx, args, name, 1);
        CheckX(ctx, method, name, x, box.State.ByTime);
        box.Change(ctx.Run, s => left ? s with { Left = x } : s with { Right = x });
        return PineValue.Na;
    }

    // ---- linefills ----

    private static void RegisterLinefills()
    {
        Register("linefill.new", (ctx, args) =>
        {
            if (DrawingOf<PineLine>(args, 0) is not { } line1 || DrawingOf<PineLine>(args, 1) is not { } line2)
                return PineValue.Na;
            // Two lines carry one linefill: filling the same pair again, in either order, keeps the one there
            // (TradingView, probes d6 and d7). That the new colour replaces the old one is not probed.
            foreach (var existing in ctx.Run.Drawings.Live(PineDrawingKind.Linefill))
            {
                if (existing is not PineLinefill fill) continue;
                if ((fill.State.Line1 == line1 && fill.State.Line2 == line2)
                    || (fill.State.Line1 == line2 && fill.State.Line2 == line1))
                {
                    var colour = ColourArg(ctx, args, "color", 2);
                    fill.Change(ctx.Run, s => s with { Color = colour });
                    return PineValue.ReferenceValue(fill);
                }
            }
            var state = new PineLinefillState(line1, line2, ColourArg(ctx, args, "color", 2));
            return AddDrawing(ctx, new PineLinefill(ctx.Run.Drawings.NextSerial(), ctx.Run.BarIndex, state));
        });
        Register("linefill.delete", (ctx, args) => DeleteDrawing<PineLinefill>(ctx, args));
        Register("linefill.get_line1", (ctx, args) =>
            DrawingOf<PineLinefill>(args, 0) is { } fill ? PineValue.ReferenceValue(fill.State.Line1) : PineValue.Na);
        Register("linefill.get_line2", (ctx, args) =>
            DrawingOf<PineLinefill>(args, 0) is { } fill ? PineValue.ReferenceValue(fill.State.Line2) : PineValue.Na);
        Register("linefill.set_color", (ctx, args) =>
            Set<PineLinefill, PineLinefillState>(ctx, args, s => s with { Color = ColourArg(ctx, args, "color", 1) }));
    }

    // ---- polylines ----

    private static void RegisterPolylines()
    {
        Register("polyline.new", (ctx, args) =>
        {
            bool byTime = StringArg(ctx, args, "xloc", 3) == XlocTime;
            var points = new List<PineChartPoint>();
            if (Arg(ctx, args, "points", 0, out var array) && array.Reference is PineArray items)
            {
                if (items.Items.Count > PineLimits.MaxPolylinePoints)
                    throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                        $"polyline.new got {items.Items.Count.ToString("N0", CultureInfo.InvariantCulture)} points; a polyline holds at most {PineLimits.MaxPolylinePoints.ToString("N0", CultureInfo.InvariantCulture)}");
                foreach (var item in items.Items)
                {
                    if (PointOf(item) is not { } point) continue;
                    CheckX(ctx, "polyline.new", "points", byTime ? point.Time : point.Index, byTime);
                    points.Add(point);
                }
            }
            var state = new PinePolylineState(points,
                BoolArg(ctx, args, "curved", 1),
                BoolArg(ctx, args, "closed", 2),
                byTime,
                ColourOrDefault(ctx, args, "line_color", 4, ConstantColour("color.blue")),
                ColourArg(ctx, args, "fill_color", 5),
                StringArg(ctx, args, "line_style", 6) ?? "sol",
                IntArg(ctx, args, "line_width", 7) ?? 1);
            return AddDrawing(ctx, new PinePolyline(ctx.Run.Drawings.NextSerial(), ctx.Run.BarIndex, state));
        });
        Register("polyline.delete", (ctx, args) => DeleteDrawing<PinePolyline>(ctx, args));
    }

    // ---- tables ----

    private static void RegisterTables()
    {
        Register("table.new", (ctx, args) =>
        {
            int columns = Math.Max(0, IntArg(ctx, args, "columns", 1) ?? 0);
            int rows = Math.Max(0, IntArg(ctx, args, "rows", 2) ?? 0);
            if ((long)columns * rows > ctx.Options.MaxCollectionElements)
                throw new PineRuntimeException(PineErrorCodes.CollectionTooLarge,
                    $"A table of {columns.ToString("N0", CultureInfo.InvariantCulture)} columns by {rows.ToString("N0", CultureInfo.InvariantCulture)} rows has more cells than the limit of {ctx.Options.MaxCollectionElements.ToString("N0", CultureInfo.InvariantCulture)}");
            var state = new PineTableState(
                StringArg(ctx, args, "position", 0) ?? "top_right", columns, rows,
                ColourArg(ctx, args, "bgcolor", 3),
                ColourArg(ctx, args, "frame_color", 4),
                IntArg(ctx, args, "frame_width", 5) ?? 0,
                ColourArg(ctx, args, "border_color", 6),
                IntArg(ctx, args, "border_width", 7) ?? 0);
            return AddDrawing(ctx, new PineTable(ctx.Run.Drawings.NextSerial(), ctx.Run.BarIndex, state));
        });
        Register("table.delete", (ctx, args) => DeleteDrawing<PineTable>(ctx, args));

        Register("table.cell", (ctx, args) =>
        {
            if (DrawingOf<PineTable>(args, 0) is not { } table) return PineValue.Na;
            var (column, row) = CellOf(ctx, args, table, "table.cell");
            var cell = new PineTableCell(
                StringArg(ctx, args, "text", 3) ?? string.Empty,
                Arg(ctx, args, "width", 4, out var width) && !double.IsNaN(width.Number) ? width.Number : 0,
                Arg(ctx, args, "height", 5, out var height) && !double.IsNaN(height.Number) ? height.Number : 0,
                ColourOrDefault(ctx, args, "text_color", 6, ConstantColour("color.black")),
                StringArg(ctx, args, "text_halign", 7) ?? "center",
                StringArg(ctx, args, "text_valign", 8) ?? "center",
                SizeText(ctx, args, "text_size", 9, ctx.Version == 5 ? "auto" : "normal"),
                ColourArg(ctx, args, "bgcolor", 10),
                StringArg(ctx, args, "tooltip", 11),
                StringArg(ctx, args, "text_font_family", 12) ?? "default");
            table.SetCell(ctx.Run, column, row, cell);
            return PineValue.Na;
        });
        RegisterCellSetter("table.cell_set_text", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { Text = StringArg(ctx, args, "text", 3) ?? string.Empty });
        RegisterCellSetter("table.cell_set_width", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { Width = NumberOrZero(ctx, args, "width", 3) });
        RegisterCellSetter("table.cell_set_height", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { Height = NumberOrZero(ctx, args, "height", 3) });
        RegisterCellSetter("table.cell_set_text_color", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { TextColor = ColourArg(ctx, args, "text_color", 3) });
        RegisterCellSetter("table.cell_set_text_halign", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { TextHAlign = StringArg(ctx, args, "text_halign", 3) ?? "center" });
        RegisterCellSetter("table.cell_set_text_valign", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { TextVAlign = StringArg(ctx, args, "text_valign", 3) ?? "center" });
        RegisterCellSetter("table.cell_set_text_size", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { TextSize = SizeText(ctx, args, "text_size", 3, "normal") });
        RegisterCellSetter("table.cell_set_bgcolor", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { BackgroundColor = ColourArg(ctx, args, "bgcolor", 3) });
        RegisterCellSetter("table.cell_set_tooltip", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { Tooltip = StringArg(ctx, args, "tooltip", 3) });
        RegisterCellSetter("table.cell_set_text_font_family", (in PineCallContext ctx, PineValue[] args, PineTableCell c) => c with { FontFamily = StringArg(ctx, args, "text_font_family", 3) ?? "default" });

        Register("table.clear", (ctx, args) =>
        {
            if (DrawingOf<PineTable>(args, 0) is not { } table) return PineValue.Na;
            var (startColumn, startRow) = CellOf(ctx, args, table, "table.clear", "start_column", "start_row");
            int endColumn = IntArg(ctx, args, "end_column", 3) ?? startColumn;
            int endRow = IntArg(ctx, args, "end_row", 4) ?? startRow;
            CheckCell(table, "table.clear", endColumn, endRow);
            for (int r = startRow; r <= endRow; r++)
                for (int c = startColumn; c <= endColumn; c++)
                    if (table.Cell(c, r) is not null) table.SetCell(ctx.Run, c, r, null);
            table.RemoveMergesWithin(ctx.Run, startColumn, startRow, endColumn, endRow);
            return PineValue.Na;
        });
        Register("table.merge_cells", (ctx, args) =>
        {
            if (DrawingOf<PineTable>(args, 0) is not { } table) return PineValue.Na;
            var (startColumn, startRow) = CellOf(ctx, args, table, "table.merge_cells", "start_column", "start_row");
            int endColumn = IntArg(ctx, args, "end_column", 3) ?? startColumn;
            int endRow = IntArg(ctx, args, "end_row", 4) ?? startRow;
            CheckCell(table, "table.merge_cells", endColumn, endRow);
            table.Merge(ctx.Run, new PineTableMerge(startColumn, startRow, endColumn, endRow));
            return PineValue.Na;
        });

        Register("table.set_position", (ctx, args) =>
        {
            if (DrawingOf<PineTable>(args, 0) is not { } table) return PineValue.Na;
            string position = StringArg(ctx, args, "position", 1) ?? table.State.Position;
            ctx.Run.Drawings.ReplaceTableAt(position, table);
            table.Change(ctx.Run, s => s with { Position = position });
            return PineValue.Na;
        });
        Register("table.set_bgcolor", (ctx, args) =>
            Set<PineTable, PineTableState>(ctx, args, s => s with { BackgroundColor = ColourArg(ctx, args, "bgcolor", 1) }));
        Register("table.set_frame_color", (ctx, args) =>
            Set<PineTable, PineTableState>(ctx, args, s => s with { FrameColor = ColourArg(ctx, args, "frame_color", 1) }));
        Register("table.set_frame_width", (ctx, args) =>
            Set<PineTable, PineTableState>(ctx, args, s => s with { FrameWidth = IntArg(ctx, args, "frame_width", 1) ?? 0 }));
        Register("table.set_border_color", (ctx, args) =>
            Set<PineTable, PineTableState>(ctx, args, s => s with { BorderColor = ColourArg(ctx, args, "border_color", 1) }));
        Register("table.set_border_width", (ctx, args) =>
            Set<PineTable, PineTableState>(ctx, args, s => s with { BorderWidth = IntArg(ctx, args, "border_width", 1) ?? 0 }));
    }

    private delegate PineTableCell CellChange(in PineCallContext ctx, PineValue[] args, PineTableCell cell);

    private static void RegisterCellSetter(string name, CellChange change)
    {
        Register(name, (ctx, args) =>
        {
            if (DrawingOf<PineTable>(args, 0) is not { } table) return PineValue.Na;
            var (column, row) = CellOf(ctx, args, table, name);
            table.SetCell(ctx.Run, column, row, change(ctx, args, table.Cell(column, row) ?? PineTableCell.Empty));
            return PineValue.Na;
        });
    }

    private static (int Column, int Row) CellOf(in PineCallContext ctx, PineValue[] args, PineTable table,
        string method, string columnName = "column", string rowName = "row")
    {
        int column = IntArg(ctx, args, columnName, 1) ?? -1;
        int row = IntArg(ctx, args, rowName, 2) ?? -1;
        CheckCell(table, method, column, row);
        return (column, row);
    }

    // TradingView stops the script on a cell outside the table (RE10039).
    private static void CheckCell(PineTable table, string method, int column, int row)
    {
        if (column < 0 || column >= table.Columns)
            throw new PineRuntimeException(PineErrorCodes.TableCellOutOfRange,
                $"{method}: column {column.ToString(CultureInfo.InvariantCulture)} is outside the table, which has {Count(table.Columns, "column")}");
        if (row < 0 || row >= table.Rows)
            throw new PineRuntimeException(PineErrorCodes.TableCellOutOfRange,
                $"{method}: row {row.ToString(CultureInfo.InvariantCulture)} is outside the table, which has {Count(table.Rows, "row")}");
    }

    private static string Count(int n, string word) =>
        n.ToString("N0", CultureInfo.InvariantCulture) + " " + word + (n == 1 ? string.Empty : "s");

    // ---- shared ----

    private static PineValue AddDrawing(in PineCallContext ctx, PineDrawing drawing)
    {
        ctx.Run.Drawings.Add(drawing);
        return PineValue.ReferenceValue(drawing);
    }

    private static PineValue CopyDrawing<T>(in PineCallContext ctx, PineValue[] args) where T : PineDrawing
    {
        if (DrawingOf<T>(args, 0) is not { } drawing) return PineValue.Na;
        var store = ctx.Run.Drawings;
        return AddDrawing(ctx, drawing.CopyAs(store.NextSerial(), ctx.Run.BarIndex));
    }

    private static PineValue DeleteDrawing<T>(in PineCallContext ctx, PineValue[] args) where T : PineDrawing
    {
        if (DrawingOf<T>(args, 0) is { } drawing) ctx.Run.Drawings.Delete(drawing);
        return PineValue.Na;
    }

    // A deleted drawing, or na, changes nothing and reads na (probe e, 2026-12-25).
    private static T? DrawingOf<T>(PineValue[] args, int index) where T : PineDrawing =>
        Present(args, index, out var value) && value.Reference is T { IsDeleted: false } drawing ? drawing : null;

    private static PineValue Get<T>(PineValue[] args, Func<T, double> read) where T : PineDrawing =>
        DrawingOf<T>(args, 0) is { } drawing ? PineValue.NumberValue(read(drawing)) : PineValue.Na;

    private static PineValue Set<T, TState>(in PineCallContext ctx, PineValue[] args, Func<TState, TState> change)
        where T : PineDrawing<TState> where TState : class
    {
        if (DrawingOf<T>(args, 0) is { } drawing) drawing.Change(ctx.Run, change);
        return PineValue.Na;
    }

    private static double Number(in PineCallContext ctx, PineValue[] args, string name, int fallback) =>
        Arg(ctx, args, name, fallback, out var value) ? value.Number : double.NaN;

    private static double NumberOrZero(in PineCallContext ctx, PineValue[] args, string name, int fallback)
    {
        double n = Number(ctx, args, name, fallback);
        return double.IsNaN(n) ? 0 : n;
    }

    // x arguments are ints: a bar index or a time.
    private static double BarX(in PineCallContext ctx, PineValue[] args, string name, int fallback) =>
        TruncateOrNa(Number(ctx, args, name, fallback));

    private static double TruncateOrNa(double value) => double.IsNaN(value) ? double.NaN : Math.Truncate(value);

    private static (double X, double Y) PointXy(in PineCallContext ctx, PineValue[] args, string name, bool byTime)
    {
        if (!Arg(ctx, args, name, -1, out var value) || PointOf(value) is not { } point)
            return (double.NaN, double.NaN);
        return (byTime ? point.Time : point.Index, point.Price);
    }

    private static void CheckX(in PineCallContext ctx, string method, string argument, double x, bool byTime)
    {
        if (byTime || double.IsNaN(x)) return;
        int bar = ctx.Run.BarIndex;
        string at = x.ToString("N0", CultureInfo.InvariantCulture);
        if (x > bar + DrawingBarsAhead)
            throw new PineRuntimeException(PineErrorCodes.DrawingTooFarAhead,
                $"{method}: {argument} is bar {at}, more than 500 bars after this one. A drawing placed by bar index can reach at most 500 bars into the future");
        if (x < bar - DrawingBarsBack)
            throw new PineRuntimeException(PineErrorCodes.DrawingTooFarBack,
                $"{method}: {argument} is bar {at}, more than 5,000 bars before this one. To draw that far back, use xloc.bar_time and a time");
    }

    // A colour argument left out takes the function's default; one passed as na means no colour.
    private static uint? ColourOrDefault(in PineCallContext ctx, PineValue[] args, string name, int fallback,
        uint? whenAbsent) =>
        Arg(ctx, args, name, fallback, out var value) ? ColourOf(value) : whenAbsent;

    private static uint? ConstantColour(string name) => ColourOf(ConstantValue(name));

    // v6 sizes are a size.* word or a number of points.
    private static string SizeText(in PineCallContext ctx, PineValue[] args, string name, int fallback,
        string whenAbsent)
    {
        if (!Arg(ctx, args, name, fallback, out var value)) return whenAbsent;
        if (value.Reference is string text) return text;
        return double.IsNaN(value.Number) ? whenAbsent : value.Number.ToString("R", CultureInfo.InvariantCulture);
    }
}
