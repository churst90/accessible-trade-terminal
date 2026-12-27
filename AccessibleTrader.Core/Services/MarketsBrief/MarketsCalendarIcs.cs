using System.Globalization;
using System.Text;
using AccessibleTrader.Core.Services.MarketEvents;

namespace AccessibleTrader.Core.Services.MarketsBrief
{
    /// <summary>
    /// The calendar as a file a calendar app can follow (RFC 5545): the same releases and decisions as
    /// the page, from this week's Monday to a year ahead. Each event's UID is fixed (the US event's id,
    /// or the bank and day), so an app that follows the address updates an event instead of adding a
    /// copy. A release with a known time is a 30-minute event at that moment in UTC; a day with no
    /// announced time is an all-day event.
    /// </summary>
    public static class MarketsCalendarIcs
    {
        public const string PageUrl = "https://accessibletrader.com/calendar";
        public const int DaysAhead = 371;

        public static string Write(
            DateTime nowUtc,
            IReadOnlyList<CentralBankRow> rates,
            IEnumerable<MarketEvent>? usEvents = null,
            IEnumerable<CentralBankMeetingList>? meetings = null)
        {
            nowUtc = DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc);
            var monday = MarketsCalendar.Monday(DateOnly.FromDateTime(nowUtc));
            var entries = MarketsCalendar.Entries(nowUtc, rates, usEvents, meetings, monday, monday.AddDays(DaysAhead))
                .OrderBy(e => e.Date).ThenBy(e => e.At ?? DateTime.MaxValue).ThenBy(e => e.Uid, StringComparer.Ordinal);

            var sb = new StringBuilder();
            void Line(string s) => Fold(sb, s);
            Line("BEGIN:VCALENDAR");
            Line("VERSION:2.0");
            Line("PRODID:-//Accessible Trade Terminal//Economic calendar//EN");
            Line("CALSCALE:GREGORIAN");
            Line("METHOD:PUBLISH");
            Line("X-WR-CALNAME:Economic calendar (Accessible Trade Terminal)");
            Line("REFRESH-INTERVAL;VALUE=DURATION:PT12H");
            Line("X-PUBLISHED-TTL:PT12H");
            string stamp = nowUtc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            foreach (var e in entries)
            {
                Line("BEGIN:VEVENT");
                Line("UID:" + e.Uid + "@accessibletrader.com");
                Line("DTSTAMP:" + stamp);
                if (e.At is { } at)
                {
                    Line("DTSTART:" + at.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
                    Line("DURATION:PT30M");
                }
                else
                {
                    Line("DTSTART;VALUE=DATE:" + e.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                    Line("DTEND;VALUE=DATE:" + e.Date.AddDays(1).ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                }
                Line("SUMMARY:" + Escape(e.Row.What));
                Line("DESCRIPTION:" + Escape($"Previous: {e.Row.Previous}. Actual: {e.Row.Actual}. More on {PageUrl}"));
                Line("URL:" + PageUrl);
                Line("TRANSP:TRANSPARENT");
                Line("END:VEVENT");
            }
            Line("END:VCALENDAR");
            return sb.ToString();
        }

        /// <summary>Backslash, semicolon, comma and line breaks escaped (RFC 5545 3.3.11).</summary>
        internal static string Escape(string s)
            => s.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");

        /// <summary>
        /// One content line, ended by CRLF and folded so no line is over 75 octets (RFC 5545 3.1): a
        /// fold never splits a UTF-8 character, and each continuation starts with one space.
        /// </summary>
        internal static void Fold(StringBuilder sb, string line)
        {
            int limit = 75, used = 0;
            foreach (var rune in line.EnumerateRunes())
            {
                int n = rune.Utf8SequenceLength;
                if (used + n > limit)
                {
                    sb.Append("\r\n ");
                    used = 1;
                }
                sb.Append(rune.ToString());
                used += n;
            }
            sb.Append("\r\n");
        }
    }
}
