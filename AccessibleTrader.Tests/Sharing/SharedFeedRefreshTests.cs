using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Analysis;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.GoBar;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Core.Services.Workspace.Reducers;
using AccessibleTrader.Core.Services.Sharing.Feed;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sharing.Contracts;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests.Sharing
{
    /// <summary>
    /// F1 and F2 of the accessibility review of the website viewer, with the REAL workspace store and
    /// the real feedback coordinator: a routine update from the owner replaces the bars in place (the
    /// cursor stays on its bar, the chart never leaves Ready, nothing is said or played), a really
    /// different chart loads once and says so once, and the share's id (the link's secret) is never
    /// in anything heard or shown.
    /// </summary>
    public sealed class SharedFeedRefreshTests
    {
        private const string Id = "q3Vb7kP0xYw2LmN8rT5sAa1c";
        private const long T0 = 1_798_718_400_000;
        private const long Hour = 3_600_000;

        private sealed class Rig
        {
            public required EventBus Bus { get; init; }
            public required WorkspaceStore Store { get; init; }
            public required SharedFeedStore Feed { get; init; }
            public required LinkedTabApplier Applier { get; init; }
            public required CounterSpeechManager Speech { get; init; }
            public List<string> Announced { get; } = new();
            public List<InitializationStatus> InitStatuses { get; } = new();
            public int NewBars, IntraBars, Loads;
            public string Key { get; set; } = "";

            public async Task<LinkedApplyOutcome> Show(ShareDocument doc)
            {
                Feed.Set(Id, doc);
                string display = SharedFeedStore.DisplayOf(doc), venue = SharedFeedStore.VenueName(doc);
                if (Key.Length == 0 || SharedFeedStore.Shown(Key) != display || SharedFeedStore.VenueOf(Key) != venue)
                {
                    Feed.Revoke(Key);
                    Key = Feed.Grant(Id, display, venue);
                }
                var form = SharedFeedForm.Build(display, doc);
                SharedFeedForm.Retarget(form, Key);
                return await Applier.ApplyAsync(LinkedTabForm.Write(form));
            }
        }

        private static Rig Make()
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

            var speech = new CounterSpeechManager();
            var formatter = new SpeechFormatter();
            var router = new SpeechFeedbackRouter(speech, formatter, store);
            _ = new AccessibilityFeedbackCoordinator(
                store, new NavigationFeedbackManager(router, formatter), router,
                new AudioFeedbackRouter(new MockNavigationSonifier(), new MockEarconService()),
                formatter, bus, new MockEarconService(), new SdkCandlePatternAnalyzer(),
                new ChartPatternCache(new ChartPatternDetector(new SwingStructureAnalyzer())),
                new ChartPatternFocus(), new MockAutoNarrationService());

            Rig? rig = null;
            // Loads the chart the way the market orchestrator does: Loading, the identity, the bars as
            // an initial load, Ready. Only the network is missing.
            var orch = Substitute.For<IMarketOrchestrator>();
            orch.LoadOnActiveTabAsync(default, default, default, default, default).ReturnsForAnyArgs(ci =>
            {
                rig!.Loads++;
                store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Loading));
                var identity = new ChartIdentity("MyData", (string)ci[0]!, (string)ci[1]!, (string)ci[2]!);
                store.Dispatch(new SetIdentityAction(identity));
                feed.TryGet(identity.Symbol, out var entry);
                store.Dispatch(new UpdateDataAction(new TimeSeriesBuffer<Ohlcv>(SharedFeedProvider.BarsOf(entry.Document)), IsInitialLoad: true));
                store.Dispatch(new RequestInitializationStatusAction(InitializationStatus.Ready));
                return Task.FromResult(new GoBarLoadOutcome(GoBarLoadOutcomeKind.Loaded));
            });
            rig = new Rig
            {
                Bus = bus, Store = store, Feed = feed, Speech = speech,
                Applier = new LinkedTabApplier(store, init, orch, engine, bus, feed),
            };
            bus.Subscribe<AnnouncementEvent>(e => rig.Announced.Add(e.Message));
            bus.Subscribe<NewBarEvent>(_ => rig.NewBars++);
            bus.Subscribe<IntraBarUpdateEvent>(_ => rig.IntraBars++);
            store.StateStream.Subscribe(s => { if (rig.InitStatuses.Count == 0 || rig.InitStatuses[^1] != s.InitStatus) rig.InitStatuses.Add(s.InitStatus); });
            return rig;
        }

        /// <summary>Bars from hour <paramref name="first"/> to <paramref name="last"/> (inclusive), as the owner's app sends.</summary>
        private static ShareDocument Window(int first, int last, string timeframe = "1h", string symbol = "BTCUSDT")
        {
            var d = ShareDocumentTests.Good(last - first + 1);
            int n = last - first + 1;
            d.Instrument!.Symbol = symbol;
            d.Instrument.Timeframe = timeframe;
            d.Bars!.Time = Enumerable.Range(first, n).Select(i => T0 + i * Hour).ToArray();
            d.Bars.Close = Enumerable.Range(first, n).Select(i => 100.5 + i).ToArray();
            d.Series![0].Outputs![0].Values = Enumerable.Range(first, n).Select(i => (double?)(50.0 + i)).ToArray();
            d.Drawings = null;
            return d;
        }

        private static int IndexOfHour(WorkspaceState s, int hour)
        {
            var t = DateTimeOffset.FromUnixTimeMilliseconds(T0 + hour * Hour).UtcDateTime;
            for (int i = 0; i < s.Data.Count; i++) if (s.Data[i].Date == t) return i;
            return -1;
        }

        private static void Quiet(Rig r) { r.Announced.Clear(); r.Speech.Utterances.Clear(); r.NewBars = r.IntraBars = 0; r.InitStatuses.Clear(); r.InitStatuses.Add(r.Store.State.InitStatus); }

        [Fact]
        public async Task A_routine_update_keeps_the_cursor_on_its_bar_and_says_nothing()
        {
            var r = Make();
            Assert.True((await r.Show(Window(0, 9))).Applied);
            r.Store.Dispatch(new NavigateAction(4));
            Quiet(r);
            int loads = r.Loads;

            // The owner's newest bar is updated in place, then one more bar opens.
            var next = Window(0, 10);
            Assert.True((await r.Show(next)).Applied);

            Assert.Equal(loads, r.Loads);                                         // not loaded again
            Assert.Equal(4, IndexOfHour(r.Store.State, 4) == 4 ? r.Store.State.CurrentDataIndex : -1);
            Assert.Equal(11, r.Store.State.Data.Count);
            Assert.All(r.InitStatuses, x => Assert.Equal(InitializationStatus.Ready, x));   // never left Ready
            Assert.Empty(r.Announced);
            Assert.Empty(r.Speech.Utterances);                                    // no Ready line, no bar line
            Assert.Equal(0, r.NewBars + r.IntraBars);
        }

        [Fact]
        public async Task A_cursor_on_the_forming_last_bar_stays_on_that_bar_when_the_next_one_opens()
        {
            var r = Make();
            await r.Show(Window(0, 9));
            r.Store.Dispatch(new NavigateAction(9));
            Quiet(r);

            await r.Show(Window(0, 10));

            Assert.Equal(9, r.Store.State.CurrentDataIndex);
            Assert.Equal(IndexOfHour(r.Store.State, 9), r.Store.State.CurrentDataIndex);
            Assert.Empty(r.Speech.Utterances);
        }

        [Fact]
        public async Task A_full_snapshot_cut_at_the_front_keeps_the_cursor_on_the_same_bar_time()
        {
            var r = Make();
            await r.Show(Window(0, 9));
            r.Store.Dispatch(new NavigateAction(6));     // hour 6
            Quiet(r);
            int loads = r.Loads;

            await r.Show(Window(3, 11));                  // the owner's window moved: hours 3 to 11

            Assert.Equal(loads, r.Loads);
            Assert.Equal(IndexOfHour(r.Store.State, 6), r.Store.State.CurrentDataIndex);
            Assert.Equal(3, r.Store.State.CurrentDataIndex);
            Assert.Empty(r.Speech.Utterances);
            Assert.Empty(r.Announced);
            Assert.All(r.InitStatuses, x => Assert.Equal(InitializationStatus.Ready, x));
        }

        [Fact]
        public async Task A_cursor_whose_bar_is_gone_goes_to_the_nearest_bar()
        {
            var r = Make();
            await r.Show(Window(0, 9));
            r.Store.Dispatch(new NavigateAction(1));     // hour 1
            Quiet(r);

            await r.Show(Window(5, 12));                  // hour 1 is gone; the nearest is hour 5

            Assert.Equal(0, r.Store.State.CurrentDataIndex);
            Assert.InRange(r.Store.State.ViewportStartIndex, 0, r.Store.State.Data.Count - 1);
        }

        [Fact]
        public async Task A_real_timeframe_change_loads_again_and_says_the_real_instrument_once()
        {
            var r = Make();
            await r.Show(Window(0, 9));
            Quiet(r);
            int loads = r.Loads;

            await r.Show(Window(0, 9, timeframe: "4h"));

            Assert.Equal(loads + 1, r.Loads);
            var said = r.Speech.Utterances.Select(u => u.Text).ToList();
            Assert.Single(said);
            Assert.Contains("BTCUSDT", said[0]);
            Assert.Contains("Ready", said[0]);
        }

        [Fact]
        public async Task The_share_id_is_in_nothing_that_is_heard_or_shown()
        {
            var r = Make();
            await r.Show(Window(0, 9));
            await r.Show(Window(0, 10));
            await r.Show(Window(0, 10, timeframe: "4h"));

            var s = r.Store.State;
            Assert.DoesNotContain(Id, s.Identity.Symbol);
            Assert.DoesNotContain(Id, s.Identity.ToString());
            Assert.All(r.Speech.Utterances, u => Assert.DoesNotContain(Id, u.Text));
            Assert.All(r.Announced, a => Assert.DoesNotContain(Id, a));
            Assert.DoesNotContain(Id, TabReducer.GetTabLabel(s));
            Assert.All(s.ActiveSeries, x => Assert.DoesNotContain(Id, x.Config.IndicatorCode));
            Assert.Equal("BTCUSDT", SharedFeedStore.Shown(s.Identity.Symbol));

            // The handle this page reads by is in nothing that is heard or shown either.
            string handle = s.Identity.Symbol.Split('~')[2];
            Assert.All(r.Speech.Utterances, u => Assert.DoesNotContain(handle, u.Text));
            Assert.All(r.Announced, a => Assert.DoesNotContain(handle, a));
            Assert.DoesNotContain(handle, TabReducer.GetTabLabel(s));
            Assert.DoesNotContain(handle, TabLabel.For(s.Identity));
        }

        [Fact]
        public void A_document_with_no_instrument_symbol_is_called_Shared_chart_and_two_shares_never_share_a_name()
        {
            var feed = new SharedFeedStore();
            var none = Window(0, 3);
            none.Instrument!.Symbol = "";
            feed.Set("aaaaaaaaaaaaaaaaaaaaaaaa", none);
            Assert.Equal("Shared chart", SharedFeedStore.Shown(feed.Grant("aaaaaaaaaaaaaaaaaaaaaaaa", SharedFeedStore.DisplayOf(none))));
            feed.Set("bbbbbbbbbbbbbbbbbbbbbbbb", Window(0, 3));
            feed.Set("cccccccccccccccccccccccc", Window(0, 3));
            string kb = feed.Grant("bbbbbbbbbbbbbbbbbbbbbbbb", "BTCUSDT"), kc = feed.Grant("cccccccccccccccccccccccc", "BTCUSDT");
            Assert.NotEqual(kb, kc);
            Assert.Equal("BTCUSDT", SharedFeedStore.Shown(kb));
            Assert.True(feed.TryGet(kc, out var hit));
            Assert.Equal("cccccccccccccccccccccccc", hit.ShareId);
            feed.Remove("bbbbbbbbbbbbbbbbbbbbbbbb");
            Assert.False(feed.TryGet(kb, out _));
            Assert.False(feed.TryGet("BTCUSDT", out _));
        }

        // ---- Privacy: a visitor reads a share's bars and values only through the key their own page was given ----

        private sealed class Buf(int n) : IIndicatorResultBuffer
        {
            public readonly Dictionary<string, double[]> Data = new();
            public Span<double> GetComponentSpan(string name)
            {
                if (!Data.TryGetValue(name, out var a)) { a = new double[n]; Data[name] = a; }
                return a;
            }
            public void SetValue(string name, int i, double v) => GetComponentSpan(name)[i] = v;
            public void WriteZoneBands(string code, List<ZoneBandConfig> z) { }
            public IReadOnlyList<ZoneBandConfig> ReadZoneBands(string code) => Array.Empty<ZoneBandConfig>();
        }

        private static async Task<int> BarCount(SharedFeedStore feed, string symbol)
        {
            var (bars, _) = await new SharedFeedProvider(feed).FetchOhlcvAsync(new MarketDataRequest("MyData", symbol, "1h", 500, null, null));
            return bars.Count;
        }

        [Fact]
        public async Task A_visitor_who_never_opened_the_link_gets_no_bars_and_no_values_by_alias_handle_or_id()
        {
            var r = Make();
            var doc = Window(0, 9);
            await r.Show(doc);
            Assert.Equal(10, await BarCount(r.Feed, r.Key));           // the page that opened it reads it

            string sid = doc.Series![0].Id!;
            foreach (string guess in new[]
                     { "BTCUSDT", "BTCUSDT~Kraken", "BTCUSDT~Kraken~", "BTCUSDT~Kraken~AAAAAAAAAAAAAAAAAAAAAA", "Shared chart", Id, r.Key.ToUpperInvariant(), r.Key + "x" })
            {
                Assert.Equal(0, await BarCount(r.Feed, guess));
                var buf = new Buf(10);
                new SharedFeedSeriesProvider(r.Feed).Calculate(SharedFeedSeriesProvider.CodeFor(guess, sid), SharedFeedProvider.BarsOf(doc).ToArray(), new(), buf);
                Assert.Empty(buf.Data);
            }
            var good = new Buf(10);
            new SharedFeedSeriesProvider(r.Feed).Calculate(SharedFeedSeriesProvider.CodeFor(r.Key, sid), SharedFeedProvider.BarsOf(doc).ToArray(), new(), good);
            Assert.NotEmpty(good.Data);                                  // control: the key itself does read
        }

        [Fact]
        public async Task Two_shares_of_the_same_instrument_never_swap_bars_and_a_second_grant_is_a_different_key()
        {
            var feed = new SharedFeedStore();
            var a = Window(0, 4); var b = Window(0, 6);
            feed.Set("aaaaaaaaaaaaaaaaaaaaaaaa", a);
            feed.Set("bbbbbbbbbbbbbbbbbbbbbbbb", b);
            string ka = feed.Grant("aaaaaaaaaaaaaaaaaaaaaaaa", "BTCUSDT", "Kraken"), kb = feed.Grant("bbbbbbbbbbbbbbbbbbbbbbbb", "BTCUSDT", "Kraken");
            Assert.NotEqual(ka, kb);
            Assert.Equal(5, await BarCount(feed, ka));
            Assert.Equal(7, await BarCount(feed, kb));
            // The same person reopening a page gets a new key; the old one stops working once taken back.
            string ka2 = feed.Grant("aaaaaaaaaaaaaaaaaaaaaaaa", "BTCUSDT", "Kraken");
            Assert.NotEqual(ka, ka2);
            feed.Revoke(ka);
            Assert.Equal(0, await BarCount(feed, ka));
            Assert.Equal(5, await BarCount(feed, ka2));
        }

        [Fact]
        public async Task A_saved_or_restored_tab_naming_the_alias_or_another_visitors_key_opens_nothing_and_a_share_that_ends_takes_its_keys()
        {
            var r = Make();
            var doc = Window(0, 9);
            await r.Show(doc);
            int loads = r.Loads;
            string theirs = r.Key;
            Quiet(r);

            // Another page: a tab restored or imported that names the alias, or a key copied from someone else.
            foreach (string sym in new[] { "BTCUSDT", "BTCUSDT~Kraken~AAAAAAAAAAAAAAAAAAAAAA" })
            {
                var form = SharedFeedForm.Build("BTCUSDT", doc);
                form.Symbol = sym;
                var outcome = await r.Applier.ApplyAsync(LinkedTabForm.Write(form));
                Assert.False(outcome.Applied && sym != theirs);
            }
            Assert.Equal(loads, r.Loads);

            r.Feed.Remove(Id);
            Assert.False(r.Feed.TryGet(theirs, out _));
            Assert.Equal(0, await BarCount(r.Feed, theirs));

            // The same share coming back (the owner shares again, the relay reconnects) does not bring a
            // page's old key back to life: the page that still holds it must ask for a new one.
            r.Feed.Set(Id, doc);
            Assert.False(r.Feed.TryGet(theirs, out _));
        }

        // ---- What is shown and said names the owner's venue, never "Shared chart", and never the key ----

        [Fact]
        public async Task The_Ready_line_and_tab_label_name_the_owners_venue_and_a_share_with_no_instrument_is_just_Shared_chart()
        {
            var r = Make();
            await r.Show(Window(0, 9));
            var said = r.Speech.Utterances.Select(u => u.Text).Where(t => t.Contains("Ready")).ToList();
            Assert.Contains("BTCUSDT on Kraken, 1h. Ready.", said);
            Assert.Equal("BTCUSDT 1h on Kraken", TabLabel.For(r.Store.State.Identity));
            Assert.Equal("opened BTCUSDT on Kraken, 1 hour", LinkedTabForm.Differences(new TabConfiguration(), new TabConfiguration { Provider = "Shared chart", Symbol = r.Key, Timeframe = "1h" })[0]);

            var bare = Make();
            var none = Window(0, 9);
            none.Instrument = null;
            await bare.Show(none);
            var bareSaid = bare.Speech.Utterances.Select(u => u.Text).Where(t => t.Contains("Ready")).ToList();
            Assert.Contains("Shared chart, 1d. Ready.", bareSaid);
            Assert.DoesNotContain(bareSaid, t => t.Contains("on Shared chart"));
            Assert.Equal("Shared chart 1d", TabLabel.For(bare.Store.State.Identity));
        }
    }
}
