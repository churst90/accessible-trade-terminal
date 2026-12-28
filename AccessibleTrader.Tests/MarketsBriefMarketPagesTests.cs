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
    public void Stocks_say_which_trading_is_open_first_and_when_regular_trading_next_opens_skipping_holidays()
    {
        // Sunday morning: closed, overnight trading starts that evening.
        Assert.Equal(new[]
        {
            "US stock markets are closed.",
            "Regular trading next opens on Monday 28 December 2026 at 9:30 a.m. US Eastern (14:30 UTC).",
            "Nasdaq and NYSE Arca open again for overnight trading later today at 9:00 p.m. US Eastern (02:00 UTC).",
        }, MarketsMarketPages.StocksNow(Utc(2026, 12, 27, 9)));
        // 7:00 a.m. on a trading day: still the overnight session.
        Assert.Equal(new[]
        {
            "Nasdaq and NYSE Arca are open now for overnight trading.",
            "Regular trading next opens later today at 9:30 a.m. US Eastern (14:30 UTC).",
        }, MarketsMarketPages.StocksNow(Utc(2026, 12, 28, 12)));
        Assert.Equal(new[] { "US stock markets are open now for regular trading.", "Regular trading ends today at 4:00 p.m. US Eastern (21:00 UTC)." },
            MarketsMarketPages.StocksNow(Utc(2026, 12, 28, 15)));
        // 5:00 p.m.: the extended session to 8:00 p.m.
        Assert.Equal(new[]
        {
            "Nasdaq and NYSE Arca are open now for extended trading.",
            "Extended trading ends today at 8:00 p.m. US Eastern (01:00 UTC); regular trading next opens on Tuesday 29 December 2026 at 9:30 a.m. US Eastern (14:30 UTC).",
        }, MarketsMarketPages.StocksNow(Utc(2026, 12, 28, 22)));
        // 8:30 p.m.: the hour's stop between 8:00 and 9:00 p.m.
        Assert.Equal(new[]
        {
            "US stock markets are closed.",
            "Regular trading next opens on Tuesday 29 December 2026 at 9:30 a.m. US Eastern (14:30 UTC).",
            "Nasdaq and NYSE Arca open again for overnight trading later today at 9:00 p.m. US Eastern (02:00 UTC).",
        }, MarketsMarketPages.StocksNow(Utc(2026, 12, 29, 1, 30)));
        // Thursday 10:00 p.m. before New Year's Day: Friday is a holiday, so nothing until Sunday evening and Monday.
        Assert.Equal(new[]
        {
            "US stock markets are closed.",
            "Regular trading next opens on Monday 4 January 2027 at 9:30 a.m. US Eastern (14:30 UTC).",
            "Nasdaq and NYSE Arca open again for overnight trading on Sunday 3 January 2027 at 9:00 p.m. US Eastern (02:00 UTC).",
        }, MarketsMarketPages.StocksNow(Utc(2027, 1, 1, 3)));
        // Summer time: 9:30 a.m. US Eastern is 13:30 UTC, 9:00 p.m. is 01:00 UTC.
        Assert.Equal(new[]
        {
            "US stock markets are closed.",
            "Regular trading next opens on Monday 7 June 2027 at 9:30 a.m. US Eastern (13:30 UTC).",
            "Nasdaq and NYSE Arca open again for overnight trading on Sunday 6 June 2027 at 9:00 p.m. US Eastern (01:00 UTC).",
        }, MarketsMarketPages.StocksNow(Utc(2027, 6, 5, 12)));
    }

    [Fact]
    public void The_stocks_page_heading_is_its_first_sentence_whole()
    {
        var stocks = Pages(Fetch(), Utc(2026, 12, 28, 22)).Single(p => p.Id == "stocks");
        Assert.Equal("Nasdaq and NYSE Arca are open now for extended trading", stocks.Headline);
        Assert.Null(Pages(Fetch(), Utc(2026, 12, 27, 9)).Single(p => p.Id == "bonds").Headline);
    }

    [Fact]
    public void Indices_lead_with_the_index_funds_and_do_not_repeat_the_stocks_heading()
    {
        // Each heading is short, the times follow it (accessibility lead, 2026-12-28), and the indices
        // heading is about indices, so /markets does not say the same sentence twice.
        var open = Pages(Fetch(), Utc(2026, 12, 28, 15));
        Assert.Equal("US stock markets are open now for regular trading", open.Single(p => p.Id == "stocks").Headline);
        Assert.Equal(new[] { "US index funds are open now for regular trading.", "Regular trading ends today at 4:00 p.m. US Eastern (21:00 UTC)." },
            open.Single(p => p.Id == "indices").Today);
        Assert.Equal(new[]
        {
            "US index funds are closed for regular trading.",
            "Regular trading next opens on Tuesday 29 December 2026 at 9:30 a.m. US Eastern (14:30 UTC).",
            "Nasdaq and NYSE Arca open again for overnight trading later today at 9:00 p.m. US Eastern (02:00 UTC).",
        }, Pages(Fetch(), Utc(2026, 12, 29, 1, 30)).Single(p => p.Id == "indices").Today);
        // Overnight: the funds' regular session is shut; the stock sentence says what is open.
        Assert.Equal(new[]
        {
            "US index funds are closed for regular trading.",
            "Nasdaq and NYSE Arca are open now for overnight trading.",
            "Regular trading next opens later today at 9:30 a.m. US Eastern (14:30 UTC).",
        }, Pages(Fetch(), Utc(2026, 12, 28, 12)).Single(p => p.Id == "indices").Today);
        Assert.All(new[] { Utc(2026, 12, 27, 9), Utc(2026, 12, 28, 12), Utc(2026, 12, 28, 15), Utc(2026, 12, 28, 22), Utc(2027, 1, 1, 3) }, t =>
        {
            var pages = Pages(Fetch(), t);
            Assert.NotEqual(pages.Single(p => p.Id == "stocks").Headline, pages.Single(p => p.Id == "indices").Headline);
        });
    }

    [Fact]
    public void Stock_hours_give_UTC_with_the_days_and_warn_of_a_clock_change_on_its_first_trading_day()
    {
        const string Extended = " Since Sunday 6 December 2026, Nasdaq and NYSE Arca also trade US stocks 23 hours a day on weekdays,"
            + " from 9:00 p.m. US Eastern on Sunday to 8:00 p.m. on Friday ({0} UTC on Monday to {1} UTC on Saturday),"
            + " stopping for an hour from 8:00 to 9:00 p.m. on the other evenings. The New York Stock Exchange itself keeps regular hours.";
        Assert.Equal("Regular trading runs from 9:30 a.m. to 4:00 p.m. US Eastern, Monday to Friday: 14:30 to 21:00 UTC."
            + string.Format(Extended, "02:00", "01:00"),
            MarketsMarketPages.StocksHours(Utc(2026, 12, 27, 9)));
        // The clocks change on Sunday 14 March 2027.
        Assert.Equal("Regular trading runs from 9:30 a.m. to 4:00 p.m. US Eastern, Monday to Friday: 14:30 to 21:00 UTC."
            + string.Format(Extended, "02:00", "01:00")
            + " From Monday 15 March 2027, after the US clocks change, regular trading is 13:30 to 20:00 UTC.",
            MarketsMarketPages.StocksHours(Utc(2027, 3, 1, 12)));
        Assert.Contains("(01:00 UTC on Monday to 00:00 UTC on Saturday)", MarketsMarketPages.StocksHours(Utc(2027, 6, 5, 12)));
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
    public void Forex_reads_the_ECB_reference_rates_for_every_currency_in_the_table()
    {
        var rates = MacroReaders.EcbExchangeRates(Fixture("ecb_exr_handmade.csv"));
        Assert.Equal(new[] { MacroIds.EurChf, MacroIds.EurGbp, MacroIds.EurJpy, MacroIds.EurUsd }, rates.Select(s => s.Id).OrderBy(i => i));

        string csv = "KEY,FREQ,CURRENCY,CURRENCY_DENOM,EXR_TYPE,EXR_SUFFIX,TIME_PERIOD,OBS_VALUE,OBS_STATUS,TITLE\n"
            + string.Concat(new[] { "CNY", "CAD", "AUD", "INR", "BRL", "MXN", "ZAR" }
                .Select(c => $"EXR.D.{c}.EUR.SP00.A,D,{c},EUR,SP00,A,2026-12-24,2.5,A,x\n"));
        Assert.Equal(new[] { MacroIds.EurAud, MacroIds.EurBrl, MacroIds.EurCad, MacroIds.EurCny, MacroIds.EurInr, MacroIds.EurMxn, MacroIds.EurZar }.OrderBy(i => i),
            MacroReaders.EcbExchangeRates(csv).Select(s => s.Id).OrderBy(i => i));
        // Every currency in the table is asked of the ECB.
        string ecb = MarketsSources.For(new DateOnly(2026, 12, 28)).Single(s => s.Id == "ecb-exr").Url.ToString();
        Assert.All(MarketsMarketPages.Currencies.Where(c => c.Code != "EUR"), c => Assert.Contains("+" + c.Code + "+", ecb.Replace("EXR/D.", "EXR/D.+").Replace(".EUR.", "+.EUR.")));
    }

    [Fact]
    public void Forex_gives_what_a_dollar_bought_its_moves_and_leads_with_how_the_dollar_did()
    {
        var rates = MacroReaders.EcbExchangeRates(Fixture("ecb_exr_handmade.csv"))
            .Append(Series(MacroIds.EurCny, (23, 8.26), (24, 8.25)))
            // No rate on the newest day: left out of the table.
            .Append(Series(MacroIds.EurMxn, (23, 21.0)));
        var forex = Pages(Fetch(rates.Append(Series(MacroIds.DollarBroad, (17, 120.00), (18, 120.36))).ToArray()), Utc(2026, 12, 27, 9))
            .Single(p => p.Id == "forex");
        // A dollar's worth = the currency's euro rate / the dollar's euro rate; 1/1.1736 for the euro itself.
        Assert.Equal(new[]
        {
            ("EUR", "0.8521", (string?)"unchanged"),   // 0.8517 to 0.8521 is under 0.05%
            ("JPY", "156.03", "up 0.1%"),
            ("CNY", "7.0297", "down 0.1%"),
            ("GBP", "0.7435", "up 0.2%"),
            ("CHF", "0.7934", "up 0.1%"),
        }, forex.Rates.Select(r => (r.Code, r.PerDollar, r.Move)));
        Assert.Equal("2026-12-24", forex.RatesDate);
        Assert.Equal(new[]
        {
            "The US dollar rose against 3 of 5 major currencies on 24 December 2026.",
            "The currency market is closed for the weekend. It opens again later today at 5:00 p.m. US Eastern (22:00 UTC).",
            "The euro was unchanged against the US dollar from the day before.",
            "The Federal Reserve's broad dollar index, which measures the US dollar against the currencies of the main US trading partners, was 120.36 on 18 December 2026, up 0.3% from the day before.",
        }, forex.Today);
        Assert.Equal("The US dollar rose against 3 of 5 major currencies on 24 December 2026", forex.Headline);
        Assert.Equal(new[] { "ECB", "Federal Reserve Board" }, forex.Credits);

        // Only one day of rates: the table has no moves, and the heading says what it is.
        var oneDay = Pages(Fetch(Series(MacroIds.EurUsd, (23, 1.25)), Series(MacroIds.EurJpy, (23, 180.0))), Utc(2026, 12, 27, 9)).Single(p => p.Id == "forex");
        Assert.Equal(new[] { ("EUR", "0.8000", (string?)null), ("JPY", "144.00", null) }, oneDay.Rates.Select(r => (r.Code, r.PerDollar, r.Move)));
        Assert.Equal("What one US dollar bought on 23 December 2026, at the European Central Bank's rates.", oneDay.Today[0]);
        var allDown = Pages(Fetch(Series(MacroIds.EurUsd, (22, 1.15), (23, 1.17)), Series(MacroIds.EurJpy, (22, 180.0), (23, 180.0))), Utc(2026, 12, 27, 9))
            .Single(p => p.Id == "forex");
        Assert.Equal("The US dollar fell against all 2 major currencies on 23 December 2026.", allDown.Today[0]);
        Assert.Equal("The euro was up 1.7% against the US dollar from the day before.", allDown.Today[2]);

        // Only the dollar index: no table, the ECB is not credited, and the clock leads.
        var noEuro = Pages(Fetch(Series(MacroIds.DollarBroad, (18, 120.30))), Utc(2026, 12, 27, 9)).Single(p => p.Id == "forex");
        Assert.Empty(noEuro.Rates);
        Assert.Null(noEuro.RatesDate);
        Assert.Equal(new[] { "Federal Reserve Board" }, noEuro.Credits);
        Assert.StartsWith("The currency market is closed", noEuro.Today[0]);
        Assert.Equal(2, noEuro.Today.Count);
    }

    [Fact]
    public void Crypto_coming_up_has_only_the_Fed_inflation_and_jobs()
    {
        Assert.Equal(new[] { "cpi", "fomc", "nfp" }, MarketsMarketPages.CryptoEvents.OrderBy(e => e));
        var pages = MarketsMarketPages.Build(Fetch(), Utc(2026, 12, 27, 9), publishers => publishers, null, Array.Empty<CentralBankMeetingList>());
        var crypto = pages.Single(p => p.Id == "crypto").ComingUp;
        Assert.NotEmpty(crypto);
        Assert.All(crypto, c => Assert.Matches("rate decision|US inflation|jobs report", c.Sentence));
        Assert.True(pages.Single(p => p.Id == "stocks").ComingUp.Count >= crypto.Count);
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
        // The figure first, its direction in the heading, the size of the move after it.
        Assert.Equal("The US 10-year Treasury yield rose to 4.15% on 24 December 2026", bonds.Headline);
        Assert.Equal("That is up 0.03 percentage points from the day before.", bonds.Today[1]);
        Assert.Equal("The 2-year yield was 3.52% and the 3-month yield was 3.61%.", bonds.Today[2]);
        Assert.StartsWith("The US yield curve is normal", bonds.Today[3]);
        Assert.Equal("The 10-year yield on the euro area's AAA-rated government bonds was 2.87% on 23 December 2026.", bonds.Today[4]);
        Assert.Equal("The US 10-year Treasury yield fell to 4.10% on 24 December 2026",
            Pages(Fetch(Series(MacroIds.Us10Y, (23, 4.12), (24, 4.10))), Utc(2026, 12, 27, 9)).Single(p => p.Id == "bonds").Headline);
        Assert.Equal(new[] { "The US 10-year Treasury yield was 4.12% on 24 December 2026.", "It was unchanged from the day before." },
            Pages(Fetch(Series(MacroIds.Us10Y, (23, 4.121), (24, 4.122))), Utc(2026, 12, 27, 9)).Single(p => p.Id == "bonds").Today);
        Assert.Equal(new[] { "The US 10-year Treasury yield was 4.15% on 24 December 2026." },
            Pages(Fetch(Series(MacroIds.Us10Y, (24, 4.15))), Utc(2026, 12, 27, 9)).Single(p => p.Id == "bonds").Today);
        Assert.Equal(new[] { "U.S. Treasury", "ECB" }, bonds.Credits);

        var euroOnly = Pages(Fetch(Series(MacroIds.Ea10Y, (23, 2.87))), Utc(2026, 12, 27, 9)).Single(p => p.Id == "bonds");
        Assert.Equal(new[] { "ECB" }, euroOnly.Credits);
        Assert.Single(euroOnly.Today);
        Assert.Empty(Pages(Fetch(), Utc(2026, 12, 27, 9)).Single(p => p.Id == "bonds").Credits);
    }

    [Fact]
    public void Every_page_is_there_in_order_and_only_the_pages_on_US_stock_hours_list_closed_days()
    {
        var pages = Pages(Fetch(), Utc(2026, 12, 27, 9));
        Assert.Equal(MarketsMarketPages.Ids, pages.Select(p => p.Id));
        Assert.Equal(new[] { "stocks", "crypto", "forex", "commodities", "bonds", "indices" }, MarketsMarketPages.Ids);
        Assert.Equal(new[] { "stocks", "commodities", "indices" }, pages.Where(p => p.Closed.Count > 0).Select(p => p.Id));
        // With no figures, bonds have nothing to say (the page says the figures are not available); the rest still have their clocks.
        Assert.Equal(new[] { "bonds" }, pages.Where(p => p.Today.Count == 0).Select(p => p.Id));
        Assert.All(pages.Where(p => p.Id is "stocks" or "crypto" or "commodities" or "indices"), p => Assert.Empty(p.Credits));
    }

    [Fact]
    public void Commodities_lead_with_the_EIA_oil_prices_each_with_its_day_then_the_funds_clock()
    {
        var page = Pages(Fetch(Series(MacroIds.Wti, (23, 80.00), (24, 81.20)), Series(MacroIds.Brent, (23, 85.00), (24, 84.90))),
            Utc(2026, 12, 28, 15)).Single(p => p.Id == "commodities");
        Assert.Equal(new[]
        {
            "WTI crude oil rose to $81.20 a barrel on 24 December 2026, up 1.5% from the day before.",
            "Brent crude oil fell to $84.90 a barrel on the same day, down 0.1% from the day before.",
            "US commodity funds are open now for regular trading.",
            "Regular trading ends today at 4:00 p.m. US Eastern (21:00 UTC).",
        }, page.Today);
        Assert.Equal("WTI crude oil rose to $81.20 a barrel on 24 December 2026, up 1.5% from the day before", page.Headline);
        Assert.Equal(new[] { "EIA" }, page.Credits);
        Assert.Equal(MarketsMarketPages.StocksHours(Utc(2026, 12, 28, 15)), page.Hours);

        // Brent a day behind says its own day; one point has no move; an unchanged price says so.
        var apart = Pages(Fetch(Series(MacroIds.Wti, (23, 80.00), (24, 80.00)), Series(MacroIds.Brent, (23, 84.90))),
            Utc(2026, 12, 27, 9)).Single(p => p.Id == "commodities");
        Assert.Equal(new[]
        {
            "WTI crude oil was $80.00 a barrel on 24 December 2026, unchanged from the day before.",
            "Brent crude oil was $84.90 a barrel on 23 December 2026.",
            "US commodity funds are closed for regular trading.",
        }, apart.Today.Take(3));

        // No EIA key: the funds' clock is the heading, and nothing is credited.
        var none = Pages(Fetch(), Utc(2026, 12, 27, 9)).Single(p => p.Id == "commodities");
        Assert.Equal("US commodity funds are closed for regular trading", none.Headline);
        Assert.Empty(none.Credits);
    }
}
