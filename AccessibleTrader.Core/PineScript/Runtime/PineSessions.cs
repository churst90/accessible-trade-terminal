using System.Globalization;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal sealed class PineSessionSegment
{
    public int StartMinute { get; init; }
    public int EndMinute { get; init; }
    public bool AllDay { get; init; }
    public bool Overnight { get; init; }
    public HashSet<int> Days { get; init; } = new();
}

internal readonly record struct PineTimeframeSpec(int Multiplier, string Unit, long Seconds)
{
    public bool IsMinutes => Unit is "" or "m";
    public bool IsSeconds => Unit == "S";
    public bool IsTicks => Unit == "T";
    public bool IsDaily => Unit == "D";
    public bool IsWeekly => Unit == "W";
    public bool IsMonthly => Unit == "M";
    public bool IsIntraday => IsMinutes || IsSeconds;
}

internal static class PineSessions
{
    public static string DefaultSessionString(PineRuntimeOptions options)
    {
        string? type = options.SymbolInfo?.Type;
        if (!string.IsNullOrWhiteSpace(type) &&
            type.Equals("crypto", StringComparison.OrdinalIgnoreCase))
            return "0000-0000:1234567";
        if (!string.IsNullOrWhiteSpace(type) &&
            (type.Equals("stock", StringComparison.OrdinalIgnoreCase) ||
             type.Equals("fund", StringComparison.OrdinalIgnoreCase) ||
             type.Equals("dr", StringComparison.OrdinalIgnoreCase)))
            return "0930-1600:23456";
        string zone = PineTimeZones.EffectiveTimeZone(options);
        if (zone is "America/New_York" or "US/Eastern")
        {
            // The bank's stock symbols use the regular US session; crypto and 24h symbols are 00:00-00:00.
            if (!string.IsNullOrWhiteSpace(type) && !type.Equals("stock", StringComparison.OrdinalIgnoreCase))
                return "0000-0000:1234567";
        }
        return "0000-0000:1234567";
    }

    public static List<PineSessionSegment> Parse(string session)
    {
        var result = new List<PineSessionSegment>();
        if (string.IsNullOrWhiteSpace(session)) session = "0000-0000:1234567";
        foreach (string rawPart in session.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string part = rawPart.Trim();
            if (part.Length == 0) continue;
            var days = new HashSet<int> { 1, 2, 3, 4, 5, 6, 7 };
            int colon = part.IndexOf(':');
            if (colon >= 0)
            {
                string mask = part[(colon + 1)..].Trim();
                part = part[..colon].Trim();
                if (mask.Length > 0 && mask.All(char.IsDigit))
                {
                    days.Clear();
                    foreach (char c in mask)
                        if (c >= '1' && c <= '7') days.Add(c - '0');
                }
            }
            int dash = part.IndexOf('-');
            if (dash < 0) continue;
            if (!TryParseHhmm(part[..dash], out int start) || !TryParseHhmm(part[(dash + 1)..], out int end))
                continue;
            bool allDay = start == end;
            result.Add(new PineSessionSegment
            {
                StartMinute = start,
                EndMinute = end,
                AllDay = allDay,
                Overnight = !allDay && end < start,
                Days = days,
            });
        }
        if (result.Count == 0)
            result.Add(new PineSessionSegment
            {
                StartMinute = 0, EndMinute = 0, AllDay = true,
                Days = new HashSet<int> { 1, 2, 3, 4, 5, 6, 7 },
            });
        return result;
    }

