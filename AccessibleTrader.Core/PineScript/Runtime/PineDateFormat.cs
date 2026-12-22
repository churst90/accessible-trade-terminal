using System.Globalization;
using System.Text;

namespace AccessibleTrader.Core.PineScript.Runtime;

internal static class PineDateFormat
{
    public static string Format(long unixMs, string? format, string zoneId)
    {
        if (string.IsNullOrEmpty(format)) format = "yyyy-MM-dd'T'HH:mm:ssZ";
        var zone = PineTimeZones.FindZone(zoneId);
        DateTime local = PineTimeZones.ToLocal(unixMs, zone.Id);
        var sb = new StringBuilder();
        int i = 0;
        while (i < format.Length)
        {
            char c = format[i];
            if (c == '\'')
            {
                if (i + 1 < format.Length && format[i + 1] == '\'')
                {
                    sb.Append('\'');
                    i += 2;
                    continue;
                }
                i++;
                while (i < format.Length)
                {
                    if (format[i] == '\'')
                    {
                        if (i + 1 < format.Length && format[i + 1] == '\'')
                        {
                            sb.Append('\'');
                            i += 2;
                            continue;
                        }
                        i++;
                        break;
                    }
                    sb.Append(format[i++]);
                }
                continue;
            }
            if (!IsToken(c))
            {
                sb.Append(c);
                i++;
                continue;
            }
            int start = i;
            while (i < format.Length && format[i] == c) i++;
            int count = i - start;
            AppendToken(sb, c, count, local, zone, unixMs);
        }
        return sb.ToString();
    }

    private static bool IsToken(char c) => c is 'y' or 'Y' or 'M' or 'd' or 'D' or 'E' or 'H' or 'h'
        or 'm' or 's' or 'S' or 'a' or 'z' or 'Z' or 'w' or 'u' or 'X' or 'x';

    private static void AppendToken(StringBuilder sb, char token, int count, DateTime local,
        TimeZoneInfo zone, long unixMs)
    {
        CultureInfo inv = CultureInfo.InvariantCulture;
        string Number(int value, bool pad)
        {
            return pad ? value.ToString("00", inv) : value.ToString(inv);
        }
        int isoDow = local.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)local.DayOfWeek;
        switch (token)
        {
            case 'y' or 'Y':
            {
                int year = local.Year;
                if (count == 2) sb.Append((year % 100).ToString("00", inv));
                else sb.Append(year.ToString("D4", inv));
                break;
            }
            case 'M':
            {
                if (count >= 4) sb.Append(local.ToString("MMMM", inv));
                else if (count == 3) sb.Append(local.ToString("MMM", inv));
                else sb.Append(Number(local.Month, count >= 2));
                break;
            }
            case 'd':
                sb.Append(Number(local.Day, count >= 2));
                break;
            case 'D':
                sb.Append(Number(local.DayOfYear, count >= 2));
                break;
            case 'E':
            {
                if (count >= 4) sb.Append(local.ToString("dddd", inv));
                else sb.Append(local.ToString("ddd", inv));
                break;
            }
            case 'H':
                sb.Append(Number(local.Hour, count >= 2));
                break;
            case 'h':
            {
                int h = local.Hour % 12;
                if (h == 0) h = 12;
                sb.Append(Number(h, count >= 2));
                break;
            }
            case 'm':
                sb.Append(Number(local.Minute, count >= 2));
                break;
            case 's':
                sb.Append(Number(local.Second, count >= 2));
                break;
            case 'S':
            {
                int ms = local.Millisecond;
                string text = ms.ToString("000", inv);
                if (count <= 3) sb.Append(text[..count].Length == count ? text.PadRight(count, '0')[..count] : text);
                else sb.Append(text.PadRight(count, '0'));
                break;
            }
            case 'a':
                sb.Append(local.Hour < 12 ? "AM" : "PM");
                break;
            case 'z':
                sb.Append(PineTimeZones.ZoneAbbreviation(zone, local));
                break;
            case 'Z' or 'X' or 'x':
            {
                TimeSpan offset = zone.GetUtcOffset(local);
                char sign = offset < TimeSpan.Zero ? '-' : '+';
                offset = offset.Duration();
                string sep = count >= 2 && (token is 'X' or 'x' || count >= 5) ? ":" : string.Empty;
                sb.Append(sign).Append(offset.Hours.ToString("00", inv)).Append(sep)
                  .Append(offset.Minutes.ToString("00", inv));
                break;
            }
            case 'w':
            {
                // SimpleDateFormat's week-of-year in the US locale: week 1 starts on January 1,
                // and each Sunday after it starts the next week (not ISO weeks).
                var jan1 = new DateTime(local.Year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
                int days = local.DayOfYear - 1;
                int firstSunday = ((int)DayOfWeek.Sunday - (int)jan1.DayOfWeek + 7) % 7;
                int sundays = firstSunday <= days ? (days - firstSunday) / 7 + 1 : 0;
                sb.Append(Number(1 + sundays, count >= 2));
                break;
            }
            case 'u':
                sb.Append(Number(isoDow, count >= 2));
                break;
        }
    }
}
