using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.GoBar;
using NSubstitute;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Core.Services.Sharing.Feed;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sharing.Contracts;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.Sharing
{
    /// <summary>
    /// A desktop share's form through the real tab applier: the chart takes its owner's series as values
    /// from the feed store (nothing is worked out again), never lists them as indicators a person could
    /// add, and never sends them onward as a chart of the viewer's own.
    /// </summary>
    public sealed class SharedFeedApplierTests
    {
        private const string Id = "q3Vb7kP0xYw2LmN8rT5sAa1c";

        [Fact]
        public async Task A_desktop_chart_is_drawn_from_the_store_and_its_series_never_cross_outward_or_into_the_lists()
        {
            var bus = new EventBus();
            var store = new WorkspaceStore(bus, new ViewportRangeCalculator(), new ViewportNavigationService(), new VolumeStateService());
            var styling = new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService());
            var prefs = new MockIndicatorPreferencesService();
            var factory = new IndicatorModelFactory(styling, prefs);
            var library = new WorkspaceLibraryService(NullLogger<WorkspaceLibraryService>.Instance, new TempWorkspacePaths());
            var registry = new CustomIndicatorRegistry();
            var feed = new SharedFeedStore();
            var providers = new List<IIndicatorProvider>
            {
                new CoreIndicatorProvider(), new SkenderTrendProvider(), new SkenderBoundedOscillatorProvider(),
                new SharedFeedSeriesProvider(feed),
            };
            var indicators = new IndicatorService(providers, NullLogger<IndicatorService>.Instance);
            var engine = new IndicatorEngine(indicators, registry, providers);
            var series = new SeriesManagementService(store, bus, factory, styling, library, registry, engine, prefs);
            var init = new WorkspaceInitializer(series, store, indicators, undo: new ChartUndoStack());
            var orch = NSubstitute.Substitute.For<IMarketOrchestrator>();
            orch.LoadOnActiveTabAsync(default, default, default, default, default).ReturnsForAnyArgs(ci =>
            {
                store.Dispatch(new SetIdentityAction(new ChartIdentity("Crypto", (string)ci[0]!, (string)ci[1]!, (string)ci[2]!)));
                return Task.FromResult(new GoBarLoadOutcome(GoBarLoadOutcomeKind.Loaded));
            });
            var applier = new LinkedTabApplier(store, init, orch, engine, bus, feed);

            var doc = ShareDocumentTests.Good(4);
            doc.Series!.Add(new ShareSeries
            {
                Id = "custom-1", Name = "My score", Kind = "custom", Pane = 1,
                Outputs = [new ShareOutput { Name = "Score", Style = "line", Values = [1.5, null, 3.25, 4] }],
            });
            feed.Set(Id, doc);
            var alias = feed.Grant(Id, SharedFeedStore.DisplayOf(doc));
            var form = SharedFeedForm.Build(SharedFeedStore.DisplayOf(doc), doc);
            SharedFeedForm.Retarget(form, alias);

            var outcome = await applier.ApplyAsync(LinkedTabForm.Write(form));

            Assert.True(outcome.Applied, outcome.Problem);
            var ids = store.State.ActiveSeries.Select(s => s.Id).ToList();
            Assert.Contains("custom-1", ids);                  // the owner's custom series is on the chart

            // Nothing of the feed crosses outward, and none is offered to add.
            Assert.DoesNotContain("custom-1", applier.FrontForm().Series.Select(s => s.Id));
            Assert.Contains(indicators.GetAvailableIndicators(), i => SharedFeedSeriesProvider.IsFeedCode(i.Code));   // it does exist as an indicator
            Assert.DoesNotContain(IndicatorCatalog.Available(indicators, new DemoPolicy(HostMode.Full)), i => SharedFeedSeriesProvider.IsFeedCode(i.Code));
            Assert.True(engine.IsBuiltIn(SharedFeedSeriesProvider.CodeFor(alias, "custom-1")) == false);
        }
    }
}
