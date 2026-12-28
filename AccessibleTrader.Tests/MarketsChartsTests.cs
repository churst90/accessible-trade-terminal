using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The big picture page's charts (MarketsCharts): what each draws, and the caption and Listen sentence
/// that say it in words, since the picture itself is hidden from screen readers.
/// </summary>
public class MarketsChartsTests
{
    private static readonly DateOnly Latest = new(2026, 12, 24);

    private static MacroSeries Daily(string id, Func<DateOnly, double> value, int days = 400, Func<DateOnly, bool>? published = null)
        => new(id, Enumerable.Range(0, days + 1).Select(i => Latest.AddDays(-i)).Where(d => published?.Invoke(d) ?? true)
            .Select(d => new MacroPoint(d, value(d))));

    private static IReadOnlyList<MarketsChart> Charts(params MacroSeries[] series)
        => MarketsCharts.Build(new MarketsSnapshot(Latest, series));

    private static MarketsChart Chart(string id, params MacroSeries[] series) => Charts(series).Single(c => c.Id == id);

    [Fact]
    public void Oil_draws_wti_then_brent_a_point_a_week_and_says_each_in_words()
    {
        var chart = Chart("oil",
            Daily(MacroIds.Brent, d => d == Latest ? 74.85 : d == new DateOnly(2026, 6, 4) ? 91.2 : d == new DateOnly(2026, 3, 5) ? 65.1 : 89.78),
            Daily(MacroIds.Wti, d => d == Latest ? 70.1 : 85));

        Assert.Equal("line", chart.Kind);
        Assert.Equal(new[] { "WTI", "Brent" }, chart.Series.Select(s => s.Name));
        Assert.Equal(
            "WTI ended at 70.10 dollars a barrel, down from 85.00 dollars on 24 December 2025. Over the year, between 70.10 dollars and 85.00 dollars. "
            + "Brent ended at 74.85 dollars a barrel, down from 89.78 dollars on 24 December 2025. Over the year, between 65.10 dollars and 91.20 dollars. "
            + "Weekly, 24 December 2025 to 24 December 2026.", chart.Caption);
        Assert.Equal("Listen to oil prices", chart.ListenName);
        Assert.Equal("Higher price, higher pitch. WTI then Brent, one note a week, oldest first, moving from left to right, about 5 seconds each.", chart.ListenHow);
        Assert.Equal(0.15 * 74.85, chart.MinSpan, 6);
        Assert.False(chart.IncludeZero);

        var brent = chart.Series[1].Values;
        Assert.Equal("2025-12-24", brent[0].X);
        Assert.Equal("2026-12-24", brent[^1].X);
        Assert.Equal("74.85 dollars", brent[^1].Text);
        Assert.InRange(brent.Count, 52, 54);
    }

    [Fact]
    public void The_captions_range_is_every_day_of_the_year_not_only_the_weekly_points_drawn()
    {
        // 23 December is a Wednesday, never one of the weekly points (Thursdays, from the 24th).
        var chart = Chart("oil", Daily(MacroIds.Brent, d => d == new DateOnly(2026, 12, 23) ? 99 : 80));
        Assert.DoesNotContain(chart.Series[0].Values, v => v.X == "2026-12-23");
        Assert.Contains("Over the year, between 80.00 dollars and 99.00 dollars.", chart.Caption);
    }

    [Fact]
    public void A_price_from_before_the_year_is_not_in_the_captions_range()
    {
        // 10 December 2025 is two weeks before the line's year starts (24 December 2025).
        var chart = Chart("oil", Daily(MacroIds.Brent, d => d == new DateOnly(2025, 12, 10) ? 99 : 80));
        Assert.Contains("All year at 80.00 dollars.", chart.Caption);
        Assert.DoesNotContain("99", chart.Caption);
    }

    [Fact]
    public void With_only_brent_the_oil_chart_has_one_line_and_says_so()
    {
        var chart = Chart("oil", Daily(MacroIds.Brent, _ => 80));
        Assert.Equal(new[] { "Brent" }, chart.Series.Select(s => s.Name));
        Assert.StartsWith("Brent ended at 80.00 dollars a barrel, unchanged from 80.00 dollars on", chart.Caption);
        Assert.Equal("Higher price, higher pitch. Brent, one note a week, oldest first, moving from left to right, about 5 seconds each.", chart.ListenHow);
    }

