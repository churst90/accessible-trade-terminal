using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

// What one website visitor keeps and runs (Cody, 2026-12-27): a number of saved scripts, a size for each,
// a number of Pine scripts on their charts at once, and a guest's scripts kept for the visit only. The
// desktop has none of these limits.
public class PineAccountLimitsTests
{
    private static string Indicator(int n) => $"//@version=6\nindicator(\"Script {n}\")\nplot(close + {n}, \"p\")";
    private static string Library(string name) => $"//@version=6\nlibrary(\"{name}\")\nexport triple(float x) => x * 3";
    private static string Strategy(int n) => $"//@version=6\nstrategy(\"Strategy {n}\")\nif close > open\n    strategy.entry(\"L\", strategy.long)";

    private sealed class Paths(string root) : IPlatformPathService
    {
        public string AppDataDirectory { get; } = root;
        public string CacheDirectory { get; } = root;
    }

    private static (PineScriptLibrary Library, string Root) Scripts(PineAccountLimits? limits)
    {
        string root = TestTemp.NewDir("att-pine-limits-");
        return (new PineScriptLibrary(new PineScriptStore(new Paths(root)), new RuntimeIndicatorRegistry(), limits: limits), root);
    }


    [Fact]
    public void An_account_keeps_up_to_its_most_scripts_and_libraries_together()
    {
        var (library, _) = Scripts(new PineAccountLimits(maxSaved: 3));
        Assert.True(library.Add(Indicator(1)).Ok);
        Assert.True(library.Add(Indicator(2)).Ok);
        Assert.Null(library.AddLibrary("cody/MathLib/1", Library("MathLib")).Error);

        var refused = library.Add(Indicator(3));
        Assert.False(refused.Ok);
        Assert.Equal("You have 3 saved scripts and libraries, the most the website keeps. Delete one to add another.", refused.Error);
        Assert.Equal(refused.Error, library.AddLibrary("cody/Other/1", Library("Other")).Error);
        Assert.Equal(2, library.Scripts.Count);

        // Changing one already kept is not another.
        Assert.True(library.UpdateSource(library.Scripts[0].Id, Indicator(9)).Ok);
        Assert.Null(library.AddLibrary("cody/MathLib/1", Library("MathLib") + "\nexport double(float x) => x * 2").Error);

        // Deleting one makes room.
        Assert.True(library.Delete(library.Scripts[0].Id));
        Assert.True(library.Add(Indicator(3)).Ok);
    }

    [Fact]
    public void A_script_longer_than_the_website_keeps_is_refused_when_added_or_changed()
    {
        var (library, _) = Scripts(new PineAccountLimits(maxSourceBytes: 2048));
        string longScript = Indicator(1) + "\n//" + new string('x', 2048);
        string refusal = "This script is 3 kilobytes. The website accepts scripts up to 2 kilobytes. Shorten it and try again.";
        Assert.Equal(refusal, library.Add(longScript).Error);

        var kept = library.Add(Indicator(1)).Entry!;
        Assert.Equal(refusal, library.UpdateSource(kept.Id, longScript).Error);
        Assert.Equal(Indicator(1), library.Find(kept.Id)!.Record.Source);
        Assert.Equal(refusal, library.AddLibrary("cody/MathLib/1", Library("MathLib") + "\n//" + new string('x', 2048)).Error);
    }

    [Theory]
    [InlineData(2048, true)]
    [InlineData(2049, false)]
    public void The_size_is_counted_in_bytes_up_to_and_including_the_limit(int bytes, bool kept)
    {
        var limits = new PineAccountLimits(maxSourceBytes: 2048);
        // é is two bytes in UTF-8: counted as two.
        string source = new string('é', bytes / 2) + (bytes % 2 == 1 ? "x" : "");
        Assert.Equal(kept, limits.RefuseSource(source) is null);
    }

    [Fact]
    public void On_the_desktop_there_is_no_limit()
    {
        var (library, _) = Scripts(null);
        for (int i = 0; i < 60; i++) Assert.True(library.Add(Indicator(i)).Ok);
        Assert.True(library.Add(Indicator(99) + "\n//" + new string('x', 300 * 1024)).Ok);
    }

    [Fact]
    public void A_guests_scripts_and_libraries_run_and_come_back_on_a_reload()
    {
        // Written into the guest's own folder, which goes with the rest of their setup when the visit ends.
        // Kept in the page alone (as at first), a reload brought back a chart naming a script that was gone,
        // with nothing on it (found by hand 2026-12-27).
        bool guest = true;
        var (library, root) = Scripts(new PineAccountLimits(keeps: () => !guest));
        var added = library.Add(Indicator(1));
        Assert.True(added.Ok);
        Assert.NotNull(added.Entry!.Provider);
        Assert.Null(library.AddLibrary("cody/MathLib/1", Library("MathLib")).Error);
        Assert.True(library.UpdateSource(added.Entry.Id, Indicator(2)).Ok);
        Assert.Single(library.Scripts);
        Assert.Single(library.Libraries);

        var reloaded = new PineScriptLibrary(new PineScriptStore(new Paths(root)), new RuntimeIndicatorRegistry(),
            limits: new PineAccountLimits(keeps: () => !guest));
        Assert.Empty(reloaded.LoadAtStartup()); // none failed to load
        var back = Assert.Single(reloaded.Scripts);
        Assert.Equal(added.Entry.Code, back.Code);
        Assert.NotNull(back.Provider);
        Assert.Contains("close + 2", back.Record.Source);
        Assert.Single(reloaded.Libraries);
    }

