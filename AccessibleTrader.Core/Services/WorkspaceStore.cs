using System.Collections.Immutable;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Workspace.Reducers;
using AccessibleTrader.Core.Services.Charts;
using DynamicData;

namespace AccessibleTrader.Core.Services
{
    public interface IWorkspaceStore
    {
        WorkspaceState State { get; }
        IObservable<WorkspaceState> StateStream { get; }
        void Dispatch(WorkspaceAction action);

        /// <summary>
        /// While the returned scope is open, the store lets chart changes through on a read-only
        /// shared tab: the owner's chart arriving is the one thing allowed to change it
        /// (<c>LinkedTabApplier.ApplyAsync</c>). A store that does not refuse anything has nothing
        /// to open.
        /// </summary>
        IDisposable BeginLinkedApply() => NoScope.Instance;

        IObservable<IChangeSet<Ohlcv, DateTime>> DataStream { get; }
        IObservable<IChangeSet<ChartSeries, string>> SeriesStream { get; }
    }

    internal sealed class NoScope : IDisposable
    {
        public static readonly NoScope Instance = new();
        public void Dispose() { }
    }

    public class WorkspaceStore : IWorkspaceStore, IDisposable
    {
        // Open linked-apply scopes (a count, not a flag: an apply can be waiting on a load while
        // another begins). Read under no lock; a stale read lets or refuses one change at the edge.
        private int _linkedApply;

        private sealed class LinkedApplyScope : IDisposable
        {
            private WorkspaceStore? _store;
            public LinkedApplyScope(WorkspaceStore store) => _store = store;
            public void Dispose()
            {
                // Once only, so a second Dispose cannot open someone else's scope.
                if (Interlocked.Exchange(ref _store, null) is { } store)
                    Interlocked.Decrement(ref store._linkedApply);
            }
        }

        public IDisposable BeginLinkedApply()
        {
            Interlocked.Increment(ref _linkedApply);
            return new LinkedApplyScope(this);
        }

        private readonly BehaviorSubject<WorkspaceState> _stateSubject = new(WorkspaceState.Initial);
        private readonly object _lock = new();
        private readonly IEventBus _eventBus;
        private readonly DeferredEventBus _deferredBus;
        private readonly IViewportRangeCalculator _rangeCalculator;
        private readonly IViewportNavigationService _navService;
        private readonly IVolumeStateService _volumeService;
        private volatile WorkspaceState _currentState = WorkspaceState.Initial;

        private readonly SourceCache<Ohlcv, DateTime> _dataSource = new(x => x.Date);
        private readonly SourceCache<ChartSeries, string> _seriesSource = new(x => x.Id);

        public WorkspaceState State => _currentState;
        public IObservable<WorkspaceState> StateStream => _stateSubject.AsObservable();

        public IObservable<IChangeSet<Ohlcv, DateTime>> DataStream => _dataSource.Connect();
        public IObservable<IChangeSet<ChartSeries, string>> SeriesStream => _seriesSource.Connect();

        private readonly VisitorSession? _visitor;

        public WorkspaceStore(
            IEventBus eventBus,
            IViewportRangeCalculator rangeCalculator,
            IViewportNavigationService navService,
            IVolumeStateService volumeService,
            VisitorSession? visitor = null)
        {
            _visitor = visitor;
            _eventBus = eventBus;
            _deferredBus = new DeferredEventBus(eventBus);
            _rangeCalculator = rangeCalculator;
            _navService = navService;
            _volumeService = volumeService;
            // Removed redundant Connect().Subscribe() calls that caused circular state updates.
            // Cache synchronization is now handled surgically within the Dispatch method.
        }