    private static bool TryParseHhmm(string text, out int minutes)
    {
        minutes = 0;
        text = text.Trim();
        if (text.Length is < 1 or > 4) return false;
        if (text.Length <= 2)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int hours)) return false;
            if (hours is < 0 or > 24) return false;
            minutes = hours == 24 ? 1440 : hours * 60;
            return true;
        }
        text = text.PadLeft(4, '0');
        if (!int.TryParse(text[..2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int h) ||
            !int.TryParse(text[2..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int m)) return false;
        if (h > 24 || m > 59) return false;
        minutes = h * 60 + m;
        return true;
    }

    public static int PineDayOfWeek(DateTime local)
    {
        int sun0 = (int)local.DayOfWeek;
        return sun0 == 0 ? 1 : sun0 + 1;
    }

    public static bool InSession(long unixMs, string session, string zoneId)
    {
        DateTime local = PineTimeZones.ToLocal(unixMs, zoneId);
        int minuteOfDay = local.Hour * 60 + local.Minute;
        int day = PineDayOfWeek(local);
        int prevDay = day == 1 ? 7 : day - 1;
        foreach (var seg in Parse(session))
        {
            if (seg.AllDay)
            {
                if (seg.Days.Contains(day)) return true;
                continue;
            }
            if (!seg.Overnight)
            {
                if (minuteOfDay >= seg.StartMinute && minuteOfDay < seg.EndMinute && seg.Days.Contains(day))
                    return true;
            }
            else
            {
                if (minuteOfDay >= seg.StartMinute && seg.Days.Contains(day)) return true;
                if (minuteOfDay < seg.EndMinute && seg.Days.Contains(prevDay)) return true;
            }
        }
        return false;
    }

    private static (PineSessionSegment Segment, DateTime StartDate) FindContaining(long unixMs, string session, string zoneId)
    {
        DateTime local = PineTimeZones.ToLocal(unixMs, zoneId);
        int minuteOfDay = local.Hour * 60 + local.Minute;
        int day = PineDayOfWeek(local);
        int prevDay = day == 1 ? 7 : day - 1;
        foreach (var seg in Parse(session))
        {
            if (seg.AllDay && seg.Days.Contains(day))
                return (seg, local.Date);
            if (!seg.Overnight && minuteOfDay >= seg.StartMinute && minuteOfDay < seg.EndMinute && seg.Days.Contains(day))
                return (seg, local.Date);
            if (seg.Overnight && minuteOfDay >= seg.StartMinute && seg.Days.Contains(day))
                return (seg, local.Date);
            if (seg.Overnight && minuteOfDay < seg.EndMinute && seg.Days.Contains(prevDay))
                return (seg, local.Date.AddDays(-1));
        }
        var fallback = Parse(session)[0];
        return (fallback, local.Date);
    }

    public static (DateTime Start, DateTime End) SessionBounds(long unixMs, string session, string zoneId)
    {
        var (seg, startDate) = FindContaining(unixMs, session, zoneId);
        if (seg is null) return (DateTime.MinValue, DateTime.MinValue);
        DateTime start = startDate.AddMinutes(seg.StartMinute);
        if (seg.AllDay) return (start, start.AddDays(1));
        DateTime end = seg.Overnight ? startDate.AddDays(1).AddMinutes(seg.EndMinute)
            : startDate.AddMinutes(seg.EndMinute);
        return (start, end);
    }

    public static long SessionStartMs(long unixMs, string session, string zoneId)
    {
        var (start, _) = SessionBounds(unixMs, session, zoneId);
        return PineTimeZones.LocalToUtcMs(start, PineTimeZones.FindZone(zoneId));
    }

    public static long SessionEndMs(long unixMs, string session, string zoneId)
    {
        var (_, end) = SessionBounds(unixMs, session, zoneId);
        var zone = PineTimeZones.FindZone(zoneId);
        if (end.Hour == 16 && end.Minute == 0 && IsNewYorkZone(zone) && IsUsEarlyCloseDate(end.Date))
            end = end.Date.AddHours(13);
        return PineTimeZones.LocalToUtcMs(end, zone);
    }

    private static bool IsNewYorkZone(TimeZoneInfo zone) =>
        zone.Id is "America/New_York" or "US/Eastern" ||
        zone.Id.EndsWith("/New_York", StringComparison.OrdinalIgnoreCase);

    private static bool IsUsEarlyCloseDate(DateTime date)
    {
        int year = date.Year;
        if (year < 2019 || year == 2020) return false;
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return false;
        if (date.Month == 7 && date.Day == 3 && date.DayOfWeek is >= DayOfWeek.Monday and <= DayOfWeek.Thursday)
            return true;
        if (date.Month == 11)
        {
            DateTime fourthThursday = FourthThursday(date.Year);
            if (date.Date == fourthThursday.Date.AddDays(1)) return true;
        }
        return date.Month == 12 && date.Day == 24;
    }

    private static readonly DateTime[] FixedHolidays = Array.Empty<DateTime>();

    private static DateTime FourthThursday(int year)
    {
        DateTime first = new(year, 11, 1, 0, 0, 0, DateTimeKind.Unspecified);
        int offset = ((int)DayOfWeek.Thursday - (int)first.DayOfWeek + 7) % 7;
        return first.AddDays(offset + 21);
    }

    public static bool IsUsMarketHoliday(DateTime date)
    {
        date = date.Date;
        if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) return true;
        int year = date.Year;
        if ((date.Month == 1 && date.Day == 1) || (date.Month == 1 && date.Day == 2 && new DateTime(year, 1, 1).DayOfWeek == DayOfWeek.Sunday))
            return true;
        if (date.Month == 1 && date.DayOfWeek == DayOfWeek.Monday && date.Day is >= 15 and <= 21) return true;
        if (date.Month == 2 && date.DayOfWeek == DayOfWeek.Monday && date.Day is >= 15 and <= 21) return true;
        if (date.Month == 5 && date.DayOfWeek == DayOfWeek.Monday && date.Day >= 25) return true;
        if ((date.Month == 6 && date.Day == 19) || (date.Month == 6 && date.Day == 20 && new DateTime(year, 6, 19).DayOfWeek == DayOfWeek.Sunday))
            return true;
        if ((date.Month == 7 && date.Day == 4) || (date.Month == 7 && date.Day == 5 && new DateTime(year, 7, 4).DayOfWeek == DayOfWeek.Sunday))
            return true;
        if (date.Month == 9 && date.DayOfWeek == DayOfWeek.Monday && date.Day <= 7) return true;
        DateTime fourthThursday = FourthThursday(year);
        if (date.Date == fourthThursday.Date.AddDays(1) && year >= 2019 && year != 2020) return true;
        if ((date.Month == 12 && date.Day == 25) || (date.Month == 12 && date.Day == 26 && new DateTime(year, 12, 25).DayOfWeek == DayOfWeek.Sunday))
            return true;
        return false;
    }

    public static long TradingDayMs(long unixMs, string session, string zoneId)
    {
        var (start, _) = SessionBounds(unixMs, session, zoneId);
        var utc = new DateTime(start.Year, start.Month, start.Day, 0, 0, 0, DateTimeKind.Utc);
        return new DateTimeOffset(utc).ToUnixTimeMilliseconds();
    }

    public static PineTimeframeSpec ParseTimeframe(string? period)
    {
        string text = (period ?? string.Empty).Trim();
        if (text.Length == 0) return new PineTimeframeSpec(1, "", 60);
        int digitsEnd = 0;
        while (digitsEnd < text.Length && char.IsDigit(text[digitsEnd])) digitsEnd++;
        int multiplier = 1;
        if (digitsEnd > 0)
            int.TryParse(text[..digitsEnd], NumberStyles.Integer, CultureInfo.InvariantCulture, out multiplier);
        if (multiplier <= 0) multiplier = 1;
        string rest = text[digitsEnd..].Trim();
        string unit;
        if (rest.Length == 0) unit = "";
        else
        {
            char c = char.ToUpperInvariant(rest[0]);
            unit = c switch
            {
                'D' => "D", 'W' => "W", 'M' => "M", 'S' => "S", 'T' => "T",
                _ => "",
            };
        }
        long seconds = InSeconds(multiplier, unit);
        return new PineTimeframeSpec(multiplier, unit, seconds);
    }

    private static long InSeconds(int multiplier, string unit) => unit switch
    {
        "D" => (long)multiplier * 86400L,
        "W" => (long)multiplier * 604800L,
        "M" => (long)multiplier * 2628003L,
        "S" => multiplier,
        "T" => 0,
        _ => (long)multiplier * 60L,
    };

    public static long InSeconds(string? period)
    {
        var spec = ParseTimeframe(period);
        return spec.Seconds;
    }

    public static string FromSeconds(double seconds)
    {
        if (double.IsNaN(seconds)) return "NaN";
        if (seconds <= 1) return "1S";
        if (seconds < 60)
        {
            foreach (int candidate in new[] { 1, 5, 10, 15, 30, 45 })
                if (seconds <= candidate) return candidate.ToString(CultureInfo.InvariantCulture) + "S";
            return "1";
        }
        if (seconds > 31_622_400) return "12M";
        if (seconds >= 86400)
        {
            double totalDays = Math.Ceiling(seconds / 86400.0);
            if (seconds >= 604800 && seconds % 604800 == 0 && seconds / 604800 <= 52)
                return (seconds / 604800).ToString("0", CultureInfo.InvariantCulture) + "W";
            if (seconds <= 31_622_400)
                return totalDays.ToString("0", CultureInfo.InvariantCulture) + "D";
            double months = Math.Ceiling(seconds / 2_628_003.0);
            if (months < 1) months = 1;
            if (months >= 12) return "12M";
            return months.ToString("0", CultureInfo.InvariantCulture) + "M";
        }
        double minutes = Math.Max(1, Math.Ceiling(seconds / 60.0));
        return minutes.ToString("0", CultureInfo.InvariantCulture);
    }
}