    [Fact]
    public void A_guest_is_told_once_that_what_they_add_is_not_kept()
    {
        var bus = new SpyEventBus();
        bool guest = true;
        var library = new PineScriptLibrary(new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-limits-"))),
            new RuntimeIndicatorRegistry(), bus, limits: new PineAccountLimits(keeps: () => !guest));
        List<string?> Said() => bus.Log.OfType<FeedbackRequestEvent>().Select(e => e.Message).ToList();

        Assert.False(library.Add("not a script (").Ok);
        Assert.Empty(Said()); // nothing was added
        Assert.True(library.Add(Indicator(1)).Ok);
        Assert.Equal(new[] { PineScriptLibrary.GuestNotKeptSentence }, Said());
        Assert.True(library.Add(Indicator(2)).Ok);
        Assert.Null(library.AddLibrary("cody/MathLib/1", Library("MathLib")).Error);
        Assert.Single(Said());

        var librariesFirst = new PineScriptLibrary(new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-limits-"))),
            new RuntimeIndicatorRegistry(), bus, limits: new PineAccountLimits(keeps: () => false));
        Assert.Null(librariesFirst.AddLibrary("cody/MathLib/1", Library("MathLib")).Error);
        Assert.Equal(2, Said().Count);
    }

    [Fact]
    public void A_signed_in_visitor_is_not_told_their_scripts_are_not_kept()
    {
        var bus = new SpyEventBus();
        var library = new PineScriptLibrary(new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-limits-"))),
            new RuntimeIndicatorRegistry(), bus, limits: new PineAccountLimits());
        Assert.True(library.Add(Indicator(1)).Ok);
        Assert.DoesNotContain(bus.Log.OfType<FeedbackRequestEvent>(), e => e.Message == PineScriptLibrary.GuestNotKeptSentence);
    }

    [Fact]
    public void A_guest_can_delete_what_they_added_and_it_stays_deleted()
    {
        var (library, root) = Scripts(new PineAccountLimits(keeps: () => false));
        var added = library.Add(Indicator(1)).Entry!;
        Assert.True(library.Delete(added.Id));
        Assert.Null(library.AddLibrary("cody/MathLib/1", Library("MathLib")).Error);
        Assert.Null(library.DeleteLibrary("cody/MathLib/1").Error);
        Assert.Empty(library.Scripts);
        var reloaded = new PineScriptLibrary(new PineScriptStore(new Paths(root)), new RuntimeIndicatorRegistry(),
            limits: new PineAccountLimits(keeps: () => false));
        Assert.Empty(reloaded.LoadAtStartup());
        Assert.Empty(reloaded.Scripts);
        Assert.Empty(reloaded.Libraries);
    }

    [Fact]
    public void Strategies_are_counted_apart_and_a_guests_are_kept_for_the_visit()
    {
        string root = TestTemp.NewDir("att-pine-limits-");
        var strategies = new PineStrategyLibrary(new PineScriptStore(new Paths(root)),
            limits: new PineAccountLimits(maxSaved: 2, maxSourceBytes: 2048, keeps: () => false));
        var first = strategies.Save(null, Strategy(1));
        Assert.True(first.Ok);
        Assert.True(strategies.Save(null, Strategy(2)).Ok);
        Assert.Equal("You have 2 saved strategies, the most the website keeps. Delete one to add another.",
            strategies.Save(null, Strategy(3)).Error);
        Assert.True(strategies.Save(first.Record!.Id, Strategy(4)).Ok);
        Assert.Equal("This script is 3 kilobytes. The website accepts scripts up to 2 kilobytes. Shorten it and try again.",
            strategies.Save(first.Record.Id, Strategy(1) + "\n//" + new string('x', 2048)).Error);
        Assert.True(strategies.Delete(first.Record.Id));
        Assert.Single(strategies.Strategies);
        Assert.Single(new PineStrategyLibrary(new PineScriptStore(new Paths(root)),
            limits: new PineAccountLimits(keeps: () => false)).Strategies);
    }

    [Fact]
    public void A_check_counts_against_the_runs_a_minute()
    {
        var pool = new PineRunPool(6, 2);
        var turns = new PineRunTurns(pool, () => "me");
        string root = TestTemp.NewDir("att-pine-limits-");
        var library = new PineScriptLibrary(new PineScriptStore(new Paths(root)), new RuntimeIndicatorRegistry(), turns: turns);
        Assert.True(library.Add(Indicator(1)).Ok);
        Assert.True(library.UpdateSource(library.Scripts[0].Id, Indicator(2)).Ok);
        var refused = library.Add(Indicator(3));
        Assert.StartsWith("You have checked scripts too often. Try again in ", refused.Error);
        Assert.Equal(refused.Error, library.AddLibrary("cody/MathLib/1", Library("MathLib")).Error);
        Assert.Single(library.Scripts);
    }

