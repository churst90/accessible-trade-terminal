using System.Reactive.Linq;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Sharing
{
    /// <summary>
    /// The tabs as a page's sharing and remote assistance see them: the front tab's form and link,
    /// opening and finding linked tabs, and applying a form that came from someone else. One seam,
    /// so the page's attachment can be tested with two fake pages talking through the real hubs.
    /// </summary>
    public interface ILinkedTabSurface
    {
        /// <summary>The front tab's link, or null for an ordinary tab.</summary>
        TabLink? FrontLink { get; }
        /// <summary>The front tab's name ("BTCUSDT 1h on kraken").</summary>
        string FrontLabel { get; }
        /// <summary>The front tab as the text that crosses.</summary>
        string CaptureFront();
        /// <summary>Series of the front tab that would not cross.</summary>
        IReadOnlyList<string> LeftOut();
        /// <summary>Marks the front tab (null clears it).</summary>
        void SetFrontLink(TabLink? link);
        /// <summary>Opens a new empty tab in front.</summary>
        void OpenTab();
        /// <summary>Brings the tab with this link key to the front. False when there is none.</summary>
        bool Front(string key);
        /// <summary>Brings the tab <paramref name="delta"/> along to the front, wrapping around.</summary>
        void Step(int delta);
        /// <summary>Brings the tab at <paramref name="index"/> to the front.</summary>
        void FrontAt(int index);
        /// <summary>The front tab's position.</summary>
        int FrontIndex { get; }
        /// <summary>Clears the link of every tab with this key (the share or session ended).</summary>
        void Unlink(string key);
        /// <summary>Closes the tab with this link key (a helper's remote tab when the session ends).</summary>
        void Close(string key);
        /// <summary>Closes the tab with this link key even when it is the last: an empty tab takes its
        /// place, so nothing of it stays on screen (a shared chart taken down).</summary>
        void Remove(string key);
        /// <summary>True when a tab carries this link key.</summary>
        bool Has(string key);
        /// <summary>The positions of tabs (front or behind) that carry no link but draw a chart from the
        /// "Shared chart" feed: copies of a desktop share that a saved session brought back.</summary>
        IReadOnlyList<int> KeptSharedFeedTabs() => Array.Empty<int>();
        /// <summary>Closes the tab at this position; the last tab is replaced by an empty one.</summary>
        void CloseAt(int index) { }
        /// <summary>The share ids this page's own shared tabs send to, front and behind.</summary>
        IReadOnlyList<string> OwnedKeys();
        /// <summary>Every tab's name in order, as a helper is shown them: "ETHUSDT 4h", "New Tab",
        /// ", shared" or ", read only" after a linked one, never whose chart a followed tab is.</summary>
        IReadOnlyList<string> Names();
        /// <summary>True when the front tab has no chart and no link: a shared chart opens in it
        /// rather than beside it.</summary>
        bool FrontIsBlank { get; }
        /// <summary>Applies someone else's form to the front tab.</summary>
        Task<LinkedApplyOutcome> ApplyAsync(string json);
        /// <summary>True while a form from someone else is being applied.</summary>
        bool IsApplying { get; }
        /// <summary>Fires after the tabs change, at most every <paramref name="quiet"/>.</summary>
        IObservable<object?> Changes(TimeSpan quiet);
    }

    /// <summary>The real tabs: the page's <see cref="IWorkspaceStore"/> and <see cref="LinkedTabApplier"/>.</summary>
    public sealed class WorkspaceLinkedTabSurface : ILinkedTabSurface
    {
        private readonly IWorkspaceStore _store;
        private readonly LinkedTabApplier _applier;

        public WorkspaceLinkedTabSurface(IWorkspaceStore store, LinkedTabApplier applier)
        {
            _store = store;
            _applier = applier;
        }

        public TabLink? FrontLink => _store.State.ActiveTabLink;
        public string FrontLabel => TabLabel.For(_store.State.Identity);
        public string CaptureFront() => _applier.CaptureFront();
        public IReadOnlyList<string> LeftOut() => _applier.LeftOut();
        public void SetFrontLink(TabLink? link) => _store.Dispatch(new SetTabLinkAction(link));
        public void OpenTab() => _store.Dispatch(new OpenLinkedTabAction());
        public int FrontIndex => _store.State.ActiveTabIndex;
        public bool IsApplying => _applier.IsApplying;
        public Task<LinkedApplyOutcome> ApplyAsync(string json) => _applier.ApplyAsync(json);

        public bool Front(string key)
        {
            var state = _store.State;
            if (state.ActiveTabLink?.Key == key) return true;
            var tab = state.TabSnapshots?.FirstOrDefault(t => t.Link?.Key == key);
            if (tab == null) return false;
            _store.Dispatch(new SwitchTabAction(tab.TabIndex));
            return true;
        }

        public void Step(int delta)
        {
            int count = _store.State.TabCount;
            if (count < 2) return;
            _store.Dispatch(new SwitchTabAction(((_store.State.ActiveTabIndex + delta) % count + count) % count));
        }

        public void FrontAt(int index)
        {
            if (index >= 0 && index < _store.State.TabCount) _store.Dispatch(new SwitchTabAction(index));
        }

        public void Unlink(string key) => _store.Dispatch(new ClearTabLinksAction(key));

        public void Close(string key)
        {
            var state = _store.State;
            int? index = state.ActiveTabLink?.Key == key ? state.ActiveTabIndex
                : state.TabSnapshots?.FirstOrDefault(t => t.Link?.Key == key)?.TabIndex;
            if (index is not { } i) return;
            // The last tab cannot close; it stays as an ordinary tab instead.
            if (state.TabCount > 1) _store.Dispatch(new CloseTabAction(i));
            _store.Dispatch(new ClearTabLinksAction(key));
        }

        public void Remove(string key)
        {
            if (!Has(key)) return;
            if (_store.State.TabCount <= 1) _store.Dispatch(new OpenLinkedTabAction());
            Close(key);
        }

        public IReadOnlyList<int> KeptSharedFeedTabs()
        {
            var state = _store.State;
            var found = new List<int>();
            if (state.ActiveTabLink == null && DemoPolicy.IsSharedFeed(state.Identity.Provider)) found.Add(state.ActiveTabIndex);
            foreach (var t in state.TabSnapshots ?? System.Collections.Immutable.ImmutableList<TabSnapshot>.Empty)
                if (t.Link == null && DemoPolicy.IsSharedFeed(t.Identity.Provider) && !found.Contains(t.TabIndex)) found.Add(t.TabIndex);
            return found;
        }

        public void CloseAt(int index)
        {
            var state = _store.State;
            if (index < 0 || index >= state.TabCount) return;
            if (state.TabCount <= 1) _store.Dispatch(new OpenLinkedTabAction());
            _store.Dispatch(new CloseTabAction(index));
        }

        public bool Has(string key)
        {
            var state = _store.State;
            return state.ActiveTabLink?.Key == key || (state.TabSnapshots?.Any(t => t.Link?.Key == key) ?? false);
        }

        public IReadOnlyList<string> OwnedKeys()
        {
            var state = _store.State;
            var links = (state.TabSnapshots?.Select(t => t.Link) ?? Enumerable.Empty<TabLink?>()).Append(state.ActiveTabLink);
            return links.Where(l => l is { Role: TabLinkRole.SharedOwner }).Select(l => l!.Key).Distinct().ToList();
        }

        public IReadOnlyList<string> Names()
        {
            var state = _store.State;
            var behind = (state.TabSnapshots ?? System.Collections.Immutable.ImmutableList<TabSnapshot>.Empty)
                .GroupBy(t => t.TabIndex).ToDictionary(g => g.Key, g => g.First());
            var names = new List<string>(state.TabCount);
            for (int i = 0; i < state.TabCount; i++)
            {
                if (i == state.ActiveTabIndex) names.Add(Name(state.Identity, state.ActiveTabLink));
                else names.Add(behind.TryGetValue(i, out var tab) ? Name(tab.Identity, tab.Link) : "New Tab");
            }
            return names;
        }

        private static string Name(ChartIdentity identity, TabLink? link)
        {
            string name = string.IsNullOrEmpty(identity.Symbol) ? "New Tab" : $"{Workspace.TabLabel.SymbolShown(identity)} {identity.Timeframe}";
            return link?.Role switch
            {
                TabLinkRole.SharedOwner => name + ", shared",
                TabLinkRole.SharedViewer => name + ", read only",
                _ => name,
            };
        }

        public bool FrontIsBlank =>
            _store.State.ActiveTabLink == null && string.IsNullOrEmpty(_store.State.Identity.Symbol);

        public IObservable<object?> Changes(TimeSpan quiet) =>
            _store.StateStream.Skip(1).Sample(quiet).Select(_ => (object?)null);
    }
}
