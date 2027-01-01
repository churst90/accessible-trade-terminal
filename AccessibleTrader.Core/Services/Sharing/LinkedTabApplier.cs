using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.GoBar;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Core.Services.Sharing
{
    /// <summary>What applying someone else's form did: the changes as phrases, or why nothing was applied.</summary>
    public sealed record LinkedApplyOutcome(bool Applied, IReadOnlyList<string> Differences, string? Problem = null);

    /// <summary>
    /// <b>One browser session's end of a linked tab: what it sends, and how it takes what arrives.</b>
    ///
    /// <para><see cref="CaptureFront"/> is the tab in front as the text that crosses
    /// (<see cref="LinkedTabForm"/>). <see cref="ApplyAsync"/> reads a form that came from someone
    /// else, opens its chart if it is a different one (the same load the Go bar uses, so the website
    /// still refuses a provider it does not offer), applies the rest through
    /// <see cref="IWorkspaceInitializer.ApplyLinkedForm"/>, and says what actually changed.</para>
    ///
    /// <para><see cref="IsApplying"/> is the linked-apply scope: while it is true, the sending side
    /// must not send the tab back. The sender also compares what it captures with the last text it
    /// sent or applied, so a change is never bounced between two people.</para>
    /// </summary>
    public sealed class LinkedTabApplier
    {
        private readonly IWorkspaceStore _store;
        private readonly IWorkspaceInitializer _initializer;
        private readonly IMarketOrchestrator _orchestrator;
        private readonly IIndicatorEngine _engine;
        private readonly IEventBus _bus;
        private readonly Feed.ISharedFeedStore? _feed;
        // The version of each followed desktop share this applier last drew, so a chart is loaded
        // again when the owner's bars changed and left alone when nothing did.
        private readonly Dictionary<string, long> _drawn = new(StringComparer.Ordinal);

        public LinkedTabApplier(IWorkspaceStore store, IWorkspaceInitializer initializer,
            IMarketOrchestrator orchestrator, IIndicatorEngine engine, IEventBus bus,
            Feed.ISharedFeedStore? feed = null)
        {
            _feed = feed;
            _store = store;
            _initializer = initializer;
            _orchestrator = orchestrator;
            _engine = engine;
            _bus = bus;
        }

        /// <summary>True while someone else's form is being applied.</summary>
        public bool IsApplying { get; private set; }

        /// <summary>The tab in front as the text that crosses.</summary>
        public string CaptureFront() => LinkedTabForm.Capture(_store.State, _engine.IsBuiltIn);

        /// <summary>The tab in front's form, only the series that cross, as a copy of its own.</summary>
        public TabConfiguration FrontForm() => LinkedTabForm.Snapshot(_store.State, _engine.IsBuiltIn);

        /// <summary>The names of the front tab's series that would not cross (scripts, the person's own data).</summary>
        public IReadOnlyList<string> LeftOut()
        {
            LinkedTabForm.KeepCrossing(WorkspaceLibraryService.CreateTabConfig(_store.State), _engine.IsBuiltIn, out var leftOut);
            return leftOut;
        }

        public async Task<LinkedApplyOutcome> ApplyAsync(string json)
        {
            if (!LinkedTabForm.TryRead(json, out var form, out var why))
                return new(false, Array.Empty<string>(), why);
            // A desktop share's series are its owner's values, held in the feed store; they are not
            // built from an indicator here, so they do not go through the list below.
            var feedSeries = new List<SeriesConfig>();
            long feedVersion = -1;
            ShareDocument? entryDoc = null;
            if (Core.Services.DemoPolicy.IsSharedFeed(form.Provider))
            {
                if (_feed == null || !_feed.TryGet(form.Symbol, out var entry))
                    return new(false, Array.Empty<string>(), "That shared chart is not available here.");
                feedVersion = entry.Version;
                entryDoc = entry.Document;
                string mine = Feed.SharedFeedSeriesProvider.Prefix + form.Symbol + "~";
                feedSeries = (form.Series ?? new())
                    .Where(x => x.IndicatorCode.StartsWith(mine, StringComparison.Ordinal)).ToList();
                form.Series = (form.Series ?? new()).Where(x => !feedSeries.Contains(x)).ToList();
            }
            // This side's own list decides what it will build, whatever the sender's said.
            form = LinkedTabForm.KeepCrossing(form, _engine.IsBuiltIn, out _);

            var before = FrontForm();
            IsApplying = true;
            // The store refuses edits on a read-only tab; the owner's chart arriving is no edit.
            using var scope = _store.BeginLinkedApply();
            try
            {
                var id = _store.State.Identity;
                bool otherChart = !string.Equals(id.Provider, form.Provider, StringComparison.OrdinalIgnoreCase)
                                  || !string.Equals(id.Symbol, form.Symbol, StringComparison.OrdinalIgnoreCase)
                                  || !string.Equals(id.Timeframe, form.Timeframe, StringComparison.Ordinal);
                // A chart is loaded again ONLY when it is another chart (provider, symbol or
                // timeframe) or there is nothing on it yet. The owner's bars changing is not that:
                // the new bars replace the old in place, so the cursor, the view and the chart's
                // readiness stay as they are and nothing is said.
                bool reload = otherChart
                    || (feedVersion >= 0 && _store.State.Data.Count == 0);
                bool replaceBars = !reload && feedVersion >= 0 && entryDoc != null
                    && (!_drawn.TryGetValue(form.Symbol, out var was) || was != feedVersion);
                if (reload)
                {
                    MarketType? market = Enum.TryParse<MarketType>(MarketKey.Category(form.Market), ignoreCase: true, out var m)
                        ? m : null;
                    string? subType = MarketKey.SubType(form.Market);
                    var loaded = await _orchestrator.LoadOnActiveTabAsync(
                        form.Provider, form.Symbol, form.Timeframe, market,
                        string.IsNullOrEmpty(subType) ? null : subType).ConfigureAwait(false);
                    if (loaded.Kind != GoBarLoadOutcomeKind.Loaded)
                        return new(false, Array.Empty<string>(),
                            $"Could not open {Workspace.TabLabel.SymbolOnProvider(new ChartIdentity { Provider = form.Provider, Symbol = form.Symbol })} here.");
                }

                if (replaceBars)
                {
                    var bars = Feed.SharedFeedProvider.BarsOf(entryDoc!);
                    if (bars.Count > 0)
                        _store.Dispatch(new UpdateDataAction(new TimeSeriesBuffer<Ohlcv>(bars), IsInitialLoad: false));
                }

                if (feedVersion >= 0)
                {
                    // The chart's own series (candles, volume, price) as the load left them, then the
                    // owner's series after them.
                    var core = WorkspaceLibraryService.CreateTabConfig(_store.State).Series
                        .Where(x => SeriesManagementService.IsCoreCode(x.IndicatorCode)
                                    || x.Id is CoreSeriesIds.VolumeProfile or CoreSeriesIds.MarketProfile).ToList();
                    form.Series = core.Concat(form.Series ?? new()).Concat(feedSeries).ToList();
                    _drawn[form.Symbol] = feedVersion;
                }

                var fresh = _initializer.ApplyLinkedForm(form).ToList();
                // A series that is the same as before keeps its old numbers unless told otherwise;
                // the owner's numbers may have changed under the same name.
                if (feedVersion >= 0)
                    foreach (var f in feedSeries) if (!fresh.Contains(f.Id)) fresh.Add(f.Id);
                foreach (var seriesId in fresh)
                    _bus.Publish(new IndicatorUpdatedEvent(seriesId));
            }
            finally
            {
                IsApplying = false;
            }

            return new(true, LinkedTabForm.Differences(before, FrontForm()));
        }
    }
}
