using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Sharing.Feed;
using AccessibleTrader.Sharing.Contracts;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Identity;

namespace AccessibleTrader.WebHost.Services.Sharing
{
    /// <summary>Who this page belongs to, as sharing and remote assistance need it.</summary>
    public interface ILinkedPerson
    {
        /// <summary>The signed-in account id, or null for a guest or a visitor.</summary>
        string? UserId { get; }
        /// <summary>The account's display name as it is now (it can change on the account page).</summary>
        Task<string?> DisplayNameAsync();
    }

    /// <summary>The page's signed-in account, read from the server's own sign-in.</summary>
    public sealed class AccountLinkedPerson(ICurrentUser user, UserManager<AppUser> users) : ILinkedPerson
    {
        public string? UserId => user.IsAuthenticated ? user.UserId : null;

        public async Task<string?> DisplayNameAsync() =>
            UserId is { } id ? (await users.FindByIdAsync(id).ConfigureAwait(false))?.DisplayName : null;
    }

    /// <summary>A server with no accounts: nobody on it can share or ask for help.</summary>
    public sealed class NoLinkedPerson : ILinkedPerson
    {
        public static readonly NoLinkedPerson Instance = new();
        public string? UserId => null;
        public Task<string?> DisplayNameAsync() => Task.FromResult<string?>(null);
    }

    /// <summary>
    /// <b>One browser page's end of shared charts and remote assistance</b>
    /// (docs/SHARED_CHARTS_DESIGN.md, piece 5). Scoped, hosted only, created with the page.
    ///
    /// <para>It watches the tab in front (<see cref="ILinkedTabSurface.Changes"/>) and sends its form
    /// where the tab's link says: to the share's viewers when this person shares it, to the person
    /// helped when it is a helper's remote tab, and to the helper when this person is being helped.
    /// It compares what it captures with the last text it sent or applied, and sends nothing while a
    /// form from someone else is being applied, so a change never bounces between two pages.</para>
    ///
    /// <para>What the hubs say arrives on their threads; every piece of it is queued and run one at
    /// a time on the page's own synchronization context (<see cref="Attach"/>), so the tabs are
    /// only ever touched as the page touches them.</para>
    /// </summary>
    public sealed class LinkedChartsAttachment : ILinkedCharts, ILinkedChartsPanel, IRemoteAssistSide, IDisposable
    {
        /// <summary>How long the tabs must be still before a change is sent (a run of edits is one form).</summary>
        public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(400);

        /// <summary>What the dialogs say when the page has no signed-in account.</summary>
        public const string SignIn = "Sign in to share a chart or use remote assistance.";

        /// <summary>How many shared charts one page follows at once.</summary>
        public const int MaxFollows = 5;

        /// <summary>Said when a link would be one follow too many; no tab is opened.</summary>
        public static readonly string TooManyFollows =
            $"You are following too many shared charts ({MaxFollows}). Close a shared chart first. No tab was opened.";

        private readonly SharedChartHub _shares;
        private readonly RelayShareFeed? _relay;
        private readonly RemoteAssistHub _remote;
        private readonly ILinkedPerson _person;
        private readonly ILinkedTabSurface _tabs;
        private readonly IEventBus _bus;
        private readonly string _baseUrl;
        private readonly IDisposable _watch;
        private readonly TimeProvider _clock;
        private readonly SharedChartReports? _reportsTo;
        private readonly Action? _saveSession;

        // The shares this page's tabs send to, each held on the hub while a tab here carries it.
        // A share belongs to its tab: when the tab goes, the share stops; when the page closes
        // (a reload, signing out) it stays, and the restored tab picks it up again.
        private readonly HashSet<string> _owned = new();

        private readonly object _queueGate = new();
        private Task _queue = Task.CompletedTask;
        private SynchronizationContext? _context;
        private bool _disposed;

        // Last text sent or applied, per share id.
        private readonly Dictionary<string, string> _last = new();

        /// <summary>How many people one helper helps at once.</summary>
        public const int MaxHelping = 5;

        /// <summary>Said when a sixth person would be one too many; nothing is joined.</summary>
        public static readonly string TooManyHelping =
            $"You are already helping {MaxHelping} people. End one first.";

        // Remote assistance on this page, one per session id: at most one as the person helped, and
        // up to MaxHelping as the helper, each with its own stage, tab bar and last form.
        private sealed class Session
        {
            public required string Id { get; init; }
            public required bool Helping { get; init; }
            public required IRemoteAssistSide Side { get; init; }
            public RemoteStage Stage { get; set; }
            public string? Other { get; set; }
            public string? Pending { get; set; }   // a form that came while the remote tab was behind
            public bool Seeded { get; set; }       // the helper has the other person's chart; until then it sends nothing
            public string? Last { get; set; }      // last text sent or applied
            // The tab bar of the person helped. Their side: the last list sent, and the helper's last
            // choice answered. The helper's side: their tabs as last heard, and a choice on its way.
            public string? TabsSent { get; set; }
            public int ChoiceAnswered { get; set; }
            public IReadOnlyList<string>? TheirTabs { get; set; }
            public int TheirFront { get; set; }
            public int Choices { get; set; }
            public (int Choice, int Index)? Choosing { get; set; }
            public string Plain => PlainName(Other ?? "");
        }
        private readonly Dictionary<string, Session> _sessions = new();
        private int _ownTab = -1;
        private string? _lastRemote;   // the remote tab in front last, for Ctrl+Alt+Shift+R

        private Session? Asker => _sessions.Values.FirstOrDefault(x => !x.Helping);
        private IEnumerable<Session> Helped => _sessions.Values.Where(x => x.Helping);
        private Session? FrontSession =>
            _tabs.FrontLink is { Role: TabLinkRole.RemoteHelper } link && _sessions.TryGetValue(link.Key, out var x) ? x : null;
        private bool AnyConnected => _sessions.Values.Any(x => x.Stage == RemoteStage.Connected);

        // What the page's own side hears when the hub names no session: the asker's, or the only one.
        private Session? Lone => Asker ?? (_sessions.Count == 1 ? _sessions.Values.First() : null);

        // One per session the page helps in: the hub tells a side what happened, and the side
        // needs to say which session it was.
        private sealed class HelperSide(LinkedChartsAttachment owner, string id) : IRemoteAssistSide
        {
            public void AskedToAllow(string helperName) { }
            public void Connected(string otherName) => owner.ConnectedIn(id, otherName);
            public void Notice(string said) => owner.NoticeIn(id, said);
            public void FormArrived(string json, string? keyEcho) => owner.FormArrivedIn(id, json);
            public void CursorArrived(DateTime barTimeUtc) { }
            public void TabStepAsked(int delta) { }
            public void TabsArrived(IReadOnlyList<string> names, int front, int answered) => owner.TabsArrivedIn(id, names, front, answered);
            public void Ended(string why) => owner.EndedIn(id, why);
        }