    [Fact]
    public void A_chart_with_nothing_to_draw_is_left_out()
    {
        Assert.Empty(Charts());
        Assert.Equal(new[] { "central-bank-rates" }, Charts(Daily(MacroIds.Ecb, _ => 2.0)).Select(c => c.Id));
        // One point is not a line.
        Assert.DoesNotContain(Charts(new MacroSeries(MacroIds.Brent, new[] { new MacroPoint(Latest, 80) })), c => c.Id == "oil");
    }

    [Fact]
    public void The_yield_gap_is_the_10_year_minus_the_2_year_on_days_both_were_published_said_in_steps()
    {
        // The euro area's 2-year is missing on Wednesdays: those days are not in its line, and its year
        // starts on Tuesday 23 December 2025 (the 24th was a Wednesday).
        var chart = Chart("yield-gap",
            Daily(MacroIds.Us10Y, d => d == Latest ? 4.45 : 4.0), Daily(MacroIds.Us2Y, d => 4.1),
            Daily(MacroIds.Ea10Y, _ => 2.6), Daily(MacroIds.Ea2Y, d => 2.6, published: d => d.DayOfWeek != DayOfWeek.Wednesday));

        Assert.Equal(new[] { "United States", "Euro area" }, chart.Series.Select(s => s.Name));
        Assert.Equal(
            "The US 10-year pays 0.35 percentage points more than the 2-year; on 24 December 2025 it paid 0.10 less. "
            + "Over the year, it ranged from 0.10 less to 0.35 more. "
            + "The euro area 10-year pays the same as the 2-year; on 23 December 2025 it paid the same. "
            + "All year it paid the same. "
            + "Weekly, 23 December 2025 to 24 December 2026.", chart.Caption);
        Assert.DoesNotContain(chart.Series[1].Values, v => DateOnly.Parse(v.X).DayOfWeek == DayOfWeek.Wednesday);
        Assert.True(chart.IncludeZero);
        Assert.Equal(1.0, chart.MinSpan);
        Assert.Equal(0.35, chart.Series[0].Values[^1].Value, 6);
        Assert.Equal("0.35 more", chart.Series[0].Values[^1].Text);
        Assert.Contains("a short note plays at zero", chart.ListenHow);
        Assert.EndsWith("United States then Euro area, one note a week, oldest first, moving from left to right, about 5 seconds each.", chart.ListenHow);
    }

    [Fact]
    public void An_inverted_curve_says_less()
    {
        var chart = Chart("yield-gap", Daily(MacroIds.Us10Y, _ => 3.9), Daily(MacroIds.Us2Y, _ => 4.1));
        Assert.StartsWith("The US 10-year pays 0.20 percentage points less than the 2-year; on 24 December 2025 it paid 0.20 less.", chart.Caption);
        Assert.Equal(-0.2, chart.Series[0].Values[^1].Value, 6);
    }

    [Fact]
    public void A_gap_that_rounds_to_zero_is_the_same_and_an_end_at_zero_is_no_gap()
    {
        // 4.124 minus 4.12 is not exactly zero, but said to two places it is the same.
        var flat = Chart("yield-gap", Daily(MacroIds.Us10Y, _ => 4.124), Daily(MacroIds.Us2Y, _ => 4.12));
        Assert.StartsWith("The US 10-year pays the same as the 2-year; on 24 December 2025 it paid the same. All year it paid the same.", flat.Caption);
        Assert.Equal("the same", flat.Series[0].Values[^1].Text);

        var rising = Chart("yield-gap", Daily(MacroIds.Us10Y, d => d == Latest ? 4.5 : 4.124), Daily(MacroIds.Us2Y, _ => 4.12));
        Assert.Contains("Over the year, it ranged from no gap to 0.38 more.", rising.Caption);

        var steady = Chart("yield-gap", Daily(MacroIds.Us10Y, _ => 3.9), Daily(MacroIds.Us2Y, _ => 4.1));
        Assert.Contains("All year it paid 0.20 less.", steady.Caption);
    }

