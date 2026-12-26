using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal static class PineLibraryValues
{
    public static bool IsLibraryValueName(string name) =>
        name is "time_close" or "time_tradingday" or "timenow" or "last_bar_index" or "last_bar_time"
            or "ask" or "bid" or "aggressor_side"
            or "year" or "month" or "weekofyear" or "dayofmonth" or "dayofweek"
            or "hour" or "minute" or "second" or "runtime.calculation.mode"
            or "line.all" or "label.all" or "box.all" or "linefill.all" or "polyline.all" or "table.all"
        || name.StartsWith("syminfo.", StringComparison.Ordinal)
        || name.StartsWith("timeframe.", StringComparison.Ordinal)
        || name.StartsWith("session.", StringComparison.Ordinal)
        || name.StartsWith("chart.", StringComparison.Ordinal);

    public static PineValue Read(PineRunContext run, string name)
    {
        var options = run.Options;
        switch (name)
        {
            case "line.all": return PineBuiltinRegistry.AllDrawings(run, PineDrawingKind.Line);
            case "label.all": return PineBuiltinRegistry.AllDrawings(run, PineDrawingKind.Label);
            case "box.all": return PineBuiltinRegistry.AllDrawings(run, PineDrawingKind.Box);
            case "linefill.all": return PineBuiltinRegistry.AllDrawings(run, PineDrawingKind.Linefill);
            case "polyline.all": return PineBuiltinRegistry.AllDrawings(run, PineDrawingKind.Polyline);
            case "table.all": return PineBuiltinRegistry.AllDrawings(run, PineDrawingKind.Table);
            case "time_close":
            {
                var chart = PineSessions.ParseTimeframe(options.TimeframePeriod);
                string session = PineSessions.DefaultSessionString(options);
                string zone = PineTimeZones.EffectiveTimeZone(options);
                return PineValue.NumberValue(PineBuiltinRegistry.BarCloseMs(
                    run.CurrentBar.Time, chart.Seconds, session, zone));
            }
            case "time_tradingday":
            {
                string session = PineSessions.DefaultSessionString(options);
                string zone = PineTimeZones.EffectiveTimeZone(options);
                return PineValue.NumberValue(PineSessions.TradingDayMs(run.CurrentBar.Time, session, zone));
            }
            case "timenow":
                return PineValue.NumberValue(options.Now ??
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            case "last_bar_index":
                return PineValue.NumberValue(run.LastBarIndex >= 0 ? run.LastBarIndex : run.BarIndex);
            case "last_bar_time":
                return PineValue.NumberValue(run.LastBarTime != 0 ? run.LastBarTime : run.CurrentBar.Time);
            case "ask" or "bid" or "aggressor_side":
                return PineValue.Na;
            case "runtime.calculation.mode":
                return PineValue.StringValue("chart");
            case "year" or "month" or "weekofyear" or "dayofmonth" or "dayofweek"
                or "hour" or "minute" or "second":
                return CalendarValue(run, name, run.CurrentBar.Time,
                    PineTimeZones.EffectiveTimeZone(options));
        }
        if (name.StartsWith("syminfo.", StringComparison.Ordinal))
            return ReadSymbolInfo(run, name["syminfo.".Length..]);
        if (name.StartsWith("timeframe.", StringComparison.Ordinal))
            return ReadTimeframe(run, name["timeframe.".Length..]);
        if (name.StartsWith("session.", StringComparison.Ordinal))
            return ReadSession(run, name["session.".Length..]);
        if (name.StartsWith("chart.", StringComparison.Ordinal))
            return ReadChart(run, name["chart.".Length..]);
        return PineValue.Na;
    }

    public static PineValue CalendarValue(PineRunContext run, string name, long timeMs, string zoneId)
    {
        DateTime local = PineTimeZones.ToLocal(timeMs, zoneId);
        return name switch
        {
            "year" => PineValue.NumberValue(local.Year),
            "month" => PineValue.NumberValue(local.Month),
            "weekofyear" => PineValue.NumberValue(ISOWeek.GetWeekOfYear(local)),
            "dayofmonth" => PineValue.NumberValue(local.Day),
            "dayofweek" => PineValue.NumberValue(PineSessions.PineDayOfWeek(local)),
            "hour" => PineValue.NumberValue(local.Hour),
            "minute" => PineValue.NumberValue(local.Minute),
            "second" => PineValue.NumberValue(local.Second),
            _ => PineValue.Na,
        };
    }

    private static PineValue ReadTimeframe(PineRunContext run, string field)
    {
        var options = run.Options;
        var spec = PineSessions.ParseTimeframe(options.TimeframePeriod);
        return field switch
        {
            "period" or "main_period" => PineValue.StringValue(options.TimeframePeriod),
            "multiplier" => PineValue.NumberValue(options.TimeframeMultiplier),
            "isdaily" => PineValue.BoolValue(spec.IsDaily),
            "isweekly" => PineValue.BoolValue(spec.IsWeekly),
            "ismonthly" => PineValue.BoolValue(spec.IsMonthly),
            "isdwm" => PineValue.BoolValue(spec.IsDaily || spec.IsWeekly || spec.IsMonthly),
            "isintraday" => PineValue.BoolValue(spec.IsIntraday),
            "isminutes" => PineValue.BoolValue(spec.IsMinutes),
            "isseconds" => PineValue.BoolValue(spec.IsSeconds),
            "isticks" => PineValue.BoolValue(spec.IsTicks),
            _ => PineValue.Na,
        };
    }

    private static PineValue ReadSession(PineRunContext run, string field)
    {
        var options = run.Options;
        string session = PineSessions.DefaultSessionString(options);
        string zone = PineTimeZones.EffectiveTimeZone(options);
        long time = run.CurrentBar.Time;
        switch (field)
        {
            case "ismarket": return PineValue.BoolValue(PineSessions.InSession(time, session, zone));
            case "ispremarket" or "ispostmarket": return PineValue.BoolValue(false);
            case "isfirstbar" or "isfirstbar_regular": return PineValue.BoolValue(IsFirstBar(run, session, zone));
            case "islastbar" or "islastbar_regular": return PineValue.BoolValue(IsLastBar(run, session, zone));
            default: return PineValue.Na;
        }
    }

    private static bool IsFirstBar(PineRunContext run, string session, string zone)
    {
        long time = run.CurrentBar.Time;
        if (!PineSessions.InSession(time, session, zone)) return false;
        long start = PineSessions.SessionStartMs(time, session, zone);
        if (time == start) return true;
        // Bars may be offset inside the session; the first bar is the one whose previous
        // committed bar belongs to an earlier session (or has no previous bar).
        var committed = run.Runner.CommittedBars;
        if (committed.Count == 0) return run.BarIndex == 0;
        long prev = committed[^1].Time;
        return PineSessions.SessionStartMs(prev, session, zone) != start;
    }

    private static bool IsLastBar(PineRunContext run, string session, string zone)
    {
        long time = run.CurrentBar.Time;
        if (!PineSessions.InSession(time, session, zone)) return false;
        var spec = PineSessions.ParseTimeframe(run.Options.TimeframePeriod);
        long close = PineBuiltinRegistry.BarCloseMs(time, spec.Seconds, session, zone);
        long end = PineSessions.SessionEndMs(time, session, zone);
        return close >= end;
    }

    private static PineValue ReadChart(PineRunContext run, string field)
    {
        var chart = run.Options.Chart;
        switch (field)
        {
            case "bg_color":
                return chart?.BackgroundColor is { } bg ? PineValue.NumberValue(bg) : PineValue.Na;
            case "fg_color":
                return chart?.ForegroundColor is { } fg ? PineValue.NumberValue(fg) : PineValue.Na;
            case "is_standard":
                return PineValue.BoolValue(chart?.IsStandard ?? true);
            case "is_heikinashi":
                return PineValue.BoolValue(chart?.IsHeikinAshi ?? false);
            case "is_renko":
                return PineValue.BoolValue(chart?.IsRenko ?? false);
            case "is_kagi":
                return PineValue.BoolValue(chart?.IsKagi ?? false);
            case "is_linebreak":
                return PineValue.BoolValue(chart?.IsLineBreak ?? false);
            case "is_pnf":
                return PineValue.BoolValue(chart?.IsPointAndFigure ?? false);
            case "is_range":
                return PineValue.BoolValue(chart?.IsRange ?? false);
            case "left_visible_bar_time":
                return chart?.LeftVisibleBarTime is { } left ? PineValue.NumberValue(left) : PineValue.Na;
            case "right_visible_bar_time":
                return chart?.RightVisibleBarTime is { } right ? PineValue.NumberValue(right) : PineValue.Na;
            default:
                return PineValue.Na;
        }
    }

    private static PineValue ReadSymbolInfo(PineRunContext run, string field)
    {
        var info = run.Options.SymbolInfo;
        string? tickerId = info?.TickerId;
        string? prefix = info?.Prefix ?? DerivePart(tickerId, prefix: true);
        string? ticker = info?.Ticker ?? DerivePart(tickerId, prefix: false);
        string? mainId = info?.MainTickerId ?? tickerId;
        string? text = field switch
        {
            "tickerid" => tickerId,
            "main_tickerid" => mainId,
            "prefix" => prefix,
            "ticker" => ticker,
            "description" => info?.Description,
            "type" => info?.Type,
            "currency" => info?.Currency,
            "basecurrency" => info?.BaseCurrency,
            "timezone" => info?.Timezone,
            // The session type: the terminal's charts are regular-session charts.
            "session" => info?.Session ?? "regular",
            "country" => info?.Country,
            "current_contract" => info?.CurrentContract,
            "industry" => info?.Industry,
            "isin" => info?.Isin,
            "root" => info?.Root,
            "sector" => info?.Sector,
            "volumetype" => info?.VolumeType,
            _ => null,
        };
        if (text is not null) return PineValue.StringValue(text);
        double? number = field switch
        {
            "mintick" => run.Options.KnownMinTick,
            "mincontract" => info?.Mincontract,
            "minmove" => info?.Minmove,
            "pointvalue" => info?.PointValue,
            "pricescale" => info?.Pricescale,
            "employees" => info?.Employees,
            "expiration_date" => info?.ExpirationDate,
            "shareholders" => info?.Shareholders,
            "shares_outstanding_float" => info?.SharesOutstandingFloat,
            "shares_outstanding_total" => info?.SharesOutstandingTotal,
            "recommendations_buy" => info?.RecommendationsBuy,
            "recommendations_buy_strong" => info?.RecommendationsBuyStrong,
            "recommendations_date" => info?.RecommendationsDate,
            "recommendations_hold" => info?.RecommendationsHold,
            "recommendations_sell" => info?.RecommendationsSell,
            "recommendations_sell_strong" => info?.RecommendationsSellStrong,
            "recommendations_total" => info?.RecommendationsTotal,
            "target_price_average" => info?.TargetPriceAverage,
            "target_price_date" => info?.TargetPriceDate,
            "target_price_estimates" => info?.TargetPriceEstimates,
            "target_price_high" => info?.TargetPriceHigh,
            "target_price_low" => info?.TargetPriceLow,
            "target_price_median" => info?.TargetPriceMedian,
            _ => null,
        };
        if (number is not null) return PineValue.NumberValue(number.Value);
        if (IsStringSymbolField(field)) return MissingSymbolString(run, field);
        if (IsNumericSymbolField(field)) return MissingSymbolNumber(run, field);
        return PineValue.Na;
    }

    private static string? DerivePart(string? tickerId, bool prefix)
    {
        if (string.IsNullOrEmpty(tickerId)) return null;
        int colon = tickerId.IndexOf(':');
        if (colon < 0) return prefix ? string.Empty : tickerId;
        return prefix ? tickerId[..colon] : tickerId[(colon + 1)..];
    }

    private static bool IsStringSymbolField(string field) => field is
        "tickerid" or "main_tickerid" or "prefix" or "ticker" or "description" or "type"
        or "currency" or "basecurrency" or "timezone" or "session" or "country"
        or "current_contract" or "industry" or "isin" or "root" or "sector" or "volumetype";

    private static bool IsNumericSymbolField(string field) => field is
        "mintick" or "mincontract" or "minmove" or "pointvalue" or "pricescale" or "employees"
        or "expiration_date" or "shareholders" or "shares_outstanding_float" or "shares_outstanding_total"
        or "recommendations_buy" or "recommendations_buy_strong" or "recommendations_date"
        or "recommendations_hold" or "recommendations_sell" or "recommendations_sell_strong"
        or "recommendations_total" or "target_price_average" or "target_price_date"
        or "target_price_estimates" or "target_price_high" or "target_price_low" or "target_price_median";

    private static PineValue MissingSymbolString(PineRunContext run, string field)
    {
        run.Runner.RecordMissingSymbolInfo("syminfo." + field);
        return PineValue.StringValue(string.Empty);
    }

    private static PineValue MissingSymbolNumber(PineRunContext run, string field)
    {
        run.Runner.RecordMissingSymbolInfo("syminfo." + field);
        return PineValue.Na;
    }
}
