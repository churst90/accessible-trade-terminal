using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The five market pages' changing words (MarketsMarketPages): the clock sentences, the holidays, and
/// the figures with their credits. Times are checked on both sides of the US clock changes.
/// </summary>
public class MarketsBriefMarketPagesTests
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "MarketsBrief", name));

    private static DateTime Utc(int y, int m, int d, int h, int min = 0) => new(y, m, d, h, min, 0, DateTimeKind.Utc);

    private static MacroSeries Series(string id, params (int Day, double Value)[] points)
        => new(id, points.Select(p => new MacroPoint(new DateOnly(2026, 12, p.Day), p.Value)));

    private static MarketsFetchResult Fetch(params MacroSeries[] series)
        => new(new MarketsSnapshot(new DateOnly(2026, 12, 26), series), Array.Empty<MarketsSourceStatus>());

    private static IReadOnlyList<MarketsMarketPage> Pages(MarketsFetchResult fetch, DateTime now)
        => MarketsMarketPages.Build(fetch, now, publishers => publishers, Array.Empty<AccessibleTrader.Core.Services.MarketEvents.MarketEvent>(),
            Array.Empty<CentralBankMeetingList>());

    [Fact]
    public void The_next_six_closed_days_are_full_day_holidays_with_the_exchanges_names()
    {
        var closed = MarketsMarketPages.Closed(Utc(2026, 12, 27, 9), MarketsMarketPages.ClosedDays);
        Assert.Equal(new[]
        {
            ("2027-01-01", "Friday 1 January 2027", "New Year's Day"),
            ("2027-01-18", "Monday 18 January 2027", "Martin Luther King, Jr. Day"),
            ("2027-02-15", "Monday 15 February 2027", "Washington's Birthday (Presidents' Day)"),
            ("2027-03-26", "Friday 26 March 2027", "Good Friday"),
            ("2027-05-31", "Monday 31 May 2027", "Memorial Day"),
            // 19 June 2027 is a Saturday: kept on the Friday.
            ("2027-06-18", "Friday 18 June 2027", "Juneteenth National Independence Day (observed)"),
        }, closed.Select(c => (c.Date, c.Day, c.Holiday)));
    }

    [Fact]
    public void A_Saturday_New_Year_closes_no_day_and_a_Saturday_Christmas_closes_the_Friday()
    {
        // Christmas 2027 and New Year's Day 2028 are both Saturdays. The exchanges close Friday 24
        // December but trade on Friday 31 December, the year's last day.
        var closed = MarketsMarketPages.Closed(Utc(2027, 12, 20, 15), 2);
        Assert.Equal(new[] { ("2027-12-24", "Christmas Day (observed)"), ("2028-01-17", "Martin Luther King, Jr. Day") },
            closed.Select(c => (c.Date, c.Holiday)));
    }

    [Fact]
    public void Stocks_say_whether_they_are_open_and_when_they_next_open_skipping_holidays()
    {
        Assert.Equal("US stock markets are closed. They next open on Monday 28 December 2026 at 9:30 a.m. US Eastern (14:30 UTC).",
            MarketsMarketPages.StocksNow(Utc(2026, 12, 27, 9)));
        Assert.Equal("US stock markets are closed. They next open later today at 9:30 a.m. US Eastern (14:30 UTC).",
            MarketsMarketPages.StocksNow(Utc(2026, 12, 28, 12)));
        Assert.Equal("US stock markets are open now, until 4:00 p.m. US Eastern (21:00 UTC).",
            MarketsMarketPages.StocksNow(Utc(2026, 12, 28, 15)));
        // Thursday evening before New Year's Day: Friday is a holiday, so Monday.
        Assert.Equal("US stock markets are closed. They next open on Monday 4 January 2027 at 9:30 a.m. US Eastern (14:30 UTC).",
            MarketsMarketPages.StocksNow(Utc(2026, 12, 31, 22)));
        // Summer time: 9:30 a.m. US Eastern is 13:30 UTC.
        Assert.Equal("US stock markets are closed. They next open on Monday 7 June 2027 at 9:30 a.m. US Eastern (13:30 UTC).",
            MarketsMarketPages.StocksNow(Utc(2027, 6, 5, 12)));
    }

    [Fact]
    public void Stock_hours_give_UTC_and_warn_of_a_clock_change_on_its_first_trading_day()
    {
        Assert.Equal("Regular trading runs from 9:30 a.m. to 4:00 p.m. US Eastern, Monday to Friday: 14:30 to 21:00 UTC.",
            MarketsMarketPages.StocksHours(Utc(2026, 12, 27, 9)));
        // The clocks change on Sunday 14 March 2027.
        Assert.Equal("Regular trading runs from 9:30 a.m. to 4:00 p.m. US Eastern, Monday to Friday: 14:30 to 21:00 UTC."
            + " From Monday 15 March 2027, after the US clocks change, that is 13:30 to 20:00 UTC.",
            MarketsMarketPages.StocksHours(Utc(2027, 3, 1, 12)));
    }

    [Fact]
    public void Forex_says_the_week_is_open_or_when_it_opens_again()
    {
        Assert.Equal("The currency market is closed for the weekend. It opens again later today at 5:00 p.m. US Eastern (22:00 UTC).",
            MarketsMarketPages.ForexNow(Utc(2026, 12, 27, 9)));
        Assert.Equal("The currency market is closed for the weekend. It opens again on Sunday 3 January 2027 at 5:00 p.m. US Eastern (22:00 UTC).",
            MarketsMarketPages.ForexNow(Utc(2027, 1, 1, 23)));
        Assert.Equal("The currency market is open now, until 5:00 p.m. US Eastern (22:00 UTC) on Friday 1 January 2027.",
            MarketsMarketPages.ForexNow(Utc(2026, 12, 29, 15)));
        Assert.Equal("The currency market trades around the clock from 5:00 p.m. US Eastern on Sunday to 5:00 p.m. on Friday: 22:00 UTC on Sunday to 22:00 UTC on Friday.",
            MarketsMarketPages.ForexHours(Utc(2026, 12, 27, 9)));
    }

    [Fact]
    public void Forex_reads_the_ECB_reference_rates_and_the_dollar_index_and_credits_only_what_it_shows()
    {
        var rates = MacroReaders.EcbExchangeRates(Fixture("ecb_exr_handmade.csv"));
        Assert.Equal(new[] { MacroIds.EurChf, MacroIds.EurGbp, MacroIds.EurJpy, MacroIds.EurUsd }, rates.Select(s => s.Id).OrderBy(i => i));

        var forex = Pages(Fetch(rates.Append(Series(MacroIds.DollarBroad, (17, 120.00), (18, 120.36))).ToArray()), Utc(2026, 12, 27, 9))
            .Single(p => p.Id == "forex");
        Assert.Equal(new[]
        {
            "The currency market is closed for the weekend. It opens again later today at 5:00 p.m. US Eastern (22:00 UTC).",
            "On 24 December 2026 one euro bought 1.1736 US dollars, 0.8726 British pounds, 183.12 Japanese yen and 0.9311 Swiss francs, at the European Central Bank's reference rates.",
            // 1.1741 to 1.1736 is less than 0.05%.
            "The euro was unchanged against the US dollar from the day before.",
            "On 18 December 2026 the Federal Reserve's broad dollar index, which measures the US dollar against the currencies of the main US trading partners, was 120.36, up 0.3% from the day before.",
        }, forex.Today);
        Assert.Equal(new[] { "ECB", "Federal Reserve Board" }, forex.Credits);

        // Only the dollar index: the ECB is not credited, and a rate missing on the newest day is left out.
        var dollarOnly = Pages(Fetch(Series(MacroIds.DollarBroad, (18, 120.30)), Series(MacroIds.EurUsd, (22, 1.15), (23, 1.17)),
            Series(MacroIds.EurJpy, (22, 180.5))), Utc(2026, 12, 27, 9)).Single(p => p.Id == "forex");
        Assert.Equal("On 23 December 2026 one euro bought 1.1700 US dollars, at the European Central Bank's reference rates.", dollarOnly.Today[1]);
        Assert.Equal("The euro was up 1.7% against the US dollar from the day before.", dollarOnly.Today[2]);
        var noEuro = Pages(Fetch(Series(MacroIds.DollarBroad, (18, 120.30))), Utc(2026, 12, 27, 9)).Single(p => p.Id == "forex");
        Assert.Equal(new[] { "Federal Reserve Board" }, noEuro.Credits);
        Assert.Equal(2, noEuro.Today.Count);
    }

    [Fact]
    public void Bonds_give_the_Treasury_yields_the_curve_and_the_euro_area_and_credit_each()
    {
        var bonds = Pages(Fetch(
                Series(MacroIds.Us10Y, (23, 4.12), (24, 4.15)),
                Series(MacroIds.Us2Y, (23, 3.50), (24, 3.52)),
                Series(MacroIds.Us3M, (24, 3.61)),
                Series(MacroIds.Ea10Y, (23, 2.87))),
            Utc(2026, 12, 27, 9)).Single(p => p.Id == "bonds");
        Assert.Equal("On 24 December 2026 the US 10-year Treasury yield was 4.15%, up 0.03 percentage points from the day before.", bonds.Today[0]);
        Assert.Equal("The 2-year yield was 3.52% and the 3-month yield was 3.61%.", bonds.Today[1]);
        Assert.StartsWith("The US yield curve is normal", bonds.Today[2]);
        Assert.Equal("On 23 December 2026 the 10-year yield on the euro area's AAA-rated government bonds was 2.87%.", bonds.Today[3]);
        Assert.Equal(new[] { "U.S. Treasury", "ECB" }, bonds.Credits);

        var euroOnly = Pages(Fetch(Series(MacroIds.Ea10Y, (23, 2.87))), Utc(2026, 12, 27, 9)).Single(p => p.Id == "bonds");
        Assert.Equal(new[] { "ECB" }, euroOnly.Credits);
        Assert.Single(euroOnly.Today);
        Assert.Empty(Pages(Fetch(), Utc(2026, 12, 27, 9)).Single(p => p.Id == "bonds").Credits);
    }

    [Fact]
    public void Every_page_is_there_in_order_and_only_stocks_and_indices_list_closed_days()
    {
        var pages = Pages(Fetch(), Utc(2026, 12, 27, 9));
        Assert.Equal(MarketsMarketPages.Ids, pages.Select(p => p.Id));
        Assert.Equal(new[] { "stocks", "indices" }, pages.Where(p => p.Closed.Count > 0).Select(p => p.Id));
        // With no figures, bonds have nothing to say (the page says the figures are not available); the rest still have their clocks.
        Assert.Equal(new[] { "bonds" }, pages.Where(p => p.Today.Count == 0).Select(p => p.Id));
        Assert.All(pages.Where(p => p.Id is "stocks" or "crypto" or "indices"), p => Assert.Empty(p.Credits));
    }
}
