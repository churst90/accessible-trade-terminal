using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Core.Services.Feeds
{
    /// <summary>
    /// <b>Bars closing on charts you have open but are not looking at.</b>
    ///
    /// <para>
    /// ── The defect this closes ─────────────────────────────────────────────────
    /// The whole new-bar feature reached exactly ONE chart. There is a single publisher of
    /// <see cref="NewBarEvent"/> in the codebase — the workspace store's live-data path — the
    /// only thing that dispatches into it from a tick is <c>DataManager</c>, and
    /// <c>DataManager</c> binds the FOCUSED feed by design. Meanwhile
    /// <see cref="BackgroundTabFeedService"/> deliberately keeps up to
    /// <see cref="BackgroundTabFeedService.MaxLiveBackgroundFeeds"/> non-focused tabs on live
    /// subscriptions, precisely so background charts stay current. Those bars closed in silence.
    /// <b>A user who opened four charts to watch four markets was told about bar closes on one
    /// of them</b> — and the feature table recorded that as working, because it had been read at
    /// the subscriber and never traced to the publisher.
    /// See docs/archive/BACKGROUND_MONITOR_PHASE3_SCOPE.md §1 F1.
    /// </para>
    ///
    /// <para>
    /// ── Why a separate event and not a wider <c>NewBarEvent</c> ───────────────
    /// <see cref="NewBarEvent"/> carries no identity because it is always about the focused
    /// chart, and its subscribers fill in the rest from <c>WorkspaceStore.State</c>:
    /// Heikin-Ashi, candle patterns, chart formations. Every one of those would have described
    /// the FOCUSED chart while announcing a different chart's bar. So this publishes
    /// <see cref="BackgroundBarClosedEvent"/>, which names its own symbol.
    /// </para>
    ///
    /// <para>
    /// ── What reaches the user, and why not speech ─────────────────────────────
    /// <b>Cody, 2026-09-08: notification and earcon by default, speech opt-in.</b> A bar close
    /// on a chart you are not looking at interrupting the chart you ARE looking at is the kind
    /// of thing that gets a feature switched off altogether — and for a screen-reader user an
    /// interruption is not a notification, it is the loss of the sentence being read. The
    /// notification and the earcon are ambient; speech is behind
    /// <see cref="SettingsKeys.SpeakBackgroundTabBars"/>, default off.
    ///
    /// <para>Two corrections to what this paragraph used to claim. (1) "By default" was false
    /// of the toast until 2026-09-11: it rode <c>notifications.desktop.newBars</c>, which
    /// defaulted OFF, so the shipped default was an earcon and nothing else. It is true now —
    /// <see cref="SettingsKeys.NotifyUnseenEvents"/> defaults ON. (2) The EARCON has never ridden
    /// any of those switches; it plays unconditionally, which is what "ambient" means here and
    /// what <c>SettingsKeys</c> used to describe the other way round.</para>
    /// </para>
    ///
    /// <para>
    /// ── Why the earcon and the speech live HERE and not in the coordinator ────
    /// <c>AccessibilityFeedbackCoordinator</c> owns the FOCUSED bar close and reads its gate
    /// (<c>AnnounceNewBars</c>) out of <c>WorkspaceState</c>. It has no
    /// <see cref="ISettingsManager"/>, and the background gate must not become another
    /// <see cref="WorkspaceState"/> field — a hand-written clone is a second place every field
    /// has to be added, and this repo has lost switches across a restart that way before. Making
    /// this class the single owner of the background route also satisfies the rule the last two
    /// phases were built on: <b>one delivery owner per event</b>. Toast is the exception, and
    /// deliberately so — it belongs with the other toasts, under the same user switch.
    /// </para>
    ///
    /// <para>
    /// ── Eligibility is TAB membership, not liveness ───────────────────────────
    /// Only feeds <see cref="IBackgroundTabFeedService"/> made live are announced. The hub also
    /// holds leased feeds that belong to monitors, evaluators and split views; those are not
    /// tabs the user opened and have no business announcing anything. Asked at announcement
    /// time, because tabs open and close between a subscription and a bar close.
    /// </para>
    /// </summary>
    public sealed class BackgroundBarAnnouncer : IDisposable
    {
        private readonly IMarketFeedHub _hub;
        private readonly IBackgroundTabFeedService _tabFeeds;
        private readonly IWorkspaceStore _store;
        private readonly IEventBus _bus;
        private readonly ISettingsManager _settings;
        private readonly IEarconService _earcons;
        private readonly ISpeechFeedbackRouter _speech;
        private readonly Accessibility.HeadlessChartFactory? _charts;
        private readonly ILogger<BackgroundBarAnnouncer>? _logger;
        private bool _disposed;

        /// <summary>
        /// One narrator per background tab, with the crossover memory the ladder needs. Keyed by
        /// identity and rebuilt when the tab's series change — the same shape
        /// <c>LocalBackgroundMonitor</c> uses for the browser-closed half, because it is the same
        /// job: a chart nobody is looking at, scanned at its close.
        /// </summary>
        private readonly Dictionary<ChartIdentity, (string Signature, Accessibility.HeadlessChart Chart)> _narrators = new();
        private readonly object _narratorGate = new();

        /// <summary>
        /// "Narrate indicator signals as they form" for each background tab: its own watcher, the
        /// forming bar it was watching, and when it last read it. Cody, 2026-12-06: <i>"I want to
        /// hear what's going on, then consider looking at the tab if it is noteworthy....so all
        /// tabs should announce the forming marker, not just the current tab."</i> The focused
        /// tab is the focused narrator's (<c>AutoNarrationService</c>), so its entry is dropped
        /// whenever it is seen here.
        /// </summary>
        private sealed class FormingWatch
        {
            public readonly Accessibility.FormingSignalWatcher Watcher = new();
            public DateTime? FormingDate;
            public DateTime LastRead = DateTime.MinValue;
            public bool InFlight;
        }

        private readonly Dictionary<ChartIdentity, FormingWatch> _forming = new();
        private readonly object _formingGate = new();

        /// <summary>
        /// How often a background tab's forming bar is recomputed, at most. Every tick on every
        /// tab would be the focused chart's work times the number of tabs; this is well inside
        /// the 3-second hold, so a signal is still said within a few seconds of staying.
        /// </summary>
        internal static readonly TimeSpan FormingReadEvery = TimeSpan.FromSeconds(2);

        /// <summary>The clock the forming reads and their hold are measured on. Tests set it.</summary>
        internal Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

        /// <param name="charts">The narration ladder for a background tab, added 2026-09-11 on
        /// Cody's call ("giving the narration for other tabs would be useful to have the full
        /// ladder"). Optional: without it this class behaves as it did, announcing the two-clause
        /// sentence alone, which is what every head that does not register the factory gets.</param>
        public BackgroundBarAnnouncer(
            IMarketFeedHub hub,
            IBackgroundTabFeedService tabFeeds,
            IWorkspaceStore store,
            IEventBus bus,
            ISettingsManager settings,
            IEarconService earcons,
            ISpeechFeedbackRouter speech,
            ILogger<BackgroundBarAnnouncer>? logger = null,
            Accessibility.HeadlessChartFactory? charts = null)
        {
            _hub = hub;
            _tabFeeds = tabFeeds;
            _store = store;
            _bus = bus;
            _settings = settings;
            _earcons = earcons;
            _speech = speech;
            _charts = charts;
            _logger = logger;
            _hub.BackgroundFeedUpdated += OnBackgroundFeedUpdated;
        }

        private void OnBackgroundFeedUpdated(ChartFeed feed, FeedUpdateKind kind)
        {
            // LiveAppend is the ONLY kind that means "a bar closed". LiveReplace is the forming
            // bar being refreshed in place — announcing it would be a toast per tick. The other
            // kinds are loads, restores, gap-fills and prepends: history arriving, not a bar
            // ending. This mirrors the store's own test (`newCount > prevDataCount`).
            // The forming bar refreshed: only the forming signals read it (OnFormingTick).
            if (kind == FeedUpdateKind.LiveReplace) { OnFormingTick(feed); return; }
            if (kind != FeedUpdateKind.LiveAppend) return;

            // Replay owns the announcement channel while it runs — the same guard the focused
            // toast applies. Without it, stepping through a recorded session is interleaved with
            // live bar closes from other tabs and neither is followable.
            if (_store.State.IsPlaying) return;

            if (!IsAnOpenBackgroundTab(feed.Identity)) return;

            var bars = feed.Bars;
            // The append has already happened, so the bar that CLOSED is the one before the
            // newly opened last bar. Fewer than two and there is no closed bar to name — which
            // is the seed case, not an error.
            if (bars.Count < 2) return;

            // A Renko tab draws bricks, so its news is the bricks this close completed — and a
            // close that completed none is not news at all: no chime, no toast, no words. Cody,
            // 2026-11-19: "yes announce new bricks on renko views". Built from the CLOSED bars
            // here, on the hub's thread, because it decides whether the earcon plays; it is one
            // pass over the bars.
            var brickTab = BrickTabFor(feed.Identity);
            if (brickTab != null)
            {
                double box = Charts.BrickNews.BoxFor(bars, brickTab.Renko, brickTab.BrickBoxSize, brickTab.ChartStyle);
                var bricks = Charts.BrickNews.CompletedAtClose(
                    bars, box, feed.Identity, brickTab.ChartStyle, brickTab.Renko);
                if (bricks.Count == 0) return;
                try { _earcons.PlayNewBar(); }
                catch (Exception ex) { _logger?.LogWarning(ex, "Background brick earcon failed."); }
                string? signal = brickTab.ChartStyle == PriceChartStyle.PointAndFigure
                    ? Charts.BrickNews.PnfSignalAtClose(bars, box, feed.Identity, brickTab.Renko) : null;
                _ = AnnounceBricksAsync(feed, bricks, brickTab.ChartStyle, box, signal);
                return;
            }

            var closed = bars[bars.Count - 2];
            var opened = bars[bars.Count - 1];

            // The earcon goes first and goes NOW — it is ambient, it says "something closed
            // somewhere else", and it must not wait behind an indicator computation.
            try { _earcons.PlayNewBar(); }
            catch (Exception ex) { _logger?.LogWarning(ex, "Background bar earcon failed."); }

            // The words. Composing the ladder means computing the tab's indicators, which is
            // async, so the rest of the announcement leaves this thread — the feed hub raised
            // this event and must not be blocked on a scan.
            _ = AnnounceAsync(feed, closed, opened);
        }

        /// <summary>
        /// The notification and the speech, with the narration ladder behind them when the tab
        /// has series flagged with N.
        ///
        /// <para><b>Cody, 2026-09-11:</b> <i>"giving the narration for other tabs would be useful
        /// to have the full ladder."</i> Until then a background tab got a two-clause sentence
        /// while the SAME chart with the browser closed got the full ladder — so closing the
        /// browser told you more than leaving it open, which is not a defensible thing for a
        /// terminal to do.</para>
        /// </summary>
        private async Task AnnounceAsync(ChartFeed feed, Ohlcv closed, Ohlcv opened)
        {
            try
            {
                // The close and open as the tab draws them: Heikin-Ashi on a Heikin-Ashi tab, as
                // the focused chart says them.
                if (IsHeikinAshiTab(feed.Identity) && feed.Bars is { Count: >= 2 } all
                    && all[^1].Date == opened.Date && all[^2].Date == closed.Date)
                {
                    var drawn = ChartMath.BarsAsDrawn(all, all.Count - 1, 2, isHeikinAshi: true);
                    if (drawn.Count == 2) (closed, opened) = (drawn[0], drawn[1]);
                }

                var observed = await LadderAsync(feed).ConfigureAwait(false);
                string? ladder = observed?.Narration;
                string sentence = BackgroundSentence(feed.Identity, closed, opened, ladder);

                // The notification route. DesktopNotificationService subscribes this under the
                // one "events you cannot see" switch — and, since 2026-09-11, this is the ONLY
                // bar close that takes it: the focused chart's is spoken in the live region and
                // never notified, because the user is already being told. The ladder rides the
                // notification body too, exactly as it does with the browser closed: the
                // notification IS the announcement, so it carries the whole sentence.
                _bus.Publish(new BackgroundBarClosedEvent(feed.Identity, closed, opened, ladder, observed?.NarrationBrief));

                // Speech, opt-in. Named symbol first: this is by definition about a chart the
                // user is not looking at, so an announcement that opened with a price would be
                // unattributable. Never interrupting, on the Narration channel — the same tier the
                // focused bar close uses, so F2 silences both (Shift+F2 did until 2026-09-30,
                // when Cody made new bars narration). ONE utterance, ladder
                // included, as in-session and as headless.
                if (SpeakEnabled())
                    _speech.Speak(sentence, interrupt: false, channel: SpeechChannel.Narration);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Background bar announcement failed for {Symbol}.",
                    feed.Identity.Symbol);
            }

            // A signal said forming that is not on the bar that just closed "did not confirm" —
            // said now, after the close, rather than at the next tick the throttle lets through.
            if (FormingEnabled() && !_store.State.IsPlaying && IsAnOpenBackgroundTab(feed.Identity))
                await (LastFormingRead = WatchFormingAsync(feed)).ConfigureAwait(false);
        }

        // ── Forming signals on background tabs ─────────────────────────────────

        /// <summary>A tick on a background tab's forming bar: read it, at most every
        /// <see cref="FormingReadEvery"/> and never two at once.</summary>
        private void OnFormingTick(ChartFeed feed)
        {
            if (_charts == null) return;
            if (!FormingEnabled())
            {
                lock (_formingGate) _forming.Clear();
                return;
            }
            if (_store.State.IsPlaying || !IsAnOpenBackgroundTab(feed.Identity)) return;
            // A Renko or point-and-figure tab's series are indexed by brick; its news is the
            // bricks a close completes, as it is at the close.
            if (BrickTabFor(feed.Identity) != null) return;

            DateTime now = Clock();
            lock (_formingGate)
            {
                if (_forming.TryGetValue(feed.Identity, out var w) && (w.InFlight || now - w.LastRead < FormingReadEvery))
                    return;
            }
            LastFormingRead = WatchFormingAsync(feed);
        }

        /// <summary>The most recent forming read, for tests to wait on.</summary>
        internal Task LastFormingRead { get; private set; } = Task.CompletedTask;

        /// <summary>
        /// Read the tab's forming bar and say what has appeared on it, gone from it, or — the
        /// first read after a close — did not confirm on the bar that closed. Each line is led
        /// with the chart, as on the focused chart: "ETHUSDT 4h, Cipher B forming: ...".
        /// </summary>
        private async Task WatchFormingAsync(ChartFeed feed)
        {
            var id = feed.Identity;
            FormingWatch w;
            lock (_formingGate)
            {
                // The tab the user is on is the focused narrator's. Dropped, not kept: when they
                // leave it again this starts over rather than resuming from a bar long gone.
                _forming.Remove(_store.State.Identity);
                if (id.Equals(_store.State.Identity)) return;
                if (!_forming.TryGetValue(id, out w!)) _forming[id] = w = new FormingWatch();
                if (w.InFlight) return;
                w.InFlight = true;
                w.LastRead = Clock();
            }

            try
            {
                var chart = NarratorFor(id);
                if (chart == null) return;
                var read = await chart.ReadFormingAsync(feed.Bars, CancellationToken.None).ConfigureAwait(false);
                if (read == null) return;

                string? unconfirmed = null, forming;
                lock (_formingGate)
                {
                    // Focused, or the setting switched off, while it was computing.
                    if (!_forming.TryGetValue(id, out var still) || !ReferenceEquals(still, w)) return;
                    if (w.FormingDate is DateTime was && was != read.FormingDate)
                    {
                        // The bar it was watching closed. If that is the bar just before this one
                        // its signals can be checked; if not (closes this never saw), it starts over.
                        if (was == read.ClosedDate) unconfirmed = w.Watcher.Close(read.OnClosedBar);
                        else w.Watcher.Reset();
                    }
                    w.FormingDate = read.FormingDate;
                    forming = w.Watcher.Update(read.OnFormingBar, read.FormingIndex, Clock());
                }

                string said = string.Join(" ", new[]
                    {
                        Accessibility.AutoNarrationService.OnChart(id, unconfirmed),
                        Accessibility.AutoNarrationService.OnChart(id, forming),
                    }.Where(x => !string.IsNullOrWhiteSpace(x)));
                if (said.Length > 0 && FormingEnabled())
                    _speech.Speak(said, interrupt: false, channel: SpeechChannel.Narration);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Forming-signal read failed for {Symbol}.", id.Symbol);
            }
            finally
            {
                lock (_formingGate) w.InFlight = false;
            }
        }

        /// <summary>
        /// Settings &gt; Narration "Narrate indicator signals as they form", under the Narration
        /// tab's master switch — the same two the focused chart's forming signals obey. Not
        /// behind "Speak bar closes on background tabs": asking for forming signals is asking to
        /// hear them, and Cody wants them from every tab.
        /// </summary>
        private bool FormingEnabled()
        {
            try
            {
                return (_settings.GetSetting(SettingsKeys.NarrateFormingSignals)?.ToObject<bool>() ?? false)
                    && (_settings.GetSetting(SettingsKeys.NarrateSignalsOnBarClose)?.ToObject<bool>() ?? true);
            }
            catch { return false; }
        }

        /// <summary>
        /// The bricks a background Renko tab's close completed: the toast, then the words when
        /// background speech is on, with the tab's ladder (computed on its bricks) after them.
        /// </summary>
        private async Task AnnounceBricksAsync(ChartFeed feed, IReadOnlyList<(Ohlcv Brick, BrickSpan Span)> bricks,
            PriceChartStyle style, double box, string? signal = null)
        {
            try
            {
                var observed = await LadderAsync(feed).ConfigureAwait(false);
                string? ladder = observed?.Narration;
                _bus.Publish(new BackgroundBricksFormedEvent(feed.Identity, Charts.BrickNews.Summary(bricks, style, box, signal), ladder, style,
                    observed?.NarrationBrief));
                if (SpeakEnabled())
                    _speech.Speak(Charts.BrickNews.Sentence(feed.Identity, bricks, ladder, style, box, signal),
                        interrupt: false, channel: SpeechChannel.Narration);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Background brick announcement failed for {Symbol}.",
                    feed.Identity.Symbol);
            }
        }

        /// <summary>
        /// The tab's narration ladder at this close — whole in <c>Narration</c>, shortened for a
        /// notification in <c>NarrationBrief</c> — or null when it has nothing under N or no
        /// factory is registered. Its <c>Narration</c> is null when the scan found nothing to say.
        /// </summary>
        private async Task<Accessibility.HeadlessObservation?> LadderAsync(ChartFeed feed)
        {
            if (_charts == null) return null;

            var chart = NarratorFor(feed.Identity);
            if (chart == null) return null;

            var bars = feed.Bars;
            if (bars == null || bars.Count == 0) return null;

            // isFullHistory: the feed holds the tab's whole buffer, not a catch-up window, so
            // the chart never needs to ask for more.
            var observed = await chart.ObserveAsync(bars, isFullHistory: true, CancellationToken.None)
                                      .ConfigureAwait(false);
            return observed;
        }

        /// <summary>The tab's narrator — its series under N, computed off-screen — or null when it
        /// has nothing under N or no factory is registered.</summary>
        private Accessibility.HeadlessChart? NarratorFor(ChartIdentity identity)
        {
            if (_charts == null) return null;

            var (configs, heikinAshi) = SavedSeriesFor(identity);
            if (configs == null || !Accessibility.HeadlessChartFactory.HasNarratedSeries(configs)) return null;

            // A Renko tab's series are computed on its bricks, so its narrator is a brick chart
            // with the tab's frozen box: the ladder is about the newest brick, not a time bar.
            var brickTab = BrickTabFor(identity);

            // The candle type is part of what the chart computes: a tab switched to Heikin-Ashi
            // gets a new narrator, and so does one switched to Renko or given a new box.
            string signature = Accessibility.HeadlessChartFactory.Signature(configs) + (heikinAshi ? "\nheikin-ashi" : "")
                + (brickTab == null ? "" : $"\n{brickTab.ChartStyle}|{brickTab.Renko}|{brickTab.BrickBoxSize.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}");
            lock (_narratorGate)
            {
                // A tab whose series changed gets a NEW narrator: the old one's memory is about
                // components that may no longer exist. Same rule as the headless chart cache.
                if (!_narrators.TryGetValue(identity, out var held) || held.Signature != signature)
                {
                    held = (signature, brickTab == null
                        ? _charts.Create(identity, configs, Array.Empty<AccessibleTrader.Sdk.Alerts.AlertDefinition>(), heikinAshi)
                        : _charts.Create(identity, configs, Array.Empty<AccessibleTrader.Sdk.Alerts.AlertDefinition>(),
                            heikinAshi: false, brickTab.ChartStyle, brickTab.Renko, brickTab.BrickBoxSize));
                    _narrators[identity] = held;
                }
                return held.Chart;
            }
        }

        /// <summary>The saved tab for <paramref name="identity"/> when it draws bricks, else null.</summary>
        private TabSnapshot? BrickTabFor(ChartIdentity identity)
        {
            try { return _store.State.TabSnapshots?.FirstOrDefault(s => s.Identity.Equals(identity) && s.ChartStyle.IsBrickStyle()); }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not read the chart type for {Symbol}.", identity.Symbol);
                return null;
            }
        }

        /// <summary>Does the saved tab for <paramref name="identity"/> show Heikin-Ashi candles?
        /// Whatever series it has — a tab with none still speaks its close.</summary>
        private bool IsHeikinAshiTab(ChartIdentity identity)
        {
            try { return _store.State.TabSnapshots?.Any(s => s.Identity.Equals(identity) && s.IsHeikinAshi) ?? false; }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not read the candle type for {Symbol}.", identity.Symbol);
                return false;
            }
        }

        /// <summary>
        /// The series the user actually has on that tab, from the workspace snapshot — the same
        /// source the background workspace monitors read. Null when the tab is not in the
        /// snapshot list, which means it is not a tab we should be narrating. With it, whether the
        /// tab shows Heikin-Ashi candles, which its indicators then compute on.
        /// </summary>
        private (IReadOnlyList<SeriesConfig>? Series, bool HeikinAshi) SavedSeriesFor(ChartIdentity identity)
        {
            try
            {
                var snapshots = _store.State.TabSnapshots;
                if (snapshots == null) return (null, false);
                foreach (var snap in snapshots)
                {
                    if (!snap.Identity.Equals(identity)) continue;
                    var series = snap.ActiveSeries;
                    if (series == null || series.Count == 0) return (null, false);
                    return (series.Select(s => s.Config).ToList(), snap.IsHeikinAshi);
                }
                return (null, false);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not read the saved series for {Symbol}.", identity.Symbol);
                return (null, false);
            }
        }

        private bool SpeakEnabled()
        {
            try { return _settings.GetSetting(SettingsKeys.SpeakBackgroundTabBars)?.ToObject<bool>() ?? false; }
            catch { return false; }
        }

        /// <summary>
        /// "ETH/USD 1h: close 1,234.5 at 09:31. [ladder] New bar: open 1,234.6 at 10:31."
        ///
        /// <para>The ladder, when there is one, sits between the close and the open: it is about
        /// the bar that closed, so it is heard before the next bar is named (Cody, 2026-11-02:
        /// "when a bar closes, I should hear the close and the indicator narration ladder. Then
        /// the open of the newest bar should be read as well"). It used to trail the open.</para>
        ///
        /// <para>Deliberately shorter than the focused chart's sentence, which adds candle
        /// patterns, chart-formation outcomes and the Heikin-Ashi transform — all of them read
        /// out of the state of a DIFFERENT chart, and none of them things a user wants recited
        /// about a tab they are not on.</para>
        /// </summary>
        /// <remarks>PUBLIC because the headless monitor in the WebHost project speaks the same
        /// sentence for a bar that closed with no browser attached. A background tab and a
        /// browser-closed chart are the same news; two spellings of it would be a defect nobody
        /// would notice until they read a journal.</remarks>
        public static string BackgroundSentence(ChartIdentity identity, Ohlcv closed, Ohlcv opened,
            string? ladder = null)
        {
            int barSeconds = TimeframeUtility.ToSeconds(identity.Timeframe ?? "");
            if (barSeconds <= 0)
            {
                double gap = (opened.Date - closed.Date).TotalSeconds;
                barSeconds = gap > 0 ? (int)gap : 86400;
            }

            string when = SpeechTimeFormatter.FormatBarWhen(closed.Date, barSeconds);
            string what = string.Join(" ", new[] { identity.Symbol ?? "", identity.Timeframe ?? "" }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
            string lead = what.Length == 0 ? "" : what + ": ";

            string middle = string.IsNullOrWhiteSpace(ladder) ? "" : ladder.Trim() + " ";
            return $"{lead}close {SpeechPriceFormatter.FormatPrice(closed.Close)}{when}. "
                 + middle
                 + $"New bar: open {SpeechPriceFormatter.FormatPrice(opened.Open)}"
                 + $"{SpeechTimeFormatter.FormatBarWhen(opened.Date, barSeconds)}.";
        }

        private bool IsAnOpenBackgroundTab(ChartIdentity identity)
        {
            try { return _tabFeeds.LiveBackgroundFeeds.Contains(identity); }
            catch (Exception ex)
            {
                // A feed service that throws must not take the announcement path with it, but
                // it must not silently swallow every bar close either.
                _logger?.LogWarning(ex, "Could not determine background-tab membership for {Symbol}.",
                    identity.Symbol);
                return false;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _hub.BackgroundFeedUpdated -= OnBackgroundFeedUpdated;
        }
    }
}
