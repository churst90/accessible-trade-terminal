using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// What <c>/chart/api/markets</c> hands the site: "What changed" over the newest day of figures, the
/// stale notice, one credit per publisher with its newest date, and when the server asks again.
/// </summary>
public class MarketsBriefModelTests
{
    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0, DateTimeKind.Utc);

    private static MacroSeries Series(string id, params (string Day, double Value)[] points)
        => new(id, points.Select(p => new MacroPoint(DateOnly.Parse(p.Day), p.Value)));

    private static MarketsFetchResult Fetch(DateOnly day, IEnumerable<MarketsSourceStatus>? sources, params MacroSeries[] series)
        => new(new MarketsSnapshot(day, series), (sources ?? Array.Empty<MarketsSourceStatus>()).ToList());

    [Fact]
    public void What_changed_covers_the_newest_day_of_figures_so_a_Friday_decision_is_there_until_a_newer_day()
    {
        // Figures to Friday 25 December; the Bank of England cut that day.
        var fetch = Fetch(new DateOnly(2026, 12, 27), null,
            Series(MacroIds.Boe, ("2026-11-05", 4.0), ("2026-12-25", 3.75)),
            Series(MacroIds.Sofr, ("2026-12-24", 3.9), ("2026-12-25", 3.88)));

        var model = MarketsBriefModel.Build(fetch, Utc(2026, 12, 27, 9));
        Assert.Equal("2026-12-25", model.AsOf);
        Assert.Equal("25 December 2026", model.AsOfText);
        var item = Assert.Single(model.WhatChanged);
        Assert.Equal("2026-12-25", item.Date);
        Assert.Equal("The Bank of England cut its Bank Rate", item.LinkText);
        Assert.Equal("big-picture#central-bank-rates", item.Anchor);
        Assert.Null(model.NothingChanged);

        // A newer day of figures arrives with no change in it: the cut has gone, and the sentence says since when.
        var later = Fetch(new DateOnly(2026, 12, 29), null,
            Series(MacroIds.Boe, ("2026-11-05", 4.0), ("2026-12-25", 3.75), ("2026-12-28", 3.75)));
        var after = MarketsBriefModel.Build(later, Utc(2026, 12, 29, 9));
        Assert.Empty(after.WhatChanged);
        Assert.Equal("No big changes since 27 December.", after.NothingChanged);
    }

    [Fact]
    public void A_fetch_more_than_two_days_old_carries_the_last_updated_notice()
    {
        var fetch = Fetch(new DateOnly(2026, 12, 25), null, Series(MacroIds.Sofr, ("2026-12-24", 3.9)));
        var fresh = MarketsBriefModel.Build(fetch, Utc(2026, 12, 27, 23, 59));
        Assert.False(fresh.Stale);
        Assert.Null(fresh.StaleNotice);

        var stale = MarketsBriefModel.Build(fetch, Utc(2026, 12, 28));
        Assert.True(stale.Stale);
        Assert.Equal("Figures last updated 25 December 2026.", stale.StaleNotice);
    }

    [Fact]
    public void Each_publisher_is_credited_once_with_the_newest_date_of_its_figures()
    {
        var sources = new[]
        {
            // BIS first: the page lists publishers in the catalogue's order, not the order they answered.
            new MarketsSourceStatus("bis", "BIS", MarketsSources.BisCredit, false, "HTTP 503", null),
            new MarketsSourceStatus("ecb-dfr", "ECB", MarketsSources.EcbCredit, true, null, new DateOnly(2026, 12, 23)),
            new MarketsSourceStatus("ecb-estr", "ECB", MarketsSources.EcbCredit, true, null, new DateOnly(2026, 12, 24)),
        };
        // No US events: the seed's growth figure would credit the Bureau of Economic Analysis too.
        var model = MarketsBriefModel.Build(Fetch(new DateOnly(2026, 12, 27), sources), Utc(2026, 12, 27),
            usEvents: Array.Empty<AccessibleTrader.Core.Services.MarketEvents.MarketEvent>());

        Assert.Equal(new[] { "ECB", "BIS" }, model.Credits.Select(c => c.Publisher));
        var ecb = model.Credits[0];
        Assert.Equal(MarketsSources.EcbCredit, ecb.Credit);
        Assert.Equal("2026-12-24", ecb.Newest);
        Assert.Equal("24 December 2026", ecb.NewestText);
        Assert.Null(model.Credits[1].Newest);
        Assert.Equal("source-ecb", ecb.Id);
        Assert.Equal("European Central Bank", ecb.FullName);
        Assert.Contains("€STR", ecb.What);
        Assert.Equal("https://www.ecb.europa.eu/services/disclaimer/html/index.en.html", ecb.TermsUrl);
    }

    [Fact]
    public void Every_publisher_asked_is_on_the_credits_page_with_what_we_take_and_terms_or_none_only_for_the_Treasury()
    {
        // With the EIA's key, so oil's publisher must be in the catalogue too.
        var asked = MarketsSources.For(new DateOnly(2027, 1, 5), "key").Select(s => s.Publisher).Distinct().ToList();
        Assert.Equal(asked.OrderBy(p => p), MarketsSources.Publishers.Select(p => p.Publisher).OrderBy(p => p));
        Assert.Equal(MarketsSources.Publishers.Count, MarketsSources.Publishers.Select(p => p.Id).Distinct().Count());
        foreach (var p in MarketsSources.Publishers)
        {
            Assert.Matches("^source-[a-z]+(-[a-z]+)*$", p.Id);
            Assert.False(string.IsNullOrWhiteSpace(p.What), p.Publisher);
            Assert.EndsWith(".", p.What);
            if (p.Publisher == "U.S. Treasury") Assert.Null(p.TermsUrl);
            else Assert.StartsWith("https://", p.TermsUrl);
        }
    }

    [Fact]
    public void Each_table_credits_only_its_own_publishers_that_answered_in_a_fixed_order()
    {
        var sources = new[]
        {
            new MarketsSourceStatus("treasury-2026", "U.S. Treasury", MarketsSources.TreasuryCredit, true, null, new DateOnly(2026, 12, 24)),
            new MarketsSourceStatus("ecb-estr", "ECB", MarketsSources.EcbCredit, true, null, new DateOnly(2026, 12, 24)),
            new MarketsSourceStatus("ecb-2y", "ECB", MarketsSources.EcbCredit, true, null, new DateOnly(2026, 12, 23)),
            new MarketsSourceStatus("nyfed-effr", "New York Fed", MarketsSources.NewYorkFedCredit, true, null, new DateOnly(2026, 12, 24)),
            new MarketsSourceStatus("bis", "BIS", MarketsSources.BisCredit, false, "HTTP 503", null),
            new MarketsSourceStatus("fed-h10", "Federal Reserve Board", MarketsSources.FedBoardCredit, true, null, new DateOnly(2026, 12, 19)),
        };
        var credits = MarketsBriefModel.Build(Fetch(new DateOnly(2026, 12, 27), sources), Utc(2026, 12, 27)).SectionCredits;

        Assert.Equal(new[] { MarketsSources.NewYorkFedCredit, MarketsSources.EcbCredit }, credits.CentralBankRates);
        Assert.Equal(new[] { MarketsSources.NewYorkFedCredit, MarketsSources.EcbCredit }, credits.OvernightLending);
        Assert.Equal(new[] { MarketsSources.TreasuryCredit, MarketsSources.EcbCredit }, credits.YieldCurves);
        Assert.Equal(new[] { MarketsSources.FedBoardCredit }, credits.DollarAndOil);
    }

    [Fact]
    public void The_model_lists_the_next_two_events_and_no_changes_without_figures()
    {
        var model = MarketsBriefModel.Build(Fetch(new DateOnly(2027, 1, 20), null), Utc(2027, 1, 20));
        Assert.Equal(new[] { "2027-01-22", "2027-01-27" }, model.ComingUp.Select(c => c.Date));
        Assert.Equal("Friday 22 January: the Bank of Japan's rate decision.", model.ComingUp[0].Sentence);
        Assert.Null(model.AsOf);
        Assert.Empty(model.WhatChanged);
        Assert.Null(model.NothingChanged);
        Assert.Empty(model.BigPicture);
    }

    [Fact]
    public void The_server_asks_again_after_each_day_s_slot_and_sleeps_until_the_next()
    {
        Assert.Equal(Utc(2026, 12, 26, 22, 30), MarketsRefreshSchedule.LastSlot(Utc(2026, 12, 27, 22, 29)));
        Assert.Equal(Utc(2026, 12, 27, 22, 30), MarketsRefreshSchedule.LastSlot(Utc(2026, 12, 27, 22, 30)));

        Assert.True(MarketsRefreshSchedule.Due(null, Utc(2026, 12, 27, 9)));
        Assert.False(MarketsRefreshSchedule.Due(Utc(2026, 12, 26, 22, 31), Utc(2026, 12, 27, 22, 29)));
        Assert.True(MarketsRefreshSchedule.Due(Utc(2026, 12, 26, 22, 31), Utc(2026, 12, 27, 22, 30)));
        // A restart the next morning after a missed evening fetch asks at once.
        Assert.True(MarketsRefreshSchedule.Due(Utc(2026, 12, 26, 9), Utc(2026, 12, 27, 9)));

        Assert.Equal(TimeSpan.FromMinutes(1), MarketsRefreshSchedule.UntilNext(Utc(2026, 12, 27, 22, 29)));
        Assert.Equal(TimeSpan.FromDays(1), MarketsRefreshSchedule.UntilNext(Utc(2026, 12, 27, 22, 30)));
    }
}
