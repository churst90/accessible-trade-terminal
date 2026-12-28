using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// One account's markets choices (MarketsPreferences) and the "Today for you" page built from them
/// (MarketsToday): what a saved value can never hold, and which sections show for which choices.
/// </summary>
public class MarketsAccountChoicesTests
{
    private static DateTime Utc(int y, int m, int d, int h) => new(y, m, d, h, 0, 0, DateTimeKind.Utc);

    private static MarketsBriefModel Brief(DateTime now) => MarketsBriefModel.Build(
        new MarketsFetchResult(new MarketsSnapshot(DateOnly.FromDateTime(now), Array.Empty<MacroSeries>()), Array.Empty<MarketsSourceStatus>()), now);

    private static MarketsCalendarDay Day(string iso, string heading, params MarketsCalendarRow[] rows) => new(iso, "d-" + iso, heading, rows);

    /// <summary>A brief with two calendar days (Monday 28 and Thursday 31 December), a change, and two market pages' words.</summary>
    private static MarketsBriefModel Full(DateTime now) => Brief(now) with
    {
        WhatChanged = new[] { new MarketsChangedItem("2026-12-24", "US jobless claims", " rose to 220,000.", "jobs") },
        BigPicture = new[] { "Rates are on hold almost everywhere." },
        Calendar = new[]
        {
            new MarketsCalendarWeek("2026-12-28", "w1", "Week of 28 December", new[]
            {
                Day("2026-12-28", "Monday 28 December",
                    new MarketsCalendarRow("US pending home sales", "10 a.m. US Eastern (15:00 UTC)", "1.5%", MarketsCalendar.NotOutYet)),
                Day("2026-12-31", "Thursday 31 December",
                    new MarketsCalendarRow("US jobless claims", MarketsCalendar.NoTime, MarketsTables.NotAvailable, MarketsCalendar.NotOutYet)),
            }),
        },
        Markets = new[]
        {
            new MarketsMarketPage("stocks", new[] { "Stocks line one.", "Stocks line two." }, Array.Empty<MarketsComingUpItem>(), null, Array.Empty<MarketsClosedDay>(), Array.Empty<string>()),
            new MarketsMarketPage("crypto", Array.Empty<string>(), Array.Empty<MarketsComingUpItem>(), null, Array.Empty<MarketsClosedDay>(), Array.Empty<string>()),
        },
    };

    [Fact]
    public void A_new_account_follows_nothing_and_gets_no_email()
    {
        var p = MarketsPreferences.Parse(null);
        Assert.Empty(p.Follows);
        Assert.False(p.Email.Send);
        Assert.Equal(7, p.Email.Hour);
        Assert.Equal("America/New_York", p.Email.TimeZone);
        Assert.Same(MarketsPreferences.Default, MarketsPreferences.Parse("not json"));
    }

    [Fact]
    public void A_saved_value_is_read_back_in_order_with_only_known_markets_a_real_hour_and_a_listed_zone()
    {
        var p = MarketsPreferences.Parse("""{"follows":["indices","nonsense","stocks","stocks"],"email":{"send":true,"hour":31,"timeZone":"Mars/Olympus"}}""");
        Assert.Equal(new[] { "stocks", "indices" }, p.Follows);
        Assert.True(p.Email.Send);
        Assert.Equal(7, p.Email.Hour);
        Assert.Equal(MarketsTimeZones.Default, p.Email.TimeZone);
    }

    [Fact]
    public void Following_twice_changes_nothing_and_stopping_removes_only_that_market()
    {
        var once = MarketsPreferences.Default.WithFollow("crypto", true).WithFollow("bonds", true);
        var twice = once.WithFollow("crypto", true);
        Assert.Equal(once.ToJson(), twice.ToJson());
        Assert.Equal(new[] { "crypto", "bonds" }, twice.Follows);
        Assert.Equal(new[] { "bonds" }, twice.WithFollow("crypto", false).Follows);
        // And it survives a save.
        Assert.Equal(new[] { "crypto", "bonds" }, MarketsPreferences.Parse(twice.ToJson()).Follows);
    }

    [Theory]
    [InlineData(0, "12 midnight")]
    [InlineData(7, "7 a.m.")]
    [InlineData(12, "12 noon")]
    [InlineData(18, "6 p.m.")]
    [InlineData(23, "11 p.m.")]
    public void Hours_are_said_on_the_sites_12_hour_clock(int hour, string words)
        => Assert.Equal(words, MarketsTimeZones.Hour(hour));

    [Fact]
    public void Every_listed_zone_is_named_once_and_known_to_this_machine()
    {
        Assert.Equal(MarketsTimeZones.All.Count, MarketsTimeZones.All.Select(z => z.Id).Distinct().Count());
        Assert.Equal(MarketsTimeZones.All.Count, MarketsTimeZones.All.Select(z => z.Name).Distinct().Count());
        Assert.All(MarketsTimeZones.All, z => Assert.True(TimeZoneInfo.TryFindSystemTimeZoneById(z.Id, out _), z.Id));
    }

    [Fact]
    public void The_email_sentence_says_off_or_when_and_where()
    {
        Assert.Equal("Your morning email is off.", MarketsToday.EmailSentence(new MarketsEmailChoices()));
        Assert.Equal("Your morning email is on: 7 a.m. New York (US Eastern) time, on weekdays.",
            MarketsToday.EmailSentence(new MarketsEmailChoices { Send = true }));
        Assert.Equal("Your morning email is on: 12 noon UTC, every day.",
            MarketsToday.EmailSentence(new MarketsEmailChoices { Send = true, Hour = 12, TimeZone = "UTC", EveryDay = true }));
    }

