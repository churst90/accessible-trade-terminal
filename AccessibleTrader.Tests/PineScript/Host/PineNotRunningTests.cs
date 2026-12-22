using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

// D7: a series whose script is not loaded stays on the chart and says "not running". Before
// phase 7 it computed nothing and said nothing: a restored layout looked like a quiet script.
public class PineNotRunningTests
{
    private const string Script = """
        //@version=6
        indicator("Gone script")
        plot(close, "c")
        """;

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    private sealed class Rig
    {
        public readonly RuntimeIndicatorRegistry Registry = new();
        public readonly PineScriptLibrary Library;
        public readonly IndicatorOrchestrator Orchestrator;
        public readonly MockWorkspaceStore Store = new();
        public readonly ChartSeries Series;
        public readonly PineScriptEntry Entry;
        public readonly Ohlcv[] Bars;

        public Rig(bool withLibrary = true)
        {
            Library = new PineScriptLibrary(new PineScriptStore(new Paths(TestTemp.NewDir("att-pine-notrun-"))), Registry);
            Entry = Library.Add(Script).Entry!;
            var none = new List<IIndicatorProvider>();
            var engine = new IndicatorEngine(
                new IndicatorService(none, NullLogger<IndicatorService>.Instance, runtimeIndicators: Registry),
                new CustomIndicatorRegistry(), none, Registry);
            Store.EmitState(WorkspaceState.Initial with { Identity = new ChartIdentity("Spot", "MEXC", "BTC_USDT", "1h") });
            Orchestrator = new IndicatorOrchestrator(engine, new IndicatorStateMapper(),
                Substitute.For<IDrawingService>(), Substitute.For<IProfileService>(), Substitute.For<IHeatmapService>(),
                Store, new MockNotificationHub(), NullLogger<IndicatorOrchestrator>.Instance,
                pineLibrary: withLibrary ? Library : null);
            var factory = new IndicatorModelFactory(
                new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()),
                new MockIndicatorPreferencesService());
            var meta = Entry.Provider!.GetIndicators().Single();
            Series = factory.CreateSeriesFromMetadata(meta, meta.Name, "Pane_X",
                SeriesManagementService.DefaultParameterList(meta), componentOverrides: null);
            var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            Bars = Enumerable.Range(0, 5)
                .Select(i => new Ohlcv(start.AddHours(i), 100 + i, 103 + i, 98 + i, 101 + i, 10)).ToArray();
        }

        public async Task<SeriesDataBuffer> Recalculate()
        {
            await Orchestrator.RecalculateAllAsync(Bars, new[] { Series }, CancellationToken.None);
            var update = Store.DispatchedActions.OfType<UpdateSeriesDataAction>().Last(a => a.SeriesId == Series.Id);
            return update.Data;
        }
    }

    [Fact]
    public async Task A_deleted_scripts_series_is_marked_not_running_with_the_reason()
    {
        var rig = new Rig();
        rig.Library.Delete(rig.Entry.Id);
        var buffer = await rig.Recalculate();
        Assert.True(buffer.ScriptNotRunning);
        Assert.True(buffer.ScriptStopped);
        Assert.Equal("the script is not in your imported scripts", buffer.ScriptStopReason);
    }

    [Fact]
    public async Task Without_the_library_it_is_still_marked_not_running()
    {
        var rig = new Rig(withLibrary: false);
        rig.Registry.Unregister(rig.Entry.Code);
        var buffer = await rig.Recalculate();
        Assert.True(buffer.ScriptNotRunning);
        Assert.Equal("the script is not loaded", buffer.ScriptStopReason);
    }

    [Fact]
    public async Task A_running_script_is_not_marked_and_values_are_there()
    {
        var rig = new Rig();
        var buffer = await rig.Recalculate();
        Assert.False(buffer.ScriptNotRunning);
        Assert.False(buffer.ScriptStopped);
        Assert.Contains(buffer.ComponentData.Values, v => v.Any(x => !double.IsNaN(x)));
    }

    [Fact]
    public async Task A_tick_after_the_script_is_back_clears_the_mark()
    {
        var rig = new Rig();
        rig.Registry.Unregister(rig.Entry.Code);
        var marked = await rig.Recalculate();
        Assert.True(marked.ScriptNotRunning);
        rig.Series.Data.ScriptNotRunning = marked.ScriptNotRunning;
        rig.Series.Data.ScriptStopped = marked.ScriptStopped;
        rig.Series.Data.ScriptStopReason = marked.ScriptStopReason;
        rig.Series.Data.ScriptStopBarIndex = marked.ScriptStopBarIndex;
        rig.Series.Data.ComponentData = marked.ComponentData;
        rig.Series.Data.FirstBarDate = marked.FirstBarDate;
        int before = rig.Store.DispatchedActions.Count;

        rig.Registry.Register(rig.Entry.Provider!);
        await rig.Orchestrator.RecalculateLastAsync(rig.Bars, new[] { rig.Series }, CancellationToken.None);
        Assert.True(rig.Store.DispatchedActions.Count > before, "the tick wrote nothing");
        var after = rig.Store.DispatchedActions.OfType<UpdateSeriesDataAction>().Last(a => a.SeriesId == rig.Series.Id).Data;
        Assert.False(after.ScriptNotRunning);
        Assert.False(after.ScriptStopped);
    }

    [Fact]
    public void The_series_name_and_every_bar_say_not_running()
    {
        var comp = new ComponentConfig { Name = "p0", DisplayName = "Wave", DisplayType = ComponentDisplayType.Line, IsVisible = true };
        var cfg = new SeriesConfig { Id = "s", Name = "Wave Script", IndicatorCode = "PINE_ABCD1234" };
        cfg.Components.Add(comp);
        var buffer = new SeriesDataBuffer
        {
            SeriesId = "s", ScriptStopped = true, ScriptNotRunning = true,
            ScriptStopReason = "the script is not in your imported scripts", ScriptStopBarIndex = 0,
        };
        buffer.ComponentData["p0"] = new[] { double.NaN, double.NaN, double.NaN };
        var series = new ChartSeries(cfg, buffer);
        Assert.Equal("Wave Script, not running", NavigationFeedbackManager.SeriesNameForSpeech(series));
        Assert.True(buffer.Clone().ScriptNotRunning);

        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var bars = Enumerable.Range(0, 3).Select(i => new Ohlcv(start.AddHours(i), 1, 2, 0.5, 1.5, 1)).ToList();
        var state = WorkspaceState.Initial with
        {
            Data = new TimeSeriesBuffer<Ohlcv>(bars),
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = "s",
            LastInteractionContext = InteractionContext.Component,
            FocusedComponentIndex = 0,
            SpeakTimestamps = false,
            TimestampReadLocation = "None",
            ReadColumnHeaders = false,
            SpeechOrder = "ValueOnly",
        };
        var formatter = new SpeechFormatter();
        for (int i = 0; i < 3; i++)
        {
            string said = formatter.FormatPointFeedback(state with { CurrentDataIndex = i }, false, true, series, bars[i], "");
            Assert.Contains("Wave: not running.", said);
            Assert.DoesNotContain("stopped here", said);
        }
    }
}