        // Shared charts this page follows read only, by link: the hub's handle, whose chart it is,
        // when it last changed, and the newest form that came while its tab was behind.
        private sealed class Followed
        {
            public required IDisposable Handle { get; init; }
            public required string Owner { get; set; }
            public DateTimeOffset ChangedAt { get; set; }
            public SharedChartUpdate? Waiting { get; set; }
            /// <summary>A desktop share whose owner's app is not connected; said once per spell.</summary>
            public bool OwnerOffline { get; set; }
            /// <summary>Whether the offline state (or its end) has been said to this person.</summary>
            public bool OfflineSaid { get; set; }
            /// <summary>The website lost its connection to the share; said once per spell.</summary>
            public bool ConnectionLost { get; set; }
            public bool ConnectionSaid { get; set; }
            /// <summary>An update was refused after a good chart; the tab shows the last good one.</summary>
            public bool Refused { get; set; }
            public bool RefusedSaid { get; set; }
            /// <summary>The newest good document and the owner's recipe, kept so the tab can become a
            /// real chart when the share ends or is copied (desktop shares only).</summary>
            public ShareDocument? Doc { get; set; }
            public string? Recipe { get; set; }
            /// <summary>The share ended while this tab was behind; finished when it comes to the front.</summary>
            public string? EndedSaid { get; set; }
            /// <summary>The key this page draws the share by (never the share's id); given back when the follow ends.</summary>
            public string? Key { get; set; }
        }

        /// <summary>The owner's chart as this page draws it: its symbol and series name this page's own key,
        /// so the bars and values are read only through what this page opened.</summary>
        private string Mine(string shareId, Followed f, string json)
        {
            if (_relay == null || !SharedChartAddress.IsRelayId(shareId)) return json;
            f.Key = _relay.KeyFor(shareId, f.Key);
            if (f.Key == null || !LinkedTabForm.TryRead(json, out var form, out _)) return json;
            SharedFeedForm.Retarget(form, f.Key);
            return LinkedTabForm.Write(form);
        }

        private void Release(Followed f)
        {
            if (f.Key != null) _relay?.Release(f.Key);
        }

        private void Remember(string shareId, Followed f)
        {
            if (_relay == null || !SharedChartAddress.IsRelayId(shareId)) return;
            var (doc, recipe) = _relay.Keep(shareId);
            if (doc != null) f.Doc = doc;
            if (recipe != null) f.Recipe = recipe;
        }
        private readonly Dictionary<string, Followed> _follows = new();

        public LinkedChartsAttachment(SharedChartHub shares, RemoteAssistHub remote, ILinkedPerson person,
            ILinkedTabSurface tabs, IEventBus bus, string baseUrl, TimeProvider? clock = null,
            SharedChartReports? reports = null, Action? saveSession = null, RelayShareFeed? relay = null)
        {
            _relay = relay;
            _saveSession = saveSession;
            _clock = clock ?? TimeProvider.System;
            _reportsTo = reports;
            _shares = shares;
            _remote = remote;
            _person = person;
            _tabs = tabs;
            _bus = bus;
            _baseUrl = baseUrl.TrimEnd('/');
            _watch = tabs.Changes(Quiet).Subscribe(_ => Enqueue(SyncFrontAsync));
        }

        /// <summary>The page's own context, captured when the page opens; hub callbacks run on it.</summary>
        public void Attach(SynchronizationContext? context) => _context = context;

        public event Action? Changed;

        /// <summary>Done when everything queued so far has run (tests, and the page closing).</summary>
        public Task Settled()
        {
            lock (_queueGate) return _queue;
        }

        private void Enqueue(Func<Task> work)
        {
            lock (_queueGate)
            {
                if (_disposed) return;
                _queue = _queue.ContinueWith(_ => RunAsync(work), TaskScheduler.Default).Unwrap();
            }
        }

        private Task RunAsync(Func<Task> work)
        {
            var context = _context;
            if (context == null) return Safe(work);
            var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            context.Post(async _ =>
            {
                await Safe(work);
                done.TrySetResult();
            }, null);
            return done.Task;
        }

        private static async Task Safe(Func<Task> work)
        {
            try { await work(); }
            catch (Exception) { /* one failed step must not stop the queue; the hubs log their side */ }
        }

        private void Say(string message, SpeechChannel channel = SpeechChannel.Interface) =>
            _bus.Publish(new AnnouncementEvent(message, Interrupt: false, Channel: channel));

        private void Notify() => Changed?.Invoke();

        private string? _frontKey;   // the linked tab in front when the strip was last told

        // ── What the tabs send ─────────────────────────────────────────────────

        private async Task SyncFrontAsync()
        {
            if (_tabs.IsApplying) return;
            var link = _tabs.FrontLink;

            // A different tab in front: the strip shows or goes, or shows another chart (lead rule 9).
            if (link?.Key != _frontKey)
            {
                _frontKey = link?.Key;
                Notify();
                // What changed about a shared chart while its tab was behind is said as it comes to the front.
                if (link is { Role: TabLinkRole.SharedViewer } && _follows.TryGetValue(link.Key, out var came))
                {
                    if (came.EndedSaid != null) { await FinishEndedAsync(link.Key, came); return; }
                    SayStates(came);
                }
            }

            // A followed tab closed: stop following it.
            foreach (var gone in _follows.Keys.Where(k => !_tabs.Has(k)).ToList()) Unfollow(gone);

            // A shared tab closed, or a loaded workspace replaced it: the share goes with it.
            StopGoneShares();

            // A followed tab came to the front with a change that came while it was behind.
            if (link is { Role: TabLinkRole.SharedViewer } && _follows.TryGetValue(link.Key, out var followed)
                && followed.Waiting is { } behind)
            {
                followed.Waiting = null;
                await ApplyShareAsync(link.Key, followed, behind.Json, away: true);
                return;
            }

            // A form for the helper's remote tab that came while it was in the background.
            if (FrontSession is { Pending: { } waiting } behind2)
            {
                behind2.Pending = null;
                await ApplyRemoteAsync(behind2, waiting, away: true);
                return;
            }

            if (link?.Role != TabLinkRole.RemoteHelper) _ownTab = _tabs.FrontIndex;
            else _lastRemote = link.Key;

            if (link is { Role: TabLinkRole.SharedOwner } owned) Publish(owned.Key);

            foreach (var x in _sessions.Values.Where(x => x.Stage == RemoteStage.Connected).ToList())
            {
                if (!x.Helping || (x.Seeded && link is { Role: TabLinkRole.RemoteHelper } && link.Key == x.Id))
                    SendRemote(x, force: false);
                if (!x.Helping) SendTabs(x);
            }
        }

