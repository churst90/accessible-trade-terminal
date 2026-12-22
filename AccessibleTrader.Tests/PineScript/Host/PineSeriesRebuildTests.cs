using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 7: an edited script's series on the chart follow its new plots and levels, keeping what
// the user set; a deleted one stays as it was (the recalculation marks it not running).
public class PineSeriesRebuildTests
{
    private const string TwoPlots = """
        //@version=6
        indicator("Rebuild me")
        len = input.int(14, "Length")
        plot(ta.sma(close, len), "fast")
        plot(ta.sma(close, len * 2), "slow")
        hline(50, "Mid")
        """;

    private const string OnePlot = """
        //@version=6
        indicator("Rebuild me")
        len = input.int(14, "Length")
        plot(ta.sma(close, len), "fast")
        """;

    private const string ThreePlots = """
        //@version=6
        indicator("Rebuild me")
        len = input.int(14, "Length")
        plot(ta.sma(close, len), "fast")
        plot(ta.sma(close, len * 2), "slow")
        plot(close, "price")
        hline(50, "Mid")
        """;

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private sealed class Rig
    {
        public readonly SpyEventBus Bus = new();
        public readonly RuntimeIndicatorRegistry Registry = new();
        public readonly PineScriptLibrary Library;
        public readonly WorkspaceStore Store;
        public readonly SeriesManagementService Series;
        public readonly PineScriptEntry Entry;
        public readonly IndicatorModelFactory Factory;
        public readonly IndicatorEngine Engine;
        public readonly MockIndicatorPreferencesService Prefs = new();

        public Rig(string source = TwoPlots)
        {
            Library = new PineScriptLibrary(new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-rebuild-"))), Registry);
            Entry = Library.Add(source).Entry!;
            Store = new WorkspaceStore(Bus, new MockViewportRangeCalculator(),
                new MockViewportNavigationService(), new MockVolumeStateService());
            var prefs = Prefs;
            var styling = new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService());
            var none = new List<IIndicatorProvider>();
            var custom = new CustomIndicatorRegistry();
            var engine = Engine = new IndicatorEngine(
                new IndicatorService(none, NullLogger<IndicatorService>.Instance, runtimeIndicators: Registry),
                custom, none, Registry);
            Factory = new IndicatorModelFactory(styling, prefs);
            Series = new SeriesManagementService(Store, Bus, Factory, styling,
                new WorkspaceLibraryService(NullLogger<WorkspaceLibraryService>.Instance, new TempWorkspacePaths()),
                custom, engine, prefs);
            Series.RegisterSeriesFromMetadata(Entry.Provider!.GetIndicators().Single());
        }

        public ChartSeries Pine => Store.State.ActiveSeries.Single(s => s.IndicatorCode == Entry.Code);
        public string[] Parts => Pine.Components.Select(c => c.DisplayName).ToArray();
        public int Recalcs => Bus.Log.OfType<IndicatorUpdatedEvent>().Count();

        public int Edit(string source)
        {
            Assert.True(Library.UpdateSource(Entry.Id, source).Ok);
            return Series.RebuildSeriesOf(Entry.Code);
        }
    }

    [Fact]
    public void An_edit_that_adds_a_plot_adds_the_part_and_keeps_the_series()
    {
        var rig = new Rig();
        string id = rig.Pine.Id;
        Assert.Equal(new[] { "fast", "slow" }, rig.Parts);
        int before = rig.Recalcs;

        Assert.Equal(1, rig.Edit(ThreePlots));

        Assert.Equal(id, rig.Pine.Id);
        Assert.Equal(new[] { "fast", "slow", "price" }, rig.Parts);
        Assert.Equal(before + 1, rig.Recalcs);
    }

    [Fact]
    public void An_edit_keeps_what_the_user_set_on_a_plot_that_is_still_there()
    {
        var rig = new Rig();
        var s = rig.Pine;
        s.Config.IsAutoNarrated = true;
        s.Components.Single(c => c.DisplayName == "fast").IsMuted = true;
        string input = rig.Entry.Provider!.GetIndicators().Single().Parameters.Single().Name;
        s.Config.Parameters[input] = 30;

        rig.Edit(ThreePlots);

        var after = rig.Pine;
        Assert.True(after.Config.IsAutoNarrated);
        Assert.True(after.Components.Single(c => c.DisplayName == "fast").IsMuted);
        Assert.False(after.Components.Single(c => c.DisplayName == "price").IsMuted);
        Assert.Equal(30, after.Config.Parameters[input]);
    }

    [Fact]
    public void A_plot_inserted_before_another_does_not_take_its_settings()
    {
        // Parts are keyed by position: "slow" is p1 before the edit and p2 after it.
        var rig = new Rig();
        rig.Pine.Components.Single(c => c.DisplayName == "slow").IsMuted = true;

        rig.Edit(TwoPlots.Replace("plot(ta.sma(close, len * 2), \"slow\")",
            "plot(close, \"price\")\nplot(ta.sma(close, len * 2), \"slow\")"));

        Assert.Equal(new[] { "fast", "price", "slow" }, rig.Parts);
        Assert.False(rig.Pine.Components.Single(c => c.DisplayName == "price").IsMuted);
        Assert.True(rig.Pine.Components.Single(c => c.DisplayName == "slow").IsMuted);
    }