    [Fact]
    public void While_paused_scripts_and_libraries_cannot_be_added_or_changed()
    {
        bool on = true;
        var turns = new PineRunTurns(new PineRunPool(6, 20), () => "me", enabled: () => on);
        string root = TestTemp.NewDir("att-pine-limits-");
        var library = new PineScriptLibrary(new PineScriptStore(new Paths(root)), new RuntimeIndicatorRegistry(), turns: turns);
        var kept = library.Add(Indicator(1)).Entry!;
        on = false;
        Assert.Equal(PineRunTurns.PausedCheckSentence, library.Add(Indicator(2)).Error);
        Assert.Equal(PineRunTurns.PausedCheckSentence, library.UpdateSource(kept.Id, Indicator(3)).Error);
        Assert.Equal(PineRunTurns.PausedCheckSentence, library.AddLibrary("cody/MathLib/1", Library("MathLib")).Error);
        // Deleting still works.
        Assert.True(library.Delete(kept.Id));
    }

    [Theory]
    [InlineData(1, "You have checked scripts too often. Try again in 1 second.")]
    [InlineData(0.2, "You have checked scripts too often. Try again in 1 second.")]
    [InlineData(41.5, "You have checked scripts too often. Try again in 42 seconds.")]
    public void What_a_check_over_the_runs_a_minute_says(double seconds, string expected) =>
        Assert.Equal(expected, PineRunTurns.CheckWaitSentence(TimeSpan.FromSeconds(seconds)));

    // ---- Pine scripts on the charts at once ----

    private static IndicatorMetadata Meta(string code) => new()
    {
        Code = code,
        Name = code,
        DefaultPane = "Main",
        Components = { new IndicatorComponentMetadata { Name = "Line", DisplayName = code } },
    };

    private static (ISeriesManagementService Series, IWorkspaceStore Store) Charts(PineAccountLimits? limits)
    {
        var bus = new EventBus();
        var store = new WorkspaceStore(bus, new MockViewportRangeCalculator(),
            new MockViewportNavigationService(), new MockVolumeStateService());
        var styling = new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService());
        var registry = new CustomIndicatorRegistry();
        var providers = new List<IIndicatorProvider>();
        var engine = new IndicatorEngine(new IndicatorService(providers, NullLogger<IndicatorService>.Instance), registry, providers);
        var series = new SeriesManagementService(store, bus, new IndicatorModelFactory(styling, new MockIndicatorPreferencesService()),
            styling, new WorkspaceLibraryService(NullLogger<WorkspaceLibraryService>.Instance, new TempWorkspacePaths()),
            registry, engine, new MockIndicatorPreferencesService(), limits);
        return (series, store);
    }

    private static int PineOn(IWorkspaceStore store) =>
        store.State.ActiveSeries.Count(s => s.Config.IndicatorCode.StartsWith("PINE_", StringComparison.Ordinal));

    [Fact]
    public void Pine_scripts_on_every_tab_count_and_the_next_is_refused()
    {
        var (series, store) = Charts(new PineAccountLimits(maxRunning: 3));
        series.RegisterSeriesFromMetadata(Meta("PINE_A"));
        series.RegisterSeriesFromMetadata(Meta("PINE_A")); // the same script twice is two runs
        store.Dispatch(new AddTabAction());
        series.RegisterSeriesFromMetadata(Meta("PINE_B"));

        var refused = Assert.Throws<PineLimitException>(() => series.RegisterSeriesFromMetadata(Meta("PINE_C")));
        Assert.Equal("You have 3 Pine scripts on your charts, the most the website runs at once. Remove one from a chart to add another.", refused.Message);
        Assert.Equal(1, PineOn(store));

        // Built-in indicators are not Pine scripts.
        series.RegisterSeriesFromMetadata(Meta("EMA"));

        // Removing one makes room.
        store.Dispatch(new RemoveSeriesAction(store.State.ActiveSeries.First(s => s.Config.IndicatorCode == "PINE_B").Id));
        series.RegisterSeriesFromMetadata(Meta("PINE_C"));
        Assert.Equal(1, PineOn(store));
    }

    [Fact]
    public void On_the_desktop_any_number_of_Pine_scripts_go_on_the_charts()
    {
        var (series, store) = Charts(null);
        for (int i = 0; i < 8; i++) series.RegisterSeriesFromMetadata(Meta("PINE_" + i));
        Assert.Equal(8, PineOn(store));
    }

    [Theory]
    [InlineData(4, null)]
    [InlineData(5, "You have 5 Pine scripts on your charts, the most the website runs at once. Remove one from a chart to add another.")]
    public void Up_to_the_most_on_the_charts_is_fine(int running, string? expected) =>
        Assert.Equal(expected, new PineAccountLimits().RefuseRunning(running));
}