        /// <summary>
        /// The bus handed to reducers that publish from inside <c>Reduce</c>.
        ///
        /// <para><b>What went wrong.</b> <c>WorkspaceStore.Dispatch</c> carried the comment
        /// "EventBus.Publish is non-blocking so this is safe". It is not:
        /// <c>EventBus.Publish</c> is <c>GetSubject&lt;T&gt;().OnNext(eventData)</c> over a
        /// plain <c>Subject&lt;T&gt;</c>, fully synchronous on the caller's thread. Four
        /// <c>SeriesReducer</c> paths — <c>RestoreAll</c>, <c>ToggleMute</c>,
        /// <c>ToggleHide</c>, <c>ToggleNarration</c> — publish from inside <c>Reduce</c>,
        /// which runs inside <c>lock (_lock)</c> and <b>before</b> <c>_currentState</c> is
        /// assigned. <c>lock</c> is re-entrant, so a subscriber that dispatched synchronously
        /// re-entered <c>Dispatch</c>, computed from the <i>pre-commit</i> state, committed,
        /// notified — and was then overwritten when the outer dispatch assigned its own
        /// candidate. <b>The nested update was silently lost.</b> The comment further up
        /// claiming notifications happen outside the lock specifically to prevent this was
        /// true of the tab announcements and false of the reducer-level publishes.</para>
        ///
        /// <para><b>What this does.</b> Captures anything a reducer publishes during
        /// <c>Reduce</c> and replays it after the commit, on the same thread, in order. The
        /// reducers keep their signatures and their announcements — a reducer is still the
        /// only place that knows <i>what</i> to say — they simply no longer decide
        /// <i>when</i>. Everything else on <see cref="IEventBus"/> passes straight through,
        /// because a reducer has no business subscribing to anything.</para>
        /// </summary>
        private sealed class DeferredEventBus : IEventBus
        {
            private readonly IEventBus _inner;
            private readonly List<Action> _pending = new();

            public DeferredEventBus(IEventBus inner) => _inner = inner;

            public void Publish<T>(T eventData) => _pending.Add(() => _inner.Publish(eventData));

            /// <summary>Replays and clears. Called after the commit, never inside it.</summary>
            public void Drain()
            {
                if (_pending.Count == 0) return;
                var toSend = _pending.ToArray();
                _pending.Clear();
                foreach (var send in toSend) send();
            }

            public IDisposable Subscribe<T>(Action<T> handler) => _inner.Subscribe(handler);
            public IObservable<T> AsObservable<T>() => _inner.AsObservable<T>();
            public IDisposable SubscribeCoalesced<T>(Action<T> handler, TimeSpan quietWindow)
                => _inner.SubscribeCoalesced(handler, quietWindow);
            public IDisposable SubscribeSampled<T>(Action<T> handler, TimeSpan window)
                => _inner.SubscribeSampled(handler, window);
        }

