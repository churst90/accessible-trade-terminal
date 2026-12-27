using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The home page's "At a glance" cards (MarketsGlance): each figure in words, a year of its line, and
/// the change from the line's first point to its last, so the sentence says what the picture shows.
/// </summary>
public class MarketsGlanceTests
{
    private static readonly DateOnly Latest = new(2026, 12, 24);

    private static MacroSeries Daily(string id, Func<DateOnly, double> value, int days = 400)
        => new(id, Enumerable.Range(0, days + 1).Select(i => Latest.AddDays(-i)).Select(d => new MacroPoint(d, value(d))));

    private static MacroSeries Monthly(string id, DateOnly newest, int months, Func<int, double> valueMonthsBack)
        => new(id, Enumerable.Range(0, months).Select(b => new MacroPoint(newest.AddMonths(-b), valueMonthsBack(b))));

    private static MarketsGlanceCard Card(string id, params MacroSeries[] series)
        => MarketsGlance.Build(new MarketsSnapshot(Latest, series)).Single(c => c.Id == id);

    [Fact]
    public void A_daily_figure_says_its_change_from_a_year_ago_and_its_line_keeps_a_point_a_week()
    {
        var card = Card("us-10-year", Daily(MacroIds.Us10Y, d => d >= new DateOnly(2026, 6, 1) ? 4.10 : 4.50));

        Assert.Equal("US 10-year yield", card.Label);
        Assert.Equal("big-picture#yield-curves", card.Anchor);
        Assert.Equal("4.10%", card.Figure);
        Assert.Equal("down from 4.50% on 24 December 2025", card.Change);
        Assert.Equal("down", card.Direction);
        Assert.Equal("2026-12-24", card.Date);
        Assert.Equal("As of 24 December 2026", card.DateText);

        Assert.Equal("2025-12-24", card.Points[0].Date);
        Assert.Equal("2026-12-24", card.Points[^1].Date);
        Assert.InRange(card.Points.Count, 52, 54);
        var days = card.Points.Select(p => DateOnly.Parse(p.Date)).ToList();
        Assert.All(days.Zip(days.Skip(1)), pair => Assert.InRange(pair.Second.DayNumber - pair.First.DayNumber, 1, MarketsGlance.StepDays));
        // Oldest first, and the values are the series' own.
        Assert.Equal(4.50, card.Points[0].Value);
        Assert.Equal(4.10, card.Points[^1].Value);
    }

    [Fact]
    public void The_policy_rate_is_the_feds_range_and_its_change_names_the_range_a_year_ago()
    {
        var cut = new DateOnly(2026, 9, 17);
        var card = Card("us-policy-rate",
            Daily(MacroIds.FedUpper, d => d >= cut ? 3.75 : 4.50),
            Daily(MacroIds.FedLower, d => d >= cut ? 3.50 : 4.25));

        Assert.Equal("3.50% to 3.75%", card.Figure);
        // "the ... range": said as "down from 4.25% to 4.50%" it is heard as a move from one to the other.
        Assert.Equal("down from the 4.25% to 4.50% range on 24 December 2025", card.Change);
        Assert.Equal("down", card.Direction);
        Assert.Equal("big-picture#central-bank-rates", card.Anchor);
    }

    [Fact]
    public void The_policy_rate_is_drawn_as_steps_on_the_days_it_changed()
    {
        var cut = new DateOnly(2026, 9, 17);
        var hike = new DateOnly(2026, 12, 10);
        var card = Card("us-policy-rate",
            Daily(MacroIds.FedUpper, d => d >= hike ? 4.00 : d >= cut ? 3.75 : 4.50),
            Daily(MacroIds.FedLower, d => d >= hike ? 3.75 : d >= cut ? 3.50 : 4.25));

        Assert.Equal("step", card.Shape);
        Assert.Equal(new[] { "2025-12-24", "2026-09-17", "2026-12-10", "2026-12-24" }, card.Points.Select(p => p.Date));
        Assert.Equal(new[] { 4.50, 3.75, 4.00, 4.00 }, card.Points.Select(p => p.Value));
    }

