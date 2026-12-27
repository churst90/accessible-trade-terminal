using AccessibleTrader.Core.Services.MarketEvents;
using AccessibleTrader.Core.Services.MarketsBrief;

namespace AccessibleTrader.Tests;

/// <summary>
/// "Coming up" from the shipped files, the snapshot saved and read back, and when a snapshot is stale.
/// </summary>
public class MarketsBriefComingUpTests
{
    private static DateTime Utc(int y, int m, int d, int h = 0, int min = 0) => new(y, m, d, h, min, 0, DateTimeKind.Utc);

    [Fact]
    public void The_shipped_meetings_file_has_every_bank_but_the_Fed_and_China_and_times_only_where_stated()
    {
        var lists = CentralBankMeetings.Load();
        Assert.Equal(new[] { "boc", "boe", "boj", "ecb", "rba", "snb" }, lists.Select(l => l.Bank.Id).OrderBy(i => i));
        Assert.All(lists, l => Assert.StartsWith("https://", l.Source));
        Assert.All(lists, l => Assert.All(l.Decisions, d => Assert.Equal(2027, d.Date.Year)));
        var timed = lists.Where(l => l.Decisions.Any(d => d.MomentUtc is not null)).Select(l => l.Bank.Id).OrderBy(i => i);
        Assert.Equal(new[] { "boc", "snb" }, timed);
        // The Bank of Canada's 9:45 Toronto is 14:45 UTC in winter and 13:45 UTC in summer.
        var boc = lists.Single(l => l.Bank.Id == "boc").Decisions;
        Assert.Equal(Utc(2027, 1, 27, 14, 45), boc.Single(d => d.Date == new DateOnly(2027, 1, 27)).MomentUtc);
        Assert.Equal(Utc(2027, 6, 2, 13, 45), boc.Single(d => d.Date == new DateOnly(2027, 6, 2)).MomentUtc);
    }

    [Fact]
    public void Coming_up_merges_the_US_seed_with_the_other_banks_soonest_first()
    {
        var next = ComingUp.Next(Utc(2027, 1, 20), 4);
        Assert.Equal(
            new[]
            {
                "Friday 22 January: the Bank of Japan's rate decision.",
                "Wednesday 27 January: the Bank of Canada's rate decision, 9:45 a.m. US Eastern (14:45 UTC).",
                "Wednesday 27 January: the Federal Reserve's rate decision, 2:00 p.m. US Eastern (19:00 UTC).",
            },
            next.Take(3).Select(i => i.Sentence));
    }

    [Fact]
    public void A_timed_event_drops_off_at_its_moment_and_a_day_only_one_at_the_end_of_its_day()
    {
        var us = new[]
        {
            new MarketEvent("cpi-2027-01-13", MarketEventKind.Economy, "CPI", "Consumer Price Index", Array.Empty<AccessibleTrader.Sdk.Enums.MarketType>(),
                MarketEventImportance.High, Utc(2027, 1, 13, 13, 30), MarketEventPrecision.Exact, new DateOnly(2027, 1, 13), "test"),
            new MarketEvent("ppi-2027-01-14", MarketEventKind.Economy, "PPI", "Producer Price Index", Array.Empty<AccessibleTrader.Sdk.Enums.MarketType>(),
                MarketEventImportance.Medium, Utc(2027, 1, 14, 13, 30), MarketEventPrecision.Exact, new DateOnly(2027, 1, 14), "test"),
        };
        var bank = CentralBankMeetings.Load().Where(l => l.Bank.Id == "boj").ToList();

        var before = ComingUp.Next(Utc(2027, 1, 13, 13, 29), 1, us, bank);
        Assert.Equal("Wednesday 13 January: US inflation, the Consumer Price Index (CPI), 8:30 a.m. US Eastern (13:30 UTC).", before.Single().Sentence);

        // At 13:30 the CPI is out; the medium-importance PPI is never in "Coming up"; the Bank of Japan's is next.
        Assert.Equal(new DateOnly(2027, 1, 22), ComingUp.Next(Utc(2027, 1, 13, 13, 30), 1, us, bank).Single().Date);
        Assert.Equal(new DateOnly(2027, 1, 22), ComingUp.Next(Utc(2027, 1, 22, 23, 59), 1, us, bank).Single().Date);
        Assert.Equal(new DateOnly(2027, 3, 18), ComingUp.Next(Utc(2027, 1, 23), 1, us, bank).Single().Date);
    }

    [Fact]
    public void A_time_in_Asia_says_when_it_falls_the_day_before_in_New_York()
        => Assert.Equal("9:00 p.m. US Eastern the day before (02:00 UTC)", MarketsWords.Time(Utc(2027, 1, 22, 2, 0), new DateOnly(2027, 1, 22)));

    [Fact]
    public void A_snapshot_saved_and_read_back_has_every_figure_and_source()
    {
        var snapshot = new MarketsSnapshot(new DateOnly(2026, 12, 27), new[]
        {
            new MacroSeries(MacroIds.Sofr, new[] { new MacroPoint(new DateOnly(2026, 12, 22), 4.17), new MacroPoint(new DateOnly(2026, 12, 23), 4.19) }),
            new MacroSeries(MacroIds.Snb, new[] { new MacroPoint(new DateOnly(2026, 12, 23), -0.25) }),
        });
        var sources = new[]
        {
            new MarketsSourceStatus("nyfed-sofr", "New York Fed", MarketsSources.NewYorkFedCredit, true, null, new DateOnly(2026, 12, 23)),
            new MarketsSourceStatus("bis", "BIS", MarketsSources.BisCredit, false, "HTTP 503", null),
        };
        string dir = Path.Combine(Path.GetTempPath(), "att-markets-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "markets.json");
            MarketsSnapshotFile.Save(path, new MarketsFetchResult(snapshot, sources));
            var back = MarketsSnapshotFile.Load(path)!;

            Assert.Equal(new DateOnly(2026, 12, 27), back.Snapshot.Day);
            Assert.Equal(snapshot.Get(MacroIds.Sofr)!.Points, back.Snapshot.Get(MacroIds.Sofr)!.Points);
            Assert.Equal(-0.25, back.Snapshot.Get(MacroIds.Snb)!.Latest!.Value.Value);
            Assert.Equal(sources, back.Sources);
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"day\":\"27/12/2026\",\"series\":{}}")]
    [InlineData("{\"day\":\"2026-12-27\",\"series\":{\"on.sofr\":[[\"2026-12-23\"]]}}")]
    public void A_damaged_file_reads_as_no_file(string json) => Assert.Null(MarketsSnapshotFile.FromJson(json));

    [Fact]
    public void A_snapshot_is_stale_after_two_whole_days()
    {
        var s = new MarketsSnapshot(new DateOnly(2026, 12, 25), Array.Empty<MacroSeries>());
        Assert.False(MarketsSnapshotFile.IsStale(s, new DateOnly(2026, 12, 27)));
        Assert.True(MarketsSnapshotFile.IsStale(s, new DateOnly(2026, 12, 28)));
        Assert.Equal("Figures last updated 25 December 2026.", MarketsWords.LastUpdated(s.Day));
    }
}