        // The person helped: their tab names and the one in front go to the helper's tab bar, each
        // time they change and with each answer to a choice.
        private void SendTabs(Session x)
        {
            if (_person.UserId is not { } me || x.Helping) return;
            var names = TabNames();
            int front = _tabs.FrontIndex;
            string sent = $"{front}|{x.ChoiceAnswered}|{string.Join('\n', names)}";
            if (sent == x.TabsSent) return;
            if (_remote.Tabs(me, x.Id, names, front, x.ChoiceAnswered)) x.TabsSent = sent;
        }

        private IReadOnlyList<string> TabNames() =>
            _tabs.Names().Take(RemoteAssistHub.MaxTabs).Select(n => LinkedTabForm.Plain(n, RemoteAssistHub.MaxTabName)).ToList();

        private void Publish(string shareId)
        {
            if (_person.UserId is not { } me) return;
            string json = _tabs.CaptureFront();
            if (_last.TryGetValue(shareId, out var was) && was == json) return;
            if (_shares.Publish(me, shareId, json, out var why))
            {
                _last[shareId] = json;
                Own(shareId);
                return;
            }
            if (why == "This chart is not shared by you.")
            {
                _tabs.Unlink(shareId);
                _last.Remove(shareId);
                Disown(shareId);
                Say("This chart is no longer shared.");
                Notify();
            }
            else if (why != null) Say(why);
        }

        // Locked: the page can close (Dispose) while queued work still runs.
        private void Own(string shareId)
        {
            lock (_owned) if (!_disposed && _owned.Add(shareId)) _shares.Hold(shareId);
        }

        private void Disown(string shareId)
        {
            lock (_owned) if (_owned.Remove(shareId)) _shares.Release(shareId);
        }

        private List<string> Owned()
        {
            lock (_owned) return _owned.ToList();
        }

        private void StopGoneShares()
        {
            if (_person.UserId is not { } me) return;
            var gone = Owned().Where(id => !_tabs.Has(id)).ToList();
            if (gone.Count == 0) return;
            foreach (var id in gone)
            {
                _shares.Stop(me, id);
                _last.Remove(id);
                Disown(id);
            }
            Say(gone.Count == 1
                ? "Stopped sharing a chart: its tab is gone. Its link no longer works."
                : $"Stopped sharing {gone.Count} charts: their tabs are gone. Their links no longer work.");
            SaveSession();
            Notify();
        }

        /// <summary>
        /// The saved session as it is now: a share started or stopped is saved with its tab at
        /// once, so a reload a moment later still finds it on the tab.
        /// </summary>
        private void SaveSession()
        {
            try { _saveSession?.Invoke(); }
            catch (Exception) { /* the half-minute autosave saves it instead */ }
        }

        public void TabsRestored() => Enqueue(CheckRestoredAsync);

        private Task CheckRestoredAsync()
        {
            // A copy of a desktop share that a saved session brought back: the shared feed it drew
            // from is gone, so the tab would be empty. It is closed and said once.
            var gone = _tabs.KeptSharedFeedTabs().OrderByDescending(i => i).ToList();
            foreach (var i in gone) _tabs.CloseAt(i);
            if (gone.Count > 0)
            {
                Say(gone.Count == 1 ? SharedChartLines.NoLongerAvailable : $"{gone.Count} shared charts are no longer available.");
                Notify();
            }

            if (_person.UserId is not { } me) return Task.CompletedTask;

            // A restored shared tab whose share ended (stopped elsewhere, taken down, someone
            // else's workspace file) is an ordinary tab again.
            int ended = 0;
            foreach (var id in _tabs.OwnedKeys())
            {
                if (_shares.OwnerOf(id) == me) Own(id);
                else { _tabs.Unlink(id); ended++; }
            }

            // A share of this person's that no tab carries, here or on another open page.
            int stopped = 0;
            var mine = Owned();
            foreach (var id in _shares.SharesOf(me).Where(id => !mine.Contains(id) && !_shares.IsHeld(id)).ToList())
                if (_shares.Stop(me, id)) stopped++;

            if (ended > 0)
                Say(ended == 1 ? "A tab you shared before is no longer shared: its link had ended."
                               : $"{ended} tabs you shared before are no longer shared: their links had ended.");
            if (stopped > 0)
                Say(stopped == 1 ? "Stopped sharing a chart whose tab did not come back. Its link no longer works."
                                 : $"Stopped sharing {stopped} charts whose tabs did not come back. Their links no longer work.");
            if (ended > 0 || stopped > 0) Notify();
            return Task.CompletedTask;
        }

        private void SendRemote(Session x, bool force)
        {
            if (_person.UserId is not { } me) return;
            string json = _tabs.CaptureFront();
            if (!force && x.Last == json) return;
            if (_remote.Send(me, x.Id, json, keyEcho: null, out var why)) x.Last = json;
            else if (why != null && x.Stage == RemoteStage.Connected) Say(x.Helping ? $"{x.Plain}: {why}" : why);
        }

        // ── ILinkedCharts: the keys ────────────────────────────────────────────

        // One key connects and disconnects (Cody): while a session runs it opens on "End remote assistance?".
        // On a helper's remote tab it asks about that person; the person helped is asked about their one
        // session; anywhere else it opens the list of the people helped.
        public bool CanRemoteAssist => true;

        public void RemoteAssist()
        {
            if (FrontSession is { Stage: RemoteStage.Connected } here)
                _bus.Publish(new OpenRemoteAssistEvent(ConfirmEnd: true, SessionId: here.Id));
            else
                _bus.Publish(new OpenRemoteAssistEvent(ConfirmEnd: Asker?.Stage == RemoteStage.Connected));
        }

        public void Share() => _bus.Publish(new OpenShareDialogEvent());

        /// <summary>How many reports one page sends in an hour.</summary>
        public const int ReportsPerHour = 3;
        private readonly Queue<DateTimeOffset> _reports = new();

