using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Analysis;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Core.Services.Accessibility
{
    /// <summary>
    /// Monitors series flagged with <see cref="SeriesConfig.IsAutoNarrated"/> and announces
    /// new indicator signals and zone transitions via TTS as they appear on live bar closes.
    ///
    /// <para>
    /// This is the IN-SESSION half: it is bound to the focused chart's <see cref="IWorkspaceStore"/>
    /// and scans after every <see cref="RedrawEvent"/>. What it scans FOR — markers, zone lines,
    /// clouds, overlay and level crosses, the volume reading, oscillator zones — and the memory
    /// of what has already been said live in <see cref="NarrationScanner"/>, which has no store
    /// and no bus, so the same ladder can be spoken by the background monitor with the browser
    /// closed (<see cref="HeadlessChart"/>). Cody, 2026-09-11: <i>"I also want the
    /// narration ladder to also be spoken when the browser is closed too."</i> Two copies of the
    /// scan would have been two places every rule has to be added; this class now answers only
    /// the store-shaped questions — is the chart ready, which bar just closed, is the master
    /// switch on, what did the coordinator defer.
    /// </para>
    ///
    /// <para>
    /// ONE SCAN, ONE UTTERANCE: everything a single scan finds — across every narrated series —
    /// is composed into one phrase and spoken once, one indicator at a time. See
    /// <see cref="ScanUtterance"/> for why, for the order, and for what a cap can safely drop.
    /// </para>
    /// </summary>
    public sealed class AutoNarrationService : IAutoNarrationService, IDisposable
    {
        private readonly IWorkspaceStore _store;
        private readonly IEventBus _eventBus;
        private readonly ISpeechFeedbackRouter _speechRouter;
        private readonly NarrationScanner _scanner;
        private readonly IAppSettings? _appSettings;
        private readonly FormingSignalWatcher _forming = new();
        /// <summary>The chart <see cref="_forming"/> is watching.</summary>
        private ChartIdentity _formingIdentity;
        private readonly List<IDisposable> _subs = new();

        /// <summary>The clock the forming-signal hold is measured on. Tests set it.</summary>
        internal Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

        /// <summary>
        /// The new-bar sentence the coordinator handed over, waiting to be spoken as the first
        /// clause of this bar's narration. Null when there is none. See
        /// <see cref="DeferBarCloseSentence"/>.
        /// </summary>
        private string? _pendingBarCloseSentence;
        private string? _pendingBarOpenSentence;

        /// <summary>Set of series IDs that were narrated in the previous StateStream emission.</summary>
        private HashSet<string> _prevNarratedIds = new();

        /// <summary>Data count seen on the last RedrawEvent. Zero = uninitialized.</summary>
        private int _lastDataCount = 0;

        public AutoNarrationService(
            IWorkspaceStore store,
            IEventBus eventBus,
            ISpeechFeedbackRouter speechRouter,
            IIndicatorContextAnalyzer contextAnalyzer,
            IAppSettings? appSettings = null)
        {
            _store = store;
            _appSettings = appSettings;
            _eventBus = eventBus;
            _speechRouter = speechRouter;
            _scanner = new NarrationScanner(contextAnalyzer);

            // Detect narration toggled on/off for specific series so we can seed or clear state.
            _subs.Add(store.StateStream.Subscribe(OnStateChanged));

            // Scan for new signals after every indicator recalculation pass.
            // RedrawEvent fires at the end of both RecalculateAllAsync and RecalculateLastAsync,
            // covering every bar close and every live intra-bar tick.
            _subs.Add(_eventBus.AsObservable<RedrawEvent>()
                .Subscribe(_ => OnIndicatorsUpdated()));
        }

        // ── StateStream: detect narration enable/disable ─────────────────────────

        private void OnStateChanged(WorkspaceState state)
        {
            // Before seeding: a series switched on in this same emission is seeded in the NEW
            // indexing and must not be shifted again.
            NoteOlderHistoryPrepended(state);

            var currentIds = new HashSet<string>(
                state.ActiveSeries.Where(s => s.IsAutoNarrated).Select(s => s.Id));

            // Newly enabled — seed so no historical signals fire. The seed is the FORMING bar,
            // not the bar count: see NarrationScanner.Seed for the bar that could never speak.
            foreach (var id in currentIds.Except(_prevNarratedIds))
            {
                var series = state.ActiveSeries.FirstOrDefault(s => s.Id == id);
                if (series != null) _scanner.Seed(series, state);
            }

            // Disabled — clean up tracking to keep dictionaries lean
            foreach (var id in _prevNarratedIds.Except(currentIds))
                _scanner.Forget(id);

            _prevNarratedIds = currentIds;
        }

        // ── Older history arriving in front ──────────────────────────────────────

        private ChartIdentity _lastIdentity;
        private DateTime? _firstBarDate;

        /// <summary>
        /// Older bars were loaded IN FRONT of the chart (a scroll-back backfill), so every bar
        /// index moved right by the number that arrived. Tell the scanner, whose memory of what
        /// it has said is kept by index, and move the bar count the next scan compares against.
        ///
        /// <para>
        /// Found by A2q (2026-10-01), suspected by its survey. Nothing did this: the scanner's
        /// <c>ShiftIndices</c> existed for the headless buffer, which trims from the front, and
        /// the in-session store was assumed only ever to grow at the END. It also grows at the
        /// front. The redraw after the backfill took the jump in count for a bar close and
        /// narrated a bar from deep in the loaded history as though it had just closed, and the
        /// next real close re-announced the signal the user had already heard, under its new
        /// index. HistoryBackfillNarrationTests.
        /// </para>
        ///
        /// <para>
        /// Same chart only. A new symbol or timeframe can start earlier too, and its bars are not
        /// these bars moved.
        /// </para>
        /// </summary>
        private void NoteOlderHistoryPrepended(WorkspaceState state)
        {
            var data = state.Data;
            DateTime? first = data is { Count: > 0 } ? data[0].Date : null;

            if (state.Identity == _lastIdentity && first.HasValue && _firstBarDate.HasValue
                && first.Value < _firstBarDate.Value)
            {
                int added = -1;
                for (int i = 0; i < data!.Count; i++)
                    if (data[i].Date == _firstBarDate.Value) { added = i; break; }
                if (added > 0)
                {
                    _scanner.ShiftIndices(-added);
                    if (_lastDataCount > 0) _lastDataCount += added;
                }
            }

            _lastIdentity = state.Identity;
            _firstBarDate = first;
        }

        // ── RedrawEvent: scan for new signals ────────────────────────────────────

        /// <inheritdoc />
        public bool WillNarrateBarClose()
        {
            var state = _store.State;
            return state.Data is { Count: > 0 }
                && state.DataStatus != DataStatus.LoadingHistorical
                && state.InitStatus == InitializationStatus.Ready
                && state.IsSpeechEnabled
                && state.NarrateSignalsOnBarClose
                && _prevNarratedIds.Any();
        }

        /// <inheritdoc />
        public void DeferBarCloseSentence(string sentence, string? last = null)
        {
            if (string.IsNullOrWhiteSpace(sentence) && string.IsNullOrWhiteSpace(last)) return;
            // Replacing rather than appending: if two bars closed without a scan in between,
            // the older sentence describes a bar that is no longer the one that just closed,
            // and speaking it late is worse than not speaking it.
            _pendingBarCloseSentence = sentence?.Trim();
            _pendingBarOpenSentence = last?.Trim();
        }

        /// <summary>
        /// ONE utterance per bar close: the close the coordinator deferred, then whatever this
        /// scan found about the bar that closed, then the new bar's open — spoken together or
        /// not at all. The open went before the findings until 2026-11-02, so the ladder about
        /// the closed bar was heard after the next bar had already been named.
        ///
        /// <para>
        /// The pending sentence is taken BEFORE the scan and spoken even when the scan itself
        /// bails out — a narration gate must not be able to swallow the new-bar announcement,
        /// which answers to a different switch (<c>AnnounceNewBars</c>).
        /// </para>
        /// </summary>
        private void OnIndicatorsUpdated()
        {
            string? pending = _pendingBarCloseSentence;
            string? opening = _pendingBarOpenSentence;
            _pendingBarCloseSentence = null;
            _pendingBarOpenSentence = null;

            var (scanned, unconfirmed, forming) = ScanForNarration();

            // A signal that did not confirm is about the bar that closed, so it goes with the
            // ladder, before the new bar is named; what is forming on the new bar goes after.
            string whole = string.Join(" ", new[] { pending, scanned, unconfirmed, opening, forming }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
            if (whole.Length == 0) return;

            _speechRouter.Speak(whole, interrupt: false, channel: SpeechChannel.Narration);
        }

        /// <summary>
        /// What this scan found — the ladder, the forming signals that did not confirm on the bar
        /// that closed, and what is forming now — each null when there is nothing. Speaks
        /// nothing itself — see the caller.
        /// </summary>
        private (string? Scanned, string? Unconfirmed, string? Forming) ScanForNarration()
        {
            var state = _store.State;
            if (state.Data == null || state.Data.Count == 0) return default;
            if (state.DataStatus == DataStatus.LoadingHistorical) return default;
            if (state.InitStatus != InitializationStatus.Ready) return default;
            if (!state.IsSpeechEnabled) return default;

            // The Narration tab's master switch. It sits ABOVE the per-series flag, not instead
            // of it: N picks WHICH series speak, this says whether any of them
            // do. Default ON, so on a chart with nothing flagged it gates nothing — what it buys
            // is one place to silence the whole channel without un-flagging six series and
            // having to remember which six they were.
            //
            // Placed exactly where the F2 speech gate is, and it inherits that gate's one known
            // edge: the per-series seeding in OnStateChanged is a DIFFERENT subscription and
            // keeps running while this is off (so re-enabling never replays a whole session),
            // but the 20-bar PivotConfirmWindow means the first scan after re-enabling can still
            // speak a signal from up to 20 bars back. That is pre-existing behaviour for F2, it
            // is bounded, and a signal 20 bars old is arguably still worth hearing — noted here
            // rather than special-cased.
            if (!state.NarrateSignalsOnBarClose) return default;

            if (!_prevNarratedIds.Any()) return default;

            int currentCount = state.Data.Count;
            bool isNewBar = currentCount > _lastDataCount && _lastDataCount > 0;
            int scanIndex = isNewBar ? _lastDataCount - 1 : currentCount - 1;
            _lastDataCount = currentCount;

            // Only scan confirmed (closed) bars to avoid announcing unstable live-bar values.
            // On bar close: just-closed bar is scanIndex. On intra-bar tick: penultimate bar.
            int closedBound = isNewBar ? scanIndex : currentCount - 2;
            if (closedBound < 0) return default;

            string? scanned = _scanner.ScanAll(state.ActiveSeries, state, closedBound, isNewBar);
            var (unconfirmed, forming) = WatchFormingSignals(state, isNewBar, closedBound, currentCount - 1);
            return (scanned, unconfirmed, forming);
        }

        /// <summary>
        /// The forming-bar heads-up (<see cref="FormingSignalWatcher"/>), when Settings &gt;
        /// Narration asks for it: on a close, which of the signals said forming are not on the
        /// bar that closed; on every update, what has appeared or gone on the bar forming now.
        /// Same gates as the ladder, and the same series and components.
        /// </summary>
        private (string? Unconfirmed, string? Forming) WatchFormingSignals(
            WorkspaceState state, bool isNewBar, int closedBound, int formingIndex)
        {
            if (_appSettings?.NarrateFormingSignals != true) { _forming.Reset(); return default; }

            // Another chart (a tab switch): what was forming on the last one is not forming on
            // this one. Without this, a signal said on the old tab was "gone" or "did not
            // confirm" under the new tab's name whenever the two charts held the same number of
            // bars — the watcher only started over when the bar index changed.
            if (!state.Identity.Equals(_formingIdentity))
            {
                _forming.Reset();
                _formingIdentity = state.Identity;
            }

            string? unconfirmed = isNewBar
                ? _forming.Close(_scanner.SignalsOnBar(state.ActiveSeries, state, closedBound))
                : null;
            string? forming = _forming.Update(
                _scanner.SignalsOnBar(state.ActiveSeries, state, formingIndex), formingIndex, Clock());
            return (OnChart(state.Identity, unconfirmed), OnChart(state.Identity, forming));
        }

        /// <summary>
        /// Leads a forming-signal line with the chart it is about, as a background tab's close
        /// is led: "BTCUSDT 1h, Market Structure Break of Structure gone." (Cody, 2026-12-02).
        /// </summary>
        internal static string? OnChart(ChartIdentity identity, string? words)
        {
            // No symbol, no chart to name (an empty chart still carries a timeframe).
            if (string.IsNullOrWhiteSpace(words) || string.IsNullOrWhiteSpace(identity.Symbol)) return words;
            string chart = string.IsNullOrWhiteSpace(identity.Timeframe)
                ? identity.Symbol
                : $"{identity.Symbol} {identity.Timeframe}";
            return $"{chart}, {words}";
        }

        public void Dispose()
        {
            foreach (var s in _subs) s.Dispose();
        }
    }
}
