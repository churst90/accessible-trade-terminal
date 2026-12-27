using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The markets pages' words (docs/MARKETS_SITE_DESIGN.md): numbers said without bare signs, the big
/// picture's three sentences by fixed rules, the yield curve, and the home page's "What changed".
/// </summary>
public class MarketsBriefWordingTests
{
    private static readonly DateOnly Today = new(2026, 12, 27);

    private static MacroSeries Series(string id, params (string Day, double Value)[] points)
        => new(id, points.Select(p => new MacroPoint(DateOnly.Parse(p.Day), p.Value)));

    private static MacroSeries Flat(string id, double value) => Series(id, ("2025-06-01", value), ("2026-12-24", value));

    private static MarketsSnapshot Snapshot(params MacroSeries[] series) => new(Today, series);

    [Theory]
    [InlineData(4.21, "4.21%")]
    [InlineData(-0.1, "minus 0.10%")]
    [InlineData(-0.004, "0.00%")]
    [InlineData(0.0, "0.00%")]
    public void Rates_are_said_without_a_bare_minus_sign(double value, string expected)
        => Assert.Equal(expected, MarketsWords.Percent(value));

    [Theory]
    [InlineData(-0.52, "minus 0.52")]
    [InlineData(-0.004, "0.00")]
    [InlineData(0.31, "0.31")]
    public void Levels_below_zero_say_minus(double value, string expected)
        => Assert.Equal(expected, MarketsWords.Level(value));

    [Theory]
    [InlineData(0.05, "up 0.05 percentage points")]
    [InlineData(-0.25, "down 0.25 percentage points")]
    [InlineData(-1.0, "down 1.00 percentage point")]
    [InlineData(0.001, "unchanged")]
    public void Rate_changes_are_words_in_percentage_points(double size, string expected)
        => Assert.Equal(expected, MarketsWords.RateChange(size));

    [Fact]
    public void A_change_in_US_borrowing_conditions_links_with_words_that_stand_alone_in_a_links_list()
    {
        var s = Snapshot(Series(MacroIds.Nfci, ("2026-12-11", 0.05), ("2026-12-18", -0.12)));
        var item = Assert.Single(WhatChanged.Since(s, new DateOnly(2026, 12, 17)));
        Assert.Equal("US borrowing conditions", item.LinkText);
        Assert.Equal(" became easier than average in the week ending 18 December, by the Chicago Fed's measure (minus 0.12).", item.Rest);
        Assert.Equal("big-picture#leading-indicators", item.Anchor);
    }

    [Fact]
    public void A_step_series_knows_its_last_change_and_a_flat_one_has_none()
    {
        var boe = Series(MacroIds.Boe, ("2025-08-07", 4.0), ("2025-11-06", 4.0), ("2025-12-18", 3.75), ("2026-12-24", 3.75));
        Assert.Equal(new MacroStep(new DateOnly(2025, 12, 18), 4.0, 3.75), boe.LastStep());
        Assert.Null(Flat(MacroIds.Boj, 0.5).LastStep());
    }

    [Fact]
    public void The_curve_run_starts_on_the_first_day_of_the_current_sign()
    {
        var ten = Series("t", ("2026-12-21", 4.0), ("2026-12-22", 4.0), ("2026-12-23", 4.0), ("2026-12-24", 4.0));
        var two = Series("w", ("2026-12-21", 3.9), ("2026-12-22", 4.1), ("2026-12-23", 4.2), ("2026-12-24", 4.05));
        var spread = MacroSpread.Of(ten, two);
        Assert.Equal(new DateOnly(2026, 12, 22), MacroSpread.CurrentRunStart(spread, out bool older));
        Assert.False(older);
    }

