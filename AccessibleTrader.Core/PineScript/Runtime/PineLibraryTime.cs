using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

public static partial class PineBuiltinRegistry
{
    private static void RegisterLibraryTime()
    {
        Register("time", (ctx, args) => TimeFunction(ctx, args, close: false));
        Register("time_close", (ctx, args) => TimeFunction(ctx, args, close: true));
        // Lowered on their own (PineRequestSite); these entries only mark them as supported.
        Register("request.security", (_, _) => PineValue.Na);
        Register("request.security_lower_tf", (_, _) => PineValue.Na);
        Register("timeframe.change", (ctx, args) =>
        {
            if (!Present(args, 0, out var tfValue)) return PineValue.BoolValue(false);
            string tf = tfValue.AsString ?? ctx.Options.TimeframePeriod;
            return PineValue.BoolValue(TimeframeChange(ctx, tf));
        });
        Register("timeframe.in_seconds", (ctx, args) =>
        {
            string? tf = Present(args, 0, out var value) ? value.AsString : null;
            if (string.IsNullOrEmpty(tf)) tf = ctx.Options.TimeframePeriod;
            return PineValue.NumberValue(PineSessions.InSeconds(tf));
        });
        Register("timeframe.from_seconds", (ctx, args) =>
        {
            if (!Present(args, 0, out var value) || double.IsNaN(value.Number)) return PineValue.Na;
            return PineValue.StringValue(PineSessions.FromSeconds(value.Number));
        });
    }

    private static PineValue TimeFunction(in PineCallContext ctx, PineValue[] args, bool close)
    {
        string? tf = Present(args, 0, out var tfValue) ? tfValue.AsString : null;
        if (string.IsNullOrEmpty(tf)) tf = ctx.Options.TimeframePeriod;
        int sessionIdx = ParameterIndex(ctx, "session", -1);
        int zoneIdx = ParameterIndex(ctx, "timezone", -1);
        int barsBackIdx = ParameterIndex(ctx, "bars_back", -1);
        string defaultSession = PineSessions.DefaultSessionString(ctx.Options);
        string session = sessionIdx >= 0 && Present(args, sessionIdx, out var sessionValue) &&
                         !string.IsNullOrEmpty(sessionValue.AsString)
            ? sessionValue.AsString! : defaultSession;
        string zone = zoneIdx >= 0 && Present(args, zoneIdx, out var zoneValue) &&
                      !string.IsNullOrEmpty(zoneValue.AsString)
            ? zoneValue.AsString! : PineTimeZones.EffectiveTimeZone(ctx.Options);
        int barsBack = barsBackIdx >= 0 ? IntParam(args, barsBackIdx, 0) : 0;
        long baseMs = ReferenceBarTime(ctx, barsBack);
        if (baseMs == long.MinValue) return PineValue.Na;
        if (!PineSessions.InSession(baseMs, session, zone)) return PineValue.Na;
        long result = close
            ? ComputeTimeClose(ctx, baseMs, tf, session, zone)
            : ComputeTimeOpen(ctx, baseMs, tf, session, zone);
        if (result == long.MinValue) return PineValue.Na;
        return PineValue.NumberValue(result);
    }

    private static long ReferenceBarTime(in PineCallContext ctx, int barsBack)
    {
        if (barsBack == 0) return ctx.Run.CurrentBar.Time;
        int index = ctx.Run.BarIndex - barsBack;
        if (index < 0) return long.MinValue;
        if (index == ctx.Run.BarIndex) return ctx.Run.CurrentBar.Time;
        var committed = ctx.Run.Runner.CommittedBars;
        if (index < committed.Count) return committed[index].Time;
        return long.MinValue;
    }

    private static long ComputeTimeOpen(in PineCallContext ctx, long refMs, string tf,
        string defaultSession, string zoneId)
    {
        var chart = PineSessions.ParseTimeframe(ctx.Options.TimeframePeriod);
        var requested = PineSessions.ParseTimeframe(tf);
        if (requested.IsTicks) return refMs;
        if (requested.IsDaily)
            return PineSessions.SessionStartMs(refMs, defaultSession, zoneId);
        if (requested.IsWeekly || requested.IsMonthly)
        {
            DateTime local = PineTimeZones.ToLocal(refMs, zoneId);
            if (local.Year < 2000)
            {
                DateTime date = requested.IsWeekly
                    ? local.Date.AddDays(-(((int)local.DayOfWeek + 6) % 7))
                    : new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
                if (requested.IsMonthly)
                {
                    while (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) date = date.AddDays(1);
                }
                return SessionStartOnDate(date, defaultSession, zoneId);
            }
            if (requested.IsWeekly)
            {
                DateTime monday = local.Date.AddDays(-(((int)local.DayOfWeek + 6) % 7));
                if (!PineSessions.IsUsMarketHoliday(monday))
                    return SessionStartOnDate(monday, defaultSession, zoneId);
            }
            DateTime? earliest = EarliestBarDateInPeriod(ctx, refMs, requested, zoneId);
            if (earliest is { } chosen)
                return SessionStartOnDate(chosen.Date, defaultSession, zoneId);
        }
        if (requested.IsIntraday)
        {
            long dayStart = PineSessions.SessionStartMs(refMs, defaultSession, zoneId);
            long ms = requested.Seconds * 1000;
            if (ms <= 0) return refMs;
            return dayStart + ((refMs - dayStart) / ms) * ms;
        }
        return refMs;
    }

