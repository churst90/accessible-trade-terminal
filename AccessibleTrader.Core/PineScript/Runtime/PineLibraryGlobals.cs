using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryGlobals()
    {
        foreach (string name in new[]
                 {
                     "year", "month", "weekofyear", "dayofmonth", "dayofweek",
                     "hour", "minute", "second",
                 })
        {
            string calendarName = name;
            Register(calendarName, (ctx, args) =>
            {
                if (!Present(args, 0, out var timeValue) || double.IsNaN(timeValue.Number))
                    return PineValue.Na;
                int zoneIdx = ParameterIndex(ctx, "timezone", 1);
                string zone = zoneIdx >= 0 && Present(args, zoneIdx, out var zoneValue) &&
                              !string.IsNullOrEmpty(zoneValue.AsString)
                    ? zoneValue.AsString! : PineTimeZones.EffectiveTimeZone(ctx.Options);
                return PineLibraryValues.CalendarValue(ctx.Run, calendarName,
                    (long)Math.Truncate(timeValue.Number), zone);
            });
        }
        Register("timestamp", (ctx, args) => Timestamp(ctx, args));
        Register("syminfo.prefix", (ctx, args) => SymbolPart(ctx, args, prefix: true));
        Register("syminfo.ticker", (ctx, args) => SymbolPart(ctx, args, prefix: false));
        Register("string", (ctx, args) => Present(args, 0, out var value) ? value : PineValue.Na);
        Register("color", (ctx, args) => Present(args, 0, out var value) ? value : PineValue.Na);
    }

    private static void RegisterLibraryInputs()
    {
        foreach (string name in new[]
                 {
                     "input", "input.int", "input.float", "input.bool", "input.string",
                     "input.source", "input.enum", "input.color", "input.price", "input.session",
                     "input.symbol", "input.text_area", "input.time", "input.timeframe",
                 })
        {
            Register(name, (ctx, args) =>
            {
                int titleIndex = ParameterIndex(ctx, "title", 1);
                string? title = null;
                if (Present(args, titleIndex, out var titleValue)) title = titleValue.AsString;
                var overrides = ctx.Options.InputOverrides;
                if (title is not null && overrides is not null && overrides.TryGetValue(title, out var raw))
                {
                    var converted = ConvertOverride(raw, ctx.ResultType, ctx.Version);
                    if (converted is { } value) return value;
                }
                if (Present(args, 0, out var defval)) return defval;
                return PineOps.Default(ctx.ResultType, ctx.Version);
            });
        }
    }

    private static PineValue Timestamp(in PineCallContext ctx, PineValue[] args)
    {
        bool firstIsZone = ctx.Overload is { Parameters.Count: > 0 } ov &&
                           ov.Parameters[0].Name == "timezone";
        if (ctx.Overload is { Parameters.Count: > 0 } firstOv &&
            firstOv.Parameters[0].Name == "dateString")
        {
            if (!Present(args, 0, out var text) || text.AsString is null) return PineValue.Na;
            long? parsed = PineTimeZones.ParseDateString(text.AsString);
            return parsed is { } ms ? PineValue.NumberValue(ms) : PineValue.Na;
        }
        int yearIdx, monthIdx, dayIdx, hourIdx, minuteIdx, secondIdx;
        string zone;
        int offset = firstIsZone ? 1 : 0;
        yearIdx = ParameterIndex(ctx, "year", offset);
        monthIdx = ParameterIndex(ctx, "month", offset + 1);
        dayIdx = ParameterIndex(ctx, "day", offset + 2);
        hourIdx = ParameterIndex(ctx, "hour", offset + 3);
        minuteIdx = ParameterIndex(ctx, "minute", offset + 4);
        secondIdx = ParameterIndex(ctx, "second", offset + 5);
        if (firstIsZone)
        {
            if (!Present(args, 0, out var zoneVal) || zoneVal.AsString is null) return PineValue.Na;
            zone = zoneVal.AsString;
        }
        else
        {
            zone = PineTimeZones.EffectiveTimeZone(ctx.Options);
        }
        int[] idx = { yearIdx, monthIdx, dayIdx, hourIdx, minuteIdx, secondIdx };
        var vals = new int[6];
        for (int i = 0; i < 6; i++)
        {
            if (i < 3)
            {
                if (idx[i] < 0 || !Present(args, idx[i], out var v) || double.IsNaN(v.Number))
                    return PineValue.Na;
                vals[i] = (int)Math.Truncate(v.Number);
            }
            else
            {
                vals[i] = idx[i] >= 0 && Present(args, idx[i], out var v) && !double.IsNaN(v.Number)
                    ? (int)Math.Truncate(v.Number) : 0;
            }
        }
        return PineValue.NumberValue(PineTimeZones.LocalToUtcMs(
            vals[0], vals[1], vals[2], vals[3], vals[4], vals[5], zone));
    }

    private static PineValue SymbolPart(in PineCallContext ctx, PineValue[] args, bool prefix)
    {
        string? symbol = null;
        if (Present(args, 0, out var symbolValue))
        {
            symbol = symbolValue.AsString;
            if (symbol is null) return PineValue.StringValue(prefix ? string.Empty : "NaN");
        }
        else
        {
            var info = ctx.Options.SymbolInfo;
            symbol = info?.TickerId;
            if (prefix && info?.Prefix is not null) return PineValue.StringValue(info.Prefix);
            if (!prefix && info?.Ticker is not null) return PineValue.StringValue(info.Ticker);
            if (symbol is null)
            {
                ctx.Run.Runner.RecordMissingSymbolInfo(prefix ? "syminfo.prefix" : "syminfo.ticker");
                return PineValue.StringValue(string.Empty);
            }
        }
        int colon = symbol.IndexOf(':');
        if (prefix) return PineValue.StringValue(colon >= 0 ? symbol[..colon] : string.Empty);
        return PineValue.StringValue(colon >= 0 ? symbol[(colon + 1)..] : symbol);
    }
}
