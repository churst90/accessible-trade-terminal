using System.Text;
using AccessibleTrader.Core.Services.MarketEvents;
using AccessibleTrader.Core.Services.MarketsBrief;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>The calendar file a calendar app follows (docs/MARKETS_SITE_DESIGN.md, "Calendar").</summary>
public class MarketsBriefCalendarIcsTests
{
    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0, DateTimeKind.Utc);

    private static MarketEvent Us(string id, DateTime at)
        => new(id, MarketEventKind.Economy, "x", "x", Array.Empty<AccessibleTrader.Sdk.Enums.MarketType>(),
            MarketEventImportance.High, at, MarketEventPrecision.Exact, DateOnly.FromDateTime(at), "test");

    private static CentralBankMeetingList Meeting(string bankId, DateOnly day, DateTime? at)
    {
        var bank = MacroCatalog.CentralBanks.Single(b => b.Id == bankId);
        return new CentralBankMeetingList(bank, "test", day, new[] { new ComingUpItem(day, at, $"{bank.Name}'s rate decision", bank.Id) });
    }

    // Thursday 14 January 2027: the file runs from Monday 11 January for a year.
    private static readonly DateTime Now = Utc(2027, 1, 14, 12);

    private static string Write() => MarketsCalendarIcs.Write(Now,
        new[] { new CentralBankRow("boc", "x", "x", "x", "2.25%", "2027-01-13", "x", "x", "x") },
        new[]
        {
            Us("cpi-2027-01-08", Utc(2027, 1, 8, 13, 30)),     // the week before: not in the file
            Us("cpi-2027-01-13", Utc(2027, 1, 13, 13, 30)),
            Us("cpi-2027-11-10", Utc(2027, 11, 10, 14, 30)),   // ten months ahead: in the file
            Us("cpi-2028-01-20", Utc(2028, 1, 20, 13, 30)),    // past a year: not in the file
        },
        new[] { Meeting("boc", new DateOnly(2027, 1, 20), null) });

    private static string[] Lines(string ics) => ics.Split("\r\n");

    [Fact]
    public void Every_line_ends_in_CRLF_and_none_is_over_75_octets()
    {
        string ics = Write();
        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n", ics);
        Assert.EndsWith("END:VCALENDAR\r\n", ics);
        Assert.DoesNotContain('\n', ics.Replace("\r\n", ""));
        Assert.All(Lines(ics), l => Assert.True(Encoding.UTF8.GetByteCount(l) <= 75, l));
    }

    [Fact]
    public void Events_run_from_this_Monday_for_a_year_with_fixed_uids()
    {
        var uids = Lines(Write()).Where(l => l.StartsWith("UID:")).ToList();
        Assert.Equal(new[]
        {
            "UID:cpi-2027-01-13@accessibletrader.com",
            "UID:boc-2027-01-20@accessibletrader.com",
            "UID:cpi-2027-11-10@accessibletrader.com",
        }, uids);
    }

    [Fact]
    public void A_timed_release_is_at_its_moment_in_UTC_and_a_day_without_a_time_is_all_day()
    {
        var lines = Lines(Write());
        int cpi = Array.IndexOf(lines, "UID:cpi-2027-01-13@accessibletrader.com");
        Assert.Contains("DTSTART:20270113T133000Z", lines.Skip(cpi).TakeWhile(l => l != "END:VEVENT"));
        int boc = Array.IndexOf(lines, "UID:boc-2027-01-20@accessibletrader.com");
        var bocEvent = lines.Skip(boc).TakeWhile(l => l != "END:VEVENT").ToList();
        Assert.Contains("DTSTART;VALUE=DATE:20270120", bocEvent);
        Assert.Contains("DTEND;VALUE=DATE:20270121", bocEvent);
        Assert.Contains("SUMMARY:The Bank of Canada's rate decision", bocEvent);
        Assert.Contains(bocEvent, l => l.StartsWith("DESCRIPTION:Previous: 2.25%. Actual: Not out yet."));
    }

    [Fact]
    public void Commas_and_semicolons_are_escaped()
    {
        var lines = Lines(Write());
        Assert.Contains("SUMMARY:US inflation\\, the Consumer Price Index (CPI)", lines);
        Assert.Equal("a\\;b\\,c\\\\d\\ne", MarketsCalendarIcs.Escape("a;b,c\\d\ne"));
    }

    [Fact]
    public void A_long_line_folds_between_characters_and_unfolds_to_the_original()
    {
        string text = "DESCRIPTION:" + string.Concat(Enumerable.Repeat("€STR é ", 40));
        var sb = new StringBuilder();
        MarketsCalendarIcs.Fold(sb, text);
        string folded = sb.ToString();
        Assert.All(folded.Split("\r\n"), l => Assert.True(Encoding.UTF8.GetByteCount(l) <= 75, l));
        Assert.Equal(text, folded.Replace("\r\n ", "").TrimEnd('\r', '\n'));
    }
}
