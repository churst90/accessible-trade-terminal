using AccessibleTrader.Core.PineScript.Semantics;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryOutput()
    {
        Register("plotshape", (ctx, args) => RecordShapeLike(ctx, args, PinePlotKind.Shape));
        Register("plotchar", (ctx, args) => RecordShapeLike(ctx, args, PinePlotKind.Character));
        Register("plotarrow", (ctx, args) => RecordArrow(ctx, args));
        Register("alertcondition", (ctx, args) => RecordAlertCondition(ctx, args));
        Register("hline", (ctx, args) =>
        {
            double price = NumberOrNa(args, 0);
            string title = "Hline";
            if (Present(args, 1, out var titleValue) && titleValue.AsString is { } text)
                title = text;
            ctx.Run.Runner.RecordLevel(ctx.LevelId, title, price);
            return PineValue.Na;
        });
        Register("fill", (ctx, args) => PineValue.Na);
        Register("bgcolor", (ctx, args) => PineValue.Na);
        Register("barcolor", (ctx, args) => PineValue.Na);
    }

    private static string? OutputTitle(PineValue[] args)
    {
        if (Present(args, 1, out var titleValue)) return titleValue.AsString;
        return null;
    }

    private static double BoolPlotValue(PineValue value)
    {
        if (value.IsMissing || double.IsNaN(value.Number)) return 0;
        return value.Number != 0 ? 1 : 0;
    }

    private static PineValue RecordShapeLike(in PineCallContext ctx, PineValue[] args, PinePlotKind kind)
    {
        double value;
        if (!Present(args, 0, out var series))
            value = 0;
        else if (ctx.ArgumentTypes.Length > 0 && ctx.ArgumentTypes[0]?.Kind == PineTypeKind.Bool)
            value = BoolPlotValue(series);
        else
            value = double.IsNaN(series.Number) ? double.NaN : series.Number;
        ctx.Run.Plots.Record(ctx.PlotId, OutputTitle(args), ctx.Run.BarIndex, value, kind);
        return PineValue.Na;
    }

    private static PineValue RecordArrow(in PineCallContext ctx, PineValue[] args)
    {
        double value = NumberOrNa(args, 0);
        ctx.Run.Plots.Record(ctx.PlotId, OutputTitle(args), ctx.Run.BarIndex, value, PinePlotKind.Arrow);
        return PineValue.Na;
    }

    private static PineValue RecordAlertCondition(in PineCallContext ctx, PineValue[] args)
    {
        double value = 0;
        if (Present(args, 0, out var condition))
            value = BoolPlotValue(condition);
        ctx.Run.Plots.Record(ctx.PlotId, OutputTitle(args), ctx.Run.BarIndex, value,
            PinePlotKind.AlertCondition);
        return PineValue.Na;
    }
}
