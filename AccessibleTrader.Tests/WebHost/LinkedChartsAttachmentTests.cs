using System.Reactive.Subjects;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Enums;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.WebHost.Services.Sharing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.WebHost
{
    /// <summary>
    /// Shared charts piece 5: one page's attachment, two pages talking through the real hubs. The tab
    /// in front is shared or sent where its link says and nowhere else; nothing bounces back; a
    /// helper's new remote tab sends nothing until it holds the other person's chart; the helper's own
    /// tabs never reach the person helped; ending, a page closing and a second request each leave both
    /// pages as they should be, and every step is said on the channel the design gives it.
    /// </summary>
    public sealed class LinkedChartsAttachmentTests : IDisposable
    {
        private const string CodyId = "user-cody", SamId = "user-sam";

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = new(2026, 12, 29, 20, 0, 0, TimeSpan.Zero);
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private static string Form(string symbol = "BTCUSDT", string timeframe = "1h")
        {
            var form = new TabConfiguration { Provider = "Kraken", Symbol = symbol, Timeframe = timeframe, ChartStyle = PriceChartStyle.Candles };
            form.Series.Add(new SeriesConfig { Id = CoreSeriesIds.Candles, Name = "Candles", IndicatorCode = "CANDLES" });
            return LinkedTabForm.Write(form);
        }

        private static string Symbol(string json)
        {
            Assert.True(LinkedTabForm.TryRead(json, out var form, out var why), why);
            return form.Symbol;
        }

        /// <summary>A page's tabs, as plain forms.</summary>
        private sealed class Tabs : ILinkedTabSurface
        {
            private readonly Subject<object?> _changes = new();
            public List<(string Form, TabLink? Link)> All { get; } = new();
            public int Index { get; set; }
            public int Applied { get; private set; }

            public Tabs(params string[] forms)
            {
                foreach (var f in forms) All.Add((f, null));
            }

            public string Current => All[Index].Form;
            public void Touch() => _changes.OnNext(null);

            /// <summary>The person changes the tab in front.</summary>
            public void Edit(string form)
            {
                All[Index] = (form, All[Index].Link);
                Touch();
            }

            public TabLink? FrontLink => All[Index].Link;
            public string FrontLabel => Current.Length == 0 ? "New Tab" : Symbol(Current);
            public string CaptureFront() => Current;
            public IReadOnlyList<string> LeftOut() => Array.Empty<string>();
            public void SetFrontLink(TabLink? link) { All[Index] = (Current, link); Touch(); }
            // A new tab is a real chart (the default one), not a blank: it would cross if sent.
            public void OpenTab() { All.Add((Form("BTCUSDT", "1d"), null)); Index = All.Count - 1; Touch(); }
            public int FrontIndex => Index;
            public bool IsApplying => false;

            public bool Front(string key)
            {
                int i = All.FindIndex(t => t.Link?.Key == key);
                if (i < 0) return false;
                Index = i;
                Touch();
                return true;
            }

            public void Step(int delta) { Index = ((Index + delta) % All.Count + All.Count) % All.Count; Touch(); }
            public void FrontAt(int index) { Index = index; Touch(); }

            public void Unlink(string key)
            {
                for (int i = 0; i < All.Count; i++)
                    if (All[i].Link?.Key == key) All[i] = (All[i].Form, null);
            }

            public void Close(string key)
            {
                int i = All.FindIndex(t => t.Link?.Key == key);
                if (i < 0) return;
                All.RemoveAt(i);
                if (Index >= All.Count) Index = All.Count - 1;
                Touch();
            }

            public void Remove(string key)
            {
                if (!Has(key)) return;
                if (All.Count == 1) { All.Add(("", null)); }
                Close(key);
            }

            public bool Has(string key) => All.Any(t => t.Link?.Key == key);

            public IReadOnlyList<string> OwnedKeys() =>
                All.Where(t => t.Link is { Role: TabLinkRole.SharedOwner }).Select(t => t.Link!.Key).Distinct().ToList();

            /// <summary>Closed, a page reading its tab names waits: a choice held on the way to this person.</summary>
            public ManualResetEventSlim NamesGate { get; } = new(true);

            public IReadOnlyList<string> Names()
            {
                Assert.True(NamesGate.Wait(TimeSpan.FromSeconds(10)));
                return All.Select(t => t.Form.Length == 0 ? "New Tab" : Symbol(t.Form)).ToList();
            }

            /// <summary>The person closes tab <paramref name="index"/> with their own keys.</summary>
            public void CloseAt(int index)
            {
                All.RemoveAt(index);
                if (Index >= index) Index = Math.Max(0, Index - 1);   // the tab before takes the front
                Touch();
            }

            /// <summary>The front tab is an empty one (a first visit, before any chart).</summary>
            public bool FrontIsBlank => Current.Length == 0 && FrontLink == null;

            public Task<LinkedApplyOutcome> ApplyAsync(string json)
            {
                Assert.True(LinkedTabForm.TryRead(json, out var after, out var why), why);
                if (!LinkedTabForm.TryRead(Current, out var before, out _)) before = new TabConfiguration();
                All[Index] = (json, All[Index].Link);
                Applied++;
                Touch();   // as the real tabs do: an applied form is a change like any other
                return Task.FromResult(new LinkedApplyOutcome(true, LinkedTabForm.Differences(before, after)));
            }

            public IObservable<object?> Changes(TimeSpan quiet) => _changes;
        }

        private sealed class Person(string? id, string? name) : ILinkedPerson
        {
            public string? UserId => id;
            public Task<string?> DisplayNameAsync() => Task.FromResult(name);
        }

        /// <summary>One browser page: its tabs, what it heard, and its attachment.</summary>
        private sealed class Page : IDisposable
        {
            public Tabs Tabs { get; }
            public LinkedChartsAttachment Linked { get; }
            public List<AnnouncementEvent> Said { get; } = new();
            public List<OpenRemoteAssistEvent> RemoteOpens { get; } = new();
            /// <summary>How many times the page saved its session at once.</summary>
            public int Saves { get; private set; }
            public int RemoteDialogOpened => RemoteOpens.Count;
            private readonly EventBus _bus = new();

            public Page(LinkedChartsAttachmentTests test, string? id, string? name, Tabs tabs)
            {
                Tabs = tabs;
                _bus.Subscribe<AnnouncementEvent>(Said.Add);
                _bus.Subscribe<OpenRemoteAssistEvent>(RemoteOpens.Add);
                Linked = new LinkedChartsAttachment(test._shares, test._remote, new Person(id, name), tabs, _bus,
                    "https://accessibletrader.com/terminal/", test._clock, test._reports, () => Saves++);
            }

            public IEnumerable<string> Heard(SpeechChannel channel) =>
                Said.Where(s => (s.Channel ?? SpeechChannel.Chart) == channel).Select(s => s.Message);

            public void Dispose()
            {
                Linked.Dispose();
                _bus.Dispose();
            }
        }

        private readonly Clock _clock = new();
        private SharedChartReports? _reports;
        private readonly SharedChartHub _shares;
        private readonly RemoteAssistHub _remote;
        private readonly List<Page> _pages = new();

        public LinkedChartsAttachmentTests()
        {
            _shares = new SharedChartHub(_clock, NullLogger<SharedChartHub>.Instance, new MemorySharedChartStore());
            _remote = new RemoteAssistHub(_clock, NullLogger<RemoteAssistHub>.Instance);
        }

        public void Dispose()
        {
            foreach (var p in _pages) p.Dispose();
        }

        private Page Open(string? id, string? name, params string[] forms)
        {
            var page = new Page(this, id, name, new Tabs(forms.Length == 0 ? new[] { Form() } : forms));
            _pages.Add(page);
            return page;
        }

        /// <summary>The page goes away (a reload, the browser closed); its tabs are as saved.</summary>
        private void Leave(Page page)
        {
            _pages.Remove(page);
            page.Dispose();
        }

        /// <summary>A page whose tabs came back from the saved session, each with its link.</summary>
        private Page Reopen(string? id, string? name, params (string Form, TabLink? Link)[] tabs)
        {
            var page = Open(id, name, tabs.Select(t => t.Form).ToArray());
            for (int i = 0; i < tabs.Length; i++) page.Tabs.All[i] = tabs[i];
            page.Linked.TabsRestored();
            return page;
        }

        private static TabLink Owner(string key) => new(TabLinkRole.SharedOwner, key, "");

        /// <summary>Lets every page run what it was told, until nothing more comes.</summary>
        private async Task Settle()
        {
            for (int round = 0; round < 4; round++)
                foreach (var p in _pages) await p.Linked.Settled();
        }

        // ── Shared charts ──────────────────────────────────────────────────────

        [Fact]
        public async Task Sharing_marks_the_front_tab_gives_its_link_and_sends_each_change_to_viewers_once()
        {
            var cody = Open(CodyId, "Cody");
            Assert.Null(await cody.Linked.StartSharingAsync());
            var link = Assert.IsType<TabLink>(cody.Tabs.FrontLink);
            Assert.Equal(TabLinkRole.SharedOwner, link.Role);
            Assert.Equal($"https://accessibletrader.com/terminal/s/{link.Key}", cody.Linked.FrontShare!.Link);

            var seen = new List<SharedChartUpdate>();
            using var follow = _shares.Follow(link.Key, seen.Add, _ => { }, out _, out _);
            Assert.Equal(1, cody.Linked.FrontShare!.Viewers);

            cody.Tabs.Edit(Form("ETHUSDT"));
            await Settle();
            Assert.Equal("ETHUSDT", Symbol(Assert.Single(seen).Json));

            // Nothing new: nothing sent, nothing logged.
            cody.Tabs.Touch();
            await Settle();
            Assert.Single(seen);
            Assert.Equal(2, cody.Linked.FrontLog().Count);
            Assert.Equal(_clock.Now, cody.Linked.FrontShare!.ChangedAt);
        }

        [Fact]
        public async Task Ticks_that_change_nothing_never_use_up_the_owners_changes()
        {
            // The real tabs fire on every price tick; only a real change may count against the limit.
            var cody = Open(CodyId, "Cody");
            Assert.Null(await cody.Linked.StartSharingAsync());
            for (int i = 0; i < SharedChartHub.MaxChangesPerWindow * 2; i++) cody.Tabs.Touch();
            await Settle();

            cody.Tabs.Edit(Form("ETHUSDT"));
            await Settle();
            Assert.DoesNotContain(cody.Heard(SpeechChannel.Interface), s => s.StartsWith("Changes are coming too fast"));
            Assert.Equal(2, cody.Linked.FrontLog().Count);
        }

        [Fact]
        public async Task Only_the_shared_tab_is_sent_not_the_owners_other_tabs()
        {
            var cody = Open(CodyId, "Cody", Form(), Form("SOLUSDT"));
            Assert.Null(await cody.Linked.StartSharingAsync());
            string id = cody.Tabs.FrontLink!.Key;
            var seen = new List<SharedChartUpdate>();
            using var follow = _shares.Follow(id, seen.Add, _ => { }, out _, out _);
            // The page runs each sync on its own thread between changes; here they run on the
            // pool, so the sync sharing queued must finish before the switch (a race seen 3 in 15).
            await Settle();

            cody.Tabs.FrontAt(1);
            cody.Tabs.Edit(Form("XRPUSDT"));
            await Settle();
            Assert.Empty(seen);
            Assert.Null(cody.Linked.FrontShare);
        }

        [Fact]
        public async Task Stopping_ends_the_link_for_viewers_and_a_new_link_replaces_the_old_one()
        {
            var cody = Open(CodyId, "Cody");
            Assert.Null(await cody.Linked.StartSharingAsync());
            string first = cody.Tabs.FrontLink!.Key;

            Assert.Null(await cody.Linked.NewLinkAsync());
            string second = cody.Tabs.FrontLink!.Key;
            Assert.NotEqual(first, second);
            Assert.Null(_shares.Follow(first, _ => { }, _ => { }, out _, out _));

            var ended = new List<string>();
            using var follow = _shares.Follow(second, _ => { }, ended.Add, out _, out _);
            cody.Linked.StopSharing();
            Assert.Null(cody.Tabs.FrontLink);
            Assert.Equal(new[] { "Cody stopped sharing this chart." }, ended);
            Assert.Empty(_shares.SharesOf(CodyId));
        }

        // ── A share belongs to its tab (Cody 2026-12-29) ───────────────────────

        [Fact]
        public async Task Closing_the_shared_tab_stops_its_share_even_under_a_new_link()
        {
            var cody = Open(CodyId, "Cody", Form(), Form("SOLUSDT"));
            Assert.Null(await cody.Linked.StartSharingAsync());
            Assert.Null(await cody.Linked.NewLinkAsync());
            string id = cody.Tabs.FrontLink!.Key;
            var ended = new List<string>();
            using var follow = _shares.Follow(id, _ => { }, ended.Add, out _, out _);

            cody.Tabs.Close(id);
            await Settle();

            Assert.Equal(new[] { "Cody stopped sharing this chart." }, ended);
            Assert.Empty(_shares.SharesOf(CodyId));
            Assert.Contains("Stopped sharing a chart: its tab is gone. Its link no longer works.", cody.Heard(SpeechChannel.Interface));
        }

        [Fact]
        public async Task A_reload_or_signing_out_keeps_the_share_and_the_restored_tab_sends_to_it_again()
        {
            var cody = Open(CodyId, "Cody");
            Assert.Null(await cody.Linked.StartSharingAsync());
            string id = cody.Tabs.FrontLink!.Key;
            Assert.Equal(1, cody.Saves);   // saved with its tab at once, so a quick reload finds it
            var seen = new List<SharedChartUpdate>();
            var ended = new List<string>();
            using var follow = _shares.Follow(id, seen.Add, ended.Add, out _, out _);

            // The reloaded page restores the tab before the old page has closed (Blazor keeps
            // it a few minutes): both hold the share, and the old one closing leaves it held.
            var back = Reopen(CodyId, "Cody", (Form(), Owner(id)));
            await Settle();
            Leave(cody);
            Assert.Equal(Owner(id), back.Tabs.FrontLink);

            // Another page of his opening now stops nothing: the reloaded page still holds it.
            var second = Reopen(CodyId, "Cody", (Form("XRPUSDT"), null));
            await Settle();
            Assert.Equal(new[] { id }, _shares.SharesOf(CodyId));

            // Signed out: no page of Cody's holds the share now, and a guest's page opening has
            // none of his tabs and stops nothing of his.
            Leave(back);
            Leave(second);
            Reopen(null, null, (Form("XRPUSDT"), null));
            await Settle();
            Assert.Equal(new[] { id }, _shares.SharesOf(CodyId));

            // Signed in again, the tab comes back still shared; another page of his opening
            // while that one holds the share stops nothing either.
            var again = Reopen(CodyId, "Cody", (Form(), Owner(id)));
            await Settle();
            Reopen(CodyId, "Cody", (Form("XRPUSDT"), null));
            await Settle();
            Assert.Equal(new[] { id }, _shares.SharesOf(CodyId));

            again.Tabs.Edit(Form("ETHUSDT"));
            await Settle();
            Assert.Equal("ETHUSDT", Symbol(Assert.Single(seen).Json));
            Assert.Empty(ended);
            Assert.Empty(again.Heard(SpeechChannel.Interface));
        }

        [Fact]
        public async Task A_share_whose_tab_did_not_come_back_stops_once_no_open_page_holds_it()
        {
            var cody = Open(CodyId, "Cody", Form(), Form("SOLUSDT"));
            Assert.Null(await cody.Linked.StartSharingAsync());
            string id = cody.Tabs.FrontLink!.Key;
            cody.Tabs.FrontAt(1);   // the shared tab behind: it is still held

            // A second page of Cody's, or the new page while the old one has not closed yet.
            var other = Reopen(CodyId, "Cody", (Form("ETHUSDT"), null));
            await Settle();
            Assert.Equal(new[] { id }, _shares.SharesOf(CodyId));
            Assert.Empty(other.Heard(SpeechChannel.Interface));

            Leave(cody);
            var later = Reopen(CodyId, "Cody", (Form("ETHUSDT"), null));
            await Settle();
            Assert.Empty(_shares.SharesOf(CodyId));
            Assert.Contains("Stopped sharing a chart whose tab did not come back. Its link no longer works.",
                later.Heard(SpeechChannel.Interface));
        }

        [Fact]
        public async Task A_restored_tab_whose_share_ended_or_is_someone_elses_is_an_ordinary_tab_again()
        {
            var sam = Open(SamId, "Sam");
            Assert.Null(await sam.Linked.StartSharingAsync());
            string sams = sam.Tabs.FrontLink!.Key;

            var cody = Reopen(CodyId, "Cody", (Form(), Owner(sams)), (Form("ETHUSDT"), Owner("endedlink123")));
            await Settle();

            Assert.All(cody.Tabs.All, t => Assert.Null(t.Link));
            Assert.Equal(new[] { sams }, _shares.SharesOf(SamId));   // Sam's share is untouched
            Assert.Contains("2 tabs you shared before are no longer shared: their links had ended.",
                cody.Heard(SpeechChannel.Interface));
        }

        [Fact]
        public async Task Sharing_is_refused_without_an_account_and_on_someone_elses_chart()
        {
            var guest = Open(null, null);
            Assert.Equal(LinkedChartsAttachment.SignIn, await guest.Linked.StartSharingAsync());

            var cody = Open(CodyId, "Cody");
            cody.Tabs.SetFrontLink(new TabLink(TabLinkRole.SharedViewer, "abc", "Sam"));
            Assert.Contains("someone else's chart", await cody.Linked.StartSharingAsync());
            cody.Tabs.SetFrontLink(new TabLink(TabLinkRole.RemoteHelper, "abc", "Sam"));
            Assert.Contains("Only they can share it", await cody.Linked.StartSharingAsync());
            Assert.Empty(_shares.SharesOf(CodyId));
        }

        // ── Following a shared chart (piece 6) ─────────────────────────────────

        /// <summary>Report mail, kept instead of sent.</summary>
        private sealed class Mailbox : AccessibleTrader.WebHost.Account.IAccountEmailSender
        {
            public List<(string To, string Subject, string Body)> Sent { get; } = new();
            public bool Works { get; set; } = true;
            public bool IsConfigured => true;
            public Task<bool> SendAsync(string to, string subject, string body, CancellationToken ct = default)
            {
                if (Works) Sent.Add((to, subject, body));
                return Task.FromResult(Works);
            }
        }

        private Mailbox Reporting()
        {
            var mail = new Mailbox();
            var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
            _reports = new SharedChartReports(mail, config, _clock, NullLogger<SharedChartReports>.Instance);
            return mail;
        }

        [Fact]
        public async Task A_report_mails_the_sites_owner_with_the_link_and_a_page_sends_three_an_hour()
        {
            var mail = Reporting();
            var (_, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", "");
            Assert.True((await sam.Linked.OpenShareAsync(key)).Opened);

            var first = await sam.Linked.ReportAsync("Misleading", "Says it is\nguaranteed.\u0007");
            Assert.Equal(new SharedReportOutcome(true, SharedChartReports.Sent), first);
            var (to, subject, body) = Assert.Single(mail.Sent);
            Assert.Equal("support@accessibletrader.com", to);
            Assert.Equal("Shared chart reported: Misleading", subject);
            Assert.DoesNotContain(key, subject, StringComparison.Ordinal);
            Assert.Contains("Details: Says it is guaranteed.\uFFFD", body, StringComparison.Ordinal);
            Assert.Contains($"Link: https://accessibletrader.com/terminal/s/{key}", body, StringComparison.Ordinal);
            Assert.Contains($"shared by Cody (account {CodyId})", body, StringComparison.Ordinal);
            Assert.Contains($"Reported by: account {SamId}", body, StringComparison.Ordinal);
            Assert.Contains($"curl -X POST http://127.0.0.1:5150/admin/shares/{key}/takedown", body, StringComparison.Ordinal);

            Assert.True((await sam.Linked.ReportAsync("Spam", null)).Sent);
            Assert.True((await sam.Linked.ReportAsync("Other", "")).Sent);
            Assert.Equal(new SharedReportOutcome(false, SharedChartReports.TooMany), await sam.Linked.ReportAsync("Spam", null));
            Assert.Equal(3, mail.Sent.Count);

            _clock.Now = _clock.Now.AddHours(1);
            Assert.True((await sam.Linked.ReportAsync("Spam", null)).Sent);
        }

        [Fact]
        public async Task A_report_is_refused_off_a_followed_chart_for_an_unknown_reason_and_when_mail_fails()
        {
            var mail = Reporting();
            var (_, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam");

            Assert.False((await sam.Linked.ReportAsync("Spam", null)).Sent);   // Sam's own chart in front
            sam.Linked.Report();
            Assert.Contains("Report works on a shared chart you are following.", sam.Heard(SpeechChannel.Interface));

            Assert.True((await sam.Linked.OpenShareAsync(key)).Opened);
            Assert.Equal(new SharedReportOutcome(false, "Choose a reason."), await sam.Linked.ReportAsync("Boring", null));
            mail.Works = false;
            Assert.Equal(new SharedReportOutcome(false, SharedChartReports.Failed), await sam.Linked.ReportAsync("Spam", null));
            Assert.Empty(mail.Sent);
        }

        [Fact]
        public async Task A_guests_report_says_so_and_long_details_are_cut()
        {
            var mail = Reporting();
            var (_, key) = await Shared(Form("ETHUSDT"));
            var guest = Open(null, null, "");
            Assert.True((await guest.Linked.OpenShareAsync(key)).Opened);

            Assert.True((await guest.Linked.ReportAsync("Other", new string('x', 5000))).Sent);
            string body = Assert.Single(mail.Sent).Body;
            Assert.Contains("Reported by: a guest", body, StringComparison.Ordinal);
            Assert.Contains("Details: " + new string('x', SharedChartReports.MaxDetails) + Environment.NewLine, body, StringComparison.Ordinal);
        }

        [Fact]
        public async Task The_site_sends_at_most_fifty_reports_a_day_however_many_pages_send_them()
        {
            var mail = Reporting();
            var (_, key) = await Shared(Form("ETHUSDT"));
            int pages = SharedChartReports.PerDay / LinkedChartsAttachment.ReportsPerHour + 1;
            int refused = 0;
            for (int i = 0; i < pages; i++)
            {
                var p = Open($"user-{i}", $"P{i}", "");
                Assert.True((await p.Linked.OpenShareAsync(key)).Opened);
                for (int r = 0; r < LinkedChartsAttachment.ReportsPerHour; r++)
                    if ((await p.Linked.ReportAsync("Spam", null)).Said == SharedChartReports.TooMany) refused++;
            }
            Assert.Equal(SharedChartReports.PerDay, mail.Sent.Count);
            Assert.Equal(pages * LinkedChartsAttachment.ReportsPerHour - SharedChartReports.PerDay, refused);
        }

        /// <summary>Cody shares his front tab; the link's key.</summary>
        private async Task<(Page Cody, string Key)> Shared(string form)
        {
            var cody = Open(CodyId, "Cody", form);
            Assert.Null(await cody.Linked.StartSharingAsync());
            return (cody, cody.Tabs.FrontLink!.Key);
        }

        [Fact]
        public async Task A_link_opens_in_the_empty_first_tab_read_only_and_says_whose_it_is_and_when_it_changed()
        {
            var (cody, key) = await Shared(Form("ETHUSDT"));
            _clock.Now = _clock.Now.AddMinutes(12);
            var sam = Open(SamId, "Sam", "");

            var opened = await sam.Linked.OpenShareAsync(key);

            Assert.True(opened.Opened);
            Assert.Equal("Cody's shared chart, ETHUSDT. Read only. Last changed 12 minutes ago, at 20:00 UTC.", opened.Said);
            var tab = Assert.Single(sam.Tabs.All);
            Assert.Equal(new TabLink(TabLinkRole.SharedViewer, key, "Cody"), tab.Link);
            Assert.Equal("ETHUSDT", Symbol(tab.Form));
            Assert.Equal(new LinkedFollowPanel("Cody", cody.Linked.FrontShare!.ChangedAt), sam.Linked.FrontFollowed);
            Assert.Equal(1, cody.Linked.FrontShare!.Viewers);
            Assert.Empty(sam.Said);   // startup says it, in the greeting
        }

        [Fact]
        public async Task A_link_opens_beside_a_chart_already_there_and_never_replaces_it()
        {
            var (_, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", Form("SOLUSDT"));

            Assert.True((await sam.Linked.OpenShareAsync(key)).Opened);

            Assert.Equal(2, sam.Tabs.All.Count);
            Assert.Equal("SOLUSDT", Symbol(sam.Tabs.All[0].Form));
            Assert.Null(sam.Tabs.All[0].Link);
            Assert.Equal(1, sam.Tabs.Index);
            Assert.Equal("ETHUSDT", Symbol(sam.Tabs.Current));
        }

        [Fact]
        public async Task The_owners_changes_reach_the_tab_in_front_and_are_said_on_the_chart_channel()
        {
            var (cody, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", "");
            await sam.Linked.OpenShareAsync(key);

            _clock.Now = _clock.Now.AddMinutes(1);
            cody.Tabs.Edit(Form("ETHUSDT", "4h"));
            await Settle();

            Assert.Equal(LinkedTabForm.Write(ReadForm(Form("ETHUSDT", "4h"))), LinkedTabForm.Write(ReadForm(sam.Tabs.Current)));
            var said = Assert.Single(sam.Heard(SpeechChannel.Chart));
            Assert.StartsWith("Cody ", said);
            Assert.Empty(sam.Heard(SpeechChannel.Interface));
            Assert.Equal(_clock.Now, sam.Linked.FrontFollowed!.ChangedAt);
            // Applying it is not Sam's change: nothing goes back to Cody.
            Assert.Equal(2, cody.Linked.FrontLog().Count);
        }

        [Fact]
        public async Task A_change_while_the_tab_is_behind_waits_and_is_said_once_on_coming_back()
        {
            var (cody, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", Form("SOLUSDT"));
            await sam.Linked.OpenShareAsync(key);
            sam.Tabs.FrontAt(0);
            await Settle();
            int applied = sam.Tabs.Applied;

            cody.Tabs.Edit(Form("ETHUSDT", "4h"));
            await Settle();
            Assert.Equal(applied, sam.Tabs.Applied);
            Assert.Equal("SOLUSDT", Symbol(sam.Tabs.Current));
            Assert.Empty(sam.Said);

            sam.Tabs.FrontAt(1);
            await Settle();
            Assert.Equal("4h", ReadForm(sam.Tabs.Current).Timeframe);
            var said = Assert.Single(sam.Heard(SpeechChannel.Chart));
            Assert.StartsWith("While you were away, Cody ", said);

            sam.Tabs.FrontAt(0);
            sam.Tabs.FrontAt(1);
            await Settle();
            Assert.Single(sam.Heard(SpeechChannel.Chart));
        }

        [Fact]
        public async Task Opening_the_same_link_again_goes_to_its_tab_and_opens_no_second()
        {
            var (_, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", Form("SOLUSDT"));
            await sam.Linked.OpenShareAsync(key);

            Assert.Equal(new SharedOpen(true, "Already open. ETHUSDT, Cody's chart, read only."), await sam.Linked.OpenShareAsync(key));
            sam.Tabs.FrontAt(0);
            Assert.Equal(new SharedOpen(true, "Already open."), await sam.Linked.OpenShareAsync(key));
            Assert.Equal(1, sam.Tabs.Index);
            Assert.Equal(2, sam.Tabs.All.Count);
        }

        [Fact]
        public async Task A_link_that_is_not_shared_opens_nothing_and_says_why()
        {
            var sam = Open(SamId, "Sam", Form("SOLUSDT"));
            var opened = await sam.Linked.OpenShareAsync("NoSuchLinkAtAll000000");
            Assert.False(opened.Opened);
            Assert.EndsWith(" No tab was opened.", opened.Said);
            Assert.Single(sam.Tabs.All);
            Assert.Null(sam.Linked.FrontFollowed);
        }

        [Fact]
        public async Task A_page_follows_at_most_five_shared_charts()
        {
            var sam = Open(SamId, "Sam", Form("SOLUSDT"));
            for (int i = 0; i <= LinkedChartsAttachment.MaxFollows; i++)
            {
                var owner = Open($"user-{i}", $"Owner{i}", Form("ETHUSDT"));
                Assert.Null(await owner.Linked.StartSharingAsync());
                var opened = await sam.Linked.OpenShareAsync(owner.Tabs.FrontLink!.Key);
                if (i < LinkedChartsAttachment.MaxFollows) Assert.True(opened.Opened, opened.Said);
                else Assert.Equal(new SharedOpen(false, LinkedChartsAttachment.TooManyFollows), opened);
            }
            Assert.Equal(1 + LinkedChartsAttachment.MaxFollows, sam.Tabs.All.Count);
        }

        [Fact]
        public async Task Closing_a_followed_tab_stops_following_it()
        {
            var (cody, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", Form("SOLUSDT"));
            await sam.Linked.OpenShareAsync(key);
            Assert.Equal(1, cody.Linked.FrontShare!.Viewers);

            sam.Tabs.Close(key);
            await Settle();
            Assert.Equal(0, cody.Linked.FrontShare!.Viewers);
        }

        [Fact]
        public async Task When_the_owner_stops_the_tab_stays_as_the_viewers_own_chart()
        {
            var (cody, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", Form("SOLUSDT"));
            await sam.Linked.OpenShareAsync(key);

            cody.Linked.StopSharing();
            await Settle();

            Assert.Equal(2, sam.Tabs.All.Count);
            Assert.Null(sam.Tabs.FrontLink);
            Assert.Equal("ETHUSDT", Symbol(sam.Tabs.Current));
            Assert.Null(sam.Linked.FrontFollowed);
            Assert.Equal(new[] { "Cody stopped sharing this chart. The tab stays, as your own chart." }, sam.Heard(SpeechChannel.Interface));
        }

        [Fact]
        public async Task A_chart_taken_down_leaves_nothing_of_it_even_as_the_only_tab()
        {
            var (_, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", "");
            await sam.Linked.OpenShareAsync(key);

            Assert.True(_shares.TakeDown(key));
            await Settle();

            var left = Assert.Single(sam.Tabs.All);
            Assert.Equal("", left.Form);
            Assert.Null(left.Link);
            Assert.Equal(new[] { "This chart was taken down. Its tab is closed." }, sam.Heard(SpeechChannel.Interface));
        }

        [Theory]
        [InlineData(SamId, "Copied to your charts. This tab is now yours to edit.")]
        [InlineData(null, "Copied for this visit. Sign in to keep it.")]
        public async Task Copying_makes_the_tab_the_viewers_own_and_stops_following(string? viewer, string said)
        {
            var (cody, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(viewer, viewer == null ? null : "Sam", Form("SOLUSDT"));
            await sam.Linked.OpenShareAsync(key);

            sam.Linked.CopyToMyCharts();
            await Settle();
            Assert.Equal(new[] { said }, sam.Heard(SpeechChannel.Interface));
            Assert.Null(sam.Tabs.FrontLink);
            Assert.Equal(0, cody.Linked.FrontShare!.Viewers);

            cody.Tabs.Edit(Form("ETHUSDT", "4h"));
            await Settle();
            Assert.Equal("1h", ReadForm(sam.Tabs.Current).Timeframe);
        }

        [Fact]
        public async Task The_strip_is_told_when_another_tab_comes_to_the_front_and_not_on_an_edit()
        {
            // Lead rule 9: the strip shows, goes or shows another chart as the tab in front changes.
            var (_, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", Form("SOLUSDT"));
            await sam.Linked.OpenShareAsync(key);
            await Settle();
            int told = 0;
            sam.Linked.Changed += () => told++;

            sam.Tabs.FrontAt(0);
            await Settle();
            Assert.Equal(1, told);
            Assert.Null(sam.Linked.FrontFollowed);

            sam.Tabs.Edit(Form("SOLUSDT", "4h"));
            await Settle();
            Assert.Equal(1, told);

            sam.Tabs.FrontAt(1);
            await Settle();
            Assert.Equal(2, told);
            Assert.Equal("Cody", sam.Linked.FrontFollowed?.OwnerName);
        }

        [Fact]
        public async Task A_page_closing_stops_every_follow()
        {
            var (cody, key) = await Shared(Form("ETHUSDT"));
            var sam = Open(SamId, "Sam", "");
            await sam.Linked.OpenShareAsync(key);
            sam.Dispose();
            _pages.Remove(sam);
            Assert.Equal(0, cody.Linked.FrontShare!.Viewers);
        }

        private static TabConfiguration ReadForm(string json)
        {
            Assert.True(LinkedTabForm.TryRead(json, out var form, out var why), why);
            return form;
        }

        // ── Remote assistance ──────────────────────────────────────────────────

        /// <summary>Sam asks, Cody gives the ID, Sam allows: both pages connected.</summary>
        private async Task<(Page Sam, Page Cody)> Connected(string[]? samTabs = null)
        {
            var sam = Open(SamId, "Sam", samTabs ?? new[] { Form("ETHUSDT") });
            var cody = Open(CodyId, "Cody", Form("BTCUSDT"));
            Assert.Null(await sam.Linked.AskForHelpAsync());
            string id = sam.Linked.Remote.Id!;
            Assert.StartsWith("Waiting for Sam (", await cody.Linked.HelpAsync(id));
            await Settle();
            Assert.Equal(RemoteStage.AllowOrDeny, sam.Linked.Remote.Stage);
            Assert.Equal(1, sam.RemoteDialogOpened);
            sam.Linked.Answer(allow: true);
            await Settle();
            return (sam, cody);
        }

        [Fact]
        public async Task Once_allowed_the_helper_gets_a_remote_tab_holding_the_other_persons_chart()
        {
            var (sam, cody) = await Connected();

            Assert.Equal(RemoteStage.Connected, sam.Linked.Remote.Stage);
            Assert.Equal(RemoteStage.Connected, cody.Linked.Remote.Stage);
            Assert.True(cody.Linked.Remote.Helping);
            Assert.Equal(2, cody.Tabs.All.Count);
            var link = Assert.IsType<TabLink>(cody.Tabs.FrontLink);
            Assert.Equal(TabLinkRole.RemoteHelper, link.Role);
            Assert.Equal("Sam", link.PersonName);
            Assert.Equal("ETHUSDT", Symbol(cody.Tabs.Current));

            // The helper's new, empty tab never reached Sam's chart.
            Assert.Equal("ETHUSDT", Symbol(sam.Tabs.Current));
            Assert.Equal(0, sam.Tabs.Applied);
            Assert.Equal("BTCUSDT", Symbol(cody.Tabs.All[0].Form));

            Assert.Contains(sam.Heard(SpeechChannel.Interface), s => s.StartsWith("Cody (") && s.Contains("can control your chart"));
            Assert.Contains(cody.Heard(SpeechChannel.Interface), s => s.StartsWith("Connected to Sam ("));
            // The ask is the dialog's own words, never said as well (heard once).
            Assert.DoesNotContain(sam.Heard(SpeechChannel.Interface), s => s.Contains("wants to control"));
            Assert.Contains(sam.RemoteOpens, e => !e.ConfirmEnd);
        }

        [Fact]
        public async Task A_change_on_the_remote_tab_reaches_the_other_chart_and_theirs_comes_back_without_bouncing()
        {
            var (sam, cody) = await Connected();

            cody.Tabs.Edit(Form("SOLUSDT"));
            await Settle();
            Assert.Equal("SOLUSDT", Symbol(sam.Tabs.Current));
            Assert.Contains(sam.Heard(SpeechChannel.Chart), s => s.StartsWith("Cody "));
            Assert.Equal(1, sam.Tabs.Applied);

            sam.Tabs.Edit(Form("SOLUSDT", "4h"));
            await Settle();
            Assert.Equal("4h", ReadTimeframe(cody.Tabs.Current));
            Assert.Contains(cody.Heard(SpeechChannel.Chart), s => s.StartsWith("Sam "));

            // Each applied once: nothing was sent back after being applied.
            Assert.Equal(1, sam.Tabs.Applied);
            Assert.Equal(2, cody.Tabs.Applied);
        }

        private static string ReadTimeframe(string json)
        {
            Assert.True(LinkedTabForm.TryRead(json, out var form, out _));
            return form.Timeframe;
        }

        [Fact]
        public async Task The_helpers_own_tabs_never_reach_the_person_helped()
        {
            var (sam, cody) = await Connected();

            cody.Tabs.FrontAt(0);
            cody.Tabs.Edit(Form("DOGEUSDT"));
            await Settle();
            Assert.Equal("ETHUSDT", Symbol(sam.Tabs.Current));
            Assert.Equal(0, sam.Tabs.Applied);
        }

        [Fact]
        public async Task A_change_that_comes_while_the_remote_tab_is_behind_waits_for_it()
        {
            var (sam, cody) = await Connected();
            cody.Tabs.FrontAt(0);
            await Settle();

            sam.Tabs.Edit(Form("ADAUSDT"));
            await Settle();
            Assert.Equal("BTCUSDT", Symbol(cody.Tabs.Current));
            Assert.Equal("ETHUSDT", Symbol(cody.Tabs.All[1].Form));

            cody.Linked.RemoteSwitch();
            await Settle();
            Assert.Equal(1, cody.Tabs.Index);
            Assert.Equal("ADAUSDT", Symbol(cody.Tabs.Current));
            Assert.Equal(0, sam.Tabs.Applied);
        }

        [Fact]
        public async Task The_switch_key_moves_the_helper_between_their_own_chart_and_the_remote_one()
        {
            var (sam, cody) = await Connected();
            Assert.Equal(1, cody.Tabs.Index);

            cody.Linked.RemoteSwitch();
            await Settle();
            Assert.Equal(0, cody.Tabs.Index);
            cody.Linked.RemoteSwitch();
            await Settle();
            Assert.Equal(1, cody.Tabs.Index);

            sam.Linked.RemoteSwitch();
            Assert.Contains(sam.Heard(SpeechChannel.Interface), s => s.StartsWith("Only the person helping switches charts."));
        }

        [Fact]
        public async Task The_helpers_next_tab_moves_the_other_person_and_their_new_chart_comes_back()
        {
            var (sam, cody) = await Connected(new[] { Form("ETHUSDT"), Form("LTCUSDT") });

            cody.Linked.RemoteTabStep(1);
            await Settle();
            Assert.Equal(1, sam.Tabs.Index);
            Assert.Equal("LTCUSDT", Symbol(cody.Tabs.Current));
            Assert.Equal(TabLinkRole.RemoteHelper, cody.Tabs.FrontLink!.Role);
            Assert.Equal("ETHUSDT", Symbol(sam.Tabs.All[0].Form));
        }

        // Cody 2026-12-29: "the remote person should do ctrl alt shift t then press the number of
        // the tab they want or use the arrows."
        [Fact]
        public async Task The_helpers_tab_bar_lists_the_other_persons_tabs_and_a_number_brings_one_up()
        {
            var (sam, cody) = await Connected(new[] { Form("ETHUSDT"), Form("LTCUSDT"), Form("SOLUSDT") });
            Assert.Null(sam.Linked.RemoteTabs);   // the person helped sees their own tabs
            var tabs = Assert.IsType<RemoteTabList>(cody.Linked.RemoteTabs);
            Assert.Equal("Sam", tabs.Owner);
            Assert.Equal(new[] { "ETHUSDT", "LTCUSDT", "SOLUSDT" }, tabs.Names);
            Assert.Equal(0, tabs.Front);

            cody.Linked.RemoteTabGo(2);
            Assert.Equal(2, cody.Linked.RemoteTabs!.Front);   // shown chosen at once
            await Settle();
            Assert.Equal(2, sam.Tabs.Index);
            Assert.Equal("SOLUSDT", Symbol(cody.Tabs.Current));
            Assert.Equal(2, cody.Linked.RemoteTabs!.Front);

            cody.Linked.RemoteTabGo(5);
            cody.Linked.RemoteTabGo(2);
            await Settle();
            Assert.Equal(2, sam.Tabs.Index);
            Assert.Equal(new[] { "Sam has only 3 tabs.", "Sam is already on tab 3: SOLUSDT." },
                cody.Heard(SpeechChannel.Interface).Where(s => s.StartsWith("Sam ")));

            // On the helper's own chart the bar is theirs again.
            cody.Linked.RemoteSwitch();
            await Settle();
            Assert.Null(cody.Linked.RemoteTabs);
            cody.Linked.RemoteSwitch();
            await Settle();
            Assert.NotNull(cody.Linked.RemoteTabs);

            cody.Linked.EndRemote();
            await Settle();
            Assert.Null(cody.Linked.RemoteTabs);
        }

        [Fact]
        public async Task A_tab_chosen_after_it_closed_never_brings_up_another_chart()
        {
            var (sam, cody) = await Connected(new[] { Form("ETHUSDT"), Form("LTCUSDT"), Form("SOLUSDT") });

            // Sam closes LTCUSDT before the helper's list hears of it: tab 2 is SOLUSDT now.
            sam.Tabs.All.RemoveAt(1);
            cody.Linked.RemoteTabGo(1);
            await Settle();

            Assert.Equal(0, sam.Tabs.Index);
            Assert.Equal("ETHUSDT", Symbol(cody.Tabs.Current));
            Assert.Contains("Tab 2 is no longer open. Sam's tabs updated.", cody.Heard(SpeechChannel.Interface));
            Assert.Equal(new[] { "ETHUSDT", "SOLUSDT" }, cody.Linked.RemoteTabs!.Names);
            Assert.Equal(0, cody.Linked.RemoteTabs!.Front);
        }

        [Fact]
        public async Task A_list_sent_before_the_choice_was_answered_never_undoes_it()
        {
            var (sam, cody) = await Connected(new[] { Form("ETHUSDT"), Form("LTCUSDT"), Form("SOLUSDT") });
            var fronts = new List<int?>();
            cody.Linked.Changed += () => fronts.Add(cody.Linked.RemoteTabs?.Front);

            sam.Tabs.NamesGate.Reset();   // Sam's page has the choice but has not answered yet
            cody.Linked.RemoteTabGo(2);
            // A list Sam sent before the choice reached them (answering nothing newer than before).
            ((IRemoteAssistSide)cody.Linked).TabsArrived(new[] { "ETHUSDT", "LTCUSDT", "SOLUSDT", "BTCUSDT" }, 0, 0);
            await cody.Linked.Settled();
            Assert.Equal(2, cody.Linked.RemoteTabs!.Front);
            Assert.Equal(4, cody.Linked.RemoteTabs!.Names.Count);   // the newer names are taken

            sam.Tabs.NamesGate.Set();
            await Settle();
            Assert.Equal(2, sam.Tabs.Index);
            Assert.All(fronts, f => Assert.Equal(2, f));
            Assert.DoesNotContain(cody.Heard(SpeechChannel.Interface), s => s.Contains("no longer open"));
        }

        [Fact]
        public async Task The_other_person_closing_the_helpers_tab_is_said_and_other_changes_are_not()
        {
            var (sam, cody) = await Connected(new[] { Form("ETHUSDT"), Form("LTCUSDT") });
            cody.Linked.RemoteTabGo(1);
            await Settle();

            sam.Tabs.OpenTab();      // a new tab, and Sam moves to it: heard as the chart, not the bar
            await Settle();
            sam.Tabs.FrontAt(1);
            await Settle();
            Assert.Equal(new[] { "ETHUSDT", "LTCUSDT", "BTCUSDT" }, cody.Linked.RemoteTabs!.Names);
            Assert.DoesNotContain(cody.Heard(SpeechChannel.Interface), s => s.StartsWith("Sam "));

            sam.Tabs.CloseAt(1);
            await Settle();
            Assert.Equal(new[] { "Sam closed a tab. Now on tab 1: ETHUSDT." },
                cody.Heard(SpeechChannel.Interface).Where(s => s.StartsWith("Sam ")));
            Assert.Equal(0, cody.Linked.RemoteTabs!.Front);
        }

        [Fact]
        public async Task The_remote_key_asks_to_end_a_running_session_and_otherwise_opens_the_dialog()
        {
            var lone = Open("user-lone", "Lone");
            lone.Linked.RemoteAssist();
            Assert.False(Assert.Single(lone.RemoteOpens).ConfirmEnd);

            var (sam, cody) = await Connected();
            sam.Linked.RemoteAssist();
            cody.Linked.RemoteAssist();
            Assert.True(sam.RemoteOpens[^1].ConfirmEnd);
            Assert.True(Assert.Single(cody.RemoteOpens).ConfirmEnd);
        }

        [Fact]
        public async Task Ending_closes_the_helpers_remote_tab_and_tells_both()
        {
            var (sam, cody) = await Connected();

            cody.Linked.EndRemote();
            await Settle();
            Assert.Equal(RemotePanel.Off, cody.Linked.Remote);
            Assert.Equal(RemotePanel.Off, sam.Linked.Remote);
            Assert.Single(cody.Tabs.All);
            Assert.Null(cody.Tabs.FrontLink);
            Assert.Contains("Cody ended remote assistance.", sam.Heard(SpeechChannel.Interface));
            Assert.Contains("Remote assistance with Sam ended.", cody.Heard(SpeechChannel.Interface));

            // Nothing more crosses.
            sam.Tabs.Edit(Form("ADAUSDT"));
            await Settle();
            Assert.Equal("BTCUSDT", Symbol(cody.Tabs.Current));
        }

        [Fact]
        public async Task The_person_helped_closing_their_page_ends_it_for_the_helper()
        {
            var (sam, cody) = await Connected();

            sam.Linked.Dispose();
            await Settle();
            Assert.Equal(RemotePanel.Off, cody.Linked.Remote);
            Assert.Single(cody.Tabs.All);
            Assert.Contains("Sam ended remote assistance.", cody.Heard(SpeechChannel.Interface));
        }

        [Fact]
        public async Task Deny_tells_the_helper_and_leaves_nothing_running()
        {
            var sam = Open(SamId, "Sam");
            var cody = Open(CodyId, "Cody");
            await sam.Linked.AskForHelpAsync();
            await cody.Linked.HelpAsync(sam.Linked.Remote.Id!);
            await Settle();

            sam.Linked.Answer(allow: false);
            await Settle();
            Assert.Equal(RemotePanel.Off, sam.Linked.Remote);
            Assert.Equal(RemotePanel.Off, cody.Linked.Remote);
            Assert.Contains("Sam said no.", cody.Heard(SpeechChannel.Interface));
            Assert.Single(cody.Tabs.All);
        }

        [Fact]
        public async Task A_helper_who_cancels_before_allow_is_told_so_and_the_other_person_is_told_to_ask_again()
        {
            var sam = Open(SamId, "Sam");
            var cody = Open(CodyId, "Cody");
            await sam.Linked.AskForHelpAsync();
            await cody.Linked.HelpAsync(sam.Linked.Remote.Id!);
            await Settle();

            cody.Linked.EndRemote();
            await Settle();
            Assert.Contains("Request cancelled.", cody.Heard(SpeechChannel.Interface));
            Assert.Contains("Cody cancelled. Press Ctrl+Alt+R to ask for help again.", sam.Heard(SpeechChannel.Interface));
            Assert.DoesNotContain(cody.Heard(SpeechChannel.Interface), s => s.Contains("Sam cancelled"));
            Assert.Equal(RemotePanel.Off, sam.Linked.Remote);
            Assert.Equal(RemotePanel.Off, cody.Linked.Remote);
        }

        [Fact]
        public async Task Asking_again_keeps_the_new_request_when_the_old_one_is_said_to_have_ended()
        {
            var sam = Open(SamId, "Sam");
            await sam.Linked.AskForHelpAsync();
            string first = sam.Linked.Remote.Id!;
            await sam.Linked.AskForHelpAsync();
            await Settle();

            Assert.Equal(RemoteStage.WaitingForHelper, sam.Linked.Remote.Stage);
            Assert.NotEqual(first, sam.Linked.Remote.Id);
        }

        [Fact]
        public async Task A_read_only_tab_in_front_takes_nothing_from_the_helper()
        {
            var (sam, cody) = await Connected();
            sam.Tabs.SetFrontLink(new TabLink(TabLinkRole.SharedViewer, "share1", "Eve"));
            await Settle();

            cody.Tabs.Edit(Form("SOLUSDT"));
            await Settle();
            Assert.Equal("ETHUSDT", Symbol(sam.Tabs.Current));
            Assert.Equal("ETHUSDT", Symbol(cody.Tabs.Current));
        }

        [Fact]
        public async Task The_id_is_shown_and_spoken_only_on_the_side_that_asked()
        {
            var (sam, cody) = await Connected();
            Assert.Matches("^[A-Z0-9]{4}-[A-Z0-9]{4}$", sam.Linked.Remote.Id);
            Assert.Matches(@"^(\w ){3}\w, (\w ){3}\w$", sam.Linked.Remote.SpokenId);
            Assert.Null(cody.Linked.Remote.Id);
            Assert.Null(cody.Linked.Remote.SpokenId);
            Assert.StartsWith("Cody (", sam.Linked.Remote.Other);
            Assert.StartsWith("Sam (", cody.Linked.Remote.Other);
        }

        // ── One helper, several people (review part E) ───────────────────────────

        private const string AnnId = "user-ann";

        /// <summary>The person asks, the helper joins, the person allows.</summary>
        private async Task<Page> HelpOne(Page helper, string id, string name, string symbol)
        {
            var person = Open(id, name, Form(symbol));
            Assert.Null(await person.Linked.AskForHelpAsync());
            Assert.StartsWith("Waiting for", await helper.Linked.HelpAsync(person.Linked.Remote.Id!));
            await Settle();
            person.Linked.Answer(allow: true);
            await Settle();
            return person;
        }

        [Fact]
        public async Task A_helper_helps_two_people_at_once_each_in_a_tab_named_for_them()
        {
            var cody = Open(CodyId, "Cody", Form("BTCUSDT"));
            var sam = await HelpOne(cody, SamId, "Sam", "ETHUSDT");
            var ann = await HelpOne(cody, AnnId, "Ann", "SOLUSDT");

            Assert.Equal(3, cody.Tabs.All.Count);
            Assert.Equal(new[] { "Sam", "Ann" }, cody.Tabs.All.Where(t => t.Link != null).Select(t => t.Link!.PersonName));
            Assert.Contains(cody.Heard(SpeechChannel.Chart).Concat(cody.Heard(SpeechChannel.Interface)),
                w => w.StartsWith("Connected to Ann") && w.Contains("Ctrl+Alt+Shift+T goes to the tab bar"));
            Assert.Equal(2, cody.Linked.Remote.Helped.Count);
            Assert.All(cody.Linked.Remote.Helped, h => Assert.Equal(RemoteStage.Connected, h.Stage));
            Assert.Equal(RemoteStage.Connected, sam.Linked.Remote.Stage);
            Assert.Equal(RemoteStage.Connected, ann.Linked.Remote.Stage);

            // Each person's changes reach only their own tab.
            cody.Tabs.Front(cody.Linked.Remote.Helped.First(h => h.Short == "Sam").SessionId);
            await Settle();
            sam.Tabs.Edit(Form("LTCUSDT"));
            await Settle();
            Assert.Equal("LTCUSDT", Symbol(cody.Tabs.All.First(t => t.Link?.PersonName == "Sam").Form));
            Assert.Equal("SOLUSDT", Symbol(cody.Tabs.All.First(t => t.Link?.PersonName == "Ann").Form));
        }

        [Fact]
        public async Task A_helper_of_two_hears_which_person_a_warning_or_an_ending_is_about()
        {
            var cody = Open(CodyId, "Cody", Form("BTCUSDT"));
            var sam = await HelpOne(cody, SamId, "Sam", "ETHUSDT");
            var ann = await HelpOne(cody, AnnId, "Ann", "SOLUSDT");

            _clock.Now += RemoteAssistHub.IdleLimit - RemoteAssistHub.IdleWarning + TimeSpan.FromSeconds(1);
            _remote.Sweep();
            await Settle();
            var warned = cody.Heard(SpeechChannel.Interface).ToList();
            Assert.Contains(warned, w => w.StartsWith("Remote assistance with Sam ends in 1 minute."));
            Assert.Contains(warned, w => w.StartsWith("Remote assistance with Ann ends in 1 minute."));
            // The people helped hear it about the helper, as before.
            Assert.Contains(sam.Heard(SpeechChannel.Interface), w => w.StartsWith("Remote assistance ends in 1 minute."));

            _clock.Now += RemoteAssistHub.IdleWarning;
            _remote.Sweep();
            await Settle();
            var ended = cody.Heard(SpeechChannel.Interface).ToList();
            Assert.Contains(ended, w => w.StartsWith("Remote assistance with Sam ended after 30 minutes"));
            Assert.Contains(ended, w => w.StartsWith("Remote assistance with Ann ended after 30 minutes"));
            Assert.Contains(ann.Heard(SpeechChannel.Interface), w => w.StartsWith("Remote assistance ended after 30 minutes"));
        }

        [Fact]
        public async Task The_sixth_person_is_refused_and_nothing_is_joined()
        {
            var cody = Open(CodyId, "Cody", Form("BTCUSDT"));
            for (int i = 0; i < LinkedChartsAttachment.MaxHelping; i++)
                await HelpOne(cody, $"user-{i}", $"P{i}", "ETHUSDT");
            var extra = Open("user-extra", "Extra", Form("ETHUSDT"));
            Assert.Null(await extra.Linked.AskForHelpAsync());

            string said = await cody.Linked.HelpAsync(extra.Linked.Remote.Id!);

            Assert.Equal("You are already helping 5 people. End one first.", said);
            Assert.Equal(RemoteStage.WaitingForHelper, extra.Linked.Remote.Stage);
            Assert.Equal(5, cody.Linked.Remote.Helped.Count);
        }

        [Fact]
        public async Task Ending_one_person_leaves_the_other_running_and_names_who_ended()
        {
            var cody = Open(CodyId, "Cody", Form("BTCUSDT"));
            var sam = await HelpOne(cody, SamId, "Sam", "ETHUSDT");
            var ann = await HelpOne(cody, AnnId, "Ann", "SOLUSDT");
            var samSession = cody.Linked.Remote.Helped.First(h => h.Short == "Sam").SessionId;

            cody.Linked.EndRemote(samSession);
            await Settle();

            var left = Assert.Single(cody.Linked.Remote.Helped);
            Assert.Equal("Ann", left.Short);
            Assert.Equal(2, cody.Tabs.All.Count);
            Assert.Contains("Remote assistance with Sam ended.", cody.Heard(SpeechChannel.Interface));
            Assert.Contains("Cody ended remote assistance.", sam.Heard(SpeechChannel.Interface));
            Assert.Equal(RemoteStage.None, sam.Linked.Remote.Stage);
            Assert.Equal(RemoteStage.Connected, ann.Linked.Remote.Stage);
        }

        [Fact]
        public async Task Ctrl_Alt_R_on_a_remote_tab_asks_about_that_person_and_elsewhere_opens_the_list()
        {
            var cody = Open(CodyId, "Cody", Form("BTCUSDT"));
            await HelpOne(cody, SamId, "Sam", "ETHUSDT");
            await HelpOne(cody, AnnId, "Ann", "SOLUSDT");
            var annId = cody.Linked.Remote.Helped.First(h => h.Short == "Ann").SessionId;

            cody.Linked.RemoteAssist();   // on Ann's tab, the last one opened
            var here = Assert.Single(cody.RemoteOpens);
            Assert.True(here.ConfirmEnd);
            Assert.Equal(annId, here.SessionId);

            cody.Tabs.FrontAt(0);
            await Settle();
            cody.Linked.RemoteAssist();
            var list = cody.RemoteOpens[1];
            Assert.False(list.ConfirmEnd);
            Assert.Null(list.SessionId);
        }

        [Fact]
        public async Task Ctrl_Alt_Shift_R_goes_between_the_last_remote_tab_and_the_last_own_tab()
        {
            var cody = Open(CodyId, "Cody", Form("BTCUSDT"), Form("XRPUSDT"));
            cody.Tabs.FrontAt(1);
            await Settle();
            await HelpOne(cody, SamId, "Sam", "ETHUSDT");
            await HelpOne(cody, AnnId, "Ann", "SOLUSDT");
            Assert.Equal("Ann", cody.Tabs.FrontLink!.PersonName);

            cody.Linked.RemoteSwitch();                       // back to the own tab left for Sam's and Ann's
            await Settle();
            Assert.Null(cody.Tabs.FrontLink);
            Assert.Equal("XRPUSDT", Symbol(cody.Tabs.Current));

            cody.Linked.RemoteSwitch();                       // the last remote tab: Ann's
            await Settle();
            Assert.Equal("Ann", cody.Tabs.FrontLink!.PersonName);

            cody.Tabs.Front(cody.Linked.Remote.Helped.First(h => h.Short == "Sam").SessionId);
            await Settle();
            cody.Linked.RemoteSwitch();
            await Settle();
            cody.Linked.RemoteSwitch();                       // now Sam's is the last remote tab
            await Settle();
            Assert.Equal("Sam", cody.Tabs.FrontLink!.PersonName);
        }

        [Fact]
        public async Task A_background_remote_tab_keeps_only_the_latest_form_and_says_whose_chart_it_was()
        {
            var cody = Open(CodyId, "Cody", Form("BTCUSDT"));
            var sam = await HelpOne(cody, SamId, "Sam", "ETHUSDT");
            await HelpOne(cody, AnnId, "Ann", "SOLUSDT");   // Ann's tab is in front now

            sam.Tabs.Edit(Form("LTCUSDT"));
            await Settle();
            sam.Tabs.Edit(Form("ADAUSDT"));
            await Settle();
            var said = cody.Heard(SpeechChannel.Chart).Count();

            cody.Tabs.Front(cody.Linked.Remote.Helped.First(h => h.Short == "Sam").SessionId);
            await Settle();

            Assert.Equal("ADAUSDT", Symbol(cody.Tabs.Current));
            var earlier = Assert.Single(cody.Heard(SpeechChannel.Chart).Skip(said));
            Assert.StartsWith("Earlier, Sam ", earlier);   // the name once, not "Sam's chart: Sam changed"
            Assert.DoesNotContain("chart:", earlier);
        }

        [Fact]
        public async Task Two_people_with_the_same_name_keep_their_account_ends_in_the_tab_names()
        {
            var cody = Open(CodyId, "Cody", Form("BTCUSDT"));
            await HelpOne(cody, "user-sam-aaaa", "Sam", "ETHUSDT");
            await HelpOne(cody, "user-sam-bbbb", "Sam", "SOLUSDT");

            var names = cody.Tabs.All.Where(t => t.Link != null).Select(t => t.Link!.PersonName).ToList();
            Assert.Equal(2, names.Count);
            Assert.NotEqual(names[0], names[1]);
            Assert.Contains("(…", names[1]);
        }

        [Theory]
        [InlineData("Sam (…4b2c)", "Sam")]
        [InlineData("Sam", "Sam")]
        [InlineData("Ann (Lee) (…-sam)", "Ann (Lee)")]
        public void The_tab_name_carries_the_plain_name(string named, string plain) =>
            Assert.Equal(plain, LinkedChartsAttachment.PlainName(named));
    }
}
