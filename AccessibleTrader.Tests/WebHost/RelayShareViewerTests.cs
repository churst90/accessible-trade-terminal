using System.Net.WebSockets;
using System.Reactive.Subjects;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Core.Services.Sharing.Feed;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sharing.Contracts;
using AccessibleTrader.Tests.Relay;
using AccessibleTrader.Tests.Sharing;
using AccessibleTrader.WebHost.Services.Sharing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.WebHost
{
    /// <summary>
    /// Charts shared from the desktop app, opened on the website (slice S11): the website's one follow per
    /// share, the documents it will and will not draw, and a page's tab that follows one read only. The
    /// relay is either a scripted stand-in (frames pushed by the test) or the real relay in process.
    /// </summary>
    public sealed class RelayShareViewerTests : IDisposable
    {
        private const string Secret = "viewer-test-secret-0123456789abcdef";
        private static readonly string RelayShare = "q3Vb7kP0xYw2LmN8rT5sAa1c";   // 24 characters

        // ── a scripted relay ─────────────────────────────────────────────────────

        private sealed class ScriptLink : IRelayLink
        {
            private readonly Channel<string?> _frames = Channel.CreateUnbounded<string?>();
            public int Reads, Follows, Closed;
            public List<IReadOnlyDictionary<string, string>> Sent { get; } = new();
            public int Status { get; set; } = 200;
            public string Body { get; set; } = "";

            public void Push(string frame) => _frames.Writer.TryWrite(frame);
            public void Drop() => _frames.Writer.TryWrite(null);
            public int Open => Follows - Closed;

            public Task<RelayRead> ReadAsync(string id, IReadOnlyDictionary<string, string> h, CancellationToken ct)
            {
                Interlocked.Increment(ref Reads);
                lock (Sent) Sent.Add(h);
                return Task.FromResult(new RelayRead(Status, Body));
            }

            public Task<IRelayFollowSocket> FollowAsync(string id, IReadOnlyDictionary<string, string> h, CancellationToken ct)
            {
                Interlocked.Increment(ref Follows);
                lock (Sent) Sent.Add(h);
                return Task.FromResult<IRelayFollowSocket>(new Socket(this));
            }

            private sealed class Socket(ScriptLink link) : IRelayFollowSocket
            {
                private int _done;
                public async Task<string?> ReceiveAsync(CancellationToken ct) => await link._frames.Reader.ReadAsync(ct);
                public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Increment(ref link.Closed); }
            }
        }

        private static string Json(ShareDocument d)
        {
            Assert.True(ShareDocumentCodec.TryWrite(d, out var json, out var why), why);
            return json;
        }

        private static string Snapshot(string docJson, long seq, string owner = "Cody", bool online = true, string recipe = "{}") =>
            "{\"type\":\"snapshot\",\"seq\":" + seq + ",\"id\":\"" + RelayShare + "\",\"ownerName\":\"" + owner
            + "\",\"ownerOnline\":" + (online ? "true" : "false") + ",\"createdAt\":1798718400000,\"changedAt\":1798725900000,\"snapshot\":"
            + docJson + ",\"recipe\":" + recipe + ",\"log\":[{\"at\":1798725900000,\"line\":\"Cody started sharing.\"}]}";

        private static string Owner(long seq, bool online) =>
            "{\"type\":\"owner\",\"seq\":" + seq + ",\"online\":" + (online ? "true" : "false") + ",\"since\":1798725900000}";

        private static string Update(long seq, string payload) =>
            "{\"type\":\"update\",\"seq\":" + seq + ",\"changedAt\":1798726000000,\"payload\":" + payload + "}";

        private static IConfiguration Config(string? secret = Secret, string? url = "http://relay.test") =>
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Relay:InternalUrl"] = url, ["Relay:InternalSecret"] = secret,
            }).Build();

        private readonly SharedFeedStore _store = new();
        private readonly List<IDisposable> _dispose = new();

        private RelayShareFeed Feed(IRelayLink? link, TimeProvider? clock = null, IConfiguration? config = null)
        {
            var f = new RelayShareFeed(config ?? Config(), _store, clock ?? TimeProvider.System,
                NullLogger<RelayShareFeed>.Instance, link, [TimeSpan.FromMilliseconds(5)]);
            _dispose.Add(f);
            return f;
        }

        public void Dispose() { foreach (var d in _dispose) d.Dispose(); }

        private sealed class Viewer
        {
            public List<SharedChartUpdate> Updates { get; } = new();
            public List<bool> Owner { get; } = new();
            public List<string> Ended { get; } = new();
            public List<bool> Connection { get; } = new();
            public int Refused;
            public RelayViewer Hooks => new()
            {
                OnConnection = c => { lock (Connection) Connection.Add(c); },
                OnRefused = () => Interlocked.Increment(ref Refused),
                OnUpdate = u => { lock (Updates) Updates.Add(u); },
                OnOwner = o => { lock (Owner) Owner.Add(o); },
                OnEnded = e => { lock (Ended) Ended.Add(e); },
            };
        }

        private static async Task Until(Func<bool> done, int ms = 5000)
        {
            var end = DateTime.UtcNow.AddMilliseconds(ms);
            while (!done() && DateTime.UtcNow < end) await Task.Delay(10);
            Assert.True(done(), "the condition did not come true");
        }

        // ── routing ──────────────────────────────────────────────────────────────

        [Fact]
        public async Task A_24_character_id_goes_to_the_relay_and_an_in_process_id_does_not()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good()), 1));
            using var page = new Page(this, Feed(link));

            var opened = await page.Linked.OpenShareAsync(RelayShare);
            Assert.True(opened.Opened, opened.Said);
            Assert.Equal(1, link.Follows);          // the relay was reached for the 24 character id

            // A 22 character id is the website's own: the relay is not asked, whatever the answer.
            var own = await page.Linked.OpenShareAsync("abcdefghijklmnopqrstuv");
            Assert.False(own.Opened);
            Assert.Equal("This chart is no longer shared. No tab was opened.", own.Said);
            Assert.Equal(1, link.Follows);
            Assert.Equal(0, link.Reads);
        }

        [Fact]
        public async Task Without_a_relay_address_and_secret_a_desktop_link_says_it_is_not_available()
        {
            foreach (var feed in new[] { Feed(null, config: Config(secret: null)), Feed(null, config: Config(url: null)) })
            {
                Assert.False(feed.Configured);
                var r = await feed.FollowAsync(RelayShare, new Viewer().Hooks);
                Assert.Null(r.Handle);
                Assert.Equal(RelayShareFeed.NotAvailable, r.Why);
            }
            using var page = new Page(this, null);   // no feed at all
            var opened = await page.Linked.OpenShareAsync(RelayShare);
            Assert.False(opened.Opened);
            Assert.Equal(RelayShareFeed.NotAvailable + " No tab was opened.", opened.Said);
        }

        [Fact]
        public async Task A_link_the_relay_does_not_know_says_it_is_not_shared_any_more()
        {
            var link = new ScriptLink();
            using var page = new Page(this, Feed(new Refusing(404)));
            var opened = await page.Linked.OpenShareAsync(RelayShare);
            Assert.False(opened.Opened);
            Assert.Equal("This chart is no longer shared. No tab was opened.", opened.Said);
            Assert.Equal(0, link.Follows);
        }

        private sealed class Refusing(int status) : IRelayLink
        {
            public Task<RelayRead> ReadAsync(string id, IReadOnlyDictionary<string, string> h, CancellationToken ct) =>
                Task.FromResult(new RelayRead(status, ""));
            public Task<IRelayFollowSocket> FollowAsync(string id, IReadOnlyDictionary<string, string> h, CancellationToken ct) =>
                throw new RelayRefusedException(status);
        }

        // ── what is drawn ────────────────────────────────────────────────────────

        [Fact]
        public async Task A_snapshot_is_drawn_from_its_values_and_a_custom_series_keeps_the_owners_numbers()
        {
            var doc = ShareDocumentTests.Good(4);
            doc.Series!.Add(new ShareSeries
            {
                Id = "custom-1", Name = "My score", Kind = "custom", Pane = 1,
                Outputs = [new ShareOutput { Name = "Score", Style = "line", Values = [1.5, null, 3.25, 4] }],
            });
            var link = new ScriptLink();
            link.Push(Snapshot(Json(doc), 1));
            var relay = Feed(link);
            var r = await relay.FollowAsync(RelayShare, new Viewer().Hooks);
            Assert.NotNull(r.Handle);

            // The chart's form names the shared feed, not the owner's provider.
            Assert.True(LinkedTabForm.TryRead(r.Current!.Json, out var form, out var why), why);
            Assert.Equal("Shared chart", form.Provider);
            Assert.Equal(doc.Instrument!.Symbol, form.Symbol);   // the owner's instrument, never the share's id
            Assert.DoesNotContain(RelayShare, r.Current.Json);

            // This page's own key is what reads the bars (the attachment swaps it in before opening).
            SharedFeedForm.Retarget(form, relay.KeyFor(RelayShare, null)!);

            // The bars come back as the owner had them, and the custom series as the owner's values.
            var provider = new SharedFeedProvider(_store);
            var (bars, _) = await provider.FetchOhlcvAsync(new MarketDataRequest("MyData", form.Symbol, "1h", 500, null, null));
            Assert.Equal(doc.Bars!.Close, bars.Select(b => b.Close).ToArray());

            var series = new SharedFeedSeriesProvider(_store);
            var buf = new Buf(bars.Count);
            series.Calculate(SharedFeedSeriesProvider.CodeFor(form.Symbol, "custom-1"), bars.ToArray(), new(), buf);
            Assert.Equal(1.5, buf.Data["Score"][0]);
            Assert.True(double.IsNaN(buf.Data["Score"][1]));
            Assert.Equal(3.25, buf.Data["Score"][2]);
            Assert.Equal(4, buf.Data["Score"][3]);
        }

        [Fact]
        public async Task Two_pages_on_one_share_each_get_their_own_key_and_neither_reads_by_the_others_or_by_the_name()
        {
            var link = new ScriptLink();
            var doc = ShareDocumentTests.Good(4);
            link.Push(Snapshot(Json(doc), 1));
            var relay = Feed(link);
            using var one = new Page(this, relay);
            using var two = new Page(this, relay);
            Assert.True((await one.Linked.OpenShareAsync(RelayShare)).Opened);
            Assert.True((await two.Linked.OpenShareAsync(RelayShare)).Opened);

            LinkedTabForm.TryRead(one.Tabs.All[one.Tabs.Index].Form, out var f1, out _);
            LinkedTabForm.TryRead(two.Tabs.All[two.Tabs.Index].Form, out var f2, out _);
            Assert.NotEqual(f1.Symbol, f2.Symbol);                        // a key each
            Assert.NotEqual(RelayShare, f1.Symbol);
            Assert.Equal(doc.Instrument!.Symbol, SharedFeedStore.Shown(f1.Symbol));
            Assert.True(_store.TryGet(f1.Symbol, out _));
            Assert.True(_store.TryGet(f2.Symbol, out _));
            Assert.False(_store.TryGet(doc.Instrument.Symbol, out _));    // the name alone opens nothing
            Assert.False(_store.TryGet(RelayShare, out _));

            // The key's secret part is in nothing either page said or showed.
            foreach (var (page, form) in new[] { (one, f1), (two, f2) })
            {
                string handle = form.Symbol.Split('~')[2];
                lock (page.Said) Assert.All(page.Said, e => Assert.DoesNotContain(handle, e.Message));
                Assert.DoesNotContain(handle, page.Tabs.FrontLabel);
            }
        }

        [Fact]
        public async Task A_key_is_taken_back_when_the_follow_ends_the_share_stops_or_the_page_closes()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(4)), 1));
            var relay = Feed(link);
            string Key(Page p) { LinkedTabForm.TryRead(p.Tabs.All[p.Tabs.Index].Form, out var f, out _); return f.Symbol; }

            var closing = new Page(this, relay);
            Assert.True((await closing.Linked.OpenShareAsync(RelayShare)).Opened);
            string k1 = Key(closing);
            Assert.True(_store.TryGet(k1, out _));
            closing.Dispose();                                             // the page (circuit) closes
            Assert.False(_store.TryGet(k1, out _));
            link.Push(Snapshot(Json(ShareDocumentTests.Good(4)), 1));

            // One page leaving while another still follows the same share takes back only its own key.
            using var stays = new Page(this, relay);
            Assert.True((await stays.Linked.OpenShareAsync(RelayShare)).Opened);
            string kStay = Key(stays);
            var leaves = new Page(this, relay);
            Assert.True((await leaves.Linked.OpenShareAsync(RelayShare)).Opened);
            string kLeave = Key(leaves);
            Assert.NotEqual(kStay, kLeave);
            leaves.Dispose();
            Assert.False(_store.TryGet(kLeave, out _));
            Assert.True(_store.TryGet(kStay, out _));
            stays.Dispose();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(4)), 1));

            using var stopping = new Page(this, relay);
            Assert.True((await stopping.Linked.OpenShareAsync(RelayShare)).Opened);
            string k2 = Key(stopping);
            Assert.NotEqual(k1, k2);
            link.Push("{\"type\":\"stopped\",\"seq\":2,\"takenDown\":false}");
            await Until(() => !_store.TryGet(k2, out _));                  // the owner stopped sharing
        }

        private sealed class Buf(int n) : IIndicatorResultBuffer
        {
            public readonly Dictionary<string, double[]> Data = new();
            public Span<double> GetComponentSpan(string name)
            {
                if (!Data.TryGetValue(name, out var a)) { a = new double[n]; Data[name] = a; }
                return a;
            }
            public void SetValue(string name, int i, double v) => GetComponentSpan(name)[i] = v;
            public void WriteZoneBands(string code, List<AccessibleTrader.Sdk.Models.ZoneBandConfig> z) { }
            public IReadOnlyList<AccessibleTrader.Sdk.Models.ZoneBandConfig> ReadZoneBands(string code) => Array.Empty<AccessibleTrader.Sdk.Models.ZoneBandConfig>();
        }

        [Fact]
        public async Task A_bars_upsert_update_applies_to_the_chart_and_reaches_every_viewer()
        {
            var link = new ScriptLink();
            var doc = ShareDocumentTests.Good(3);
            link.Push(Snapshot(Json(doc), 1));
            var feed = Feed(link);
            var v = new Viewer();
            var r = await feed.FollowAsync(RelayShare, v.Hooks);
            Assert.NotNull(r.Handle);
            Assert.True(_store.TryGetById(RelayShare, out var before));
            long lastT = doc.Bars!.Time![^1];

            // The last bar moves, and one new bar starts.
            string payload = "{\"kind\":\"bars.upsert\",\"bars\":["
                + "{\"t\":\"" + DateTimeOffset.FromUnixTimeMilliseconds(lastT).UtcDateTime.ToString("O") + "\",\"o\":1,\"h\":9,\"l\":0.5,\"c\":7,\"v\":3},"
                + "{\"t\":\"" + DateTimeOffset.FromUnixTimeMilliseconds(lastT + 3_600_000).UtcDateTime.ToString("O") + "\",\"o\":7,\"h\":8,\"l\":6,\"c\":6.5,\"v\":1}]}";
            link.Push(Update(2, payload));

            await Until(() => v.Updates.Count == 1);
            Assert.True(_store.TryGetById(RelayShare, out var after));
            Assert.NotEqual(before.Version, after.Version);
            Assert.Equal(4, after.Document.Bars!.Time!.Length);
            Assert.Equal(7, after.Document.Bars.Close![2]);
            Assert.Equal(6.5, after.Document.Bars.Close[3]);
            Assert.Equal(4, after.Document.Series![0].Outputs![0].Values!.Length);   // the series kept in step
        }

        [Theory]
        [InlineData("unequal")]
        [InlineData("nan")]
        [InlineData("over the cap")]
        [InlineData("not json")]
        public async Task A_bad_snapshot_is_refused_and_never_drawn(string kind)
        {
            var link = new ScriptLink();
            string good = Json(ShareDocumentTests.Good(3));
            string bad = kind switch
            {
                "unequal" => good.Replace("\"close\":[", "\"close\":[7,"),          // one column a bar too long
                "nan" => good.Replace("\"close\":[", "\"close\":[NaN,"),
                "over the cap" => JsonSerializer.Serialize(ShareDocumentTests.Good(ShareWords.MaxBars + 1)),
                _ => "{\"format\":",
            };
            // Before any good document: the first viewer is told, nothing is stored.
            link.Push(kind == "not json" ? "{\"type\":\"snapshot\",\"seq\":1,\"snapshot\":" + bad + "}" : Snapshot(bad, 1));
            var r = await Feed(link).FollowAsync(RelayShare, new Viewer().Hooks);
            Assert.Null(r.Handle);
            Assert.Equal(RelayShareFeed.Unreadable, r.Why);
            Assert.False(_store.TryGetById(RelayShare, out _));
        }

        [Fact]
        public async Task A_bad_snapshot_after_a_good_one_leaves_the_chart_as_it_was()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            var v = new Viewer();
            var feed = Feed(link);
            Assert.NotNull((await feed.FollowAsync(RelayShare, v.Hooks)).Handle);
            Assert.True(_store.TryGetById(RelayShare, out var before));

            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)).Replace("\"close\":[", "\"close\":[7,"), 2));
            link.Push(Owner(3, false));   // a later frame, so the bad one has been handled first
            await Until(() => v.Owner.Count == 1);

            Assert.True(_store.TryGetById(RelayShare, out var after));
            Assert.Equal(before.Version, after.Version);
            Assert.Equal(3, after.Document.Bars!.Time!.Length);
            Assert.Empty(v.Updates);
        }

        // ── one follow, many viewers ─────────────────────────────────────────────

        [Fact]
        public async Task One_upstream_follow_serves_many_viewers_and_closes_after_the_last()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            var feed = Feed(link);
            var a = new Viewer(); var b = new Viewer(); var c = new Viewer();
            var ra = await feed.FollowAsync(RelayShare, a.Hooks);
            var rb = await feed.FollowAsync(RelayShare, b.Hooks);
            var rc = await feed.FollowAsync(RelayShare, c.Hooks);

            Assert.Equal(1, link.Follows);           // one for three viewers
            Assert.Equal(1, feed.OpenFollows);

            link.Push(Update(2, "{\"kind\":\"bars.upsert\",\"bars\":[{\"t\":\""
                + DateTimeOffset.FromUnixTimeMilliseconds(ShareDocumentTests.Good(3).Bars!.Time![2]).UtcDateTime.ToString("O")
                + "\",\"o\":1,\"h\":9,\"l\":0.5,\"c\":7,\"v\":3}]}"));
            await Until(() => a.Updates.Count == 1 && b.Updates.Count == 1 && c.Updates.Count == 1);

            ra.Handle!.Dispose();
            rb.Handle!.Dispose();
            await Task.Delay(50);
            Assert.Equal(0, link.Closed);            // one viewer is left: the follow stays
            Assert.Equal(1, feed.OpenFollows);

            rc.Handle!.Dispose();
            await Until(() => link.Closed == 1);
            Assert.Equal(0, feed.OpenFollows);
            Assert.False(_store.TryGetById(RelayShare, out _));
        }

        [Fact]
        public async Task A_dropped_follow_is_opened_again_and_a_gap_in_the_numbers_reads_the_chart_again()
        {
            var link = new ScriptLink();
            var doc = ShareDocumentTests.Good(3);
            link.Push(Snapshot(Json(doc), 1));
            var v = new Viewer();
            var feed = Feed(link);
            Assert.NotNull((await feed.FollowAsync(RelayShare, v.Hooks)).Handle);

            link.Drop();
            await Until(() => link.Follows == 2);      // dropped, then opened again after a short wait

            // Number 5 after 1: an update was missed, so the whole chart is read again.
            var fresh = ShareDocumentTests.Good(5);
            link.Body = Snapshot(Json(fresh), 5);
            link.Push(Update(5, "{\"kind\":\"bars.upsert\",\"bars\":[]}"));
            await Until(() => link.Reads == 1);
            await Until(() => _store.TryGetById(RelayShare, out var e) && e.Document.Bars!.Time!.Length == 5);
        }

        [Fact]
        public async Task Every_read_is_signed_and_never_carries_a_forwarding_header()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            Assert.NotNull((await Feed(link).FollowAsync(RelayShare, new Viewer().Hooks)).Handle);

            var h = link.Sent.Single();
            Assert.Equal(new[] { RelayNotice.NoticeHeader, RelayNotice.SignatureHeader, RelayNotice.TimestampHeader }.Order(), h.Keys.Order());
            Assert.True(RelayNotice.IsNoticeId(h[RelayNotice.NoticeHeader]));
            Assert.Equal(RelayNotice.Sign(Secret, h[RelayNotice.NoticeHeader], h[RelayNotice.TimestampHeader],
                RelayNotice.ShareReadKind(RelayShare, follow: true), ""), h[RelayNotice.SignatureHeader]);
        }

        // ── the page's tab ───────────────────────────────────────────────────────

        [Fact]
        public async Task A_desktop_chart_opens_read_only_says_whose_it_is_and_stays_a_viewer()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            using var page = new Page(this, Feed(link));

            var opened = await page.Linked.OpenShareAsync(RelayShare);

            Assert.True(opened.Opened, opened.Said);
            Assert.StartsWith("Cody's shared chart, BTCUSDT. Read only. Last changed ", opened.Said);
            Assert.Equal(new TabLink(TabLinkRole.SharedViewer, RelayShare, "Cody"), page.Tabs.FrontLink);
            var strip = page.Linked.FrontFollowed;
            Assert.NotNull(strip);
            Assert.False(strip!.OwnerOffline);

            // An edit of the viewer's copy sends nothing anywhere: it owns no share, and none is made.
            Assert.Empty(page.Tabs.OwnedKeys());
            page.Tabs.Touch();
            await page.Linked.Settled();
            Assert.Equal(TabLinkRole.SharedViewer, page.Tabs.FrontLink!.Role);
        }

        private const string OfflineLine = "Cody's app is offline. This chart updates when it is back.";
        private const string BackLine = "Cody's app is back online.";

        [Fact]
        public async Task The_owner_being_offline_is_shown_and_said_once_for_each_spell_on_the_interface_channel()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);

            link.Push(Owner(2, false));
            link.Push(Owner(3, false));   // the same spell again: nothing more
            await Until(() => page.Linked.FrontFollowed is { OwnerOffline: true });
            await page.Linked.Settled();
            Assert.Single(page.Said, s => s.Message == OfflineLine);
            Assert.Equal(SpeechChannel.Interface, page.Said.Single(s => s.Message == OfflineLine).Channel);
            Assert.Equal(OfflineLine, SharedChartLines.Offline("Cody"));   // the strip shows the same words

            link.Push(Owner(4, true));
            await Until(() => page.Linked.FrontFollowed is { OwnerOffline: false });
            await Until(() => page.Said.Count(s => s.Message == BackLine) == 1);
            Assert.Equal(SpeechChannel.Interface, page.Said.Single(s => s.Message == BackLine).Channel);
            link.Push(Owner(5, false));   // a new spell: said again
            await Until(() => page.Said.Count(s => s.Message == OfflineLine) == 2);
        }

        [Fact]
        public async Task Opening_a_chart_whose_owner_is_offline_says_it_in_the_open_message_and_not_again()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1, online: false));
            using var page = new Page(this, Feed(link));
            var opened = await page.Linked.OpenShareAsync(RelayShare);
            Assert.True(opened.Opened);
            Assert.EndsWith(OfflineLine, opened.Said);
            await page.Linked.Settled();
            Assert.DoesNotContain(page.Said, s => s.Message == OfflineLine);
        }

        [Fact]
        public async Task The_feed_tells_a_viewer_about_each_offline_spell_once()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            var v = new Viewer();
            Assert.NotNull((await Feed(link).FollowAsync(RelayShare, v.Hooks)).Handle);

            link.Push(Owner(2, false));
            link.Push(Owner(3, false));
            link.Push(Owner(4, true));
            link.Push(Owner(5, true));
            link.Push(Owner(6, false));
            await Until(() => v.Owner.Count == 3);
            await Task.Delay(50);
            Assert.Equal(new[] { false, true, false }, v.Owner.ToArray());
        }

        [Fact]
        public async Task The_page_ignores_the_owner_state_it_already_has()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);
            await page.Linked.Settled();
            int changed = 0;
            page.Linked.Changed += () => Interlocked.Increment(ref changed);

            await page.Linked.OwnerChangedAsync(RelayShare, false);
            int first = changed;
            Assert.True(first >= 1);
            await page.Linked.OwnerChangedAsync(RelayShare, false);
            Assert.Equal(first, changed);
            await page.Linked.ConnectionChangedAsync(RelayShare, false);
            first = changed;
            Assert.True(first >= 1);
            await page.Linked.ConnectionChangedAsync(RelayShare, false);
            Assert.Equal(first, changed);
            await page.Linked.RefusedAsync(RelayShare);
            first = changed;
            Assert.True(first >= 1);
            await page.Linked.RefusedAsync(RelayShare);
            Assert.Equal(first, changed);
        }

        [Fact]
        public async Task An_offline_spell_that_began_while_the_tab_was_behind_is_said_when_it_comes_to_the_front()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            var feed = Feed(link);
            using var page = new Page(this, feed);
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);
            var spy = new Viewer();   // a second viewer of the same share: it hears a frame once the page has
            Assert.NotNull((await feed.FollowAsync(RelayShare, spy.Hooks)).Handle);

            page.Tabs.OpenTab();      // the shared tab goes behind
            await page.Linked.Settled();
            link.Push(Owner(2, false));
            await Until(() => spy.Owner.Count == 1);
            await page.Linked.Settled();
            Assert.DoesNotContain(page.Said, s => s.Message == OfflineLine);

            Assert.True(page.Tabs.Front(RelayShare));
            await Until(() => page.Said.Any(s => s.Message == OfflineLine));
            Assert.Equal(SpeechChannel.Interface, page.Said.First(s => s.Message == OfflineLine).Channel);

            // Back online and forward again while behind: said on return, once.
            page.Tabs.OpenTab();
            await page.Linked.Settled();
            link.Push(Owner(3, true));
            await Until(() => spy.Owner.Count == 2);
            await page.Linked.Settled();
            Assert.DoesNotContain(page.Said, s => s.Message == BackLine);
            Assert.True(page.Tabs.Front(RelayShare));
            await Until(() => page.Said.Count(s => s.Message == BackLine) == 1);
        }

        [Fact]
        public async Task A_lost_connection_is_shown_and_said_once_and_so_is_its_return()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            var v = new Viewer();
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);

            link.Drop();
            await Until(() => page.Linked.FrontFollowed is { ConnectionLost: true });
            await Until(() => link.Follows == 2);
            await page.Linked.Settled();
            Assert.Single(page.Said, s => s.Message == SharedChartLines.ConnectionLost);
            Assert.Equal(SpeechChannel.Interface, page.Said.Single(s => s.Message == SharedChartLines.ConnectionLost).Channel);

            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 2));
            await Until(() => page.Linked.FrontFollowed is { ConnectionLost: false });
            await Until(() => page.Said.Count(s => s.Message == SharedChartLines.Reconnected) == 1);
            Assert.Equal(SpeechChannel.Interface, page.Said.Single(s => s.Message == SharedChartLines.Reconnected).Channel);

            link.Drop();   // a new spell: said again
            await Until(() => page.Said.Count(s => s.Message == SharedChartLines.ConnectionLost) == 2);
        }

        [Fact]
        public async Task The_feed_tells_a_viewer_of_a_lost_connection_once_a_chart_has_been_shown()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            var v = new Viewer();
            Assert.NotNull((await Feed(link).FollowAsync(RelayShare, v.Hooks)).Handle);

            link.Drop();
            await Until(() => link.Follows == 2);
            link.Drop();   // dropped again before anything came back: still the same spell
            await Until(() => link.Follows == 3);
            Assert.Equal(new[] { false }, v.Connection.ToArray());
            link.Push(Owner(2, true));
            await Until(() => v.Connection.Count == 2);
            Assert.Equal(new[] { false, true }, v.Connection.ToArray());
        }

        [Fact]
        public async Task A_refused_update_after_a_good_chart_is_shown_and_said_once_until_a_good_one_comes()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);
            long lastT = ShareDocumentTests.Good(3).Bars!.Time![^1];
            string bad = "{\"kind\":\"nope\",\"bars\":[]}";
            string good = "{\"kind\":\"bars.upsert\",\"bars\":[{\"t\":\""
                + DateTimeOffset.FromUnixTimeMilliseconds(lastT).UtcDateTime.ToString("O") + "\",\"o\":1,\"h\":9,\"l\":0.5,\"c\":7,\"v\":3}]}";

            link.Push(Update(2, bad));
            link.Push(Update(3, bad));   // the same spell: nothing more
            await Until(() => page.Linked.FrontFollowed is { Refused: true });
            await page.Linked.Settled();
            Assert.Single(page.Said, s => s.Message == SharedChartLines.Refused);
            Assert.Equal(SpeechChannel.Interface, page.Said.Single(s => s.Message == SharedChartLines.Refused).Channel);

            link.Push(Update(4, good));
            await Until(() => page.Linked.FrontFollowed is { Refused: false });
            await Until(() => page.Said.Any(s => s.Message == SharedChartLines.UpToDate));
            await page.Linked.Settled();
            Assert.Single(page.Said, s => s.Message == SharedChartLines.UpToDate);      // once
            Assert.Equal(SpeechChannel.Interface, page.Said.Single(s => s.Message == SharedChartLines.UpToDate).Channel);
            link.Push(Update(5, bad));   // a new spell
            await Until(() => page.Said.Count(s => s.Message == SharedChartLines.Refused) == 2);
        }

        [Fact]
        public async Task An_update_that_clears_a_refusal_while_the_tab_is_behind_says_up_to_date_when_it_comes_to_the_front()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);
            long lastT = ShareDocumentTests.Good(3).Bars!.Time![^1];
            string bad = "{\"kind\":\"nope\",\"bars\":[]}";
            string good = "{\"kind\":\"bars.upsert\",\"bars\":[{\"t\":\""
                + DateTimeOffset.FromUnixTimeMilliseconds(lastT).UtcDateTime.ToString("O") + "\",\"o\":1,\"h\":9,\"l\":0.5,\"c\":7,\"v\":3}]}";
            link.Push(Update(2, bad));
            await Until(() => page.Said.Any(s => s.Message == SharedChartLines.Refused));

            page.Tabs.OpenTab();
            await page.Linked.Settled();
            link.Push(Update(3, good));
            await Until(() => page.Linked.FrontFollowed is null);          // the front tab is not the shared one
            await page.Linked.Settled();
            await Task.Delay(100);
            Assert.DoesNotContain(page.Said, s => s.Message == SharedChartLines.UpToDate);   // nothing while away

            Assert.True(page.Tabs.Front(RelayShare));
            await Until(() => page.Said.Any(s => s.Message == SharedChartLines.UpToDate));
            await page.Linked.Settled();
            Assert.Single(page.Said, s => s.Message == SharedChartLines.UpToDate);
        }

        [Fact]
        public async Task A_guest_owner_or_a_nameless_one_is_Someone_never_Guest()
        {
            Assert.Equal("Someone", LinkedTabForm.Who(""));
            Assert.Equal("Someone", LinkedTabForm.Who("Guest"));
            Assert.Equal("Someone", LinkedTabForm.Who("guest (…4b2c)"));
            Assert.Equal("Sam", LinkedTabForm.Who("Sam (…4b2c)"));

            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1, owner: "Guest", online: false));
            using var page = new Page(this, Feed(link));
            var opened = await page.Linked.OpenShareAsync(RelayShare);
            Assert.True(opened.Opened, opened.Said);
            Assert.Contains("Someone's app is offline. This chart updates when it is back.", opened.Said);
            Assert.DoesNotContain("Guest", opened.Said);
            Assert.DoesNotContain("Guest", page.Tabs.All[page.Tabs.Index].Link!.PersonName);
            Assert.Equal("Someone", page.Linked.FrontFollowed!.OwnerName);
        }

        [Fact]
        public async Task The_feed_tells_a_viewer_of_a_bad_snapshot_after_a_good_chart()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            var v = new Viewer();
            Assert.NotNull((await Feed(link).FollowAsync(RelayShare, v.Hooks)).Handle);

            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)).Replace("\"close\":[", "\"close\":[7,"), 2));
            link.Push(Owner(3, false));
            await Until(() => v.Owner.Count == 1);
            Assert.Equal(1, v.Refused);
        }

        [Fact]
        public async Task The_feed_tells_a_viewer_of_a_refused_update_or_snapshot_once_per_spell_and_not_before_a_chart()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            var v = new Viewer();
            Assert.NotNull((await Feed(link).FollowAsync(RelayShare, v.Hooks)).Handle);
            string bad = "{\"kind\":\"nope\",\"bars\":[]}";

            link.Push(Update(2, bad));
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)).Replace("\"close\":[", "\"close\":[7,"), 3));
            link.Push(Owner(4, false));
            await Until(() => v.Owner.Count == 1);
            Assert.Equal(1, v.Refused);

            // Before any chart: the first viewer is told "could not be shown", and no refusal is reported.
            var link2 = new ScriptLink();
            link2.Push(Snapshot(Json(ShareDocumentTests.Good(3)).Replace("\"close\":[", "\"close\":[7,"), 1));
            var v2 = new Viewer();
            var r = await Feed(link2).FollowAsync(RelayShare, v2.Hooks);
            Assert.Null(r.Handle);
            Assert.Equal(0, v2.Refused);
        }

        [Fact]
        public async Task A_stopped_or_taken_down_share_ends_the_tab_with_the_in_process_wording()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);

            link.Push("{\"type\":\"stopped\",\"seq\":2,\"takenDown\":false}");
            await Until(() => page.Said.Any(s => s.Message.Contains("stopped sharing")));
            await page.Linked.Settled();
            Assert.Contains(page.Said, s => s.Message == "Cody stopped sharing this chart. The tab stays, as your own chart.");
            Assert.Null(page.Tabs.FrontLink);
            Assert.False(_store.TryGetById(RelayShare, out _));
        }

        // ── the kept copy when a desktop share ends (F3) ─────────────────────────

        private static string RecipeJson()
        {
            var form = new TabConfiguration
            {
                Market = "Crypto", Provider = "Kraken", Symbol = "BTCUSDT", Timeframe = "1h",
                Series = new()
                {
                    new SeriesConfig { Id = "rsi-1", Name = "RSI 14", FriendlyName = "RSI 14", IndicatorCode = "RSI", Pane = "RSI", IsVisible = true },
                    new SeriesConfig { Id = "old-2", Name = "SMA 20", FriendlyName = "SMA 20", IndicatorCode = "SMA", Pane = "Main", IsVisible = true },
                },
            };
            return LinkedTabForm.Write(form);
        }

        private static string DocJson(bool loadable)
        {
            var d = ShareDocumentTests.Good(3);
            d.Instrument!.WebsiteLoadable = loadable;
            return Json(d);
        }

        [Fact]
        public async Task A_stopped_share_of_a_loadable_instrument_becomes_the_real_chart_with_the_owners_built_in_indicators()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(DocJson(true), 1, recipe: RecipeJson()));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);
            Assert.True(LinkedTabForm.TryRead(page.Tabs.Current, out var before, out _));
            Assert.Equal("Shared chart", before.Provider);

            link.Push("{\"type\":\"stopped\",\"seq\":2,\"takenDown\":false}");
            await Until(() => page.Said.Any(s => s.Message.Contains("stopped sharing")));
            await page.Linked.Settled();

            Assert.Contains(page.Said, s => s.Message == "Cody stopped sharing this chart. The tab stays, as your own chart.");
            Assert.Null(page.Tabs.FrontLink);
            Assert.True(LinkedTabForm.TryRead(page.Tabs.Current, out var after, out _));
            Assert.Equal(("Kraken", "BTCUSDT", "1h"), (after.Provider, after.Symbol, after.Timeframe));
            Assert.Equal(new[] { "rsi-1" }, after.Series!.Select(x => x.Id).ToArray());   // the one the owner still has
            Assert.DoesNotContain("Shared chart", page.Tabs.Current);
        }

        [Fact]
        public async Task A_stopped_share_of_an_instrument_the_website_cannot_load_keeps_its_bars_and_says_it_cannot_update()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(DocJson(false), 1, recipe: RecipeJson()));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);
            string was = page.Tabs.Current;

            link.Push("{\"type\":\"stopped\",\"seq\":2,\"takenDown\":false}");
            await Until(() => page.Said.Any(s => s.Message.Contains("stopped sharing")));
            await page.Linked.Settled();

            Assert.Contains(page.Said, s => s.Message == "Cody stopped sharing this chart. The tab keeps what you have seen, but it cannot update.");
            Assert.Null(page.Tabs.FrontLink);
            Assert.Equal(was, page.Tabs.Current);   // the last bars stay as they were
        }

        [Fact]
        public async Task A_share_that_stops_while_its_tab_is_behind_is_finished_when_the_tab_comes_to_the_front()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(DocJson(true), 1, recipe: RecipeJson()));
            var feed = Feed(link);
            using var page = new Page(this, feed);
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);
            var spy = new Viewer();
            Assert.NotNull((await feed.FollowAsync(RelayShare, spy.Hooks)).Handle);
            page.Tabs.OpenTab();
            await page.Linked.Settled();

            link.Push("{\"type\":\"stopped\",\"seq\":2,\"takenDown\":false}");
            await Until(() => spy.Ended.Count == 1);
            await page.Linked.Settled();
            // As an in-process share does, it is said at once, and names that it is another tab.
            Assert.Single(page.Said, s => s.Message == "Cody stopped sharing a chart you have open in another tab.");
            Assert.Equal(SpeechChannel.Interface, page.Said.Single(s => s.Message.Contains("another tab")).Channel);
            Assert.DoesNotContain(page.Said, s => s.Message == "Cody stopped sharing this chart. The tab stays, as your own chart.");

            Assert.True(page.Tabs.Front(RelayShare));
            await Until(() => page.Said.Any(s => s.Message == "Cody stopped sharing this chart. The tab stays, as your own chart."));
            Assert.Null(page.Tabs.FrontLink);
            Assert.True(LinkedTabForm.TryRead(page.Tabs.Current, out var after, out _));
            Assert.Equal("Kraken", after.Provider);
        }

        [Fact]
        public async Task Copy_to_my_charts_of_a_loadable_desktop_share_makes_the_real_chart()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(DocJson(true), 1, recipe: RecipeJson()));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);

            page.Linked.CopyToMyCharts();
            await page.Linked.Settled();

            Assert.Null(page.Tabs.FrontLink);
            Assert.True(LinkedTabForm.TryRead(page.Tabs.Current, out var after, out _));
            Assert.Equal(("Kraken", "BTCUSDT", "1h"), (after.Provider, after.Symbol, after.Timeframe));
            Assert.Equal(new[] { "rsi-1" }, after.Series!.Select(x => x.Id).ToArray());
            Assert.Contains(page.Said, s => s.Message == "Copied for this visit. Sign in to keep it.");
        }

        [Fact]
        public async Task Copy_to_my_charts_of_an_instrument_the_website_cannot_load_keeps_the_bars_and_says_so()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(DocJson(false), 1, recipe: RecipeJson()));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);
            string was = page.Tabs.Current;

            page.Linked.CopyToMyCharts();
            await page.Linked.Settled();

            Assert.Null(page.Tabs.FrontLink);
            Assert.Equal(was, page.Tabs.Current);
            Assert.Contains(page.Said, s => s.Message == "Copied for this visit. Sign in to keep it. It keeps what you have seen, but it cannot update.");
        }

        [Fact]
        public async Task A_restored_tab_that_drew_from_a_share_is_closed_and_the_person_is_told()
        {
            var link = new ScriptLink();
            var other = LinkedTabForm.Write(new TabConfiguration { Market = "Crypto", Provider = "Kraken", Symbol = "ETHUSDT", Timeframe = "1h" });
            string kept = LinkedTabForm.Write(SharedFeedForm.Build("BTCUSDT", ShareDocumentTests.Good(3)));
            using var page = new Page(this, Feed(link), other, kept);
            page.Tabs.Index = 1;

            page.Linked.TabsRestored();
            await page.Linked.Settled();

            Assert.Single(page.Tabs.All);
            Assert.Equal(other, page.Tabs.Current);
            Assert.Single(page.Said, s => s.Message == "This shared chart is no longer available.");
            Assert.Equal(SpeechChannel.Interface, page.Said.Single(s => s.Message == "This shared chart is no longer available.").Channel);
        }

        [Fact]
        public async Task A_restored_session_with_no_kept_share_copy_says_nothing_about_shared_charts()
        {
            var link = new ScriptLink();
            var other = LinkedTabForm.Write(new TabConfiguration { Market = "Crypto", Provider = "Kraken", Symbol = "ETHUSDT", Timeframe = "1h" });
            using var page = new Page(this, Feed(link), other);

            page.Linked.TabsRestored();
            await page.Linked.Settled();

            Assert.Single(page.Tabs.All);
            Assert.DoesNotContain(page.Said, s => s.Message.Contains("no longer available"));
        }

        [Fact]
        public async Task A_taken_down_share_closes_its_tab()
        {
            var link = new ScriptLink();
            link.Push(Snapshot(Json(ShareDocumentTests.Good(3)), 1));
            using var page = new Page(this, Feed(link));
            Assert.True((await page.Linked.OpenShareAsync(RelayShare)).Opened);

            link.Push("{\"type\":\"stopped\",\"seq\":2,\"takenDown\":true}");
            await Until(() => page.Said.Any(s => s.Message == "This chart was taken down. Its tab is closed."));
        }

        // ── the real relay, in process ───────────────────────────────────────────

        private sealed class TestLink(RelayTestHost h) : IRelayLink
        {
            public int Follows;
            public async Task<RelayRead> ReadAsync(string id, IReadOnlyDictionary<string, string> headers, CancellationToken ct)
            {
                using var client = h.Client();
                using var req = new HttpRequestMessage(HttpMethod.Get, "/internal/shares/" + id);
                foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
                using var resp = await client.SendAsync(req, ct);
                return new RelayRead((int)resp.StatusCode, resp.IsSuccessStatusCode ? await resp.Content.ReadAsStringAsync(ct) : "");
            }

            public async Task<IRelayFollowSocket> FollowAsync(string id, IReadOnlyDictionary<string, string> headers, CancellationToken ct)
            {
                Interlocked.Increment(ref Follows);
                var client = h.Factory.Server.CreateWebSocketClient();
                client.ConfigureRequest = r => { foreach (var (k, v) in headers) r.Headers[k] = v; };
                try { return new Sock(await client.ConnectAsync(new Uri("ws://localhost/internal/shares/" + id + "/follow"), ct)); }
                catch (InvalidOperationException) { throw new RelayRefusedException(404); }
            }

            private sealed class Sock(WebSocket ws) : IRelayFollowSocket
            {
                public async Task<string?> ReceiveAsync(CancellationToken ct)
                {
                    var buf = new byte[64 * 1024];
                    using var all = new MemoryStream();
                    while (true)
                    {
                        var r = await ws.ReceiveAsync(buf, ct);
                        if (r.MessageType == WebSocketMessageType.Close) return null;
                        all.Write(buf, 0, r.Count);
                        if (r.EndOfMessage) return Encoding.UTF8.GetString(all.ToArray());
                    }
                }
                public void Dispose() { try { ws.Abort(); } catch { } ws.Dispose(); }
            }
        }

        [Fact]
        public async Task A_chart_shared_to_the_real_relay_is_seen_on_the_website_with_its_updates()
        {
            using var h = new RelayTestHost();
            using var owner = await h.Owner();
            Assert.NotNull(owner);
            var doc = ShareDocumentTests.Good(3);
            doc.Id = "pending";
            string id = await owner!.Start(Json(doc));
            Assert.Equal(24, id.Length);

            var feed = Feed(new TestLink(h), h.Time, Config(RelayTestHost.Secret));
            var v = new Viewer();
            var r = await feed.FollowAsync(id, v.Hooks);
            Assert.True(r.Handle != null, r.Why);
            Assert.Equal("Cody", r.Current!.OwnerName);
            Assert.True(_store.TryGetById(id, out var first));
            Assert.Equal(3, first.Document.Bars!.Time!.Length);

            long t = doc.Bars!.Time![^1];
            string update = "{\"kind\":\"bars.upsert\",\"bars\":[{\"t\":\"" + DateTimeOffset.FromUnixTimeMilliseconds(t + 3_600_000).UtcDateTime.ToString("O")
                + "\",\"o\":5,\"h\":6,\"l\":4,\"c\":5.5,\"v\":2}]}";
            var ack = await owner.PublishUpdate(id, update);
            Assert.Equal("ack", ack["type"]!.GetValue<string>());

            await Until(() => v.Updates.Count == 1);
            Assert.True(_store.TryGetById(id, out var second));
            Assert.Equal(4, second.Document.Bars!.Time!.Length);
            Assert.Equal(5.5, second.Document.Bars.Close![3]);

            // Stopped at the desktop: the viewer is told.
            await owner.Stop(id);
            await Until(() => v.Ended.Count == 1);
            Assert.Equal("Cody stopped sharing this chart.", v.Ended[0]);
        }

        [Fact]
        public async Task The_real_relay_refuses_a_website_with_the_wrong_secret_and_the_viewer_is_told_it_is_unavailable()
        {
            using var h = new RelayTestHost();
            using var owner = await h.Owner();
            string id = await owner!.Start(Json(ShareDocumentTests.Good(3)));

            var feed = Feed(new TestLink(h), h.Time, Config("not-the-relay-secret-0123456789abcd"));
            var r = await feed.FollowAsync(id, new Viewer().Hooks);
            Assert.Null(r.Handle);
        }

        // ── one page ─────────────────────────────────────────────────────────────

        private sealed class Page : IDisposable
        {
            public Tabs Tabs { get; private set; } = null!;
            public LinkedChartsAttachment Linked { get; }
            public List<AnnouncementEvent> Said { get; } = new();
            private readonly EventBus _bus = new();

            public Page(RelayShareViewerTests t, RelayShareFeed? feed, params string[] forms)
            {
                Tabs = forms.Length == 0 ? new Tabs("") : new Tabs(forms);
                _bus.Subscribe<AnnouncementEvent>(e => { lock (Said) Said.Add(e); });
                var clock = TimeProvider.System;
                Linked = new LinkedChartsAttachment(
                    new SharedChartHub(clock, NullLogger<SharedChartHub>.Instance, new MemorySharedChartStore()),
                    new RemoteAssistHub(clock, NullLogger<RemoteAssistHub>.Instance),
                    NoLinkedPerson.Instance, Tabs, _bus, "https://accessibletrader.com/terminal/", clock, null, null, feed);
            }

            public void Dispose() { Linked.Dispose(); _bus.Dispose(); }
        }

        private sealed class Tabs : ILinkedTabSurface
        {
            private readonly Subject<object?> _changes = new();
            public List<(string Form, TabLink? Link)> All { get; } = new();
            public int Index { get; set; }
            public Tabs(params string[] forms) { foreach (var f in forms) All.Add((f, null)); }
            public string Current => All[Index].Form;
            public void Touch() => _changes.OnNext(null);
            public TabLink? FrontLink => All[Index].Link;
            public string FrontLabel => Current.Length == 0 ? "New Tab" : Sym(Current);
            private static string Sym(string json)
            {
                Assert.True(LinkedTabForm.TryRead(json, out var f, out var why), why);
                return f.Provider == "Shared chart" ? "BTCUSDT" : f.Symbol;
            }
            public string CaptureFront() => Current;
            public IReadOnlyList<string> LeftOut() => Array.Empty<string>();
            public void SetFrontLink(TabLink? link) { All[Index] = (Current, link); Touch(); }
            public void OpenTab() { All.Add(("", null)); Index = All.Count - 1; Touch(); }
            public int FrontIndex => Index;
            public bool IsApplying => false;
            public bool Front(string key)
            {
                int i = All.FindIndex(t => t.Link?.Key == key);
                if (i < 0) return false;
                Index = i; Touch(); return true;
            }
            public void Step(int delta) { Index = ((Index + delta) % All.Count + All.Count) % All.Count; Touch(); }
            public void FrontAt(int index) { Index = index; Touch(); }
            public void Unlink(string key)
            {
                for (int i = 0; i < All.Count; i++) if (All[i].Link?.Key == key) All[i] = (All[i].Form, null);
            }
            public void Close(string key)
            {
                int i = All.FindIndex(t => t.Link?.Key == key);
                if (i < 0) return;
                All.RemoveAt(i);
                if (Index >= All.Count) Index = Math.Max(0, All.Count - 1);
                Touch();
            }
            public void Remove(string key)
            {
                if (!Has(key)) return;
                if (All.Count == 1) All.Add(("", null));
                Close(key);
            }
            public bool Has(string key) => All.Any(t => t.Link?.Key == key);
            public IReadOnlyList<string> OwnedKeys() =>
                All.Where(t => t.Link is { Role: TabLinkRole.SharedOwner }).Select(t => t.Link!.Key).Distinct().ToList();
            public IReadOnlyList<string> Names() => All.Select(t => t.Form.Length == 0 ? "New Tab" : Sym(t.Form)).ToList();
            public bool FrontIsBlank => Current.Length == 0 && FrontLink == null;
            public Task<LinkedApplyOutcome> ApplyAsync(string json)
            {
                Assert.True(LinkedTabForm.TryRead(json, out var after, out var why), why);
                if (!LinkedTabForm.TryRead(Current, out var before, out _)) before = new TabConfiguration();
                All[Index] = (json, All[Index].Link);
                Touch();
                return Task.FromResult(new LinkedApplyOutcome(true, LinkedTabForm.Differences(before, after)));
            }
            public IObservable<object?> Changes(TimeSpan quiet) => _changes;
            public IReadOnlyList<int> KeptSharedFeedTabs() =>
                Enumerable.Range(0, All.Count).Where(i => All[i].Link == null && All[i].Form.Length > 0
                    && LinkedTabForm.TryRead(All[i].Form, out var f, out _) && f.Provider == "Shared chart").ToList();
            public void CloseAt(int index)
            {
                if (index < 0 || index >= All.Count) return;
                All.RemoveAt(index);
                if (All.Count == 0) All.Add(("", null));
                if (Index >= All.Count) Index = All.Count - 1;
                Touch();
            }
        }
    }
}
