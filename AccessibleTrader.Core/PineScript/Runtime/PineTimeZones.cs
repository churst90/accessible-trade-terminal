using System.Globalization;
using System.Text.RegularExpressions;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal static class PineTimeZones
{
    private static readonly Regex NamePattern = new(
        @"^([A-Za-z]{3,})\s+(\d{1,2})\s+(\d{4})(?:\s+(\d{1,2}):(\d{2})(?::(\d{2}))?)?(?:\s+(.*))?$",
        RegexOptions.CultureInvariant);
    private static readonly Regex IsoPattern = new(
        @"^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2})(?::(\d{2}))?(?:\.(\d+))?)?(?:\s*(Z|[+-]\d{2}:?\d{2}?))?$",
        RegexOptions.CultureInvariant);

    public static string EffectiveTimeZone(PineRuntimeOptions options)
    {
        string? infoZone = options.SymbolInfo?.Timezone;
        if (!string.IsNullOrWhiteSpace(infoZone)) return infoZone!;
        if (!string.IsNullOrWhiteSpace(options.TimeZone)) return options.TimeZone;
        return "Etc/UTC";
    }

    public static TimeZoneInfo FindZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return TimeZoneInfo.Utc;
        string text = id.Trim();
        if (TryFixedOffset(text, out var fixedZone)) return fixedZone;
        if (text is "UTC" or "GMT" or "Etc/UTC" or "Etc/GMT" or "Z") return TimeZoneInfo.Utc;
        try { return TimeZoneInfo.FindSystemTimeZoneById(text); }
        catch { return TimeZoneInfo.Utc; }
    }

    private static bool TryFixedOffset(string text, out TimeZoneInfo zone)
    {
        zone = TimeZoneInfo.Utc;
        if (!(text.StartsWith("GMT", StringComparison.OrdinalIgnoreCase) ||
              text.StartsWith("UTC", StringComparison.OrdinalIgnoreCase))) return false;
        string rest = text[3..];
        if (rest.Length == 0) return false;
        if (rest[0] is not ('+' or '-')) return false;
        int sign = rest[0] == '-' ? -1 : 1;
        string digits = rest[1..].Replace(":", string.Empty);
        if (digits.Length is < 1 or > 4 || !digits.All(char.IsDigit)) return false;
        int hours, minutes;
        if (digits.Length <= 2)
        {
            hours = int.Parse(digits, CultureInfo.InvariantCulture);
            minutes = 0;
        }
        else
        {
            int split = digits.Length - 2;
            hours = int.Parse(digits[..split], CultureInfo.InvariantCulture);
            minutes = int.Parse(digits[split..], CultureInfo.InvariantCulture);
        }
        if (hours > 14 || minutes >= 60) return false;
        var offset = new TimeSpan(sign * hours, sign * minutes, 0);
        string name = "Fixed" + rest;
        zone = TimeZoneInfo.CreateCustomTimeZone(name, offset, name, name);
        return true;
    }

    public static DateTime ToLocal(long unixMs, string zoneId)
    {
        var zone = FindZone(zoneId);
        var utc = DateTime.SpecifyKind(
            DateTimeOffset.FromUnixTimeMilliseconds(unixMs).UtcDateTime, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
    }

    public static long LocalToUtcMs(int year, int month, int day, int hour, int minute, int second,
        string zoneId, int millisecond = 0)
    {
        DateTime local;
        try
        {
            local = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)
                .AddMonths(month - 1)
                .AddDays(day - 1)
                .AddHours(hour)
                .AddMinutes(minute)
                .AddSeconds(second)
                .AddMilliseconds(millisecond);
        }
        catch (ArgumentOutOfRangeException)
        {
            return long.MinValue;
        }
        return LocalToUtcMs(local, FindZone(zoneId));
    }

    public static long LocalToUtcMs(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        TimeSpan offset;
        if (zone.IsInvalidTime(local))
        {
            var probe = local;
            for (int i = 0; i < 1440 && zone.IsInvalidTime(probe); i++) probe = probe.AddMinutes(-1);
            DateTime gapStart = probe.AddMinutes(1);
            probe = local;
            for (int i = 0; i < 1440 && zone.IsInvalidTime(probe); i++) probe = probe.AddMinutes(1);
            DateTime gapEnd = probe;
            local = local + (gapEnd - gapStart);
            offset = zone.GetUtcOffset(local);
        }
        else if (zone.IsAmbiguousTime(local))
        {
            var offsets = zone.GetAmbiguousTimeOffsets(local);
            offset = offsets.MinBy(o => o);
        }
        else
        {
            offset = zone.GetUtcOffset(local);
        }
        var utc = DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
        return new DateTimeOffset(utc).ToUnixTimeMilliseconds();
    }

    public static long? ParseDateString(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        var iso = IsoPattern.Match(text);
        if (iso.Success)
        {
            int year = int.Parse(iso.Groups[1].Value, CultureInfo.InvariantCulture);
            int month = int.Parse(iso.Groups[2].Value, CultureInfo.InvariantCulture);
            int day = int.Parse(iso.Groups[3].Value, CultureInfo.InvariantCulture);
            int hour = iso.Groups[4].Success ? int.Parse(iso.Groups[4].Value, CultureInfo.InvariantCulture) : 0;
            int minute = iso.Groups[5].Success ? int.Parse(iso.Groups[5].Value, CultureInfo.InvariantCulture) : 0;
            int second = iso.Groups[6].Success ? int.Parse(iso.Groups[6].Value, CultureInfo.InvariantCulture) : 0;
            int ms = 0;
            if (iso.Groups[7].Success)
            {
                string frac = iso.Groups[7].Value.PadRight(3, '0');
                ms = int.Parse(frac[..3], CultureInfo.InvariantCulture);
            }
            string zone = "UTC";
            if (iso.Groups[8].Success)
            {
                string z = iso.Groups[8].Value;
                zone = z == "Z" ? "UTC" : "UTC" + z;
            }
            return LocalToUtcMs(year, month, day, hour, minute, second, zone, ms);
        }
        var named = NamePattern.Match(text);
        if (named.Success && TryMonth(named.Groups[1].Value, out int m1))
        {
            int day = int.Parse(named.Groups[2].Value, CultureInfo.InvariantCulture);
            int year = int.Parse(named.Groups[3].Value, CultureInfo.InvariantCulture);
            int hour = named.Groups[4].Success ? int.Parse(named.Groups[4].Value, CultureInfo.InvariantCulture) : 0;
            int minute = named.Groups[5].Success ? int.Parse(named.Groups[5].Value, CultureInfo.InvariantCulture) : 0;
            int second = named.Groups[6].Success ? int.Parse(named.Groups[6].Value, CultureInfo.InvariantCulture) : 0;
            string zone = "UTC";
            if (named.Groups[7].Success)
            {
                string tail = named.Groups[7].Value.Trim();
                if (tail.StartsWith("GMT", StringComparison.OrdinalIgnoreCase)) zone = tail;
                else if (tail.StartsWith("UTC", StringComparison.OrdinalIgnoreCase)) zone = tail;
                else if (tail.StartsWith("+", StringComparison.Ordinal) && tail.Length >= 4)
                    zone = "GMT" + tail;
                else if (tail.StartsWith("-", StringComparison.Ordinal) && tail.Length >= 3)
                    zone = "GMT" + tail;
                else if (tail.Equals("Z", StringComparison.OrdinalIgnoreCase)) zone = "UTC";
            }
            return LocalToUtcMs(year, m1, day, hour, minute, second, zone);
        }
        // Month name first: "Feb 01 2020 22:10:05"
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 3 && TryMonth(parts[0], out int m2) &&
            int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int d2) &&
            int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int y2))
        {
            int h2 = 0, mi2 = 0, s2 = 0;
            string zone = "UTC";
            if (parts.Length >= 4 && parts[3].Contains(':'))
            {
                string[] t = parts[3].Split(':');
                h2 = int.Parse(t[0], CultureInfo.InvariantCulture);
                mi2 = t.Length > 1 ? int.Parse(t[1], CultureInfo.InvariantCulture) : 0;
                s2 = t.Length > 2 ? int.Parse(t[2], CultureInfo.InvariantCulture) : 0;
            }
            if (parts.Length >= 5)
            {
                string tail = parts[4];
                if (tail.StartsWith("GMT", StringComparison.OrdinalIgnoreCase) ||
                    tail.StartsWith("UTC", StringComparison.OrdinalIgnoreCase)) zone = tail;
            }
            return LocalToUtcMs(y2, m2, d2, h2, mi2, s2, zone);
        }
        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var dto))
            return dto.ToUnixTimeMilliseconds();
        return null;
    }

    private static bool TryMonth(string token, out int month)
    {
        string[] names = { "Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec" };
        for (int i = 0; i < names.Length; i++)
            if (token.StartsWith(names[i], StringComparison.OrdinalIgnoreCase)) { month = i + 1; return true; }
        month = 1;
        return false;
    }

    public static string ZoneAbbreviation(TimeZoneInfo zone, DateTime local)
    {
        foreach (var pair in ZoneAbbreviations)
            if (pair.Key == zone.Id) return pair.Value;
        if (zone.SupportsDaylightSavingTime && zone.IsDaylightSavingTime(local))
            return zone.DaylightName;
        return string.IsNullOrWhiteSpace(zone.StandardName) ? "UTC" : zone.StandardName;
    }

    private static readonly Dictionary<string, string> ZoneAbbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Asia/Kolkata"] = "IST", ["Asia/Calcutta"] = "IST", ["Asia/Tokyo"] = "JST",
        ["Europe/London"] = "GMT", ["Europe/Berlin"] = "CET", ["Australia/Sydney"] = "AEST",
    };
}
