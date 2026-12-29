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
            public string FrontLabel => Symbol(Current);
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

            public Task<LinkedApplyOutcome> ApplyAsync(string json)
            {
                Assert.True(LinkedTabForm.TryRead(json, out var after, out var why), why);
                LinkedTabForm.TryRead(Current, out var before, out _);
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
            public int RemoteDialogOpened => RemoteOpens.Count;
            private readonly EventBus _bus = new();

            public Page(LinkedChartsAttachmentTests test, string? id, string? name, Tabs tabs)
            {
                Tabs = tabs;
                _bus.Subscribe<AnnouncementEvent>(Said.Add);
                _bus.Subscribe<OpenRemoteAssistEvent>(RemoteOpens.Add);
                Linked = new LinkedChartsAttachment(test._shares, test._remote, new Person(id, name), tabs, _bus,
                    "https://accessibletrader.com/terminal/");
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
            Assert.Contains("Remote assistance ended.", cody.Heard(SpeechChannel.Interface));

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

        [Theory]
        [InlineData("Sam (…4b2c)", "Sam")]
        [InlineData("Sam", "Sam")]
        [InlineData("Ann (Lee) (…-sam)", "Ann (Lee)")]
        public void The_tab_name_carries_the_plain_name(string named, string plain) =>
            Assert.Equal(plain, LinkedChartsAttachment.PlainName(named));
    }
}