        public void Dispatch(WorkspaceAction action)
        {
            // A guest's third own tab: refused here, whichever way it was asked for, and said once.
            // Read when asked, not at construction: the circuit marks the visitor a guest after this exists.
            if (action is AddTabAction && _visitor is { IsGuest: true }
                && GuestTabLimit.OwnTabCount(_currentState) >= GuestTabLimit.MaxOwnTabs)
            {
                _eventBus.Publish(new AnnouncementEvent(GuestTabLimit.Refusal, true,
                    Channel: AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface));
                return;
            }

            // A read-only shared tab is the owner's chart: nothing the person does edits it. Every
            // caller that says something about its change checks first (WorkspaceActionRules.
            // RefuseIfReadOnly) so this is the backstop, and what it says is the same sentence, once.
            // Only the owner's chart arriving (a linked apply) and what the app does on its own
            // (loads, ticks, moving the view) get through; WorkspaceActionRules files every action.
            if (_currentState.ActiveTabLink is { Role: TabLinkRole.SharedViewer } viewerLink
                && Volatile.Read(ref _linkedApply) == 0
                && Sharing.WorkspaceActionRules.ChangesChart(action, _currentState))
            {
                Sharing.LinkedRefusalVoice.Say(_eventBus, Sharing.LinkedTabCommands.ReadOnlySentence(viewerLink), DateTime.UtcNow);
                return;
            }

            WorkspaceState? newState = null;
            bool seriesListChanged = false;
            bool dataChanged = false;

            // Capture pre-reducer data for live-bar event detection (outside lock is fine — snapshot only).
            int prevDataCount = _currentState.Data?.Count ?? 0;
            Ohlcv? prevLastBar  = (prevDataCount > 0) ? _currentState.Data![^1] : (Ohlcv?)null;
            Ohlcv? prevPrevBar  = (prevDataCount > 1) ? _currentState.Data![^2] : (Ohlcv?)null;
            // Bars that arrive because the owner of a shared chart changed it are not a live feed of
            // this person's own: no "new bar" or "bar updated" event, so nothing is said or played.
            bool isLiveDataAction = action is UpdateDataAction uda && !uda.IsInitialLoad
                                    && Volatile.Read(ref _linkedApply) == 0;
            bool isTabSwitchAction = action is SwitchTabAction or AddTabAction or OpenLinkedTabAction;

            lock (_lock)
            {
                var candidate = Reduce(_currentState, action);

                // The price series in the chart type's shape: candle parts, one close line, or
                // one brick part (PriceSeriesShape). Here, after EVERY reduce, rather than in the
                // chart-type reducer alone, because the series list is replaced wholesale by
                // restore, tab switch, undo and the Properties dialog, and each of those hands back
                // whatever shape it was given. Before the range fit, which reads ActiveSeries.
                candidate = PriceSeriesShape.Apply(candidate);

                // Auto-calculate ViewportRange if viewport parameters or data changed
                //
                // IsLogScale is deliberately NOT here: it changes how the range is MAPPED to
                // the pane (ChartMath.MapY / NormalizedPosition read the flag at draw and at
                // sound time), not what the range IS. Anything that changes what the range is
                // must be here, or it is silent until the next tick happens to recompute —
                // which on a paused or closed market is never. Hiding a component changes
                // ActiveSeries, so the fit follows visibility.
                if (candidate.Data != _currentState.Data ||
                    candidate.ViewportStartIndex != _currentState.ViewportStartIndex ||
                    candidate.ViewportLength != _currentState.ViewportLength ||
                    candidate.ActiveSeries != _currentState.ActiveSeries ||
                    // Line and Area autoscale from CLOSES rather than highs/lows, so a chart
                    // type change changes what the range is.
                    candidate.ChartStyle != _currentState.ChartStyle ||
                    // A COMPARE overlay is rebased to its own first visible value in Percent and
                    // Indexed, so the price that has to fit changes with the mode. Nothing else
                    // about the range moves on a scale change; without this, choosing Percent
                    // on a paused or closed market would leave the rebased comparison clipped
                    // until the next tick.
                    (candidate.ScaleMode != _currentState.ScaleMode && HasMainCompareOverlay(candidate)))
                {
                    var result = _rangeCalculator.Calculate(candidate);
                    candidate = candidate with
                    {
                        ViewportRange = result.MainRange,
                        PaneRanges = result.PaneRanges
                    };
                }

                if (candidate != _currentState)
                {
                    seriesListChanged = candidate.ActiveSeries != _currentState.ActiveSeries;
                    dataChanged = candidate.Data != _currentState.Data;

                    _currentState = candidate;
                    newState = candidate;
                }
                // NO DISCARD ON AN UNCHANGED STATE. Until 2026-09-05 this branch called
                // _deferredBus.Discard() on the grounds that "anything a reducer queued
                // describes something that did not happen". That was true of nothing: the four
                // announcing reducers publish only for a target they found, and RestoreAll's
                // "Nothing was hidden." / "Nothing was muted." are precisely the report that
                // nothing changed — which the discard turned into silence, so Ctrl+Alt+Shift+K
                // with nothing hidden was a dead key. Found while adding the narration
                // counterpart ("Nothing was narrating."), whose wiring test heard nothing. A
                // reducer is the only place that knows whether there was anything to do; the
                // store has no business overruling what it chose to say.

                // NOTIFY AFTER THE COMMIT, STILL UNDER THE LOCK.
                //
                // This block used to sit outside the lock, on the grounds that a subscriber
                // dispatching synchronously would otherwise deadlock. It cannot: `lock` is
                // re-entrant on the same thread, and the commit above has already happened,
                // so a re-entrant dispatch reduces from the NEW state, commits, and publishes
                // — in order, and without being overwritten afterwards.
                //
                // What the old arrangement did cost was ORDERING. `_currentState = candidate`
                // was inside the lock while `_seriesSource.Edit`, `_dataSource.Edit` and
                // `_stateSubject.OnNext` were outside it, so two concurrent dispatchers (the
                // live-tick thread and the UI thread — WorkspaceStoreTests treats concurrent
                // dispatch as supported) could commit S1 then S2 and publish S2 then S1. The
                // BehaviorSubject's retained value then ended up STALE relative to `State`,
                // every late subscriber received it, and the `updater.Load(newState.ActiveSeries)`
                // fallback could resurrect a series the newer state had removed. Neither
                // concurrency test asserted anything about stream ordering — they read
                // `store.State`, which was the half that was already safe.
                //
                // Serialising commit and publication under one lock is what makes the stream
                // order and the commit order the same order.
                if (newState != null)
                {
                // Sync DynamicData caches surgically.
                // These triggers downstream structural change events (SeriesStream/DataStream).
                if (seriesListChanged)
                {
                    _seriesSource.Edit(updater =>
                    {
                        // SURGICAL UPDATE: Identify the specific change to prevent massive diffing on launch.
                        if (action is AddSeriesAction add)
                        {
                            updater.AddOrUpdate(add.Series);
                        }
                        else if (action is RemoveSeriesAction rem)
                        {
                            updater.RemoveKey(rem.SeriesId);
                        }
                        else
                        {
                            // Fallback for bulk updates (e.g. initial load or full recalc)
                            updater.Load(newState.ActiveSeries);
                        }
                    });
                }

                if (dataChanged)
                {
                    _dataSource.Edit(updater =>
                    {
                        // For data, we usually append or load full history.
                        if (action is UpdateDataAction up && !up.IsInitialLoad)
                        {
                            updater.AddOrUpdate(up.NewData);
                        }
                        else
                        {
                            updater.Load(newState.Data);
                        }
                    });
                }

                _stateSubject.OnNext(newState);

                // Whatever the reducers queued during Reduce, replayed now that the state
                // they describe is the committed one. See DeferredEventBus.
                _deferredBus.Drain();

                // Publish live-bar events AFTER state is committed.
                if (isLiveDataAction && dataChanged)
                {
                    int newCount = newState.Data?.Count ?? 0;
                    if (newCount > prevDataCount && prevDataCount > 0 && newState.Data != null)
                    {
                        // A new bar opened — prevLastBar just closed.
                        _eventBus.Publish(new NewBarEvent(prevLastBar!.Value, newState.Data[^1]));
                    }
                    else if (newCount == prevDataCount && newCount > 0 && newState.Data != null)
                    {
                        // Intra-bar: same bar count, last bar replaced in place.
                        _eventBus.Publish(new IntraBarUpdateEvent(
                            newState.Data[^1],
                            prevLastBar,
                            prevPrevBar));
                    }
                }

                    // Announce the newly active tab identity for switch and close operations.
                    if (action is SwitchTabAction or CloseTabAction)
                    {
                        string label = TabReducer.GetTabLabel(newState);
                        _eventBus.Publish(new AnnouncementEvent(
                            $"Tab {newState.ActiveTabIndex + 1}: {label}", true, Channel: AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface));
                    }

                    // Publish TabSwitchedEvent so audio engine, sonification, and data services
                    // can stop playback and trigger a gap-fill catch-up for the restored tab.
                    if (isTabSwitchAction)
                    {
                        string label = TabReducer.GetTabLabel(newState);
                        _eventBus.Publish(new TabSwitchedEvent(newState.ActiveTabIndex, label));
                    }
                }
                else
                {
                    // Nothing changed — and the reducer may have SAID so ("Nothing was
                    // hidden."). That is the only thing a no-op reduce ever queues, and it is
                    // the one sentence that stops a no-op key from being a dead key. See the
                    // note above on the discard this replaced.
                    _deferredBus.Drain();

                    // A tab switch or close that changed nothing says why: already there, no
                    // such tab, or the last tab.
                    if (action is SwitchTabAction or CloseTabAction
                        && TabReducer.Refusal(_currentState, action) is string refusal)
                    {
                        _eventBus.Publish(new AnnouncementEvent(refusal, true,
                            Channel: AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface));
                    }
                }
            }
        }

