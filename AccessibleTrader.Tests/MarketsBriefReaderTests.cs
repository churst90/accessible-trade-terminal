using System.IO.Compression;
using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// Each markets source's reader on a recorded copy of the file that source published on 2026-12-27
/// (trimmed; in Fixtures/MarketsBrief). The figures asserted are the ones in those files.
/// </summary>
public class MarketsBriefReaderTests
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "MarketsBrief", name));

    private static MacroPoint Latest(IReadOnlyList<MacroSeries> series, string id)
        => series.Single(s => s.Id == id).Latest!.Value;

    private static MacroPoint At(string day, double value) => new(DateOnly.Parse(day), value);

    [Fact]
    public void New_York_Fed_gives_SOFR_EFFR_and_both_ends_of_the_Fed_range()
    {
        var sofr = MacroReaders.NewYorkFed(Fixture("nyfed_sofr.json"));
        Assert.Equal(At("2026-12-23", 4.19), Latest(sofr, MacroIds.Sofr));

        var effr = MacroReaders.NewYorkFed(Fixture("nyfed_effr.json"));
        Assert.Equal(At("2026-12-23", 4.14), Latest(effr, MacroIds.Effr));
        Assert.Equal(At("2026-12-23", 4.00), Latest(effr, MacroIds.FedLower));
        Assert.Equal(At("2026-12-23", 4.25), Latest(effr, MacroIds.FedUpper));
    }

    [Fact]
    public void ECB_series_read_the_period_and_value_columns()
    {
        Assert.Equal(At("2026-12-23", 2.697), Latest(MacroReaders.Ecb(Fixture("ecb_estr.csv"), MacroIds.Estr), MacroIds.Estr));
        Assert.Equal(At("2026-12-23", 2.75), Latest(MacroReaders.Ecb(Fixture("ecb_dfr.csv"), MacroIds.Ecb), MacroIds.Ecb));
        Assert.Equal(At("2026-12-23", 3.026664969), Latest(MacroReaders.Ecb(Fixture("ecb_yc_2y.csv"), MacroIds.Ea2Y), MacroIds.Ea2Y));
    }

    [Fact]
    public void Bank_of_England_skips_the_blank_SONIA_day_but_keeps_Bank_Rate()
    {
        var boe = MacroReaders.BankOfEngland(Fixture("boe_sonia_bankrate.csv"));
        Assert.Equal(At("2026-12-22", 3.9848), Latest(boe, MacroIds.Sonia));
        Assert.Equal(At("2026-12-23", 4.0), Latest(boe, MacroIds.Boe));
        Assert.Equal(16, boe.Single(s => s.Id == MacroIds.Sonia).Points.Count);
    }

    [Fact]
    public void Bank_of_Canada_reads_the_policy_rate_and_CORRA()
    {
        Assert.Equal(At("2026-12-23", 2.75), Latest(MacroReaders.BankOfCanada(Fixture("boc_policy.json")), MacroIds.Boc));
        Assert.Equal(At("2026-12-23", 2.82), Latest(MacroReaders.BankOfCanada(Fixture("boc_corra.json")), MacroIds.Corra));
    }

    [Fact]
    public void RBA_finds_the_cash_rate_column_by_its_series_id_and_skips_the_blank_last_day()
        => Assert.Equal(At("2026-12-23", 4.85), Latest(MacroReaders.ReserveBankOfAustralia(Fixture("rba_f1.csv")), MacroIds.Rba));

    [Fact]
    public void Treasury_reads_the_2_and_10_year_yields()
    {
        var t = MacroReaders.Treasury(Fixture("treasury_par_yields.csv"));
        Assert.Equal(At("2026-12-24", 4.85), Latest(t, MacroIds.Us2Y));
        Assert.Equal(At("2026-12-24", 5.04), Latest(t, MacroIds.Us10Y));
        Assert.Equal(4, t.Single(s => s.Id == MacroIds.Us10Y).Points.Count);
    }

    [Fact]
    public void Federal_Reserve_Board_reads_the_broad_dollar_index_below_its_description_rows()
    {
        var h10 = MacroReaders.FederalReserveBoard(Fixture("fed_h10.csv"));
        Assert.Equal(At("2026-12-18", 125.8799), Latest(h10, MacroIds.DollarBroad));
        Assert.Equal(3, h10.Single().Points.Count);
    }

    [Fact]
    public void BIS_keeps_daily_Japan_Switzerland_and_China_from_the_given_day_and_finds_the_Japan_rise()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        using (var w = new StreamWriter(archive.CreateEntry("WS_CBPOL_csv_flat.csv").Open()))
            w.Write(Fixture("bis_ws_cbpol_excerpt.csv"));
        zip.Position = 0;

        var bis = MacroReaders.BisPolicyRates(zip, new DateOnly(2026, 12, 1));

        Assert.Equal(new[] { MacroIds.Boj, MacroIds.Pboc, MacroIds.Snb }, bis.Select(s => s.Id).OrderBy(i => i));
        Assert.Equal(At("2026-12-21", 1.5), Latest(bis, MacroIds.Boj));
        Assert.Equal(new MacroStep(new DateOnly(2026, 12, 21), 1.25, 1.5), bis.Single(s => s.Id == MacroIds.Boj).LastStep());
        Assert.Equal(0.0, Latest(bis, MacroIds.Snb).Value);
        Assert.Equal(3.0, Latest(bis, MacroIds.Pboc).Value);
        Assert.All(bis, s => Assert.True(s.Points[0].Date >= new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public void CSV_records_keep_commas_quotes_and_line_breaks_inside_quotes()
    {
        var records = MacroCsv.Records(new StringReader("﻿a,\"b, \"\"c\"\"\nd\",e\r\n\r\n1,,3")).ToList();
        Assert.Equal(2, records.Count);
        Assert.Equal(new[] { "a", "b, \"c\"\nd", "e" }, records[0]);
        Assert.Equal(new[] { "1", "", "3" }, records[1]);
    }
}