        public void Report()
        {
            if (_tabs.FrontLink is not { Role: TabLinkRole.SharedViewer })
            {
                Say("Report works on a shared chart you are following.");
                return;
            }
            _bus.Publish(new OpenReportSharedChartEvent());
        }

        public async Task<SharedReportOutcome> ReportAsync(string reason, string? details)
        {
            if (_tabs.FrontLink is not { Role: TabLinkRole.SharedViewer } link || !_follows.TryGetValue(link.Key, out var followed))
                return new SharedReportOutcome(false, "This tab is no longer a shared chart you are following.");
            if (_reportsTo == null) return new SharedReportOutcome(false, SharedChartReports.Failed);
            var now = _clock.GetUtcNow();
            lock (_reports)
            {
                while (_reports.Count > 0 && now - _reports.Peek() >= TimeSpan.FromHours(1)) _reports.Dequeue();
                if (_reports.Count >= ReportsPerHour) return new SharedReportOutcome(false, SharedChartReports.TooMany);
                _reports.Enqueue(now);
            }
            var (sent, said) = await _reportsTo.SendAsync(new SharedChartReport(link.Key, _shares.OwnerOf(link.Key),
                PlainName(followed.Owner), _tabs.FrontLabel, reason, details, _person.UserId));
            return new SharedReportOutcome(sent, said);
        }

        public void ShowLog()
        {
            if (_tabs.FrontLink is not { Role: TabLinkRole.SharedOwner or TabLinkRole.SharedViewer })
            {
                Say("This chart is not shared. Press Ctrl+Alt+Shift+S to share it.");
                return;
            }
            _bus.Publish(new OpenSharedChartLogEvent());
        }

        public void CopyToMyCharts()
        {
            if (_tabs.FrontLink is not { Role: TabLinkRole.SharedViewer } link)
            {
                Say("This is already your own chart.");
                return;
            }
            if (SharedChartAddress.IsRelayId(link.Key) && _follows.TryGetValue(link.Key, out var kept))
            {
                Enqueue(() => CopyDesktopShareAsync(link.Key, kept));
                return;
            }
            Unfollow(link.Key);
            _tabs.SetFrontLink(null);
            Say(_person.UserId == null
                ? "Copied for this visit. Sign in to keep it."
                : "Copied to your charts. This tab is now yours to edit.");
            Notify();
        }

        private async Task CopyDesktopShareAsync(string shareId, Followed f)
        {
            if (!_follows.ContainsKey(shareId) || _tabs.FrontLink?.Key != shareId) return;
            Remember(shareId, f);
            Unfollow(shareId);
            _tabs.Unlink(shareId);
            bool real = await RewriteToRealChartAsync(f);
            string said = _person.UserId == null
                ? "Copied for this visit. Sign in to keep it."
                : "Copied to your charts. This tab is now yours to edit.";
            Say(real ? said : said + " " + SharedChartLines.CannotUpdate);
            Notify();
        }

