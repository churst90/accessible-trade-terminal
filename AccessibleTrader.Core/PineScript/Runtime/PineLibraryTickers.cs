namespace AccessibleTrader.Core.PineScript.Runtime;

// The ticker.* functions build ticker ids (PineTickerId) for request.security to read.
public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryTickers()
    {
        Register("ticker.new", (ctx, args) =>
        {
            string prefix = StringArg(ctx, args, "prefix", 0) ?? "";
            string? ticker = StringArg(ctx, args, "ticker", 1);
            if (ticker is null) return PineValue.Na;
            var id = new PineTickerId { Symbol = prefix + ":" + ticker };
            return Ticker(Modified(ctx, args, id, 2));
        });
        Register("ticker.modify", (ctx, args) =>
        {
            if (TickerArg(ctx, args, "tickerid", 0) is not { } id) return PineValue.Na;
            return Ticker(Modified(ctx, args, id, 1));
        });
        Register("ticker.standard", (ctx, args) =>
        {
            var id = TickerArg(ctx, args, "symbol", 0) ?? ChartTicker(ctx);
            return id is null ? PineValue.Na : PineValue.StringValue(id.Symbol);
        });
        Register("ticker.inherit", (ctx, args) =>
        {
            if (TickerArg(ctx, args, "from_tickerid", 0) is not { } source ||
                TickerArg(ctx, args, "symbol", 1) is not { } symbol) return PineValue.Na;
            return Ticker(source with { Symbol = symbol.Symbol });
        });
        Register("ticker.heikinashi", (ctx, args) =>
            TickerArg(ctx, args, "symbol", 0) is { } id
                ? Ticker(id with { Type = PineTickerId.HeikinAshiType, Inputs = "{}" })
                : PineValue.Na);
        Register("ticker.renko", (ctx, args) => Bricks(ctx, args, "renko",
            ("style", 1), ("param", 2), ("request_wicks", 3), ("source", 4)));
        Register("ticker.kagi", (ctx, args) => Bricks(ctx, args, "kagi", ("reversal", 1)));
        Register("ticker.linebreak", (ctx, args) => Bricks(ctx, args, "linebreak", ("number_of_lines", 1)));
        Register("ticker.pointfigure", (ctx, args) => Bricks(ctx, args, "pointfigure",
            ("source", 1), ("style", 2), ("param", 3), ("reversal", 4)));
    }

    private static PineValue Ticker(PineTickerId id) => PineValue.StringValue(id.ToString());

    private static PineTickerId? TickerArg(in PineCallContext ctx, PineValue[] args, string name, int fallback) =>
        StringArg(ctx, args, name, fallback) is { } text ? PineTickerId.Parse(text) : null;

    private static PineTickerId? ChartTicker(in PineCallContext ctx) =>
        PineLibraryValues.Read(ctx.Run, "syminfo.tickerid").AsString is { } text ? PineTickerId.Parse(text) : null;

    // The session, adjustment, backadjustment and settlement_as_close arguments, from position `first` on.
    private static PineTickerId Modified(in PineCallContext ctx, PineValue[] args, PineTickerId id, int first) =>
        id.Modify(
            StringArg(ctx, args, "session", first),
            StringArg(ctx, args, "adjustment", first + 1),
            StringArg(ctx, args, "backadjustment", first + 2),
            StringArg(ctx, args, "settlement_as_close", first + 3));

    private static PineValue Bricks(in PineCallContext ctx, PineValue[] args, string type,
        params (string Name, int Index)[] inputs)
    {
        if (TickerArg(ctx, args, "symbol", 0) is not { } id) return PineValue.Na;
        var parts = new List<string>();
        foreach (var (name, index) in inputs)
        {
            if (!Arg(ctx, args, name, index, out var value)) continue;
            string json = value.Reference is string text ? System.Text.Json.JsonSerializer.Serialize(text)
                : double.IsNaN(value.Number) ? "null" : PineTickerId.Number(value.Number);
            parts.Add(System.Text.Json.JsonSerializer.Serialize(name) + ":" + json);
        }
        return Ticker(id with { Type = type, Inputs = "{" + string.Join(",", parts) + "}" });
    }
}