    [Fact]
    public void The_central_bank_sentence_counts_cuts_raises_and_banks_that_held_for_a_year()
    {
        var s = Snapshot(
            Series(MacroIds.FedUpper, ("2026-06-01", 4.0), ("2026-12-10", 3.75)),
            Series(MacroIds.Ecb, ("2026-03-01", 2.25), ("2026-06-05", 2.0), ("2026-12-24", 2.0)),
            Series(MacroIds.Boj, ("2026-01-01", 0.5), ("2026-10-30", 0.75)),
            Flat(MacroIds.Snb, 0.0),
            Series(MacroIds.Boc, ("2025-01-01", 3.25), ("2025-10-29", 2.25), ("2026-12-24", 2.25)));
        Assert.Equal(
            "Of the five large central banks, two last cut rates, one last raised rates, and two have not changed rates in the past year.",
            BigPictureWording.CentralBanks(s));
    }

    [Fact]
    public void All_holding_and_no_figures_have_their_own_wording()
    {
        Assert.Equal("None of the two large central banks has changed its rate in the past year.",
            BigPictureWording.CentralBanks(Snapshot(Flat(MacroIds.Snb, 0.0), Flat(MacroIds.Boj, 0.5))));
        Assert.Null(BigPictureWording.CentralBanks(Snapshot()));
    }

    [Fact]
    public void Overnight_lending_compares_with_a_month_ago_and_drops_out_when_stale()
    {
        var lower = Snapshot(Series(MacroIds.Effr, ("2026-11-20", 3.89), ("2026-11-24", 3.89), ("2026-12-24", 3.64)));
        Assert.Equal(
            "Banks in the US now lend to each other overnight at a lower rate than a month ago: 3.64%, down 0.25 percentage points.",
            BigPictureWording.OvernightLending(lower));

        var same = Snapshot(Series(MacroIds.Effr, ("2026-11-24", 3.64), ("2026-12-24", 3.66)));
        Assert.Equal("Banks in the US lend to each other overnight at about the same rate as a month ago: 3.66%.",
            BigPictureWording.OvernightLending(same));

        var stale = Snapshot(Series(MacroIds.Effr, ("2026-10-01", 3.89), ("2026-12-10", 3.64)));
        Assert.Null(BigPictureWording.OvernightLending(stale));
    }

    [Fact]
    public void Without_the_Chicago_Fed_index_the_third_sentence_is_the_US_curve()
    {
        var s = Snapshot(
            Series(MacroIds.Us10Y, ("2026-12-23", 4.2), ("2026-12-24", 4.21)),
            Series(MacroIds.Us2Y, ("2026-12-23", 3.9), ("2026-12-24", 3.95)));
        Assert.Equal(new[] { "In the US, long-term interest rates are above short-term ones, the normal shape." },
            BigPictureWording.ThreeSentences(s));

        var withIndex = Snapshot(s.AllSeries.Append(Series(MacroIds.Nfci, ("2026-12-11", -0.5), ("2026-12-18", -0.52))).ToArray());
        Assert.Equal(
            "Borrowing in the US is easier than average, by the Chicago Fed's measure of financial conditions (minus 0.52 in the week ending 18 December).",
            BigPictureWording.ThreeSentences(withIndex).Single());
    }

    [Fact]
    public void The_yield_curve_sentence_says_the_shape_the_gap_and_since_when()
    {
        var ten = Series(MacroIds.Us10Y, ("2026-12-21", 4.0), ("2026-12-22", 3.9), ("2026-12-23", 3.92), ("2026-12-24", 3.9));
        var two = Series(MacroIds.Us2Y, ("2026-12-21", 3.9), ("2026-12-22", 4.2), ("2026-12-23", 4.21), ("2026-12-24", 4.2));
        Assert.Equal(
            "The US yield curve is inverted, which means short-term rates are above long-term ones: the 10-year yield, 3.90%, "
            + "is 0.30 percentage points below the 2-year, 4.20%. It has been inverted since 22 December 2026.",
            BigPictureWording.YieldCurve("US", ten, two));

        var normalAllAlong = BigPictureWording.YieldCurve("US",
            Series(MacroIds.Us10Y, ("2026-12-23", 4.2), ("2026-12-24", 4.21)),
            Series(MacroIds.Us2Y, ("2026-12-23", 3.9), ("2026-12-24", 3.95)));
        Assert.EndsWith("It has been normal since at least 23 December 2026.", normalAllAlong);
    }