    [Fact]
    public void The_feds_range_takes_its_bottom_from_the_tops_day_not_a_later_one()
    {
        // The bottom of the range was read on a later day than the top: that later figure is not the top's range.
        var chart = Chart("central-bank-rates",
            Daily(MacroIds.FedUpper, _ => 4.25, published: d => d <= new DateOnly(2026, 12, 20)),
            Daily(MacroIds.FedLower, d => d <= new DateOnly(2026, 12, 20) ? 4.00 : 3.75));
        var fed = chart.Series.Single().Values.Single();
        Assert.Equal("4.00% to 4.25%", fed.Text);
        Assert.Equal(4.0, fed.Low);
    }

    [Fact]
    public void Central_bank_rates_are_bars_highest_first_the_fed_as_its_range_and_a_bank_with_no_figure_is_named()
    {
        var chart = Chart("central-bank-rates",
            Daily(MacroIds.FedUpper, _ => 4.25), Daily(MacroIds.FedLower, _ => 4.00),
            Daily(MacroIds.Ecb, _ => 2.0), Daily(MacroIds.Boe, _ => 4.25), Daily(MacroIds.Boj, _ => 0.5),
            Daily(MacroIds.Boc, _ => 2.25), Daily(MacroIds.Rba, _ => 3.6), Daily(MacroIds.Snb, _ => 0));

        Assert.Equal("bars", chart.Kind);
        Assert.True(chart.IncludeZero);
        var bars = chart.Series.Single().Values;
        // Equal tops keep the table's order: the Fed before the Bank of England.
        Assert.Equal(new[] { "Federal Reserve", "Bank of England", "Reserve Bank of Australia", "Bank of Canada", "European Central Bank", "Bank of Japan", "Swiss National Bank" },
            bars.Select(b => b.X));
        Assert.Equal("4.00% to 4.25%", bars[0].Text);
        Assert.Equal(4.0, bars[0].Low);
        Assert.Equal(4.25, bars[0].Value);
        Assert.Null(bars[1].Low);
        Assert.Equal("0.00%", bars[^1].Text);
        Assert.Equal(
            "Highest: the Federal Reserve at 4.00% to 4.25%; lowest: the Swiss National Bank at 0.00%. "
            + "No figure: the People's Bank of China. Each bank's latest rate; the table gives the day of each.", chart.Caption);
        Assert.Equal("Listen to central bank rates", chart.ListenName);
    }

    [Fact]
    public void Every_chart_has_its_own_listen_name()
    {
        var charts = Charts(Daily(MacroIds.Brent, _ => 80), Daily(MacroIds.Us10Y, _ => 4), Daily(MacroIds.Us2Y, _ => 4), Daily(MacroIds.Ecb, _ => 2));
        Assert.Equal(3, charts.Count);
        Assert.Equal(3, charts.Select(c => c.ListenName).Distinct().Count());
    }

    [Fact]
    public void The_brief_carries_the_charts()
    {
        var now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        var brief = MarketsBriefModel.Build(new MarketsFetchResult(
            new MarketsSnapshot(Latest, new[] { Daily(MacroIds.Brent, _ => 80) }), Array.Empty<MarketsSourceStatus>()), now);
        Assert.Equal("oil", brief.Charts.Single().Id);
    }

    [Fact]
    public void Listen_says_how_long_the_longest_line_plays_at_the_terminals_tenth_of_a_second_a_note()
    {
        Assert.Equal(0.1, MarketsCharts.ListenSecondsPerNote);
        Assert.Equal("moving from left to right, about 5 seconds each.", MarketsCharts.Played(new[] { 53, 40 }));
        Assert.Equal("moving from left to right, about 1 second each.", MarketsCharts.Played(new[] { 10 }));
        Assert.Equal("moving from left to right, about 1 second each.", MarketsCharts.Played(new[] { 2 }));
    }
}
