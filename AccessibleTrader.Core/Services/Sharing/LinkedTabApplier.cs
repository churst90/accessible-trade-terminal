using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.GoBar;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;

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

        public LinkedTabApplier(IWorkspaceStore store, IWorkspaceInitializer initializer,
            IMarketOrchestrator orchestrator, IIndicatorEngine engine, IEventBus bus)
        {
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
                if (otherChart)
                {
                    MarketType? market = Enum.TryParse<MarketType>(MarketKey.Category(form.Market), ignoreCase: true, out var m)
                        ? m : null;
                    string? subType = MarketKey.SubType(form.Market);
                    var loaded = await _orchestrator.LoadOnActiveTabAsync(
                        form.Provider, form.Symbol, form.Timeframe, market,
                        string.IsNullOrEmpty(subType) ? null : subType).ConfigureAwait(false);
                    if (loaded.Kind != GoBarLoadOutcomeKind.Loaded)
                        return new(false, Array.Empty<string>(),
                            $"Could not open {form.Symbol} on {form.Provider} here.");
                }

                foreach (var seriesId in _initializer.ApplyLinkedForm(form))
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