    [Fact]
    public void A_renamed_plot_is_a_new_plot()
    {
        var rig = new Rig();
        rig.Pine.Components.Single(c => c.DisplayName == "slow").IsMuted = true;

        rig.Edit(TwoPlots.Replace("\"slow\"", "\"slower\""));

        Assert.Equal(new[] { "fast", "slower" }, rig.Parts);
        Assert.False(rig.Pine.Components.Single(c => c.DisplayName == "slower").IsMuted);
    }

    [Fact]
    public void A_tab_saved_before_the_edit_restores_onto_the_right_plots()
    {
        // Another tab, or a restart before the workspace was written, still has the old keys.
        var rig = new Rig();
        var saved = rig.Pine.Config.Clone();
        saved.Components.Single(c => c.DisplayName == "slow").IsMuted = true;
        Assert.True(rig.Library.UpdateSource(rig.Entry.Id,
            TwoPlots.Replace("plot(ta.sma(close, len * 2), \"slow\")",
                "plot(close, \"price\")\nplot(ta.sma(close, len * 2), \"slow\")")).Ok);
        var meta = rig.Library.Find(rig.Entry.Id)!.Provider!.GetIndicators().Single();

        var restored = SeriesManagementService.MaterializeSaved(saved, meta, rig.Factory,
            Array.Empty<IReadOnlyDictionary<string, object>>(), rig.Engine, rig.Prefs);

        Assert.True(restored.Components.Single(c => c.DisplayName == "slow").IsMuted);
        Assert.False(restored.Components.Single(c => c.DisplayName == "price").IsMuted);
        Assert.Equal("p1", saved.Components.Single(c => c.DisplayName == "slow").Name);
    }

    [Fact]
    public void An_edit_that_drops_a_plot_and_its_hline_drops_them_but_keeps_the_users_level()
    {
        var rig = new Rig();
        Assert.Contains(rig.Pine.Levels, l => l.Name == "Mid");
        rig.Pine.Levels.Add(new LevelConfig { Name = "Mine", Value = 42, IsUserDefined = true });

        rig.Edit(OnePlot);

        Assert.Equal(new[] { "fast" }, rig.Parts);
        Assert.DoesNotContain(rig.Pine.Levels, l => l.Name == "Mid");
        Assert.Contains(rig.Pine.Levels, l => l.Name == "Mine" && l.Value == 42);
    }

    [Fact]
    public void Two_copies_on_the_chart_are_both_rebuilt_and_keep_different_names()
    {
        var rig = new Rig();
        rig.Series.RegisterSeriesFromMetadata(rig.Entry.Provider!.GetIndicators().Single());
        string[] Names() => rig.Store.State.ActiveSeries.Where(s => s.IndicatorCode == rig.Entry.Code)
            .Select(s => s.FriendlyName).ToArray();
        Assert.Equal(2, Names().Distinct().Count());

        Assert.Equal(1, rig.Edit(ThreePlots));

        Assert.Equal(2, Names().Distinct().Count());
        Assert.All(rig.Store.State.ActiveSeries.Where(s => s.IndicatorCode == rig.Entry.Code),
            s => Assert.Equal(3, s.Components.Count));
    }

    [Fact]
    public void A_fill_names_the_plots_it_fills_after_an_edit_moves_them()
    {
        const string filled = """
            //@version=6
            indicator("Filled")
            a = plot(close + 1, "upper")
            b = plot(close - 1, "lower")
            fill(a, b)
            """;
        var rig = new Rig(filled);
        Assert.NotEmpty(rig.Pine.Config.CloudFills);

        rig.Edit(filled.Replace("a = plot(", "plot(close, \"mid\")\na = plot("));

        var keys = rig.Pine.Components.Select(c => c.Name).ToHashSet();
        var fill = Assert.Single(rig.Pine.Config.CloudFills);
        Assert.Equal("upper", rig.Pine.Components.Single(c => c.Name == fill.UpperComponentName).DisplayName);
        Assert.Equal("lower", rig.Pine.Components.Single(c => c.Name == fill.LowerComponentName).DisplayName);
    }

    private const string ThreeFilled = """
        //@version=6
        indicator("Three filled")
        a = plot(close + 1, "upper")
        b = plot(close, "middle")
        c = plot(close - 1, "lower")
        fill(a, b, title = "band")
        """;

    [Fact]
    public void An_edit_that_fills_other_plots_moves_the_fill_with_no_part_moving()
    {
        var rig = new Rig(ThreeFilled);
        rig.Edit(ThreeFilled.Replace("fill(a, b,", "fill(a, c,"));

        var fill = Assert.Single(rig.Pine.Config.CloudFills);
        Assert.Equal("lower", rig.Pine.Components.Single(c => c.Name == fill.LowerComponentName).DisplayName);
    }

