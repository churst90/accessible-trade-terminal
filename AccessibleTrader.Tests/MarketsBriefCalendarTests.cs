using AccessibleTrader.Core.Services.MarketEvents;
using AccessibleTrader.Core.Services.MarketsBrief;
using Xunit;

namespace AccessibleTrader.Tests;

/// <summary>The calendar page's weeks, days and cells (docs/MARKETS_SITE_DESIGN.md, "Calendar").</summary>
public class MarketsBriefCalendarTests
{
    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0, DateTimeKind.Utc);

    private static MarketEvent Us(string id, DateTime at, MarketEventFigures? figures = null, string spoken = "x")
        => new(id, id.StartsWith("fomc") ? MarketEventKind.Fed : MarketEventKind.Economy, spoken, spoken,
            Array.Empty<AccessibleTrader.Sdk.Enums.MarketType>(), MarketEventImportance.High, at, MarketEventPrecision.Exact,
            DateOnly.FromDateTime(at), "test", figures);

    private static MarketEventFigures Cpi(double cpi, double core) => new(new[]
    {
        new MarketEventFigure("CPI", cpi, null, MarketEventFigureUnit.Percent, MarketEventFigureDirection.HigherIsHotter),
        new MarketEventFigure("core CPI", core, null, MarketEventFigureUnit.Percent, MarketEventFigureDirection.HigherIsHotter),
    });

    private static MarketEventFigures Jobs(double payrolls, double unemployment) => new(new[]
    {
        new MarketEventFigure("payrolls", payrolls, null, MarketEventFigureUnit.Thousands, MarketEventFigureDirection.HigherIsStronger),
        new MarketEventFigure("unemployment", unemployment, null, MarketEventFigureUnit.Percent, MarketEventFigureDirection.HigherIsWeaker),
    });

    private static MarketEventFigures Gdp(double growth, int estimate) => new(new[]
    {
        new MarketEventFigure("GDP", growth, null, MarketEventFigureUnit.Percent, MarketEventFigureDirection.HigherIsStronger),
    }, estimate);

    private static CentralBankRow Rate(string id, string rate, string asOf)
        => new(id, id, "x", "x", rate, asOf, asOf, "x", "x");

    private static CentralBankMeetingList Meeting(string bankId, DateOnly day, DateTime? at)
    {
        var bank = MacroCatalog.CentralBanks.Single(b => b.Id == bankId);
        return new CentralBankMeetingList(bank, "test", day, new[] { new ComingUpItem(day, at, $"{bank.Name}'s rate decision", bank.Id) });
    }

    // Thursday 14 January 2027, 12:00 UTC: this week runs from Monday 11 January.
    private static readonly DateTime Now = Utc(2027, 1, 14, 12);

    private static IReadOnlyList<MarketsCalendarWeek> Build() => MarketsCalendar.Build(Now,
        new[] { Rate("fed", "3.50% to 3.75%", "2027-01-13"), Rate("ecb", "2.00%", "2027-01-13"), Rate("boe", "3.75%", "2027-01-12") },
        new[]
        {
            Us("cpi-2026-12-10", Utc(2026, 12, 10, 13, 30), Cpi(0.3, 0.2)),
            Us("cpi-2027-01-13", Utc(2027, 1, 13, 13, 30), Cpi(0.4, 0.3)),
            Us("nfp-2026-12-04", Utc(2026, 12, 4, 13, 30), Jobs(-20, 4.6)),
            Us("nfp-2027-01-15", Utc(2027, 1, 15, 13, 30)),
            Us("ppi-2026-12-11", Utc(2026, 12, 11, 13, 30)),
            Us("ppi-2027-01-12", Utc(2027, 1, 12, 13, 30)),
            Us("gdp-2026-11-25", Utc(2026, 11, 25, 13, 30), Gdp(4.3, 2)),
            Us("gdp-2026-12-23", Utc(2026, 12, 23, 13, 30)),
            Us("gdp-2027-01-28", Utc(2027, 1, 28, 13, 30)),
            Us("fomc-2027-01-27", Utc(2027, 1, 27, 19, 0), spoken: "Fed decision"),
        },
        new[]
        {
            Meeting("ecb", new DateOnly(2027, 1, 12), Utc(2027, 1, 12, 13, 15)),
            Meeting("boe", new DateOnly(2027, 1, 13), Utc(2027, 1, 13, 12, 0)),
            Meeting("boc", new DateOnly(2027, 1, 20), null),
        });

    [Fact]
    public void Four_weeks_from_this_Monday_with_only_the_days_that_have_releases_and_empty_weeks_kept()
    {
        var weeks = Build();

        Assert.Equal(new[] { "2027-01-11", "2027-01-18", "2027-01-25", "2027-02-01" }, weeks.Select(w => w.Monday));
        Assert.Equal("Week of Monday 11 January", weeks[0].Heading);
        Assert.Equal("week-2027-01-11", weeks[0].Id);
        // Past days of this week stay; Thursday 14 January has nothing, so it is left out.
        Assert.Equal(new[] { "2027-01-12", "2027-01-13", "2027-01-15" }, weeks[0].Days.Select(d => d.Date));
        Assert.Equal("Wednesday 13 January", weeks[0].Days[1].Heading);
        Assert.Equal("day-2027-01-13", weeks[0].Days[1].Id);
        Assert.Empty(weeks[3].Days);
        // Within a day, by time: the Bank of England at 12:00 UTC before the CPI at 13:30.
        Assert.Equal(new[] { "The Bank of England's rate decision", "US inflation, the Consumer Price Index (CPI)" },
            weeks[0].Days[1].Rows.Select(r => r.What));
    }

    [Fact]
    public void A_release_says_its_figure_once_out_and_the_previous_is_only_the_release_just_before()
    {
        var weeks = Build();
        var row = (string date, string what) => weeks.SelectMany(w => w.Days).Single(d => d.Date == date).Rows.Single(r => r.What.StartsWith(what));

        var cpi = row("2027-01-13", "US inflation");
        Assert.Equal("8:30 a.m. US Eastern (13:30 UTC)", cpi.When);
        Assert.Equal("Prices up 0.4% in the month; core prices up 0.3%", cpi.Actual);
        Assert.Equal("Prices up 0.3% in the month; core prices up 0.2%", cpi.Previous);

        var jobs = row("2027-01-15", "The US jobs report");
        Assert.Equal(MarketsCalendar.NotOutYet, jobs.Actual);
        Assert.Equal("Payrolls down 20 thousand; unemployment 4.6%", jobs.Previous);

        // Past with no figure in the data: see the publisher, never "Not out yet".
        var ppi = row("2027-01-12", "US producer prices");
        Assert.Equal("See the Bureau of Labor Statistics", ppi.Actual);
        Assert.Equal(MarketsTables.NotAvailable, ppi.Previous);

        // The release just before (23 December) has no figure: not the older November one.
        var gdp = row("2027-01-28", "US economic growth");
        Assert.Equal(MarketsTables.NotAvailable, gdp.Previous);
        Assert.Equal(MarketsCalendar.NotOutYet, gdp.Actual);
    }

    [Fact]
    public void A_rate_decision_ahead_shows_the_rate_now_and_one_past_shows_the_rate_only_once_the_table_has_caught_up()
    {
        var weeks = Build();
        var row = (string date) => weeks.SelectMany(w => w.Days).Single(d => d.Date == date).Rows.First(r => r.What.EndsWith("rate decision"));

        var fed = row("2027-01-27");
        Assert.Equal("The Federal Reserve's rate decision", fed.What);
        Assert.Equal("3.50% to 3.75%", fed.Previous);
        Assert.Equal(MarketsCalendar.NotOutYet, fed.Actual);

        Assert.Equal("2.00%", row("2027-01-12").Actual);                     // ECB: table dated the 13th
        Assert.Equal("See the Bank of England", row("2027-01-13").Actual);   // table still dated the 12th
        Assert.Equal(MarketsCalendar.NoTime, row("2027-01-20").When);        // Bank of Canada: day only
    }

    [Theory]
    [InlineData(-0.5, 2, "Shrank 0.5% at an annual rate (second estimate)")]
    [InlineData(0.04, 1, "Flat, 0.0% at an annual rate (first estimate)")]
    [InlineData(2.3, 3, "Grew 2.3% at an annual rate (third estimate)")]
    public void Growth_says_which_way_and_which_estimate(double growth, int estimate, string expected)
        => Assert.Equal(expected, MarketsCalendar.Figure(Us("gdp-2027-01-28", Utc(2027, 1, 28, 13, 30), Gdp(growth, estimate))));

    [Fact]
    public void Payrolls_over_a_thousand_thousand_are_millions_and_a_flat_month_is_unchanged()
    {
        Assert.Equal("Payrolls up 1.2 million; unemployment 4.0%", MarketsCalendar.Figure(Us("nfp-2027-01-08", Utc(2027, 1, 8, 13, 30), Jobs(1200, 4.0))));
        Assert.Equal("Payrolls unchanged; unemployment 4.0%", MarketsCalendar.Figure(Us("nfp-2027-01-08", Utc(2027, 1, 8, 13, 30), Jobs(0.2, 4.0))));
        Assert.Equal("Prices unchanged in the month; core prices down 0.1%", MarketsCalendar.Figure(Us("cpi-2027-01-13", Utc(2027, 1, 13, 13, 30), Cpi(0.0, -0.1))));
    }
}