        /// <summary>
        /// Top-level dispatcher: routes each <see cref="WorkspaceAction"/> to the
        /// reducer that owns its domain. Single-line identity / mode / init /
        /// settings / volume actions are inlined because they delegate to a
        /// service or are one-shot field assignments — splitting them into
        /// their own file would add overhead without benefit.
        /// </summary>
        private WorkspaceState Reduce(WorkspaceState state, WorkspaceAction action) => action switch
        {
            // ── Viewport / navigation ────────────────────────────────────────
            UpdateDataAction
                or NavigateAction or NavigateRelativeAction
                or SetCursorAction
                or PanAction or ZoomAction
                // WheelZoomAction has a reducer case in ViewportReducer and is
                // dispatched by GlobalInputService.OnWheel, but was MISSING from
                // this routing list — every mouse-wheel zoom fell through to the
                // "unhandled" arm and silently did nothing (found 2026-07-23,
                // same class as the Shift+F2/F3 dead-action bug).
                or WheelZoomAction
                or WorkspacePanEvent or WorkspaceZoomEvent
                or JumpToLatestAction
                or AdjustGranularityAction
                => ViewportReducer.Reduce(state, action, _navService),

            // ── Series (management + focus + visibility/audio) ───────────────
            SelectSeriesAction or SetPrimarySeriesIdAction or SelectComponentAction
                or SelectBinAction or SetInteractionContextAction
                or ToggleMuteAction or ToggleHideAction or ToggleNarrationAction
                // Shift+H / Shift+M: the THIRD action to be implemented in
                // SeriesReducer, dispatched from CommandDispatcher, and left out of
                // this list (found 2026-08-24, after WheelZoomAction above and
                // ToggleEventSpeech/ToggleEarcons below). This one is the documented
                // escape hatch that un-hides / un-mutes everything at once, so its
                // absence made H and M a one-way door for a screen-reader user — and
                // because RestoreAll'''s own announcement lives inside the reducer, the
                // keypress was completely silent. ActionRoutingReachabilityTests now
                // enumerates every WorkspaceAction subtype so there cannot be a fourth.
                or RestoreAllComponentsAction
                // Ctrl+Alt+Shift+O: narration's counterpart to the two above (2026-09-05).
                or ClearAllNarrationAction
                or AddSeriesAction or RemoveSeriesAction or AddLevelAction or RemoveLevelAction
                or SetLevelAudibleAction
                or UpdateSeriesAction or UpdateSeriesDataAction
                or UpdateSeriesZoneBandsAction or UpdateSeriesParametersAction
                // The DEFERRED bus, not the real one. SeriesReducer publishes announcements
                // from inside Reduce (RestoreAll, ToggleMute, ToggleHide, ToggleNarration) and
                // Reduce runs under `lock (_lock)` — see DeferredEventBus for what that cost.
                => SeriesReducer.Reduce(state, action, _deferredBus),

            // ── Playback + accessibility + chart display ─────────────────────
            AdjustPlaybackSpeedAction or SetPlaybackSpeedAction
                or SetPlaybackAction or TogglePauseAction
                or ToggleSpeechAction or ToggleSonificationAction
                // Shift+F2 / Shift+F3: the reducer cases and their spoken
                // confirmations existed but the actions were MISSING from this
                // routing list — they fell through to "unhandled" and the
                // shortcuts silently did nothing (found live 2026-07-23).
                or ToggleEventSpeechAction or ToggleEarconsAction
                or ToggleHeikinAshiAction or SetChartStyleAction or SetRenkoSettingsAction
                or ToggleLogScaleAction or SetPriceScaleAction
                or TogglePriceInvertAction or SetPriceInvertedAction
                => PlaybackReducer.Reduce(state, action),

            // ── Tabs + pane layout ───────────────────────────────────────────
            AddTabAction or OpenLinkedTabAction or CloseTabAction or SwitchTabAction or ReplaceTabSeriesAction
                or SetTabLinkAction or ClearTabLinksAction
                or ResizePaneAction or SetPaneHeightRatiosAction or SetRestoredLoadAction
                => TabReducer.Reduce(state, action),

            // ── Drawing (coordinate entry) ───────────────────────────────────
            EnterCoordinateEntryAction or SetCoordinateEntryAnchorAction
                or ExitCoordinateEntryAction
                => DrawingReducer.Reduce(state, action),

            // ── Volume (fully owned by IVolumeStateService) ──────────────────
            AdjustChartVolumeAction a => _volumeService.ApplyChartVolume(state, a),
            AdjustVolumeAction a      => _volumeService.Apply(state, a),

            // ── Identity / mode / provider context ───────────────────────────
            //
            // Setting the identity CLEARS the data. It used to be a one-field projection, and
            // that is how a chart came to show the wrong market: `LoadChartAsync` dispatches
            // this, awaits the fetch, and dispatches Ready — but a fetch that comes back empty
            // returns early without dispatching anything (an open circuit, a 200 OK with no
            // bars for a delisted ticker, a symbol outside the plan). The title, the toolbar and
            // Identity then all said ETH/USD while Data was still BTC/USD's 200 bars, status
            // said Ready, and nothing was spoken. `PaperTradingProvider.OnState` prices
            // positions and fills resting orders from exactly that (Identity, last bar) pair.
            //
            // Data belongs to an identity, so it cannot outlive one. The three dispatch sites
            // are the chart load and the two workspace-restore sites, all of which either load
            // data next or have none yet; tab switch and resume restore their snapshots by a
            // different action and are unaffected.
            SetIdentityAction a        => state with
            {
                Identity = a.Identity,
                Data = new TimeSeriesBuffer<Ohlcv>(),
                // The real bars belong to the identity that loaded them, exactly as Data does.
                // The frozen box is re-resolved on the first load of the new symbol/timeframe.
                TimeBars = null,
                BrickSpans = ImmutableArray<BrickSpan>.Empty,
                BrickBoxSize = 0,
                CurrentDataIndex = 0,
                ViewportStartIndex = 0,
            },
            ChangeModeAction a         => state with { Mode = a.Mode },
            SetProviderContextAction a => state with { CurrentDataShape = a.DataShape, SymbolDisplayName = a.SymbolDisplayName },

            // ── Init / data status (bounded state machine) ───────────────────
            RequestInitializationStatusAction a => CanTransition(state.InitStatus, a.Status)
                ? state with { InitStatus = a.Status }
                : state,
            SetDataStatusAction a => state with { DataStatus = a.Status },

            // A tick is the ONLY thing that can clear Stale — a status that only ever goes one
            // way is a status nobody can trust the second time.
            LiveTickObservedAction t => state with
            {
                LastTickUtc = t.AtUtc,
                DataStatus = state.DataStatus == DataStatus.Stale ? DataStatus.Ready : state.DataStatus,
            },

            MarkFeedStaleAction => state with { DataStatus = DataStatus.Stale },
            SetReplayModeAction a => state with { IsReplaying = a.Active },

            // ── User settings (caller-supplied projection) ───────────────────
            UpdateSettingsAction a => a.Updater(state),

            _ => state
        };

