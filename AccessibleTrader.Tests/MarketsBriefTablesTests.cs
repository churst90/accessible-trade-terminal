using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// The big picture page's tables: every cell in words and never empty, the Fed as a range, the next
/// decision from the calendar, a month's change for overnight rates, and each curve's shape since when.
/// </summary>
public class MarketsBriefTablesTests
{
    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0, DateTimeKind.Utc);

    private static MacroSeries Series(string id, params (string Day, double Value)[] points)
        => new(id, points.Select(p => new MacroPoint(DateOnly.Parse(p.Day), p.Value)));

    private static MarketsSnapshot Snapshot(params MacroSeries[] series) => new(new DateOnly(2027, 1, 20), series);

    [Fact]
    public void Central_bank_rows_say_the_rate_the_last_change_and_the_next_decision_and_never_leave_a_cell_empty()
    {
        var s = Snapshot(
            Series(MacroIds.FedLower, ("2026-06-01", 3.75), ("2026-12-10", 4.0), ("2027-01-19", 4.0)),
            Series(MacroIds.FedUpper, ("2026-06-01", 4.0), ("2026-12-10", 4.25), ("2027-01-19", 4.25)),
            Series(MacroIds.Snb, ("2025-11-22", -0.25), ("2027-01-19", -0.25)));

        var rows = MarketsTables.CentralBanks(s, Utc(2027, 1, 20));

        Assert.Equal(MacroCatalog.CentralBanks.Select(b => b.Id), rows.Select(r => r.Id));
        var fed = rows[0];
        Assert.Equal("Federal Reserve", fed.Bank);
        Assert.Equal("4.00% to 4.25%", fed.Rate);
        Assert.Equal("Raised 0.25 percentage points on 10 December 2026", fed.LastChange);
        Assert.Equal("19 January 2027", fed.AsOfText);
        Assert.Equal("Wednesday 27 January, 2:00 p.m. US Eastern (19:00 UTC)", fed.NextDecision);

        var snb = rows.Single(r => r.Id == "snb");
        Assert.Equal("minus 0.25%", snb.Rate);
        Assert.Equal("No change since at least 22 November 2025", snb.LastChange);

        var boj = rows.Single(r => r.Id == "boj");
        Assert.Equal(MarketsTables.NotAvailable, boj.Rate);
        Assert.Null(boj.AsOf);
        Assert.Equal("Friday 22 January", boj.NextDecision);
        Assert.Equal("Not announced in advance", rows.Single(r => r.Id == "pboc").NextDecision);

        Assert.All(rows, r => Assert.All(new[] { r.Bank, r.Rate, r.AsOfText, r.LastChange, r.NextDecision },
            cell => Assert.False(string.IsNullOrWhiteSpace(cell))));
        Assert.All(rows, r => Assert.DoesNotContain("-", r.Rate));
    }

    [Fact]
    public void Overnight_rows_name_the_rate_in_full_and_say_the_month_s_change_in_words()
    {
        var s = Snapshot(
            Series(MacroIds.Sofr, ("2026-12-15", 4.10), ("2027-01-19", 3.85)),
            Series(MacroIds.Estr, ("2026-12-15", 2.70), ("2027-01-19", 2.70)),
            Series(MacroIds.Sonia, ("2027-01-19", 3.96)));

        var rows = MarketsTables.Overnight(s);

        Assert.Equal(new[] { MacroIds.Sofr, MacroIds.Estr, MacroIds.Sonia }, rows.Select(r => r.Id));
        Assert.Equal("Secured Overnight Financing Rate (SOFR)", rows[0].Name);
        Assert.Equal("Down 0.25 percentage points", rows[0].MonthChange);
        Assert.Equal("Euro short-term rate (€STR)", rows[1].Name);
        Assert.Equal("About the same", rows[1].MonthChange);
        Assert.Equal(MarketsTables.NotAvailable, rows[2].MonthChange);
        Assert.Equal("19 January 2027", rows[2].AsOfText);
    }

    [Fact]
    public void Dollar_and_oil_rows_say_the_level_and_the_move_over_a_day_and_a_month_in_words()
    {
        var s = Snapshot(
            Series(MacroIds.DollarBroad, ("2026-12-10", 120.0), ("2027-01-14", 121.0), ("2027-01-15", 122.4)),
            Series(MacroIds.Wti, ("2027-01-15", 71.4)));

        var rows = MarketsTables.DollarAndOil(s);

        Assert.Equal(new[] { MacroIds.DollarBroad, MacroIds.Wti }, rows.Select(r => r.Id));
        Assert.Equal("122.40", rows[0].Latest);
        Assert.Equal("Up 1.2%", rows[0].DayChange);
        Assert.Equal("Up 2.0%", rows[0].MonthChange);
        Assert.Equal("15 January 2027", rows[0].AsOfText);
        Assert.Equal("71.40 dollars a barrel", rows[1].Latest);
        Assert.Equal(MarketsTables.NotAvailable, rows[1].DayChange);
        Assert.Equal(MarketsTables.NotAvailable, rows[1].MonthChange);
    }

    [Fact]
    public void Yield_curve_rows_say_the_gap_and_the_shape_since_its_first_day()
    {
        var s = Snapshot(
            Series(MacroIds.Us2Y, ("2027-01-15", 4.10), ("2027-01-18", 4.00), ("2027-01-19", 3.95)),
            Series(MacroIds.Us10Y, ("2027-01-15", 4.00), ("2027-01-18", 4.05), ("2027-01-19", 4.21)),
            Series(MacroIds.Ea2Y, ("2027-01-19", 2.40)),
            Series(MacroIds.Ea10Y, ("2027-01-19", 2.10)));

        var rows = MarketsTables.YieldCurves(s);

        Assert.Equal(new[] { "United States", "Euro area" }, rows.Select(r => r.Economy));
        Assert.Equal("3.95%", rows[0].TwoYear);
        Assert.Equal("4.21%", rows[0].TenYear);
        Assert.Equal("0.26 percentage points above", rows[0].Gap);
        Assert.Equal("Normal, since 18 January 2027", rows[0].Shape);
        Assert.Equal("0.30 percentage points below", rows[1].Gap);
        Assert.Equal("Inverted, since at least 19 January 2027", rows[1].Shape);
        Assert.StartsWith("The US yield curve is normal", rows[0].Sentence);
        Assert.StartsWith("The euro area yield curve is inverted", rows[1].Sentence);
    }
}