    [Fact]
    public void Today_shows_each_followed_market_in_page_order_and_says_so_when_a_market_has_nothing_new()
    {
        var now = Utc(2026, 12, 29, 12);   // a Tuesday
        var prefs = MarketsPreferences.Default.WithFollow("crypto", true).WithFollow("stocks", true);

        var today = MarketsToday.Build(Full(now), prefs, now);

        Assert.Equal(new[] { "stocks", "crypto" }, today.Markets!.Select(m => m.Id));
        Assert.Equal(new[] { "Stocks line one.", "Stocks line two." }, today.Markets![0].Lines);
        Assert.Equal(new[] { MarketsToday.NothingNew }, today.Markets![1].Lines);
        Assert.Null(today.NoMarkets);
        Assert.Equal("Tuesday 29 December 2026", today.Day);
        Assert.Equal("2026-12-29", today.DayIso);

        // Every market page can be followed and is named on the Today page, commodities included.
        var all = MarketsMarketPages.Ids.Aggregate(MarketsPreferences.Default, (p, id) => p.WithFollow(id, true));
        Assert.Equal(MarketsMarketPages.Ids, MarketsToday.Build(Full(now), all, now).Markets!.Select(m => m.Id));
        Assert.Equal("Commodities", MarketsToday.Build(Full(now), MarketsPreferences.Default.WithFollow("commodities", true), now).Markets!.Single().Name);
    }

    [Fact]
    public void Following_nothing_says_where_to_follow_a_market()
    {
        var now = Utc(2026, 12, 29, 12);
        var today = MarketsToday.Build(Full(now), MarketsPreferences.Default, now);
        Assert.Empty(today.Markets!);
        Assert.Equal(MarketsToday.NoMarkets, today.NoMarkets);
    }

    [Fact]
    public void Coming_up_is_today_and_tomorrow_on_a_weekday_and_the_whole_week_on_a_Monday()
    {
        // Wednesday 30 December: Thursday's row is tomorrow's.
        var wednesday = Utc(2026, 12, 30, 12);
        var mid = MarketsToday.Build(Full(wednesday), MarketsPreferences.Default, wednesday);
        Assert.Equal("Coming up today and tomorrow", mid.ComingUpHeading);
        Assert.Equal(new[] { "Thursday 31 December: US jobless claims, time not announced." }, mid.ComingUp);

        // Monday 28 December: the whole week, both rows.
        var monday = Utc(2026, 12, 28, 12);
        var week = MarketsToday.Build(Full(monday), MarketsPreferences.Default, monday);
        Assert.Equal("The week ahead", week.ComingUpHeading);
        Assert.Equal(new[]
        {
            "Monday 28 December: US pending home sales at 10 a.m. US Eastern (15:00 UTC). Previous 1.5%.",
            "Thursday 31 December: US jobless claims, time not announced.",
        }, week.ComingUp);

        // The week ahead switched off: a Monday is like any day.
        var noWeek = MarketsPreferences.Default with { Email = new MarketsEmailChoices { WeekAhead = false } };
        Assert.Equal("Coming up today and tomorrow", MarketsToday.Build(Full(monday), noWeek, monday).ComingUpHeading);
    }

    [Fact]
    public void The_day_is_the_one_in_the_accounts_time_zone()
    {
        // 03:00 UTC on Tuesday is still Monday evening in New York, and already Tuesday in Tokyo.
        var now = Utc(2026, 12, 29, 3);
        Assert.Equal("2026-12-28", MarketsToday.Build(Full(now), MarketsPreferences.Default, now).DayIso);
        var tokyo = MarketsPreferences.Default with { Email = new MarketsEmailChoices { TimeZone = "Asia/Tokyo" } };
        Assert.Equal("2026-12-29", MarketsToday.Build(Full(now), tokyo, now).DayIso);
    }

    [Fact]
    public void A_section_whose_choice_is_off_is_not_there_and_choosing_nothing_says_so()
    {
        var now = Utc(2026, 12, 29, 12);
        var bigOnly = MarketsPreferences.Default with
        {
            Email = new MarketsEmailChoices { Changes = false, MarketLines = false, ComingUp = false, WeekAhead = false, BigPicture = true },
        };
        var some = MarketsToday.Build(Full(now), bigOnly, now);
        Assert.Null(some.Changed);
        Assert.Null(some.Markets);
        Assert.Null(some.ComingUp);
        Assert.Equal(new[] { "Rates are on hold almost everywhere." }, some.BigPicture);
        Assert.Null(some.NothingChosen);

        var none = MarketsToday.Build(Full(now), bigOnly with { Email = bigOnly.Email with { BigPicture = false } }, now);
        Assert.Null(none.BigPicture);
        Assert.Equal(MarketsToday.NothingChosen, none.NothingChosen);
    }

    [Fact]
    public void A_calendar_row_names_what_is_known_and_leaves_out_what_is_not()
    {
        Assert.Equal("Friday 8 January: US jobs report at 8:30 a.m. US Eastern (13:30 UTC). Previous 4.6%. Actual 4.5%.",
            MarketsToday.Sentence("Friday 8 January", new MarketsCalendarRow("US jobs report", "8:30 a.m. US Eastern (13:30 UTC)", "4.6%", "4.5%")));
        Assert.Equal("Friday 8 January: US jobs report, time not announced. See What changed for the figure.",
            MarketsToday.Sentence("Friday 8 January", new MarketsCalendarRow("US jobs report", MarketsCalendar.NoTime, MarketsTables.NotAvailable, "See What changed")));
    }
}
