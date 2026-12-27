using AccessibleTrader.Core.Services.MarketEvents;
using AccessibleTrader.Core.Services.MarketsBrief;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Tests;

/// <summary>
/// The big picture's sections 5 (inflation, jobs and growth) and 6 (leading indicators), and the home
/// page's release items (docs/MARKETS_SITE_DESIGN.md, "Sections 5 and 6 as built").
/// bls_unemployment.json is BLS's answer as recorded on 2026-12-27 (October 2025 is "-"). The files
/// named *_handmade.json are made by hand in the shape of the real answers and are unverified against
/// a live response until the first fetch: Eurostat's queries were never answered with figures here.
/// </summary>
public class MarketsBriefEconomyTests
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "MarketsBrief", name));

    private static DateOnly D(int y, int m, int d = 1) => new(y, m, d);
    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0, DateTimeKind.Utc);

    private static MacroSeries Unemployment() => MacroReaders.Bls(Fixture("bls_unemployment.json"), "LNS14000000", MacroIds.UsUnemployment).Single();

    private static readonly EurostatPick[] HicpPick =
    {
        EurostatPick.Of("geo", MarketsSources.EuroArea),
        EurostatPick.Of("unit", "RCH_A"),
        new(new[] { "coicop", "coicop18" }, new[] { "CP00", "TOTAL" }),
    };

    private static readonly EurostatPick[] AreaPick = { EurostatPick.Of("geo", MarketsSources.EuroArea) };

    /// <summary>Every BLS and Eurostat fixture, the Treasury file, on the given day.</summary>
    private static MarketsSnapshot Snapshot(DateOnly day)
    {
        var series = new List<MacroSeries>();
        series.AddRange(MacroReaders.Bls(Fixture("bls_cpi_handmade.json"), "CUUR0000SA0", MacroIds.UsCpi));
        series.AddRange(MacroReaders.Bls(Fixture("bls_cpi_core_handmade.json"), "CUUR0000SA0L1E", MacroIds.UsCoreCpi));
        series.AddRange(MacroReaders.Bls(Fixture("bls_unemployment.json"), "LNS14000000", MacroIds.UsUnemployment));
        series.AddRange(MacroReaders.Bls(Fixture("bls_payrolls_handmade.json"), "CES0000000001", MacroIds.UsPayrolls));
        series.AddRange(MacroReaders.Eurostat(Fixture("eurostat_hicp_handmade.json"), MacroIds.EaHicp, HicpPick));
        series.AddRange(MacroReaders.Eurostat(Fixture("eurostat_une_rt_m_handmade.json"), MacroIds.EaUnemployment, AreaPick));
        series.AddRange(MacroReaders.Eurostat(Fixture("eurostat_gdp_handmade.json"), MacroIds.EaGdp, AreaPick));
        series.AddRange(MacroReaders.Treasury(Fixture("treasury_par_yields.csv")));
        return new MarketsSnapshot(day, series);
    }

    private static MarketEvent Us(string id, DateTime at, MarketEventFigures? figures = null)
        => new(id, MarketEventKind.Economy, "x", "x", Array.Empty<AccessibleTrader.Sdk.Enums.MarketType>(),
            MarketEventImportance.High, at, MarketEventPrecision.Exact, DateOnly.FromDateTime(at), "test", figures);

    private static MarketEventFigures Gdp(double growth, int estimate, DateOnly quarter) => new(new[]
    {
        new MarketEventFigure("GDP", growth, null, MarketEventFigureUnit.Percent, MarketEventFigureDirection.HigherIsStronger),
    }, estimate, quarter);

    // Sunday 27 December 2026: the calendar runs from Monday 21 December to Sunday 17 January.
    private static readonly DateTime Now = Utc(2026, 12, 27, 9);

    private static readonly MarketEvent[] Events =
    {
        Us("cpi-2026-12-10", Utc(2026, 12, 10, 13, 30)),
        Us("cpi-2027-01-13", Utc(2027, 1, 13, 13, 30)),
        Us("nfp-2026-12-04", Utc(2026, 12, 4, 13, 30)),
        Us("nfp-2027-02-05", Utc(2027, 2, 5, 13, 30)),     // past the calendar's four weeks: no link
        Us("gdp-2026-10-29", Utc(2026, 10, 29, 12, 30), Gdp(3.4, 1, D(2026, 7))),
        Us("gdp-2026-11-25", Utc(2026, 11, 25, 13, 30), Gdp(4.3, 2, D(2026, 7))),
        Us("gdp-2026-12-23", Utc(2026, 12, 23, 13, 30)),  // after the seed was made: no figure
        Us("gdp-2027-01-28", Utc(2027, 1, 28, 13, 30)),
    };

    // ---- Readers ----

    [Fact]
    public void Bls_reads_each_month_and_skips_the_annual_average_and_the_month_not_published()
    {
        var u = Unemployment();
        Assert.Equal(34, u.Points.Count); // 35 rows, October 2025 is "-"
        Assert.Equal(new MacroPoint(D(2026, 11), 4.0), u.Latest);
        Assert.DoesNotContain(u.Points, p => p.Date == D(2025, 10));
        Assert.Equal(new MacroPoint(D(2024, 1), 3.7), u.Points[0]);

        var cpi = MacroReaders.Bls(Fixture("bls_cpi_handmade.json"), "CUUR0000SA0", MacroIds.UsCpi).Single();
        Assert.DoesNotContain(cpi.Points, p => p.Value == 999.9); // M13, the annual average
    }

    [Fact]
    public void Bls_without_success_or_for_another_series_has_no_figures()
    {
        string json = Fixture("bls_unemployment.json");
        Assert.Empty(MacroReaders.Bls(json.Replace("REQUEST_SUCCEEDED", "REQUEST_NOT_PROCESSED"), "LNS14000000", MacroIds.UsUnemployment));
        Assert.Empty(MacroReaders.Bls(json, "CUUR0000SA0", MacroIds.UsCpi));
    }

    [Fact]
    public void Eurostat_picks_the_one_series_asked_for()
    {
        var hicp = MacroReaders.Eurostat(Fixture("eurostat_hicp_handmade.json"), MacroIds.EaHicp, HicpPick).Single();
        Assert.Equal(11, hicp.Points.Count);
        Assert.Equal(new MacroPoint(D(2026, 11), 2.1), hicp.Latest);   // the annual rate, all items; not 0.1 nor 9.9

        // Quarters, and values given as an array.
        var gdp = MacroReaders.Eurostat(Fixture("eurostat_gdp_handmade.json"), MacroIds.EaGdp, AreaPick).Single();
        Assert.Equal(new[] { D(2025, 10), D(2026, 1), D(2026, 4), D(2026, 7) }, gdp.Points.Select(p => p.Date));
        Assert.Equal(0.2, gdp.Latest!.Value.Value);

        // A category index may also be an array of codes, in position order.
        var arrays = JObject.Parse(Fixture("eurostat_gdp_handmade.json"));
        arrays["dimension"]!["time"]!["category"]!["index"] = new JArray("2025-Q4", "2026-Q1", "2026-Q2", "2026-Q3");
        Assert.Equal(gdp.Points, MacroReaders.Eurostat(arrays.ToString(), MacroIds.EaGdp, AreaPick).Single().Points);
    }

    [Fact]
    public void Eurostat_reads_nothing_rather_than_a_figure_for_something_else()
    {
        string hicp = Fixture("eurostat_hicp_handmade.json");
        // Without the unit picked, two series are left: none is read.
        Assert.Empty(MacroReaders.Eurostat(hicp, MacroIds.EaHicp, HicpPick.Where(p => p.Dimensions[0] != "unit").ToList()));
        // A picked code the answer does not list, and a picked dimension it does not have.
        Assert.Empty(MacroReaders.Eurostat(hicp, MacroIds.EaHicp, new[] { EurostatPick.Of("geo", "EA20"), HicpPick[1], HicpPick[2] }));
        Assert.Empty(MacroReaders.Eurostat(hicp, MacroIds.EaHicp, new[] { HicpPick[0], HicpPick[1], EurostatPick.Of("ecoicop", "CP00") }));

        // The answer recorded on 2026-12-27 for a query whose area matched nothing: geo has no categories.
        var empty = JObject.Parse(Fixture("eurostat_une_rt_m_handmade.json"));
        empty["size"]![5] = 0;
        empty["dimension"]!["geo"]!["category"]!["index"] = new JObject();
        empty["value"] = new JObject();
        Assert.Empty(MacroReaders.Eurostat(empty.ToString(), MacroIds.EaUnemployment, AreaPick));

        // A second area in the answer and no pick for it.
        var two = JObject.Parse(Fixture("eurostat_une_rt_m_handmade.json"));
        two["size"]![5] = 2;
        ((JObject)two["dimension"]!["geo"]!["category"]!["index"]!)["DE"] = 1;
        Assert.Empty(MacroReaders.Eurostat(two.ToString(), MacroIds.EaUnemployment, Array.Empty<EurostatPick>()));
    }

    [Fact]
    public void The_Treasury_file_gives_the_3_month_yield_too()
    {
        var bill = MacroReaders.Treasury(Fixture("treasury_par_yields.csv")).Single(s => s.Id == MacroIds.Us3M);
        Assert.Equal(new MacroPoint(D(2026, 12, 24), 4.46), bill.Latest);
    }

    // ---- Section 5 ----

    [Fact]
    public void Inflation_is_the_year_to_the_month_and_says_which_month_has_no_figure()
    {
        var rows = MarketsEconomyTables.Inflation(Snapshot(D(2026, 12, 27)), Now, Events);
        Assert.Equal(new[] { "us-cpi", "us-cpi-core", "ea-hicp" }, rows.Select(r => r.Id));

        var cpi = rows[0];
        Assert.Equal("2.7% in the year to November 2026", cpi.Latest);
        // October 2025 was not collected, so October 2026's year has no figure.
        Assert.Equal("Not available for October 2026", cpi.Previous);
        Assert.Equal("Wednesday 13 January 2027", cpi.NextRelease);
        Assert.Equal("calendar#day-2027-01-13", cpi.NextLink);
        Assert.Equal("2.9% in the year to November 2026", rows[1].Latest);

        Assert.Equal(new ReleaseRow("ea-hicp", "Euro area consumer prices (HICP)", "2.1% in the year to November 2026",
            "2.2% in the year to October 2026", MarketsEconomyTables.NotListed, null), rows[2]);
    }

    [Fact]
    public void Jobs_give_the_months_change_and_the_rate()
    {
        var rows = MarketsEconomyTables.Jobs(Snapshot(D(2026, 12, 27)), Now, Events);
        var unemployment = rows.Single(r => r.Id == "us-unemployment");
        Assert.Equal("4.0% in November 2026", unemployment.Latest);
        Assert.Equal("4.1% in October 2026", unemployment.Previous);
        // The next jobs report is past the calendar's four weeks: its day, no link.
        Assert.Equal("Friday 5 February 2027", unemployment.NextRelease);
        Assert.Null(unemployment.NextLink);

        var payrolls = rows.Single(r => r.Id == "us-payrolls");
        Assert.Equal("Up 64 thousand in November 2026", payrolls.Latest);
        Assert.Equal("Up 100 thousand in October 2026", payrolls.Previous);

        Assert.Equal("6.4% in November 2026", rows.Single(r => r.Id == "ea-unemployment").Latest);
    }

    [Fact]
    public void A_change_needing_a_month_not_published_says_so()
    {
        // November 2025's change needs October 2025, which BLS did not publish.
        var u = Unemployment();
        var pay = new MacroSeries(MacroIds.UsPayrolls, new[] { new MacroPoint(D(2025, 9), 100), new MacroPoint(D(2025, 11), 150) });
        var snapshot = new MarketsSnapshot(D(2025, 12, 20), new[] { pay, u });
        var row = MarketsEconomyTables.Jobs(snapshot, Utc(2025, 12, 20), Events).Single(r => r.Id == "us-payrolls");
        Assert.Equal("Not available for November 2025", row.Latest);
        Assert.Equal("Not available for October 2025", row.Previous);
    }

    [Fact]
    public void Us_growth_is_the_latest_release_out_and_says_to_see_BEA_when_the_seed_has_no_figure()
    {
        var (row, shown) = MarketsEconomyTables.UsGdp(Now, Events);
        Assert.Equal(MarketsEconomyTables.SeeBea, row.Latest);   // 23 December's release came after the seed
        Assert.Equal("Grew 4.3% at an annual rate in the third quarter of 2026 (second estimate)", row.Previous);
        Assert.Equal("Thursday 28 January 2027", row.NextRelease);
        Assert.Null(row.NextLink);
        Assert.Equal(D(2026, 7), shown);

        // Before 23 December the second estimate is the latest and the first is the previous.
        var (early, _) = MarketsEconomyTables.UsGdp(Utc(2026, 12, 1), Events);
        Assert.Equal("Grew 4.3% at an annual rate in the third quarter of 2026 (second estimate)", early.Latest);
        Assert.Equal("Grew 3.4% at an annual rate in the third quarter of 2026 (first estimate)", early.Previous);

        // No figure at all: BEA is not credited.
        Assert.Null(MarketsEconomyTables.UsGdp(Now, Events.Select(e => e with { Figures = null })).Shown);
    }

    [Fact]
    public void Euro_area_growth_is_on_the_previous_quarter()
    {
        var row = MarketsEconomyTables.Growth(Snapshot(D(2026, 12, 27)), Now, Events).Single(r => r.Id == "ea-gdp");
        Assert.Equal("Grew 0.2% in the third quarter of 2026", row.Latest);
        Assert.Equal("Grew 0.1% in the second quarter of 2026", row.Previous);
        Assert.Equal(MarketsEconomyTables.NotListed, row.NextRelease);
    }

    [Fact]
    public void Missing_figures_read_not_available()
    {
        var empty = new MarketsSnapshot(D(2026, 12, 27), Array.Empty<MacroSeries>());
        var rows = MarketsEconomyTables.Inflation(empty, Now, Events)
            .Concat(MarketsEconomyTables.Jobs(empty, Now, Events))
            .Append(MarketsEconomyTables.EuroGdp(empty));
        Assert.All(rows, r => Assert.Equal(MarketsTables.NotAvailable, r.Latest));
        Assert.All(MarketsEconomyTables.Leading(empty), r => Assert.Equal(MarketsTables.NotAvailable, r.Latest));
    }

    // ---- Section 6 ----

    [Fact]
    public void The_Sahm_rule_uses_the_averages_there_are_and_reads_against_the_line()
    {
        // 4.1 now; the lowest of the ten earlier averages there are (two include October 2025) is 4.13.
        var rows = MarketsEconomyTables.Leading(Snapshot(D(2026, 12, 27)));
        var sahm = rows.Single(r => r.Id == "us-sahm");
        Assert.Equal("minus 0.03 percentage points", sahm.Latest);
        Assert.StartsWith("Below 0.50", sahm.Reading);
        Assert.Equal("2026-11", sahm.AsOf);
        Assert.Equal("November 2026", sahm.AsOfText);

        // Rising unemployment: 3.5 for a year, then 4.0, 4.2, 4.4 (average 4.2): 0.70 points.
        var rising = Enumerable.Range(0, 15).Select(i => new MacroPoint(D(2025, 9).AddMonths(i), i switch { 12 => 4.0, 13 => 4.2, 14 => 4.4, _ => 3.5 })).ToList();
        Assert.Equal(0.70, MarketsEconomyTables.Sahm(new MacroSeries(MacroIds.UsUnemployment, rising))!.Value, 6);
        var risen = MarketsEconomyTables.Leading(new MarketsSnapshot(D(2026, 12, 27), new[] { new MacroSeries(MacroIds.UsUnemployment, rising) }));
        Assert.StartsWith("At or above 0.50", risen.Single(r => r.Id == "us-sahm").Reading);
    }

    [Fact]
    public void The_Sahm_rule_needs_nine_of_the_twelve_earlier_averages()
    {
        var full = Enumerable.Range(0, 15).Select(i => new MacroPoint(D(2025, 9).AddMonths(i), 4.0)).ToList();
        Assert.Equal(0, MarketsEconomyTables.Sahm(new MacroSeries(MacroIds.UsUnemployment, full))!.Value, 6);
        // One month gone takes out the three averages that include it: nine left, still enough.
        var nine = full.Where(p => p.Date != D(2026, 1)).ToList();
        Assert.NotNull(MarketsEconomyTables.Sahm(new MacroSeries(MacroIds.UsUnemployment, nine)));
        // Two months gone, apart: six or fewer left, not enough.
        var six = nine.Where(p => p.Date != D(2026, 6)).ToList();
        Assert.Null(MarketsEconomyTables.Sahm(new MacroSeries(MacroIds.UsUnemployment, six)));
        // The newest three months must all be there.
        Assert.Null(MarketsEconomyTables.Sahm(new MacroSeries(MacroIds.UsUnemployment, full.Where(p => p.Date != D(2026, 10)).ToList())));
    }

    [Fact]
    public void The_10_year_minus_3_month_gap_reads_like_the_yield_curve_table()
    {
        var curve = MarketsEconomyTables.Leading(Snapshot(D(2026, 12, 27))).Single(r => r.Id == "us-curve-3m");
        Assert.Equal("10-year 0.58 percentage points above the 3-month", curve.Latest);
        Assert.StartsWith("Normal, since ", curve.Reading);
        Assert.Equal("2026-12-24", curve.AsOf);
    }

    // ---- Home page: What changed ----

    [Fact]
    public void A_new_inflation_figure_is_news_on_its_release_day()
    {
        var item = Assert.Single(MarketsEconomyTables.Releases(Snapshot(D(2026, 12, 10)), D(2026, 12, 9), Events));
        Assert.Equal(WhatChanged.PriorityRelease, item.Priority);
        Assert.Equal("US inflation was 2.7% in the year to November", item.LinkText);
        Assert.Equal(".", item.Rest);   // October's year needs October 2025: no comparison
        Assert.Equal("big-picture#inflation-jobs-growth", item.Anchor);

        // With both years: compared.
        var cpi = new MacroSeries(MacroIds.UsCpi, new[]
        {
            new MacroPoint(D(2025, 10), 100), new MacroPoint(D(2025, 11), 100),
            new MacroPoint(D(2026, 10), 103), new MacroPoint(D(2026, 11), 102.7),
        });
        var compared = Assert.Single(MarketsEconomyTables.Releases(new MarketsSnapshot(D(2026, 12, 10), new[] { cpi }), D(2026, 12, 9), Events));
        Assert.Equal("US inflation was 2.7% in the year to November" + ", down from 3.0% in October.", compared.Sentence);
    }

    [Fact]
    public void A_new_jobs_report_is_news_with_the_unemployment_rate()
    {
        var item = Assert.Single(MarketsEconomyTables.Releases(Snapshot(D(2026, 12, 4)), D(2026, 12, 3), Events));
        Assert.Equal("The US added 64 thousand jobs in November", item.LinkText);
        Assert.Equal(", and unemployment was 4.0%, down from 4.1% in October.", item.Rest);
    }

    [Fact]
    public void A_release_is_not_news_before_its_figure_is_fetched_nor_after_its_day()
    {
        // Every month from January 2025, so October has its year-on-year figure (the recorded data
        // has none for October, which would hide the check).
        static MacroSeries Cpi(DateOnly last) => new(MacroIds.UsCpi, Enumerable.Range(0, 24)
            .Select(i => new MacroPoint(D(2025, 1).AddMonths(i), 300 + i)).Where(p => p.Date <= last).ToList());
        MacroSeries[] Releasing(DateOnly last) => new[] { Cpi(last) };
        // Fetched on release day before the figure was in: the newest month is still October.
        Assert.Empty(MarketsEconomyTables.Releases(new MarketsSnapshot(D(2026, 12, 10), Releasing(D(2026, 10))), D(2026, 12, 9), Events));
        // A seed date that moved: December's figure is already in, so this is not November's release day.
        Assert.Empty(MarketsEconomyTables.Releases(new MarketsSnapshot(D(2026, 12, 10), Releasing(D(2026, 12))), D(2026, 12, 9), Events));
        // Once November is in, it is news (so the lines above are not empty for another reason).
        Assert.Equal("US inflation was 3.9% in the year to November", Assert.Single(
            MarketsEconomyTables.Releases(new MarketsSnapshot(D(2026, 12, 10), Releasing(D(2026, 11))), D(2026, 12, 9), Events)).LinkText);
        // The day after: "What changed" has moved on.
        Assert.Empty(MarketsEconomyTables.Releases(Snapshot(D(2026, 12, 11)), D(2026, 12, 10), Events));
    }

    [Fact]
    public void A_release_ranks_after_a_rate_decision_and_before_the_rest()
    {
        var fed = new MacroSeries(MacroIds.FedUpper, new[] { new MacroPoint(D(2026, 12, 9), 4.5), new MacroPoint(D(2026, 12, 10), 4.25) });
        var snapshot = new MarketsSnapshot(D(2026, 12, 10), Snapshot(D(2026, 12, 10)).AllSeries.Append(fed).ToList());
        var items = WhatChanged.Since(snapshot, D(2026, 12, 9), MarketsEconomyTables.Releases(snapshot, D(2026, 12, 9), Events));
        Assert.Equal(new[] { WhatChanged.PriorityCentralBank, WhatChanged.PriorityRelease }, items.Take(2).Select(i => i.Priority));
        // And ahead of every other kind of item, by the fixed order.
        Assert.True(WhatChanged.PriorityCentralBank < WhatChanged.PriorityRelease);
        Assert.All(new[] { WhatChanged.PriorityYieldCurve, WhatChanged.PriorityOvernight, WhatChanged.PriorityConditions,
            WhatChanged.PriorityOil, WhatChanged.PriorityDollar }, p => Assert.True(WhatChanged.PriorityRelease < p));
    }

    [Fact]
    public void The_home_page_lists_a_release_on_its_day()
    {
        // The day's yields make 10 December the newest day of figures.
        var day = new MacroSeries(MacroIds.Us10Y, new[] { new MacroPoint(D(2026, 12, 9), 5.0), new MacroPoint(D(2026, 12, 10), 5.01) });
        var snapshot = new MarketsSnapshot(D(2026, 12, 10),
            Snapshot(D(2026, 12, 10)).AllSeries.Where(s => s.Id is MacroIds.UsCpi or MacroIds.UsUnemployment).Append(day).ToList());
        var model = MarketsBriefModel.Build(new MarketsFetchResult(snapshot, Array.Empty<MarketsSourceStatus>()), Utc(2026, 12, 10, 23), usEvents: Events);
        var item = Assert.Single(model.WhatChanged);
        Assert.Equal("US inflation was 2.7% in the year to November", item.LinkText);
        Assert.Equal("2026-12-10", item.Date);
    }

    [Fact]
    public void The_shipped_seed_fills_the_growth_row_and_the_calendar_lists_growth_and_producer_prices()
    {
        // The seed marks GDP and PPI Medium (Fed, CPI and jobs are High); the page lists them all the
        // same. The tests above build their own events, so this one reads the real seed.
        var (row, shown) = MarketsEconomyTables.UsGdp(Now, null);
        Assert.Equal(MarketsEconomyTables.SeeBea, row.Latest);   // 23 December: the seed has no figure for it
        Assert.Equal("Grew 4.3% at an annual rate in the third quarter of 2026 (second estimate)", row.Previous);
        Assert.Equal("Thursday 28 January 2027", row.NextRelease);
        Assert.Equal(D(2026, 7), shown);

        var rows = MarketsCalendar.Build(Now, Array.Empty<CentralBankRow>())
            .SelectMany(w => w.Days).SelectMany(d => d.Rows.Select(r => (d.Date, r.What))).ToList();
        Assert.Contains(("2026-12-23", "US economic growth, gross domestic product (GDP)"), rows);
        Assert.Contains(("2027-01-14", "US producer prices, the Producer Price Index (PPI)"), rows);
    }

    // ---- Credits ----

    [Fact]
    public void Monthly_and_quarterly_figures_are_dated_by_their_month_or_quarter_and_BEA_only_when_shown()
    {
        var snapshot = Snapshot(D(2026, 12, 27));
        var fetch = new MarketsFetchResult(snapshot, new[]
        {
            new MarketsSourceStatus("bls-unemployment", "Bureau of Labor Statistics", MarketsSources.BlsCredit, true, null, D(2026, 11)),
            new MarketsSourceStatus("eurostat-gdp", "Eurostat", "eurostat credit", true, null, D(2026, 7)),
            new MarketsSourceStatus("eurostat-unemployment", "Eurostat", "eurostat credit", true, null, D(2026, 11)),
            new MarketsSourceStatus("treasury-2026", "U.S. Treasury", "treasury credit", true, null, D(2026, 12, 24)),
        });
        var model = MarketsBriefModel.Build(fetch, Now, usEvents: Events);

        var bls = model.Credits.Single(c => c.Publisher == "Bureau of Labor Statistics");
        Assert.Equal(("2026-11", "November 2026"), (bls.Newest, bls.NewestText));
        // November's unemployment ends after the third quarter's growth.
        var eurostat = model.Credits.Single(c => c.Publisher == "Eurostat");
        Assert.Equal(("2026-11", "November 2026"), (eurostat.Newest, eurostat.NewestText));
        Assert.Equal("24 December 2026", model.Credits.Single(c => c.Publisher == "U.S. Treasury").NewestText);

        var bea = model.Credits.Single(c => c.Id == MarketsSources.Bea.Id);
        Assert.Equal(("2026", "Third quarter of 2026"), (bea.Newest, bea.NewestText));
        Assert.Equal(new[] { MarketsSources.BeaCredit, "eurostat credit" }, model.SectionCredits.Growth);
        Assert.Equal(new[] { "treasury credit", MarketsSources.BlsCredit }, model.SectionCredits.Leading);
        Assert.Equal(new[] { MarketsSources.BlsCredit, "eurostat credit" }, model.SectionCredits.Jobs);

        Assert.Equal(new[] { "us-gdp", "ea-gdp" }, model.Growth.Select(r => r.Id));
        Assert.Equal(3, model.Inflation.Count);
        Assert.Equal(2, model.Leading.Count);

        var noFigures = MarketsBriefModel.Build(fetch, Now, usEvents: Events.Select(e => e with { Figures = null }).ToList());
        Assert.DoesNotContain(noFigures.Credits, c => c.Id == MarketsSources.Bea.Id);
        Assert.Equal(new[] { "eurostat credit" }, noFigures.SectionCredits.Growth);
    }

    [Fact]
    public void The_requests_ask_for_the_euro_area_and_enough_months()
    {
        var sources = MarketsSources.For(D(2026, 12, 27));
        Assert.Equal(new[] { "bls-cpi", "bls-cpi-core", "bls-unemployment", "bls-payrolls" },
            sources.Where(s => s.Id.StartsWith("bls-")).Select(s => s.Id));
        var hicp = sources.Single(s => s.Id == "eurostat-hicp").Url.ToString();
        Assert.Contains("geo=EA21", hicp);
        Assert.Contains("sinceTimePeriod=2025-10", hicp);
        Assert.Contains("sinceTimePeriod=2024-Q4", sources.Single(s => s.Id == "eurostat-gdp").Url.ToString());
        Assert.All(sources.Where(s => s.Publisher == "Eurostat"),
            s => Assert.Equal("Source: Eurostat (prc_hicp_minr, une_rt_m, namq_10_gdp), accessed 27 December 2026.", s.Credit));
        Assert.Equal(MacroPeriod.Quarter, MarketsSources.PeriodOf("eurostat-gdp"));
        Assert.Equal(MacroPeriod.Month, MarketsSources.PeriodOf("bls-cpi"));
        Assert.Equal(MacroPeriod.Day, MarketsSources.PeriodOf("treasury-2026"));
    }
}