    [Fact]
    public void What_changed_puts_a_rate_decision_first_and_keeps_three()
    {
        var s = Snapshot(
            Series(MacroIds.FedLower, ("2026-12-01", 3.75), ("2026-12-26", 3.5)),
            Series(MacroIds.FedUpper, ("2026-12-01", 4.0), ("2026-12-26", 3.75)),
            Series(MacroIds.Sofr, ("2026-12-24", 3.9), ("2026-12-26", 3.75)),
            Series(MacroIds.Brent, ("2026-12-24", 70.0), ("2026-12-26", 66.0)),
            Series(MacroIds.DollarBroad, ("2026-12-24", 120.0), ("2026-12-26", 121.5)),
            Series(MacroIds.Wti, ("2026-12-24", 70.0), ("2026-12-26", 69.0)));

        var items = WhatChanged.Since(s, new DateOnly(2026, 12, 25));

        Assert.Equal(
            new[]
            {
                "The Federal Reserve cut its federal funds target range by 0.25 percentage points, to a range of 3.50% to 3.75%, on 26 December.",
                "The Secured Overnight Financing Rate (SOFR) fell 0.15 percentage points to 3.75% on 26 December.",
                "Brent crude oil fell 5.7% to 66.00 dollars a barrel on 26 December.",
            },
            items.Select(i => i.Sentence));
        Assert.Equal("The Federal Reserve cut its federal funds target range", items[0].LinkText);
        Assert.Equal("big-picture#central-bank-rates", items[0].Anchor);
    }

    [Fact]
    public void Within_one_kind_the_newest_change_comes_first()
    {
        // The Fed is first in the catalogue; the Bank of England's later cut must still lead.
        var s = Snapshot(
            Series(MacroIds.FedUpper, ("2026-12-01", 4.0), ("2026-12-24", 3.75)),
            Series(MacroIds.Boe, ("2026-12-01", 4.0), ("2026-12-26", 3.75)));
        Assert.Equal(new[] { "boe", "fed" },
            WhatChanged.Since(s, new DateOnly(2026, 12, 23))
                .Select(i => i.LinkText.Contains("England") ? "boe" : "fed"));
    }

    [Fact]
    public void What_changed_ignores_anything_on_or_before_the_day_and_small_moves()
    {
        var s = Snapshot(
            Series(MacroIds.Boe, ("2026-11-01", 4.0), ("2026-12-25", 3.75)),
            Series(MacroIds.Sofr, ("2026-12-24", 3.9), ("2026-12-26", 3.82)),
            Series(MacroIds.Wti, ("2026-12-24", 70.0), ("2026-12-26", 67.0)));
        Assert.Empty(WhatChanged.Since(s, new DateOnly(2026, 12, 25)));
        Assert.Equal("No big changes since 25 December.", WhatChanged.NothingSince(new DateOnly(2026, 12, 25)));
    }

    [Fact]
    public void A_curve_that_turned_is_news_but_one_inverted_for_all_history_read_is_not()
    {
        var turned = Snapshot(
            Series(MacroIds.Us10Y, ("2026-12-23", 4.0), ("2026-12-24", 4.0), ("2026-12-26", 4.0)),
            Series(MacroIds.Us2Y, ("2026-12-23", 3.9), ("2026-12-24", 3.95), ("2026-12-26", 4.05)));
        Assert.Equal("The US yield curve turned inverted on 26 December: short-term rates are now above long-term ones.",
            WhatChanged.Since(turned, new DateOnly(2026, 12, 25)).Single().Sentence);

        var always = Snapshot(
            Series(MacroIds.Us10Y, ("2026-12-26", 4.0)),
            Series(MacroIds.Us2Y, ("2026-12-26", 4.05)));
        Assert.Empty(WhatChanged.Since(always, new DateOnly(2026, 12, 25)));
    }
}
