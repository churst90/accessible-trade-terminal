using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Strategies;
using NSubstitute;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>Bundle version 2: outlines the old spec cannot hold travel in a bundle and come back whole.</summary>
public class StrategyBundleOutlineTests
{
    private sealed class MemOutlines : IOutlineLibrary
    {
        public Dictionary<string, StrategyOutline> Items { get; } = new();
        public IReadOnlyList<StrategyOutline> Outlines => Items.Values.ToList();
        public StrategyOutline? GetOutlineById(string id) => Items.GetValueOrDefault(id);
        public void Upsert(StrategyOutline o) => Items[o.Id] = o;
        public void RemoveOutline(string id) => Items.Remove(id);
        public void Save() { }
        public void Reload() { }
    }

    private static IStrategyLibrary EmptyLib()
    {
        var l = Substitute.For<IStrategyLibrary>();
        l.GetById(Arg.Any<string>()).Returns((StrategySpec?)null);
        return l;
    }

    // An outline the old spec cannot hold: two entries, a nested group, a limit.
    private static StrategyOutline Rich(string id = "o.rich", bool auto = false, string? roslyn = null)
    {
        var o = new StrategyOutline(id, "Rich outline", "d", new OutlineProperties(StrategyExecutionMode.Suggestion, auto, false),
            Array.Empty<OutlineCondition>(), Array.Empty<OutlineEntry>(), Array.Empty<OutlineLimit>(),
            new[] { "a note" }, roslyn, null, new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc));
        o = OutlineEdits.AddCondition(o, out _);
        o = OutlineEdits.AddEntry(o, out _);
        o = OutlineEdits.AddEntry(o, out _);
        o = OutlineEdits.AddExit(o, 0, new OutlineExit(OutlineExitKind.Stop, new StopSource(StopSourceKind.PercentOfPrice, 1.5)));
        return OutlineEdits.AddLimit(o, new OutlineLimit(OutlineLimitKind.MinRewardRisk, 2));
    }

    [Fact]
    public void Outlines_round_trip_through_version_2_unchanged()
    {
        var o = Rich();
        string json = StrategyBundleService.Write(Array.Empty<StrategySpec>(), new[] { o }, "test", null, DateTime.UtcNow);
        var bundle = StrategyBundleService.Read(json, out var err);
        Assert.Null(err);
        Assert.Equal(2, bundle!.FormatVersion);
        var mem = new MemOutlines();
        var result = StrategyBundleService.Import(json, EmptyLib(), mem);
        Assert.True(result.Success);
        Assert.Equal(new[] { "Rich outline" }, result.Imported);
        var back = mem.Items["o.rich"];
        Assert.Equal(2, back.Entries.Count);
        Assert.Equal(OutlineLimitKind.MinRewardRisk, back.Limits[0].Kind);
        Assert.Equal(OutlineExitKind.Stop, back.Entries[0].Exits[0].Kind);
        Assert.Equal(new[] { "a note" }, back.Notes);
    }

    [Fact]
    public void A_file_without_outlines_is_still_version_1_so_an_older_app_reads_it()
    {
        string json = StrategyBundleService.Write(Array.Empty<StrategySpec>(), Array.Empty<StrategyOutline>(), "t", null, DateTime.UtcNow);
        Assert.Contains("\"FormatVersion\": 1", json);
    }

    [Fact]
    public void Import_reads_an_old_version_1_file_as_before()
    {
        string json = "{\"FormatVersion\":1,\"Source\":\"x\",\"ExportedUtc\":\"2026-08-01T00:00:00Z\",\"Strategies\":[]}";
        var bundle = StrategyBundleService.Read(json, out var err);
        Assert.NotNull(err);              // no strategies and no outlines is still "the file contains no strategies"
        Assert.Null(bundle);
    }

    [Fact]
    public void Import_never_overwrites_never_starts_and_refuses_code()
    {
        var mem = new MemOutlines();
        mem.Upsert(Rich("o.have") with { Name = "Mine" });
        var specs = Array.Empty<StrategySpec>();
        string json = StrategyBundleService.Write(specs, new[] { Rich("o.have"), Rich("o.auto", auto: true), Rich("o.code", roslyn: "class X {}") }, "t", null, DateTime.UtcNow);
        var result = StrategyBundleService.Import(json, EmptyLib(), mem);
        Assert.Equal(new[] { "Rich outline" }, result.SkippedExisting);
        Assert.Equal("Mine", mem.Items["o.have"].Name);
        Assert.False(mem.Items["o.auto"].Properties.IsAutoActivate);
        Assert.DoesNotContain("o.code", mem.Items.Keys);
        Assert.Single(result.Rejected);
    }

    [Fact]
    public void Outlines_in_a_file_are_refused_by_name_when_the_app_has_nowhere_to_keep_them()
    {
        string json = StrategyBundleService.Write(Array.Empty<StrategySpec>(), new[] { Rich() }, "t", null, DateTime.UtcNow);
        var result = StrategyBundleService.Import(json, EmptyLib());
        Assert.Empty(result.Imported);
        Assert.Contains("Rich outline", result.Rejected[0]);
    }

    [Fact]
    public void A_version_newer_than_this_app_reads_is_refused()
    {
        var bundle = StrategyBundleService.Read("{\"FormatVersion\":3,\"Strategies\":[],\"Outlines\":[]}", out var err);
        Assert.Null(bundle);
        Assert.Contains("version 3", err);
    }
}