        /// <summary>
        /// Turns the front tab, which draws the owner's bars from the shared feed, into a chart of the
        /// owner's real instrument with the owner's built-in indicators, when the website can load that
        /// instrument itself. False when it cannot (a key of the owner's, or no instrument): the tab
        /// then keeps the bars it has and cannot update.
        /// </summary>
        private async Task<bool> RewriteToRealChartAsync(Followed f)
        {
            if (f.Doc?.Instrument is not { WebsiteLoadable: true } ins
                || string.IsNullOrWhiteSpace(ins.Provider) || string.IsNullOrWhiteSpace(ins.Symbol)) return false;
            var ids = (f.Doc.Series ?? new()).Where(x => x.Kind == ShareWords.KindBuiltIn).Select(x => x.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            TabConfiguration form;
            if (f.Recipe != null && LinkedTabForm.TryRead(f.Recipe, out var fromRecipe, out _))
            {
                form = fromRecipe;
                form.Series = (form.Series ?? new()).Where(x => ids.Contains(x.Id)).ToList();
            }
            else
            {
                form = SharedFeedForm.Build(SharedFeedStore.DefaultAlias, f.Doc);
                form.Series = new();
                form.PaneHeightRatios.Clear();
            }
            form.Market = ins.Market;
            form.Provider = ins.Provider;
            form.Symbol = ins.Symbol;
            if (!string.IsNullOrWhiteSpace(ins.Timeframe)) form.Timeframe = ins.Timeframe;
            var outcome = await _tabs.ApplyAsync(LinkedTabForm.Write(form));
            return outcome.Applied;
        }

        public void RemoteSwitch()
        {
            if (!AnyConnected)
            {
                Say("No remote assistance is running. Press Ctrl+Alt+R to start it.");
                return;
            }
            var connected = Helped.Where(x => x.Stage == RemoteStage.Connected).ToList();
            if (connected.Count == 0)
            {
                Say("Only the person helping switches charts. Press Ctrl+Alt+R to end remote assistance.");
                return;
            }
            if (FrontSession != null)
            {
                if (_ownTab >= 0) _tabs.FrontAt(_ownTab);
                else _tabs.Step(1);
                return;
            }
            // The last remote tab you were on, or the first person's when there has been none.
            var target = connected.FirstOrDefault(x => x.Id == _lastRemote) ?? connected[0];
            if (!_tabs.Front(target.Id))
                Say($"{target.Plain}'s remote chart tab is closed. Press Ctrl+Alt+R to end remote assistance.");
        }

        public RemoteTabList? RemoteTabs =>
            FrontSession is { Helping: true, Stage: RemoteStage.Connected, TheirTabs: { } names } x
                ? new RemoteTabList(x.Plain, names, x.Choosing?.Index ?? x.TheirFront)
                : null;

        public void RemoteTabGo(int index)
        {
            if (_person.UserId is not { } me || FrontSession is not { } x || RemoteTabs is not { } tabs)
            {
                Say("No remote assistance is running.");
                return;
            }
            if (index < 0 || index >= tabs.Names.Count)
            {
                Say(tabs.OnlyHas);
                return;
            }
            if (index == tabs.Front)
            {
                Say(tabs.AlreadyOn(index));
                return;
            }
            int choice = ++x.Choices;
            if (!_remote.TabGo(me, x.Id, index, tabs.Names[index], choice))
            {
                Say("That tab was not sent. Try again in a moment.");
                return;
            }
            x.Choosing = (choice, index);   // shown chosen at once; their answer confirms it
            Notify();
        }

        public void RemoteTabStep(int delta)
        {
            if (_person.UserId is not { } me || FrontSession is not { Helping: true } x) return;
            if (!_remote.TabStep(me, x.Id, delta)) Say("No remote assistance is running.");
        }

        // ── ILinkedChartsPanel: the dialogs ────────────────────────────────────

        public string FrontLabel => _tabs.FrontLabel;

        public IReadOnlyList<string> FrontLeftOut => _tabs.LeftOut();

        public LinkedSharePanel? FrontShare
        {
            get
            {
                if (_tabs.FrontLink is not { Role: TabLinkRole.SharedOwner } link || _person.UserId is not { } me)
                    return null;
                var log = _shares.Log(link.Key);
                if (log.Count == 0) return null;
                return new LinkedSharePanel(LinkFor(link.Key), log[^1].At, _shares.ViewerCount(me, link.Key), _tabs.LeftOut());
            }
        }

        /// <summary>The address a share is opened at (piece 6 serves it).</summary>
        public string LinkFor(string shareId) => $"{_baseUrl}/s/{shareId}";

        public async Task<string?> StartSharingAsync()
        {
            if (_person.UserId is not { } me) return SignIn;
            switch (_tabs.FrontLink?.Role)
            {
                case TabLinkRole.SharedOwner: return null;
                case TabLinkRole.SharedViewer:
                    return "This is someone else's chart. Copy it to your charts first with Ctrl+Alt+Shift+D.";
                case TabLinkRole.RemoteHelper:
                    return "This is the chart of the person you are helping. Only they can share it.";
            }
            string name = await _person.DisplayNameAsync() ?? "";
            string json = _tabs.CaptureFront();
            string? id = _shares.Start(me, name, json, out var why);
            if (id == null) return why;
            _last[id] = json;
            _tabs.SetFrontLink(new TabLink(TabLinkRole.SharedOwner, id, ""));
            Own(id);
            SaveSession();
            Notify();
            return null;
        }

        public void StopSharing()
        {
            if (_tabs.FrontLink is not { Role: TabLinkRole.SharedOwner } link || _person.UserId is not { } me) return;
            _shares.Stop(me, link.Key);
            _tabs.Unlink(link.Key);
            _last.Remove(link.Key);
            Disown(link.Key);
            SaveSession();
            Notify();
        }

        public Task<string?> NewLinkAsync()
        {
            if (_tabs.FrontLink is not { Role: TabLinkRole.SharedOwner } link || _person.UserId is not { } me)
                return Task.FromResult<string?>("This chart is not shared.");
            string? id = _shares.NewLink(me, link.Key, out var why);
            if (id == null)
            {
                _tabs.Unlink(link.Key);
                _last.Remove(link.Key);
                Disown(link.Key);
                Notify();
                return Task.FromResult(why);
            }
            _last.Remove(link.Key, out var json);
            if (json != null) _last[id] = json;
            _tabs.Unlink(link.Key);
            Disown(link.Key);
            _tabs.SetFrontLink(new TabLink(TabLinkRole.SharedOwner, id, ""));
            Own(id);
            SaveSession();
            Notify();
            return Task.FromResult<string?>(null);
        }

        public LinkedFollowPanel? FrontFollowed =>
            _tabs.FrontLink is { Role: TabLinkRole.SharedViewer } link && _follows.TryGetValue(link.Key, out var f)
                ? new LinkedFollowPanel(LinkedTabForm.Who(f.Owner), f.ChangedAt, f.OwnerOffline, f.ConnectionLost, f.Refused)
                : null;

        public Task<SharedOpen> OpenShareAsync(string shareId)
        {
            // Run in the queue, so a change the hub sends while the tab is being filled waits its turn.
            var done = new TaskCompletionSource<SharedOpen>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_queueGate)
                if (_disposed) return Task.FromResult(new SharedOpen(false, "This page is closing."));
            Enqueue(async () =>
            {
                try { done.TrySetResult(await OpenShareNowAsync(shareId)); }
                catch (Exception ex) { done.TrySetException(ex); }
            });
            return done.Task;
        }

        private async Task<SharedOpen> OpenShareNowAsync(string shareId)
        {
            bool wasFront = _tabs.FrontLink?.Key == shareId;
            if (_tabs.Front(shareId))
            {
                // Switching says the tab's name; already in front, it is said here.
                if (_tabs.FrontLink is { Role: TabLinkRole.SharedViewer } && !_follows.ContainsKey(shareId))
                {
                    // A tab kept from before, no longer followed: follow it again, or keep it as a copy.
                    var (again, now, refused) = await FollowAsync(shareId);
                    if (again == null)
                    {
                        _tabs.Unlink(shareId);
                        return new SharedOpen(false, $"{refused} The tab stays, as your own chart.");
                    }
                    _follows[shareId] = new Followed { Handle = again, Owner = now!.OwnerName, ChangedAt = now.ChangedAt, OwnerOffline = !now.OwnerOnline, OfflineSaid = !now.OwnerOnline };
                    await ApplyShareAsync(shareId, _follows[shareId], now.Json, away: true);
                }
                return new SharedOpen(true, wasFront ? $"Already open. {FrontName()}." : "Already open.");
            }

            if (_follows.Count >= MaxFollows) return new SharedOpen(false, TooManyFollows);
            var (handle, current, why) = await FollowAsync(shareId);
            if (handle == null) return new SharedOpen(false, $"{why} No tab was opened.");

            bool blank = _tabs.FrontIsBlank;
            if (!blank) _tabs.OpenTab();
            _tabs.SetFrontLink(new TabLink(TabLinkRole.SharedViewer, shareId, LinkedTabForm.Who(current!.OwnerName)));
            var followed = new Followed { Handle = handle, Owner = current.OwnerName, ChangedAt = current.ChangedAt, OwnerOffline = !current.OwnerOnline, OfflineSaid = !current.OwnerOnline };
            Remember(shareId, followed);
            _follows[shareId] = followed;

            var outcome = await _tabs.ApplyAsync(Mine(shareId, followed, current.Json));
            _last[shareId] = _tabs.CaptureFront();
            if (!outcome.Applied)
            {
                Unfollow(shareId);
                if (blank) _tabs.Unlink(shareId);
                else _tabs.Close(shareId);
                return new SharedOpen(false, $"{outcome.Problem ?? "The shared chart could not be shown."} No tab was opened.");
            }
            Notify();
            return new SharedOpen(true,
                $"{TabLabel.Possessive(LinkedTabForm.Who(current.OwnerName))} shared chart, {_tabs.FrontLabel}. Read only. "
                + $"Last changed {LinkedTime.Said(current.ChangedAt, _clock.GetUtcNow())}."
                + (followed.OwnerOffline ? " " + OfflineSaid(followed) : ""));
        }