    [Fact]
    public void A_tab_saved_before_an_edit_that_moved_the_plots_gets_the_new_fill()
    {
        var rig = new Rig(ThreeFilled);
        var saved = rig.Pine.Config.Clone();
        Assert.True(rig.Library.UpdateSource(rig.Entry.Id,
            ThreeFilled.Replace("a = plot(", "plot(open, \"first\")\na = plot(")).Ok);
        var meta = rig.Library.Find(rig.Entry.Id)!.Provider!.GetIndicators().Single();

        var restored = SeriesManagementService.MaterializeSaved(saved, meta, rig.Factory,
            Array.Empty<IReadOnlyDictionary<string, object>>(), rig.Engine, rig.Prefs);

        var fill = Assert.Single(restored.Config.CloudFills);
        Assert.Equal("upper", restored.Components.Single(c => c.Name == fill.UpperComponentName).DisplayName);
        Assert.Equal("middle", restored.Components.Single(c => c.Name == fill.LowerComponentName).DisplayName);
    }

    [Fact]
    public void A_chart_on_another_tab_is_rebuilt_and_counted()
    {
        var rig = new Rig();
        string id = rig.Pine.Id;
        rig.Store.Dispatch(new SelectSeriesAction(id));
        rig.Store.Dispatch(new SelectComponentAction(1));
        rig.Store.Dispatch(new AddTabAction());
        Assert.DoesNotContain(rig.Store.State.ActiveSeries, s => s.IndicatorCode == rig.Entry.Code);
        int recalcs = rig.Recalcs;

        Assert.Equal(1, rig.Edit(OnePlot.Replace("\"fast\")", "\"fast\")\nplot(close, \"price\")")));

        // Nothing on this tab to recalculate; the other tab calculates when it is opened.
        Assert.Equal(recalcs, rig.Recalcs);
        rig.Store.Dispatch(new SwitchTabAction(0));
        Assert.Equal(id, rig.Pine.Id);
        Assert.Equal(new[] { "fast", "price" }, rig.Parts);
        Assert.Equal(id, rig.Store.State.FocusedSeriesId);
        Assert.Equal(1, rig.Store.State.FocusedComponentIndex);

        rig.Store.Dispatch(new AddTabAction());
        rig.Edit(OnePlot);
        rig.Store.Dispatch(new SwitchTabAction(0));
        Assert.Equal(new[] { "fast" }, rig.Parts);
        Assert.Equal(0, rig.Store.State.FocusedComponentIndex);
    }

    [Fact]
    public void Two_charts_count_as_two()
    {
        var rig = new Rig();
        rig.Store.Dispatch(new AddTabAction());
        rig.Series.RegisterSeriesFromMetadata(rig.Entry.Provider!.GetIndicators().Single());
        Assert.Equal(2, rig.Edit(ThreePlots));
        Assert.Equal(new[] { "fast", "slow", "price" }, rig.Parts);
    }

    [Fact]
    public void Focus_on_a_part_that_is_gone_moves_to_one_that_is_there()
    {
        var rig = new Rig();
        rig.Store.Dispatch(new SelectSeriesAction(rig.Pine.Id));
        rig.Store.Dispatch(new SelectComponentAction(1));

        rig.Edit(OnePlot);

        Assert.Equal(rig.Pine.Id, rig.Store.State.FocusedSeriesId);
        Assert.Equal(0, rig.Store.State.FocusedComponentIndex);
    }

    [Fact]
    public void A_deleted_script_leaves_its_series_as_they_were_and_recalculates()
    {
        var rig = new Rig();
        var before = rig.Pine;
        int recalcs = rig.Recalcs;
        Assert.True(rig.Library.Delete(rig.Entry.Id));

        Assert.Equal(1, rig.Series.RebuildSeriesOf(rig.Entry.Code));

        Assert.Same(before, rig.Pine);
        Assert.Equal(new[] { "fast", "slow" }, rig.Parts);
        Assert.Equal(recalcs + 1, rig.Recalcs);
    }

    [Fact]
    public void Other_series_are_not_touched_and_no_series_means_nothing_happens()
    {
        var rig = new Rig();
        var other = rig.Library.Add(OnePlot.Replace("Rebuild me", "Other")).Entry!;
        rig.Series.RegisterSeriesFromMetadata(other.Provider!.GetIndicators().Single());
        var otherSeries = rig.Store.State.ActiveSeries.Single(s => s.IndicatorCode == other.Code);

        rig.Edit(ThreePlots);

        Assert.Same(otherSeries, rig.Store.State.ActiveSeries.Single(s => s.IndicatorCode == other.Code));
        int recalcs = rig.Recalcs;
        Assert.Equal(0, rig.Series.RebuildSeriesOf("PINE_NOT_ON_THE_CHART"));
        Assert.Equal(recalcs, rig.Recalcs);
    }
}
