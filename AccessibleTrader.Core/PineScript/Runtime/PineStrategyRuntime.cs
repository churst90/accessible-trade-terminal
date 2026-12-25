using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal static class PineStrategyRuntime
{
    public static bool IsSupportedValueName(string name) => name is
        "strategy.position_size" or "strategy.position_avg_price" or "strategy.position_entry_name"
        or "strategy.equity" or "strategy.netprofit" or "strategy.openprofit"
        or "strategy.initial_capital" or "strategy.opentrades" or "strategy.closedtrades"
        or "strategy.wintrades" or "strategy.losstrades" or "strategy.eventrades"
        or "strategy.grossprofit" or "strategy.grossloss"
        or "strategy.max_drawdown" or "strategy.max_runup";

    // The calls that place, change or cancel orders, or set risk rules.
    public static bool IsCommand(string name) => name is
        "strategy.entry" or "strategy.order" or "strategy.exit" or "strategy.close" or "strategy.close_all"
        or "strategy.cancel" or "strategy.cancel_all"
        || name.StartsWith("strategy.risk.", StringComparison.Ordinal);

    public static PineValue ReadVariable(PineRunContext run, string name)
    {
        var ctx = run.StrategyContext
            ?? throw MissingContext(name);
        double equity = ctx.Equity + ctx.OpenProfit;
        switch (name)
        {
            case "strategy.position_size":
                return PineValue.NumberValue(ctx.PositionSize);
            case "strategy.position_avg_price":
                return ctx.PositionSize == 0 ? PineValue.Na : PineValue.NumberValue(ctx.AveragePrice);
            case "strategy.position_entry_name":
                return ctx.PositionSize == 0 || ctx.OpenTrades.Count == 0
                    ? PineValue.StringValue("")
                    : PineValue.StringValue(ctx.OpenTrades[0].EntryId);
            case "strategy.equity":
                return PineValue.NumberValue(equity);
            case "strategy.netprofit":
                return PineValue.NumberValue(ctx.Equity - ctx.Properties.Capital);
            case "strategy.openprofit":
                return PineValue.NumberValue(ctx.OpenProfit);
            case "strategy.initial_capital":
                return PineValue.NumberValue(ctx.Properties.Capital);
            case "strategy.opentrades":
                return PineValue.NumberValue(ctx.OpenTrades.Count);
            case "strategy.closedtrades":
                return PineValue.NumberValue(ctx.ClosedTrades.Count);
            case "strategy.wintrades":
                return PineValue.NumberValue(ctx.ClosedTrades.Count(t => (t.Pnl ?? 0) > 0));
            case "strategy.losstrades":
                return PineValue.NumberValue(ctx.ClosedTrades.Count(t => (t.Pnl ?? 0) < 0));
            case "strategy.eventrades":
                return PineValue.NumberValue(ctx.ClosedTrades.Count(t => (t.Pnl ?? 0) == 0));
            case "strategy.grossprofit":
                return PineValue.NumberValue(ctx.ClosedTrades.Where(t => (t.Pnl ?? 0) > 0).Sum(t => t.Pnl!.Value));
            case "strategy.grossloss":
                return PineValue.NumberValue(ctx.ClosedTrades.Where(t => (t.Pnl ?? 0) < 0).Sum(t => -(t.Pnl!.Value)));
            case "strategy.max_drawdown":
                return PineValue.NumberValue(run.StrategyMaxDrawdown);
            case "strategy.max_runup":
                return PineValue.NumberValue(run.StrategyMaxRunup);
            default:
                throw new PineRuntimeException(PineErrorCodes.ScriptError, $"{name} is not available yet.");
        }
    }

    internal static PineRuntimeException MissingContext(string name) =>
        new(PineErrorCodes.ScriptError, $"{name} can only be used in a strategy script.");
}

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryStrategy()
    {
        Register("strategy", (ctx, args) =>
        {
            ApplyDrawingLimits(ctx, args);
            return PineValue.Na;
        });
        Register("strategy.entry", (ctx, args) => StrategyEntry(ctx, args));
        Register("strategy.exit", (ctx, args) => StrategyExit(ctx, args));
        Register("strategy.close", (ctx, args) => StrategyClose(ctx, args));
        Register("strategy.close_all", (ctx, args) => StrategyCloseAll(ctx, args));
        Register("strategy.cancel", (ctx, args) => StrategyCancel(ctx, args));
        Register("strategy.cancel_all", (ctx, args) => StrategyCancelAll(ctx, args));
        Register("strategy.risk.max_intraday_loss", (ctx, args) =>
            StrategyRiskLimit(ctx, args, "strategy.risk.max_intraday_loss", RiskLimitKind.MaxIntradayLoss));
        Register("strategy.risk.max_drawdown", (ctx, args) =>
            StrategyRiskLimit(ctx, args, "strategy.risk.max_drawdown", RiskLimitKind.MaxDrawdown));

        Register("strategy.opentrades.entry_id", (ctx, args) => StrategyTradeValue(ctx, args, "opentrades", "entry_id"));
        Register("strategy.opentrades.entry_price", (ctx, args) => StrategyTradeValue(ctx, args, "opentrades", "entry_price"));
        Register("strategy.opentrades.entry_time", (ctx, args) => StrategyTradeValue(ctx, args, "opentrades", "entry_time"));
        Register("strategy.opentrades.entry_bar_index", (ctx, args) => StrategyTradeValue(ctx, args, "opentrades", "entry_bar_index"));
        Register("strategy.opentrades.entry_comment", (ctx, args) => StrategyTradeValue(ctx, args, "opentrades", "entry_comment"));
        Register("strategy.opentrades.profit", (ctx, args) => StrategyTradeValue(ctx, args, "opentrades", "profit"));
        Register("strategy.opentrades.size", (ctx, args) => StrategyTradeValue(ctx, args, "opentrades", "size"));
        Register("strategy.opentrades.commission", (ctx, args) => StrategyTradeValue(ctx, args, "opentrades", "commission"));

        Register("strategy.closedtrades.entry_id", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "entry_id"));
        Register("strategy.closedtrades.entry_price", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "entry_price"));
        Register("strategy.closedtrades.entry_time", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "entry_time"));
        Register("strategy.closedtrades.entry_bar_index", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "entry_bar_index"));
        Register("strategy.closedtrades.entry_comment", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "entry_comment"));
        Register("strategy.closedtrades.exit_id", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "exit_id"));
        Register("strategy.closedtrades.exit_price", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "exit_price"));
        Register("strategy.closedtrades.exit_time", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "exit_time"));
        Register("strategy.closedtrades.exit_bar_index", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "exit_bar_index"));
        Register("strategy.closedtrades.exit_comment", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "exit_comment"));
        Register("strategy.closedtrades.profit", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "profit"));
        Register("strategy.closedtrades.size", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "size"));
        Register("strategy.closedtrades.commission", (ctx, args) => StrategyTradeValue(ctx, args, "closedtrades", "commission"));
    }

    private static IStrategyContext StrategyContextOrThrow(in PineCallContext ctx, string name) =>
        ctx.Run.StrategyContext ?? throw PineStrategyRuntime.MissingContext(name);

    private static bool WhenAllows(in PineCallContext ctx, PineValue[] args)
    {
        int index = ParameterIndex(ctx, "when", -1);
        if (index < 0 || !Present(args, index, out var value)) return true;
        return PineOps.Truthy(value);
    }

    private static double? OptionalNumber(in PineCallContext ctx, PineValue[] args, string name, int fallback)
    {
        int index = ParameterIndex(ctx, name, fallback);
        if (!Present(args, index, out var value)) return null;
        if (IsNa(ctx, index, value)) return null;
        if (double.IsNaN(value.Number)) return null;
        return value.Number;
    }

    private static double EffectiveMintick(in PineCallContext ctx) => ctx.Options.KnownMinTick ?? double.NaN;

    private static double? TickDistance(in PineCallContext ctx, PineValue[] args, string name, int fallback)
    {
        double? ticks = OptionalNumber(ctx, args, name, fallback);
        if (ticks is null) return null;
        double tick = EffectiveMintick(ctx);
        if (double.IsNaN(tick))
            throw new PineRuntimeException(PineErrorCodes.ScriptError,
                $"{name} is given in ticks and this symbol's tick size is not known.");
        return ticks.Value * tick;
    }

    private static string? NonEmptyString(in PineCallContext ctx, PineValue[] args, string name, int fallback)
    {
        string? text = StringArg(ctx, args, name, fallback);
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static PineValue StrategyEntry(in PineCallContext ctx, PineValue[] args)
    {
        var context = StrategyContextOrThrow(ctx, "strategy.entry");
        if (!WhenAllows(ctx, args)) return PineValue.Na;
        string id = StringArg(ctx, args, "id", 0) ?? "";
        string? direction = StringArg(ctx, args, "direction", 1);
        OrderSide side = direction switch
        {
            "long" => OrderSide.Buy,
            "short" => OrderSide.Sell,
            _ => throw new PineRuntimeException(PineErrorCodes.ScriptError,
                "strategy.entry direction must be strategy.long or strategy.short."),
        };
        double? qty = OptionalNumber(ctx, args, "qty", 2);
        double? limit = OptionalNumber(ctx, args, "limit", 3);
        double? stop = OptionalNumber(ctx, args, "stop", 4);
        string? ocaName = NonEmptyString(ctx, args, "oca_name", 5);
        string? ocaType = StringArg(ctx, args, "oca_type", 6) ?? "none";
        string? comment = NonEmptyString(ctx, args, "comment", 7);
        string? group = ocaName is null || ocaType == "none" ? null : ocaName;
        OcaType type = ocaType == "reduce" ? OcaType.Reduce : OcaType.Cancel;
        ctx.Run.RememberStrategyOrderId(id);
        context.Entry(new EntryOrder(id, side, qty, limit, stop, group, comment, type));
        return PineValue.Na;
    }

    private static PineValue StrategyExit(in PineCallContext ctx, PineValue[] args)
    {
        var context = StrategyContextOrThrow(ctx, "strategy.exit");
        if (!WhenAllows(ctx, args)) return PineValue.Na;
        string id = StringArg(ctx, args, "id", 0) ?? "";
        string fromEntry = StringArg(ctx, args, "from_entry", 1) ?? "";
        double? qty = OptionalNumber(ctx, args, "qty", 2);
        double? qtyPercent = OptionalNumber(ctx, args, "qty_percent", 3);
        double? profitTicks = OptionalNumber(ctx, args, "profit", 4);
        double? limit = OptionalNumber(ctx, args, "limit", 5);
        double? lossTicks = OptionalNumber(ctx, args, "loss", 6);
        double? stop = OptionalNumber(ctx, args, "stop", 7);
        double? trailPrice = OptionalNumber(ctx, args, "trail_price", 8);
        double? trailPoints = OptionalNumber(ctx, args, "trail_points", 9);
        double? trailOffset = OptionalNumber(ctx, args, "trail_offset", 10);
        string? ocaName = NonEmptyString(ctx, args, "oca_name", 11);
        string? comment = NonEmptyString(ctx, args, "comment", 12);

        double? profitDistance = profitTicks is null ? null : TickDistance(ctx, args, "profit", 4);
        double? lossDistance = lossTicks is null ? null : TickDistance(ctx, args, "loss", 6);
        TrailSpec? trail = null;
        if (trailPrice is not null || trailPoints is not null || trailOffset is not null)
        {
            trail = new TrailSpec(
                ActivationPrice: trailPrice,
                OffsetPrice: trailOffset is null ? null : TickDistance(ctx, args, "trail_offset", 10),
                AtrMultiple: null,
                ActivationDistance: trailPoints is null ? null : TickDistance(ctx, args, "trail_points", 9));
        }

        if (limit is null && stop is null && profitDistance is null && lossDistance is null && trail is null)
            return PineValue.Na;

        double portion = (qtyPercent ?? 100) / 100.0;
        ctx.Run.RememberStrategyOrderId(id);
        context.Exit(new ExitOrder(
            id, fromEntry, limit, stop, trail, portion, ocaName, StopAdjustOnTp1.None,
            qty, profitDistance, lossDistance, comment));
        return PineValue.Na;
    }

    private static PineValue StrategyClose(in PineCallContext ctx, PineValue[] args)
    {
        var context = StrategyContextOrThrow(ctx, "strategy.close");
        if (!WhenAllows(ctx, args)) return PineValue.Na;
        if (BoolArg(ctx, args, "immediately", 5))
            throw new PineRuntimeException(PineErrorCodes.ScriptError, "immediately is not available yet.");
        string id = StringArg(ctx, args, "id", 0) ?? "";
        string? comment = NonEmptyString(ctx, args, "comment", 1);
        double? qty = OptionalNumber(ctx, args, "qty", 2);
        double? qtyPercent = OptionalNumber(ctx, args, "qty_percent", 3);
        context.Close(new CloseOrder(
            "close " + id,
            (qtyPercent ?? 100) / 100.0,
            comment ?? ("Close entry(s) order " + id),
            FromEntry: id,
            Quantity: qty));
        return PineValue.Na;
    }

    private static PineValue StrategyCloseAll(in PineCallContext ctx, PineValue[] args)
    {
        var context = StrategyContextOrThrow(ctx, "strategy.close_all");
        if (!WhenAllows(ctx, args)) return PineValue.Na;
        if (BoolArg(ctx, args, "immediately", 2))
            throw new PineRuntimeException(PineErrorCodes.ScriptError, "immediately is not available yet.");
        string? comment = NonEmptyString(ctx, args, "comment", 0);
        // TradingView's own name for the exit, as strategy.close's is "Close entry(s) order <id>".
        context.CloseAll(comment ?? "Close position order");
        return PineValue.Na;
    }

    /// <summary>
    /// <c>strategy.risk.max_intraday_loss</c> and <c>strategy.risk.max_drawdown</c>. A script calls them on every
    /// bar; the broker keeps the latest of each. <c>alert_message</c> is kept with the limit, nothing sends it yet.
    /// </summary>
    private static PineValue StrategyRiskLimit(in PineCallContext ctx, PineValue[] args, string name, RiskLimitKind kind)
    {
        var context = StrategyContextOrThrow(ctx, name);
        double? value = OptionalNumber(ctx, args, "value", 0);
        string? type = StringArg(ctx, args, "type", 1);
        RiskLimitUnit unit = type switch
        {
            "cash" => RiskLimitUnit.Cash,
            "percent_of_equity" => RiskLimitUnit.PercentOfEquity,
            _ => throw new PineRuntimeException(PineErrorCodes.ScriptError,
                $"{name} type must be strategy.cash or strategy.percent_of_equity."),
        };
        if (value is null) return PineValue.Na;
        // The day is the symbol's, as TradingView counts it, whatever broker the strategy runs on.
        context.SetRiskLimit(new RiskLimit(kind, value.Value, unit, NonEmptyString(ctx, args, "alert_message", 2),
            PineTimeZones.FindZone(PineTimeZones.EffectiveTimeZone(ctx.Options))));
        return PineValue.Na;
    }

    private static PineValue StrategyCancel(in PineCallContext ctx, PineValue[] args)
    {
        var context = StrategyContextOrThrow(ctx, "strategy.cancel");
        if (!WhenAllows(ctx, args)) return PineValue.Na;
        string id = StringArg(ctx, args, "id", 0) ?? "";
        context.Cancel(new CancelOrder(id));
        return PineValue.Na;
    }

    private static PineValue StrategyCancelAll(in PineCallContext ctx, PineValue[] args)
    {
        var context = StrategyContextOrThrow(ctx, "strategy.cancel_all");
        if (!WhenAllows(ctx, args)) return PineValue.Na;
        foreach (string id in ctx.Run.StrategyOrderIds.ToList())
            context.Cancel(new CancelOrder(id));
        return PineValue.Na;
    }

    private static PineValue StrategyTradeValue(in PineCallContext ctx, PineValue[] args,
        string kind, string field)
    {
        string name = "strategy." + kind + "." + field;
        var context = StrategyContextOrThrow(ctx, name);
        if (!Present(args, 0, out var indexValue)) return PineValue.Na;
        if (double.IsNaN(indexValue.Number)) return PineValue.Na;
        int index = (int)Math.Truncate(indexValue.Number);
        var trades = kind == "opentrades" ? context.OpenTrades : context.ClosedTrades;
        if (index < 0 || index >= trades.Count) return PineValue.Na;
        var t = trades[index];
        double signedSize = t.Side == OrderSide.Buy ? t.Quantity : -t.Quantity;
        switch (field)
        {
            case "entry_id": return PineValue.StringValue(t.EntryId);
            case "entry_price": return PineValue.NumberValue(t.EntryPrice);
            case "entry_time": return PineValue.NumberValue(ToMs(t.EntryTime));
            case "entry_bar_index": return PineValue.NumberValue(t.EntryBarIndex);
            case "entry_comment": return PineValue.StringValue(t.EntryComment ?? "");
            case "exit_id": return t.ExitId is null ? PineValue.Na : PineValue.StringValue(t.ExitId);
            case "exit_price": return t.ExitPrice.HasValue ? PineValue.NumberValue(t.ExitPrice.Value) : PineValue.Na;
            case "exit_time": return t.ExitTime.HasValue ? PineValue.NumberValue(ToMs(t.ExitTime.Value)) : PineValue.Na;
            case "exit_bar_index": return t.ExitBarIndex.HasValue ? PineValue.NumberValue(t.ExitBarIndex.Value) : PineValue.Na;
            case "exit_comment": return PineValue.StringValue(t.ExitComment ?? "");
            case "profit":
                if (t.Pnl.HasValue) return PineValue.NumberValue(t.Pnl.Value);
                if (kind == "closedtrades") return PineValue.Na;
                double move = t.Side == OrderSide.Buy
                    ? ctx.Run.CurrentBar.Close - t.EntryPrice
                    : t.EntryPrice - ctx.Run.CurrentBar.Close;
                return PineValue.NumberValue(move * t.Quantity - t.Commission);
            case "size":
                return PineValue.NumberValue(signedSize);
            case "commission":
                return PineValue.NumberValue(t.Commission);
            default:
                throw new PineRuntimeException(PineErrorCodes.ScriptError, $"{name} is not available yet.");
        }
    }

    private static double ToMs(DateTime time) =>
        new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
}