        /// <summary>The front tab's name as the tab bar says it, with whose chart it is.</summary>
        private string FrontName() =>
            _tabs.FrontLink is { } link ? $"{_tabs.FrontLabel}, {TabLabel.LinkSuffix(link)}" : _tabs.FrontLabel;

        /// <summary>The line shown in the strip and said once when a desktop share's owner goes offline.</summary>
        private string OfflineSaid(Followed f) => SharedChartLines.Offline(LinkedTabForm.Who(f.Owner));

        /// <summary>Follows a share: a 24 character id is a chart shared from the desktop app (read
        /// through the relay), any other is one shared from a page on this website.</summary>
        private async Task<(IDisposable? Handle, SharedChartUpdate? Current, string? Why)> FollowAsync(string shareId)
        {
            if (SharedChartAddress.IsRelayId(shareId))
            {
                if (_relay == null) return (null, null, RelayShareFeed.NotAvailable);
                var r = await _relay.FollowAsync(shareId, new RelayViewer
                {
                    OnUpdate = update => Enqueue(() => ShareChangedAsync(update)),
                    OnOwner = online => Enqueue(() => OwnerChangedAsync(shareId, online)),
                    OnEnded = said => Enqueue(() => ShareEndedAsync(shareId, said)),
                    OnConnection = ok => Enqueue(() => ConnectionChangedAsync(shareId, ok)),
                    OnRefused = () => Enqueue(() => RefusedAsync(shareId)),
                });
                return (r.Handle, r.Current, r.Why);
            }
            var h = _shares.Follow(shareId,
                update => Enqueue(() => ShareChangedAsync(update)),
                said => Enqueue(() => ShareEndedAsync(shareId, said)),
                out var current, out var why);
            return (h, current, why);
        }

        internal Task OwnerChangedAsync(string shareId, bool online)
        {
            if (!_follows.TryGetValue(shareId, out var f) || f.OwnerOffline == !online) return Task.CompletedTask;
            f.OwnerOffline = !online;
            Notify();
            if (_tabs.FrontLink?.Key == shareId) SayStates(f);   // behind: said when the tab comes to the front
            return Task.CompletedTask;
        }

        internal Task ConnectionChangedAsync(string shareId, bool connected)
        {
            if (!_follows.TryGetValue(shareId, out var f) || f.ConnectionLost == !connected) return Task.CompletedTask;
            f.ConnectionLost = !connected;
            Notify();
            if (_tabs.FrontLink?.Key == shareId) SayStates(f);
            return Task.CompletedTask;
        }

