using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.Strategies;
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
        or "strategy.max_drawdown" or "strategy.max_runup"
        or "strategy.netprofit_percent" or "strategy.grossprofit_percent" or "strategy.grossloss_percent"
        or "strategy.openprofit_percent" or "strategy.avg_trade" or "strategy.avg_trade_percent"
        or "strategy.avg_winning_trade" or "strategy.avg_winning_trade_percent"
        or "strategy.avg_losing_trade" or "strategy.avg_losing_trade_percent"
        or "strategy.max_drawdown_percent" or "strategy.max_runup_percent"
        or "strategy.max_contracts_held_all" or "strategy.max_contracts_held_long" or "strategy.max_contracts_held_short"
        or "strategy.closedtrades.first_index" or "strategy.opentrades.capital_held"
        or "strategy.account_currency" or "strategy.margin_liquidation_price";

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
                return PineValue.NumberValue(GrossLoss(ctx));
            case "strategy.max_drawdown":
                return PineValue.NumberValue(Stats(ctx)?.MaxDrawdown ?? run.StrategyMaxDrawdown);
            case "strategy.max_runup":
                return PineValue.NumberValue(Stats(ctx)?.MaxRunup ?? run.StrategyMaxRunup);
            case "strategy.max_drawdown_percent":
                return Stats(ctx) is { } dd ? PineValue.NumberValue(dd.MaxDrawdownPercent) : PineValue.Na;
            case "strategy.max_runup_percent":
                return Stats(ctx) is { } ru ? PineValue.NumberValue(ru.MaxRunupPercent) : PineValue.Na;
            case "strategy.max_contracts_held_all":
                return Stats(ctx) is { } all ? PineValue.NumberValue(all.MaxHeldAll) : PineValue.Na;
            case "strategy.max_contracts_held_long":
                return Stats(ctx) is { } hl ? PineValue.NumberValue(hl.MaxHeldLong) : PineValue.Na;
            case "strategy.max_contracts_held_short":
                return Stats(ctx) is { } hs ? PineValue.NumberValue(hs.MaxHeldShort) : PineValue.Na;
            case "strategy.netprofit_percent":
                return PercentOfCapital(ctx, ctx.Equity - ctx.Properties.Capital);
            case "strategy.grossprofit_percent":
                return PercentOfCapital(ctx, GrossProfit(ctx));
            case "strategy.grossloss_percent":
                return PercentOfCapital(ctx, GrossLoss(ctx));
            case "strategy.openprofit_percent":
                // Of the realised equity: the capital and the net profit (probe s1, every bar).
                return ctx.Equity != 0 ? PineValue.NumberValue(ctx.OpenProfit / ctx.Equity * 100.0) : PineValue.Na;
            case "strategy.avg_trade":
                return Average(ctx.ClosedTrades.Count, ctx.Equity - ctx.Properties.Capital);
            case "strategy.avg_trade_percent":
                return AveragePercent(ctx.ClosedTrades);
            case "strategy.avg_winning_trade":
                return Average(ctx.ClosedTrades.Count(t => (t.Pnl ?? 0) > 0), GrossProfit(ctx));
            case "strategy.avg_winning_trade_percent":
                return AveragePercent(ctx.ClosedTrades.Where(t => (t.Pnl ?? 0) > 0).ToList());
            case "strategy.avg_losing_trade":
                return Average(ctx.ClosedTrades.Count(t => (t.Pnl ?? 0) < 0), GrossLoss(ctx));
            case "strategy.avg_losing_trade_percent":
                return AveragePercent(ctx.ClosedTrades.Where(t => (t.Pnl ?? 0) < 0).ToList());
            case "strategy.closedtrades.first_index":
                // TradingView drops the oldest closed trades past its limit; the terminal keeps them all.
                return PineValue.NumberValue(0);
            case "strategy.opentrades.capital_held":
                return CapitalHeld(ctx);
            case "strategy.account_currency":
                return run.Options.SymbolInfo?.Currency is { Length: > 0 } currency
                    ? PineValue.StringValue(currency) : PineValue.Na;
            case "strategy.margin_liquidation_price":
                return LiquidationPrice(ctx);
            default:
                throw new PineRuntimeException(PineErrorCodes.ScriptError, $"{name} is not available yet.");
        }
    }

    private static StrategyStatistics? Stats(IStrategyContext ctx) => (ctx as IStrategyStatisticsSource)?.Statistics;

    private static double GrossProfit(IStrategyContext ctx) =>
        ctx.ClosedTrades.Where(t => (t.Pnl ?? 0) > 0).Sum(t => t.Pnl!.Value);

    // TradingView's gross loss counts the entry commissions of the trades still open, so that the net
    // profit (which has paid them) is the gross profit less the gross loss (probe s1, every bar).
    private static double GrossLoss(IStrategyContext ctx) =>
        ctx.ClosedTrades.Where(t => (t.Pnl ?? 0) < 0).Sum(t => -(t.Pnl!.Value)) + ctx.OpenTrades.Sum(t => t.Commission);

    private static PineValue PercentOfCapital(IStrategyContext ctx, double money) =>
        ctx.Properties.Capital != 0 ? PineValue.NumberValue(money / ctx.Properties.Capital * 100.0) : PineValue.Na;

    private static PineValue Average(int count, double total) =>
        count > 0 ? PineValue.NumberValue(total / count) : PineValue.Na;

    private static PineValue AveragePercent(IReadOnlyList<TradeInfo> trades) =>
        trades.Count > 0 ? PineValue.NumberValue(trades.Average(t => Percent(t, t.Pnl ?? 0))) : PineValue.Na;

    // A trade's money as a percent of what it cost to open: its quantity at the entry price and the
    // entry's commission (TradingView's trade list, probes s1 and s2).
    internal static double Percent(TradeInfo t, double money)
    {
        double cost = t.Quantity * t.EntryPrice + t.EntryCommission;
        return cost != 0 ? money / cost * 100.0 : 0.0;
    }

    // The close an open trade is marked at: on the tick under the TradingView rules.
    internal static double MarkPrice(in PineCallContext ctx, IStrategyContext context)
    {
        double close = ctx.Run.CurrentBar.Close;
        return context.Properties.FillRules == FillRules.TradingView
            ? TradingViewFillModel.ToTick(close, context.Properties.Mintick)
            : close;
    }

    // An open trade's result if it closed at the mark: the move, less the entry's commission and the
    // exit's at the mark. TradingView's opentrades.profit_percent takes this (probes s1 and s2, every bar).
    internal static double OpenResultAfterExit(TradeInfo t, double mark, StrategyProperties props)
    {
        double move = (t.Side == OrderSide.Buy ? mark - t.EntryPrice : t.EntryPrice - mark) * t.Quantity;
        double exitCommission = props.CommissionKind switch
        {
            CommissionKind.Percent => t.Quantity * mark * props.CommissionRate,
            CommissionKind.PerUnit => t.Quantity * props.CommissionRate,
            _ => props.CommissionRate,
        };
        return move - t.EntryCommission - exitCommission;
    }

    // The money the open trades tie up: each one's quantity at its entry price times its side's margin.
    // With no margin on either side (margin_long=0, margin_short=0) TradingView gives na (probe s1).
    private static PineValue CapitalHeld(IStrategyContext ctx)
    {
        var props = ctx.Properties;
        if (props.MarginLong <= 0 && props.MarginShort <= 0) return PineValue.Na;
        return PineValue.NumberValue(ctx.OpenTrades.Sum(t =>
            t.Quantity * t.EntryPrice * (t.Side == OrderSide.Buy ? props.MarginLong : props.MarginShort) / 100.0));
    }

    // The price at which the equity would no longer cover the margin of the open position: with the
    // realised equity E, the open quantity Q, the sum of quantity times entry price C and the margin m,
    // a short is called at (E + C) / (Q (1 + m)) and a long at (C - E) / (Q (1 - m)), on the tick away
    // from the position. Probe s2 (a short at 100 percent margin) matches it, rounded up, on every bar;
    // other margins are not compared. A long at 100 percent margin cannot be called: na.
    private static PineValue LiquidationPrice(IStrategyContext ctx)
    {
        var props = ctx.Properties;
        var open = ctx.OpenTrades;
        if (open.Count == 0) return PineValue.Na;
        bool longSide = open[0].Side == OrderSide.Buy;
        double margin = (longSide ? props.MarginLong : props.MarginShort) / 100.0;
        if (margin <= 0) return PineValue.Na;
        double quantity = open.Sum(t => t.Quantity);
        double cost = open.Sum(t => t.Quantity * t.EntryPrice);
        if (!(quantity > 0)) return PineValue.Na;
        double price;
        if (longSide)
        {
            if (margin >= 1) return PineValue.Na;
            price = (cost - ctx.Equity) / (quantity * (1 - margin));
            if (!(price > 0)) return PineValue.Na;
            price = OnTickAway(price, props.Mintick, up: false);
        }
        else
        {
            price = (ctx.Equity + cost) / (quantity * (1 + margin));
            price = OnTickAway(price, props.Mintick, up: true);
        }
        return PineValue.NumberValue(price);
    }

    // A plain ceiling or floor to the tick. Not the fill rounding's float-tick snap: 208163.0001 is
    // 208164 (probe s2, 18 bars), where the snap would make it 208163.
    private static double OnTickAway(double price, double tick, bool up)
    {
        if (!(tick > 0)) return price;
        double ticks = price / tick;
        return (up ? Math.Ceiling(ticks - 1e-9) : Math.Floor(ticks + 1e-9)) * tick;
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
        foreach (string kind in new[] { "opentrades", "closedtrades" })
            foreach (string field in new[] { "profit_percent", "max_runup", "max_runup_percent", "max_drawdown", "max_drawdown_percent" })
            {
                string k = kind, f = field;
                Register($"strategy.{k}.{f}", (ctx, args) => StrategyTradeValue(ctx, args, k, f));
            }
        Register("strategy.default_entry_qty", (ctx, args) => StrategyDefaultEntryQty(ctx, args));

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

    // The quantity a default-sized entry would get at a price. Percent of equity takes strategy.equity as
    // it stands, under the TradingView rules as TradingView sizes (probe s2, every bar at the open and
    // the close); a fixed size is itself; a risk-to-stop size has no stop to work from, so na.
    private static PineValue StrategyDefaultEntryQty(in PineCallContext ctx, PineValue[] args)
    {
        var context = StrategyContextOrThrow(ctx, "strategy.default_entry_qty");
        if (!Present(args, 0, out var priceValue) || !double.IsFinite(priceValue.Number) || priceValue.Number <= 0)
            return PineValue.Na;
        double price = priceValue.Number;
        var props = context.Properties;
        double equity = context.Equity + context.OpenProfit;
        return props.SizeMode switch
        {
            SizeMode.FixedQuantity => PineValue.NumberValue(props.SizeValue),
            SizeMode.FixedCash => PineValue.NumberValue(props.SizeValue / price),
            SizeMode.PercentOfEquity when props.FillRules == FillRules.TradingView => PineValue.NumberValue(
                TradingViewSizing.QuantityFromEquity(equity, TradingViewFillModel.ToTick(price, props.Mintick), props.SizeValue, props)),
            SizeMode.PercentOfEquity => PineValue.NumberValue(equity * props.SizeValue / 100.0 / price),
            _ => PineValue.Na,
        };
    }

    private static PineValue StrategyTradeValue(in PineCallContext ctx, PineValue[] args,
        string kind, string field)
    {
        string name = "strategy." + kind + "." + field;
        var context = StrategyContextOrThrow(ctx, name);
        // TradingView gives 0, not na, for these at a trade that is not there (probes s1 and s2: the
        // last closed trade before any has closed, the first open trade when flat).
        var missing = field is "profit_percent" or "max_runup" or "max_runup_percent" or "max_drawdown" or "max_drawdown_percent"
            ? PineValue.NumberValue(0) : PineValue.Na;
        if (!Present(args, 0, out var indexValue)) return missing;
        if (double.IsNaN(indexValue.Number)) return missing;
        int index = (int)Math.Truncate(indexValue.Number);
        var trades = kind == "opentrades" ? context.OpenTrades : context.ClosedTrades;
        if (index < 0 || index >= trades.Count) return missing;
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
            case "profit_percent":
                return PineValue.NumberValue(PineStrategyRuntime.Percent(t, t.Pnl ?? PineStrategyRuntime.OpenResultAfterExit(t, PineStrategyRuntime.MarkPrice(ctx, context), context.Properties)));
            case "max_runup": return PineValue.NumberValue(t.MaxRunup);
            case "max_runup_percent": return PineValue.NumberValue(PineStrategyRuntime.Percent(t, t.MaxRunup));
            case "max_drawdown": return PineValue.NumberValue(t.MaxDrawdown);
            case "max_drawdown_percent": return PineValue.NumberValue(PineStrategyRuntime.Percent(t, t.MaxDrawdown));
            default:
                throw new PineRuntimeException(PineErrorCodes.ScriptError, $"{name} is not available yet.");
        }
    }

    private static double ToMs(DateTime time) =>
        new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
}