    [Fact]
    public void Without_the_bottom_of_the_range_the_policy_rate_is_one_figure_and_no_range_is_named()
    {
        var card = Card("us-policy-rate", Daily(MacroIds.FedUpper, d => d == Latest ? 4.00 : 4.50));
        Assert.Equal("4.00%", card.Figure);
        Assert.Equal("down from 4.50% on 24 December 2025", card.Change);
    }

    [Fact]
    public void Each_line_stands_for_at_least_its_measures_smallest_meaningful_move()
    {
        var series = new[]
        {
            Daily(MacroIds.FedUpper, _ => 4.0), Daily(MacroIds.Us10Y, _ => 4.1), Daily(MacroIds.Brent, _ => 80),
            Daily(MacroIds.DollarBroad, _ => 120),
            Monthly(MacroIds.UsUnemployment, new DateOnly(2026, 11, 1), 13, _ => 4.1),
        };
        var cards = MarketsGlance.Build(new MarketsSnapshot(Latest, series)).ToDictionary(c => c.Id);

        Assert.Equal(0.5, cards["us-policy-rate"].MinSpan);
        Assert.Equal(0.5, cards["us-10-year"].MinSpan);
        Assert.Equal(12, cards["oil"].MinSpan, 6);
        Assert.Equal(4.8, cards["dollar"].MinSpan, 6);
        Assert.Equal(1.0, cards["us-unemployment"].MinSpan);
        Assert.Equal(0, cards["us-inflation"].MinSpan);
        Assert.All(cards.Values.Where(c => c.Id != "us-policy-rate"), c => Assert.Equal("line", c.Shape));
    }

    [Fact]
    public void A_change_too_small_to_show_is_unchanged_never_up_or_down()
    {
        var card = Card("dollar", Daily(MacroIds.DollarBroad, d => d == Latest ? 120.004 : 120.001));
        Assert.Equal("120.00", card.Figure);
        Assert.Equal("unchanged from 120.00 on 24 December 2025", card.Change);
        Assert.Equal("unchanged", card.Direction);
    }

    [Fact]
    public void Oil_is_said_in_dollars_a_barrel_and_rising_is_up()
    {
        var card = Card("oil", Daily(MacroIds.Brent, d => d == Latest ? 74.5 : 61.2));
        Assert.Equal("74.50 dollars a barrel", card.Figure);
        Assert.Equal("up from 61.20 dollars a barrel on 24 December 2025", card.Change);
        Assert.Equal("up", card.Direction);
    }

    [Fact]
    public void Inflation_is_the_rise_over_the_year_for_13_months_so_its_line_spans_a_year()
    {
        // The index rises 0.25% a month for two years, then 0.2% a month for the last twelve:
        // 3.0% a year then, 2.4% now.
        var november = new DateOnly(2026, 11, 1);
        var cpi = new MacroSeries(MacroIds.UsCpi, Enumerable.Range(0, 36).Select(b =>
        {
            int fromStart = 35 - b;
            double level = 300 * Math.Pow(1.0025, Math.Min(fromStart, 23)) * Math.Pow(1.002, Math.Max(0, fromStart - 23));
            return new MacroPoint(november.AddMonths(-b), level);
        }));

        var card = Card("us-inflation", cpi);

        Assert.Equal("2.4%", card.Figure);
        Assert.Equal("down from 3.0% in November 2025", card.Change);
        Assert.Equal("down", card.Direction);
        Assert.Equal("2026-11", card.Date);
        Assert.Equal("November 2026 figure", card.DateText);
        Assert.Equal(13, card.Points.Count);
        Assert.Equal("2025-11-01", card.Points[0].Date);
        Assert.Equal("big-picture#bp-inflation", card.Anchor);
    }