        internal Task RefusedAsync(string shareId)
        {
            if (!_follows.TryGetValue(shareId, out var f) || f.Refused) return Task.CompletedTask;
            f.Refused = true;
            Notify();
            if (_tabs.FrontLink?.Key == shareId) SayStates(f);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Says, on the Interface channel, what is different about the shared chart's state since it was
        /// last said: the owner's app offline or back, the connection lost or back, an update refused.
        /// Each is said once per spell, and only where the person is looking at the chart; a change that
        /// came while the tab was behind is said as it comes to the front.
        /// </summary>
        private void SayStates(Followed f)
        {
            if (f.ConnectionLost != f.ConnectionSaid)
            {
                f.ConnectionSaid = f.ConnectionLost;
                Say(f.ConnectionLost ? SharedChartLines.ConnectionLost : SharedChartLines.Reconnected);
            }
            if (f.OwnerOffline != f.OfflineSaid)
            {
                f.OfflineSaid = f.OwnerOffline;
                Say(f.OwnerOffline ? OfflineSaid(f) : SharedChartLines.BackOnline(LinkedTabForm.Who(f.Owner)));
            }
            if (f.Refused != f.RefusedSaid)
            {
                f.RefusedSaid = f.Refused;
                Say(f.Refused ? SharedChartLines.Refused : SharedChartLines.UpToDate);
            }
        }

        private void Unfollow(string shareId)
        {
            if (_follows.Remove(shareId, out var f)) { f.Handle.Dispose(); Release(f); }
            _last.Remove(shareId);
        }

        private async Task ShareChangedAsync(SharedChartUpdate update)
        {
            if (!_follows.TryGetValue(update.ShareId, out var followed)) return;
            followed.Owner = update.OwnerName;
            followed.ChangedAt = update.ChangedAt;
            Remember(update.ShareId, followed);
            if (followed.Refused)
            {
                followed.Refused = false;   // said as "up to date again" where the person is looking, else when the tab comes to the front
                Notify();
                if (_tabs.FrontLink?.Key == update.ShareId) SayStates(followed);
            }
            if (_tabs.FrontLink?.Key != update.ShareId)
            {
                followed.Waiting = update;   // applied, and said once, when its tab comes to the front
                return;
            }
            followed.Waiting = null;
            await ApplyShareAsync(update.ShareId, followed, update.Json, away: false);
        }

        /// <summary>
        /// Applies the owner's chart to the front tab and says what changed on the Chart channel (F2
        /// mutes it; the strip shows it): "Cody changed ..." as it happens, "While you were away, Cody
        /// changed ..." on coming back to the tab. Nothing is said when nothing a person would notice
        /// changed. The owner's page already sends a run of edits as one change.
        /// </summary>
        private async Task ApplyShareAsync(string shareId, Followed followed, string json, bool away)
        {
            var outcome = await _tabs.ApplyAsync(Mine(shareId, followed, json));
            _last[shareId] = _tabs.CaptureFront();
            Notify();
            if (!outcome.Applied)
            {
                if (outcome.Problem != null) Say(outcome.Problem);
                return;
            }
            if (LinkedTabForm.Sentence(LinkedTabForm.Who(followed.Owner), outcome.Differences) is { } sentence)
                Say(away ? $"While you were away, {sentence}" : sentence, SpeechChannel.Chart);
        }

        private async Task ShareEndedAsync(string shareId, string said)
        {
            if (!_follows.TryGetValue(shareId, out var f)) return;
            if (said == SharedChartHub.TakenDownSaid || !SharedChartAddress.IsRelayId(shareId))
            {
                Unfollow(shareId);
                if (said == SharedChartHub.TakenDownSaid)
                {
                    // Closed first: closing says the tab now in front, and would cut this off.
                    _tabs.Remove(shareId);
                    Say($"{said} Its tab is closed.");
                }
                else
                {
                    _tabs.Unlink(shareId);
                    Say($"{said} The tab stays, as your own chart.");
                }
                Notify();
                return;
            }

            // A share from the desktop app: the tab keeps the chart. Its bars came from the shared feed,
            // which is gone now, so it becomes the real chart when the website can load it, and
            // otherwise keeps what it has and cannot update. A tab behind is done when it comes to the front.
            f.Handle.Dispose();
            Release(f);
            _last.Remove(shareId);
            f.EndedSaid = said;
            if (_tabs.FrontLink?.Key == shareId) await FinishEndedAsync(shareId, f);
            else Say(SharedChartLines.StoppedBehind(LinkedTabForm.Who(f.Owner)));   // heard at once, as an in-process share is
        }

        private async Task FinishEndedAsync(string shareId, Followed f)
        {
            string said = f.EndedSaid ?? RelayShareFeed.NotShared;
            _follows.Remove(shareId);
            _tabs.Unlink(shareId);
            bool real = await RewriteToRealChartAsync(f);
            Say(real ? $"{said} The tab stays, as your own chart." : $"{said} {SharedChartLines.KeptNoUpdate}");
            Notify();
        }

        public IReadOnlyList<LinkedLogEntry> FrontLog() =>
            _tabs.FrontLink is { Role: TabLinkRole.SharedOwner or TabLinkRole.SharedViewer } link
                ? (SharedChartAddress.IsRelayId(link.Key) ? (_relay?.Log(link.Key) ?? Array.Empty<SharedChartLogLine>()) : _shares.Log(link.Key)).Select(l => new LinkedLogEntry(l.At, l.Sentence)).ToList()
                : Array.Empty<LinkedLogEntry>();

        public RemotePanel Remote
        {
            get
            {
                if (_sessions.Count == 0) return RemotePanel.Off;
                var people = Helped.Select(x => new RemotePerson(x.Id, x.Other ?? "", x.Plain, x.Stage)).ToList();
                var primary = Asker ?? FrontSession ?? Helped.FirstOrDefault(x => x.Stage == RemoteStage.Connected) ?? Helped.First();
                bool asking = !primary.Helping;
                return new RemotePanel(primary.Stage, primary.Helping,
                    asking ? RemoteAssistHub.Shown(primary.Id) : null,
                    asking ? RemoteAssistHub.Spoken(primary.Id) : null,
                    primary.Other, people);
            }
        }

        public async Task<string?> AskForHelpAsync()
        {
            if (_person.UserId is not { } me) return SignIn;
            string name = await _person.DisplayNameAsync() ?? "";
            if (Asker is { } old) ForgetRemote(old);
            string? id = _remote.Ask(me, name, this, out var why);
            if (id == null) return why;
            _sessions[id] = new Session { Id = id, Helping = false, Side = this, Stage = RemoteStage.WaitingForHelper };
            Notify();
            return null;
        }

        public async Task<string> HelpAsync(string typedId)
        {
            if (_person.UserId is not { } me) return SignIn;
            if (Helped.Count() >= MaxHelping) return TooManyHelping;
            string name = await _person.DisplayNameAsync() ?? "";
            // One person is asking OR helping per ask: the page's own request ends first. The people
            // already being helped carry on.
            if (Asker is { } mine) { _remote.End(me, mine.Id); ForgetRemote(mine); }
            string id = RemoteAssistHub.Normalize(typedId);
            if (_sessions.ContainsKey(id)) return "You are already helping that person.";
            var side = new HelperSide(this, id);
            var result = _remote.Join(me, name, typedId, side);
            if (result.Waiting)
            {
                _sessions[id] = new Session { Id = id, Helping = true, Side = side, Stage = RemoteStage.WaitingForAllow };
                Notify();
            }
            return result.Said;
        }

        public void Answer(bool allow)
        {
            if (_person.UserId is not { } me || Asker is not { Stage: RemoteStage.AllowOrDeny } x) return;
            if (!_remote.Answer(me, x.Id, allow))
            {
                ForgetRemote(x);
                Say(RemoteAssistHub.Expired);
                Notify();
                return;
            }
            if (!allow)
            {
                ForgetRemote(x);
                Say("Request for help declined.");
                Notify();
            }
        }

        /// <summary>Ends the page's own request or session; a helper with one person ends that one, and
        /// with several ends the one whose tab is in front.</summary>
        public void EndRemote()
        {
            var x = Asker ?? FrontSession ?? (Helped.Count() == 1 ? Helped.First() : null);
            if (x != null) EndRemote(x.Id);
        }

        public void EndRemote(string sessionId)
        {
            if (!_sessions.TryGetValue(sessionId, out var x)) return;
            if (_person.UserId is { } me && _remote.End(me, x.Id)) return; // Ended says the rest
            ForgetRemote(x);
            Notify();
        }

        /// <summary>Clears one remote session of this page, closing a helper's remote tab.</summary>
        private void ForgetRemote(Session x)
        {
            if (x.Helping) _tabs.Close(x.Id);
            _sessions.Remove(x.Id);
            if (_lastRemote == x.Id) _lastRemote = null;
        }

        // ── IRemoteAssistSide: what the hub says, queued onto the page ─────────
        // The page's own side is the one asking for help (and, for a test, the only session); each
        // person helped has a HelperSide that names its session.

        void IRemoteAssistSide.AskedToAllow(string helperName) => Enqueue(() =>
        {
            if (Asker is not { } x) return Task.CompletedTask;
            x.Stage = RemoteStage.AllowOrDeny;
            x.Other = helperName;
            // Not said here: the dialog opens as an alertdialog whose description names the helper
            // and what they could do, so saying it too would be heard twice (accessibility lead).
            _bus.Publish(new OpenRemoteAssistEvent());
            Notify();
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.Connected(string otherName) { if (Lone is { } x) ConnectedIn(x.Id, otherName); }

        private void ConnectedIn(string id, string otherName) => Enqueue(() =>
        {
            if (!_sessions.TryGetValue(id, out var x)) return Task.CompletedTask;
            x.Stage = RemoteStage.Connected;
            x.Other = otherName;
            if (x.Helping)
            {
                if (_tabs.FrontLink?.Role != TabLinkRole.RemoteHelper) _ownTab = _tabs.FrontIndex;
                // "Sam's chart" is the tab's name; two people called Sam keep their account ends.
                string plain = PlainName(otherName);
                bool clash = Helped.Any(o => o != x && o.Other != null && PlainName(o.Other) == plain);
                _tabs.OpenTab();
                _tabs.SetFrontLink(new TabLink(TabLinkRole.RemoteHelper, id, clash ? otherName : plain));
                Say($"Connected to {otherName}. Their chart is in a new tab. Press Ctrl+Alt+Shift+R to switch "
                    + "between your chart and theirs. Ctrl+Alt+Shift+T goes to the tab bar to reach other people's tabs. Press Ctrl+Alt+R to end it.");
            }
            else
            {
                Say($"{otherName} is connected and can control your chart. Press Ctrl+Alt+R to end it at any time.");
                SendRemote(x, force: true);
                SendTabs(x);
            }
            Notify();
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.Notice(string said) { if (Lone is { } x) NoticeIn(x.Id, said); }

        /// <summary>What the hub says about a session, with the person named when this page helps several:
        /// "Remote assistance ends in 1 minute." becomes "Remote assistance with Sam ends in 1 minute."</summary>
        private static string Named(Session x, string said)
        {
            if (!x.Helping || said.Contains(x.Plain, StringComparison.Ordinal)) return said;
            const string lead = "Remote assistance";
            return said.StartsWith(lead + " ", StringComparison.Ordinal)
                ? $"{lead} with {x.Plain}{said[lead.Length..]}"
                : $"{x.Plain}: {said}";
        }

        private void NoticeIn(string id, string said) => Enqueue(() =>
        {
            if (!_sessions.TryGetValue(id, out var who)) return Task.CompletedTask;
            Say(Named(who, said));
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.FormArrived(string json, string? keyEcho) { if (Lone is { } x) FormArrivedIn(x.Id, json); }

        private void FormArrivedIn(string id, string json) => Enqueue(async () =>
        {
            if (!_sessions.TryGetValue(id, out var x) || x.Stage != RemoteStage.Connected) return;
            if (x.Helping && _tabs.FrontLink?.Key != x.Id)
            {
                x.Pending = json;   // only the latest form is kept; applied when the remote tab comes to the front
                return;
            }
            if (!x.Helping && _tabs.FrontLink is { Role: TabLinkRole.SharedViewer })
            {
                // A read-only tab takes only its owner's changes; the helper is shown it as it is.
                SendRemote(x, force: true);
                return;
            }
            await ApplyRemoteAsync(x, json, away: false);
        });

        private async Task ApplyRemoteAsync(Session x, string json, bool away)
        {
            var outcome = await _tabs.ApplyAsync(json);
            x.Last = _tabs.CaptureFront();
            x.Seeded = true;
            if (!outcome.Applied)
            {
                if (outcome.Problem != null) Say(outcome.Problem);
                return;
            }
            if (LinkedTabForm.Sentence(x.Plain, outcome.Differences) is { } sentence)
                Say(away ? $"Earlier, {sentence}" : sentence, SpeechChannel.Chart);
        }

        void IRemoteAssistSide.CursorArrived(DateTime barTimeUtc) { /* the shared cursor is not built yet */ }

        void IRemoteAssistSide.TabStepAsked(int delta) => Enqueue(() =>
        {
            if (Asker is not { Stage: RemoteStage.Connected }) return Task.CompletedTask;
            _tabs.Step(delta);   // the new front tab's form goes back through SyncFront
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.TabGoAsked(int index, string name, int choice) => Enqueue(() =>
        {
            if (Asker is not { Stage: RemoteStage.Connected } x) return Task.CompletedTask;
            x.ChoiceAnswered = choice;
            // By the name the helper saw: a tab closed or opened in between never brings up another chart.
            var names = TabNames();
            if (index < names.Count && names[index] == name && index != _tabs.FrontIndex) _tabs.FrontAt(index);
            SendTabs(x);   // the answer: the new front, or the list as it is now
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.TabsArrived(IReadOnlyList<string> names, int front, int answered)
        {
            if (Lone is { } x) TabsArrivedIn(x.Id, names, front, answered);
        }

        private void TabsArrivedIn(string id, IReadOnlyList<string> names, int front, int answered) => Enqueue(() =>
        {
            if (!_sessions.TryGetValue(id, out var x) || !x.Helping || x.Stage != RemoteStage.Connected
                || front < 0 || front >= names.Count) return Task.CompletedTask;
            var was = x.TheirTabs;
            int wasFront = x.TheirFront;
            x.TheirTabs = names;
            x.TheirFront = front;
            var now = new RemoteTabList(x.Plain, names, front);
            bool looking = _tabs.FrontLink is { Role: TabLinkRole.RemoteHelper } link && link.Key == x.Id;
            if (x.Choosing is { } choosing)
            {
                if (answered < choosing.Choice)
                {
                    Notify();   // a list from before the choice: it is still on its way
                    return Task.CompletedTask;
                }
                x.Choosing = null;
                if (answered == choosing.Choice && front != choosing.Index)
                    Say(now.NoLongerOpen(choosing.Index));
            }
            else if (looking && was != null && names.Count < was.Count && names[front] != was[wasFront])
            {
                // The tab the helper was on closed under them (lead rule 9); other changes are silent.
                Say(now.ClosedATab);
            }
            Notify();
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.Ended(string why) { if (Lone is { } x) EndedIn(x.Id, why); }

        private void EndedIn(string id, string why) => Enqueue(() =>
        {
            // Said about the session the hub spoke of; a page that has since started another
            // (asking again ends the last one first) does not lose the new one.
            if (!_sessions.TryGetValue(id, out var x)) return Task.CompletedTask;
            ForgetRemote(x);
            // The helper hears which of the people it was.
            Say(Named(x, why == "Remote assistance ended." ? "Remote assistance ended." : why));
            Notify();
            return Task.CompletedTask;
        });

        /// <summary>"Sam (…4b2c)" without the account suffix, for the tab's name and spoken changes.</summary>
        public static string PlainName(string named)
        {
            int at = named.LastIndexOf(" (…", StringComparison.Ordinal);
            return at > 0 && named.EndsWith(')') ? named[..at] : named;
        }

        /// <summary>The page closed: its remote session ends; its shares stay up (they outlive a page).</summary>
        public void Dispose()
        {
            lock (_queueGate)
            {
                if (_disposed) return;
                _disposed = true;
            }
            _watch.Dispose();
            _remote.EndSide(this);
            foreach (var x in _sessions.Values) _remote.EndSide(x.Side);
            foreach (var f in _follows.Values) { f.Handle.Dispose(); Release(f); }
            _follows.Clear();
            // The page closed, not the tabs: its shares stay up for the restored tabs.
            lock (_owned)
            {
                foreach (var id in _owned) _shares.Release(id);
                _owned.Clear();
            }
        }
    }
}