    private static DateTime? EarliestBarDateInPeriod(in PineCallContext ctx, long refMs,
        PineTimeframeSpec requested, string zoneId)
    {
        DateTime refLocal = PineTimeZones.ToLocal(refMs, zoneId);
        bool Same(long ms)
        {
            DateTime local = PineTimeZones.ToLocal(ms, zoneId);
            if (requested.IsWeekly)
                return ISOWeek.GetYear(local) == ISOWeek.GetYear(refLocal) &&
                       ISOWeek.GetWeekOfYear(local) == ISOWeek.GetWeekOfYear(refLocal);
            return local.Year == refLocal.Year && local.Month == refLocal.Month;
        }
        DateTime? earliest = Same(ctx.Run.CurrentBar.Time)
            ? PineTimeZones.ToLocal(ctx.Run.CurrentBar.Time, zoneId) : null;
        var committed = ctx.Run.Runner.CommittedBars;
        for (int i = committed.Count - 1; i >= 0; i--)
        {
            long time = committed[i].Time;
            if (!Same(time))
            {
                if (earliest is not null) break;
                continue;
            }
            earliest = PineTimeZones.ToLocal(time, zoneId);
        }
        return earliest;
    }

    private static long SessionStartOnDate(DateTime date, string session, string zoneId)
    {
        var segments = PineSessions.Parse(session);
        var seg = segments[0];
        int startMinute = seg.AllDay ? 0 : seg.StartMinute;
        var start = date.Date.AddMinutes(startMinute);
        return PineTimeZones.LocalToUtcMs(start, PineTimeZones.FindZone(zoneId));
    }

    private static long ComputeTimeClose(in PineCallContext ctx, long refMs, string tf,
        string defaultSession, string zoneId)
    {
        var chart = PineSessions.ParseTimeframe(ctx.Options.TimeframePeriod);
        var requested = PineSessions.ParseTimeframe(tf);
        if (requested.IsDaily) return PineSessions.SessionEndMs(refMs, defaultSession, zoneId);
        if (requested.IsWeekly || requested.IsMonthly)
        {
            DateTime local = PineTimeZones.ToLocal(refMs, zoneId);
            DateTime last;
            if (requested.IsMonthly)
            {
                last = new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Unspecified)
                    .AddMonths(1).AddDays(-1);
            }
            else
            {
                DateTime monday = local.Date.AddDays(-(((int)local.DayOfWeek + 6) % 7));
                last = monday.AddDays(4);
            }
            while (last.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) last = last.AddDays(-1);
            return SessionEndOnDate(last, defaultSession, zoneId);
        }
        if (requested.Seconds <= chart.Seconds)
            return BarCloseMs(refMs, chart.Seconds, defaultSession, zoneId);
        if (requested.IsIntraday)
        {
            long dayStart = PineSessions.SessionStartMs(refMs, defaultSession, zoneId);
            long ms = requested.Seconds * 1000;
            if (ms <= 0) return refMs;
            long bucketStart = dayStart + ((refMs - dayStart) / ms) * ms;
            long end = bucketStart + ms;
            long sessionEnd = PineSessions.SessionEndMs(refMs, defaultSession, zoneId);
            return Math.Min(end, sessionEnd);
        }
        return BarCloseMs(refMs, chart.Seconds, defaultSession, zoneId);
    }

    private static long SessionEndOnDate(DateTime date, string session, string zoneId)
    {
        var segments = PineSessions.Parse(session);
        var seg = segments[0];
        int endMinute = seg.AllDay ? 1440 : seg.EndMinute;
        if (seg.Overnight) endMinute += 1440;
        var end = date.Date.AddMinutes(endMinute);
        return PineTimeZones.LocalToUtcMs(end, PineTimeZones.FindZone(zoneId));
    }

    internal static long BarCloseMs(long openMs, long chartSeconds, string session, string zoneId)
    {
        long interval = chartSeconds > 0 ? chartSeconds * 1000 : 0;
        long candidate = openMs + interval;
        long sessionEnd = PineSessions.SessionEndMs(openMs, session, zoneId);
        return Math.Min(candidate, sessionEnd);
    }

    internal static bool TimeframeChange(in PineCallContext ctx, string tf)
    {
        var committed = ctx.Run.Runner.CommittedBars;
        if (ctx.Run.BarIndex <= 0 || committed.Count == 0) return false;
        long prevMs = committed[^1].Time;
        long curMs = ctx.Run.CurrentBar.Time;
        string zoneId = PineTimeZones.EffectiveTimeZone(ctx.Options);
        var spec = PineSessions.ParseTimeframe(tf);
        return BucketKey(prevMs, spec, zoneId) != BucketKey(curMs, spec, zoneId);
    }

    private static string BucketKey(long ms, PineTimeframeSpec spec, string zoneId)
    {
        DateTime local = PineTimeZones.ToLocal(ms, zoneId);
        if (spec.IsDaily) return local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (spec.IsWeekly)
            return ISOWeek.GetYear(local).ToString(CultureInfo.InvariantCulture) + "-" +
                   ISOWeek.GetWeekOfYear(local).ToString("00", CultureInfo.InvariantCulture);
        if (spec.IsMonthly)
            return local.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        long seconds = spec.Seconds > 0 ? spec.Seconds : 1;
        long bucket = (long)(local.TimeOfDay.TotalSeconds) / seconds;
        return local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "#" +
               bucket.ToString(CultureInfo.InvariantCulture);
    }
}