    [Fact]
    public void A_month_that_was_never_published_is_left_out_of_the_line_never_filled_from_its_neighbour()
    {
        // October 2025 was never published (the 2025 lapse in appropriations). With September 2026 the
        // newest, that month is inside the line's year.
        var september = new DateOnly(2026, 9, 1);
        var rate = new MacroSeries(MacroIds.UsUnemployment, Enumerable.Range(0, 14)
            .Select(b => september.AddMonths(-b))
            .Where(m => m != new DateOnly(2025, 10, 1))
            .Select(m => new MacroPoint(m, m == september ? 4.6 : 4.2)));

        var card = Card("us-unemployment", rate);

        Assert.Equal("4.6%", card.Figure);
        Assert.Equal("up from 4.2% in September 2025", card.Change);
        Assert.Equal(12, card.Points.Count);
        Assert.DoesNotContain(card.Points, p => p.Date == "2025-10-01");
    }

    [Fact]
    public void A_monthly_change_too_small_to_show_is_unchanged()
    {
        var november = new DateOnly(2026, 11, 1);
        var rate = new MacroSeries(MacroIds.UsUnemployment, Enumerable.Range(0, 13)
            .Select(b => new MacroPoint(november.AddMonths(-b), b == 0 ? 4.24 : 4.21)));

        var card = Card("us-unemployment", rate);

        Assert.Equal("4.2%", card.Figure);
        Assert.Equal("unchanged from 4.2% in November 2025", card.Change);
        Assert.Equal("unchanged", card.Direction);
    }

    [Fact]
    public void A_line_with_gaps_longer_than_a_week_keeps_each_point_once()
    {
        // A point every 14 days: two weekly steps land on the same point, which is kept once.
        var sparse = new MacroSeries(MacroIds.Brent, Enumerable.Range(0, 30).Select(i => new MacroPoint(Latest.AddDays(-14 * i), 70 + i % 3)));

        var card = Card("oil", sparse);

        var dates = card.Points.Select(p => p.Date).ToList();
        Assert.Equal(dates.Distinct().Count(), dates.Count);
        Assert.InRange(dates.Count, 26, 28);
    }

    [Fact]
    public void With_no_figures_every_card_is_there_without_a_figure_and_without_a_direction()
    {
        var cards = MarketsGlance.Build(new MarketsSnapshot(Latest, Array.Empty<MacroSeries>()));

        Assert.Equal(new[] { "us-policy-rate", "us-10-year", "us-inflation", "us-unemployment", "oil", "dollar" }, cards.Select(c => c.Id));
        Assert.Equal(6, cards.Select(c => c.Label).Distinct().Count());
        Assert.All(cards, c =>
        {
            Assert.Null(c.Figure);
            Assert.Null(c.Change);
            Assert.Null(c.DateText);
            Assert.Equal("none", c.Direction);
            Assert.Empty(c.Points);
        });
    }

    [Fact]
    public void A_figure_with_nothing_before_it_has_no_change_and_no_direction()
    {
        var card = Card("us-10-year", new MacroSeries(MacroIds.Us10Y, new[] { new MacroPoint(Latest, 4.1) }));
        Assert.Equal("4.10%", card.Figure);
        Assert.Null(card.Change);
        Assert.Equal("none", card.Direction);
        Assert.Single(card.Points);
    }

    [Fact]
    public void A_line_shorter_than_a_year_is_compared_with_its_first_day_and_says_that_day()
    {
        var card = Card("us-10-year", Daily(MacroIds.Us10Y, d => d == Latest ? 4.3 : 4.0, days: 100));
        Assert.Equal("up from 4.00% on 15 September 2026", card.Change);
        Assert.Equal("2026-09-15", card.Points[0].Date);
    }

    [Fact]
    public void The_brief_carries_the_cards()
    {
        var now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        var brief = MarketsBriefModel.Build(new MarketsFetchResult(
            new MarketsSnapshot(Latest, new[] { Daily(MacroIds.Us10Y, _ => 4.1) }), Array.Empty<MarketsSourceStatus>()), now);
        Assert.Equal(6, brief.AtAGlance.Count);
        Assert.Equal("4.10%", brief.AtAGlance.Single(c => c.Id == "us-10-year").Figure);
    }
}