        /// <summary>
        /// Whether the chart carries a COMPARE overlay on the price pane — the one thing whose
        /// prices the scale mode changes (it is rebased to its own first visible value). The
        /// refit on a mode change is gated on this so a chart with no comparison is not
        /// recomputed for nothing.
        /// </summary>
        private static bool HasMainCompareOverlay(WorkspaceState state)
        {
            foreach (var s in state.ActiveSeries)
            {
                if (!s.IsVisible) continue;
                string pane = string.IsNullOrEmpty(s.Pane) ? "Main" : s.Pane;
                if (pane != "Main") continue;
                if (string.Equals(s.IndicatorCode, Indicators.SymbolCompareProvider.OverlayCode,
                        StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Gate on the InitializationStatus state machine. Error and Resetting
        /// can be entered from any state; other transitions follow the
        /// Booting → Loading → Ready → (Re-)Loading arrow.
        /// </summary>
        private static bool CanTransition(InitializationStatus current, InitializationStatus target)
        {
            if (current == target) return true;
            if (target == InitializationStatus.Error) return true; // Error can happen anytime
            if (target == InitializationStatus.Resetting) return true; // Reset can happen anytime

            return current switch
            {
                InitializationStatus.Booting => target == InitializationStatus.Loading || target == InitializationStatus.Ready,
                InitializationStatus.Loading => target == InitializationStatus.Ready,
                InitializationStatus.Resetting => target == InitializationStatus.Loading,
                InitializationStatus.Ready => target == InitializationStatus.Loading, // Re-loading new symbol
                _ => false
            };
        }

        public void Dispose()
        {
            _stateSubject.Dispose();
            _dataSource.Dispose();
            _seriesSource.Dispose();
        }
    }
}
