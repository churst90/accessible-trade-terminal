using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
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

        // Last text sent or applied, per link key (a share id, or "remote" for the session).
        private readonly Dictionary<string, string> _last = new();
        private const string RemoteKey = "remote";

        // Remote assistance on this page.
        private RemoteStage _stage = RemoteStage.None;
        private bool _helping;
        private string? _sessionId;
        private string? _other;
        private string? _pendingRemote;
        private bool _seeded;   // the helper has the other person's chart; until then it sends nothing
        private int _ownTab = -1;

        // The tab bar of the person helped. Their side: the last list sent, and the helper's last
        // choice answered. The helper's side: their tabs as last heard, and a choice on its way.
        private string? _tabsSent;
        private int _choiceAnswered;
        private IReadOnlyList<string>? _theirTabs;
        private int _theirFront;
        private int _choices;
        private (int Choice, int Index)? _choosing;

        // Shared charts this page follows read only, by link: the hub's handle, whose chart it is,
        // when it last changed, and the newest form that came while its tab was behind.
        private sealed class Followed
        {
            public required IDisposable Handle { get; init; }
            public required string Owner { get; set; }
            public DateTimeOffset ChangedAt { get; set; }
            public SharedChartUpdate? Waiting { get; set; }
        }
        private readonly Dictionary<string, Followed> _follows = new();

        public LinkedChartsAttachment(SharedChartHub shares, RemoteAssistHub remote, ILinkedPerson person,
            ILinkedTabSurface tabs, IEventBus bus, string baseUrl, TimeProvider? clock = null,
            SharedChartReports? reports = null, Action? saveSession = null)
        {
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
            if (link is { Role: TabLinkRole.RemoteHelper } && link.Key == _sessionId && _pendingRemote is { } waiting)
            {
                _pendingRemote = null;
                await ApplyRemoteAsync(waiting);
                return;
            }

            if (link?.Role != TabLinkRole.RemoteHelper) _ownTab = _tabs.FrontIndex;

            if (link is { Role: TabLinkRole.SharedOwner } owned) Publish(owned.Key);

            if (_stage == RemoteStage.Connected && _sessionId != null
                && (!_helping || (_seeded && link is { Role: TabLinkRole.RemoteHelper } && link.Key == _sessionId)))
                SendRemote(force: false);

            if (_stage == RemoteStage.Connected && !_helping) SendTabs();
        }

        // The person helped: their tab names and the one in front go to the helper's tab bar, each
        // time they change and with each answer to a choice.
        private void SendTabs()
        {
            if (_person.UserId is not { } me || _sessionId is not { } id || _helping) return;
            var names = TabNames();
            int front = _tabs.FrontIndex;
            string sent = $"{front}|{_choiceAnswered}|{string.Join('\n', names)}";
            if (sent == _tabsSent) return;
            if (_remote.Tabs(me, id, names, front, _choiceAnswered)) _tabsSent = sent;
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

        private void SendRemote(bool force)
        {
            if (_person.UserId is not { } me || _sessionId is not { } id) return;
            string json = _tabs.CaptureFront();
            if (!force && _last.TryGetValue(RemoteKey, out var was) && was == json) return;
            if (_remote.Send(me, id, json, keyEcho: null, out var why)) _last[RemoteKey] = json;
            else if (why != null && _stage == RemoteStage.Connected) Say(why);
        }

        // ── ILinkedCharts: the keys ────────────────────────────────────────────

        // One key connects and disconnects (Cody): while a session runs it opens on "End remote assistance?".
        public void RemoteAssist() => _bus.Publish(new OpenRemoteAssistEvent(ConfirmEnd: _stage == RemoteStage.Connected));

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
            Unfollow(link.Key);
            _tabs.SetFrontLink(null);
            Say(_person.UserId == null
                ? "Copied for this visit. Sign in to keep it."
                : "Copied to your charts. This tab is now yours to edit.");
            Notify();
        }

        public void RemoteSwitch()
        {
            if (_stage != RemoteStage.Connected || _sessionId == null)
            {
                Say("No remote assistance is running. Press Ctrl+Alt+R to start it.");
                return;
            }
            if (!_helping)
            {
                Say("Only the person helping switches charts. Press Ctrl+Alt+R to end remote assistance.");
                return;
            }
            if (_tabs.FrontLink?.Key == _sessionId)
            {
                if (_ownTab >= 0) _tabs.FrontAt(_ownTab);
                else _tabs.Step(1);
            }
            else if (!_tabs.Front(_sessionId))
            {
                Say("The remote chart's tab is closed. Press Ctrl+Alt+R to end remote assistance.");
            }
        }

        public RemoteTabList? RemoteTabs =>
            _helping && _stage == RemoteStage.Connected && _theirTabs is { } names
            && _tabs.FrontLink is { Role: TabLinkRole.RemoteHelper } link && link.Key == _sessionId
                ? new RemoteTabList(PlainName(_other ?? ""), names, _choosing?.Index ?? _theirFront)
                : null;

        public void RemoteTabGo(int index)
        {
            if (_person.UserId is not { } me || _sessionId is not { } id || RemoteTabs is not { } tabs)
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
            int choice = ++_choices;
            if (!_remote.TabGo(me, id, index, tabs.Names[index], choice))
            {
                Say("That tab was not sent. Try again in a moment.");
                return;
            }
            _choosing = (choice, index);   // shown chosen at once; their answer confirms it
            Notify();
        }

        public void RemoteTabStep(int delta)
        {
            if (_person.UserId is not { } me || _sessionId is not { } id || !_helping) return;
            if (!_remote.TabStep(me, id, delta)) Say("No remote assistance is running.");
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
                ? new LinkedFollowPanel(PlainName(f.Owner), f.ChangedAt)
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
                    var again = Follow(shareId, out var now, out var refused);
                    if (again == null)
                    {
                        _tabs.Unlink(shareId);
                        return new SharedOpen(false, $"{refused} The tab stays, as your own chart.");
                    }
                    _follows[shareId] = new Followed { Handle = again, Owner = now!.OwnerName, ChangedAt = now.ChangedAt };
                    await ApplyShareAsync(shareId, _follows[shareId], now.Json, away: true);
                }
                return new SharedOpen(true, wasFront ? $"Already open. {FrontName()}." : "Already open.");
            }

            if (_follows.Count >= MaxFollows) return new SharedOpen(false, TooManyFollows);
            var handle = Follow(shareId, out var current, out var why);
            if (handle == null) return new SharedOpen(false, $"{why} No tab was opened.");

            bool blank = _tabs.FrontIsBlank;
            if (!blank) _tabs.OpenTab();
            _tabs.SetFrontLink(new TabLink(TabLinkRole.SharedViewer, shareId, PlainName(current!.OwnerName)));
            var followed = new Followed { Handle = handle, Owner = current.OwnerName, ChangedAt = current.ChangedAt };
            _follows[shareId] = followed;

            var outcome = await _tabs.ApplyAsync(current.Json);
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
                $"{TabLabel.Possessive(PlainName(current.OwnerName))} shared chart, {_tabs.FrontLabel}. Read only. "
                + $"Last changed {LinkedTime.Said(current.ChangedAt, _clock.GetUtcNow())}.");
        }

        /// <summary>The front tab's name as the tab bar says it, with whose chart it is.</summary>
        private string FrontName() =>
            _tabs.FrontLink is { } link ? $"{_tabs.FrontLabel}, {TabLabel.LinkSuffix(link)}" : _tabs.FrontLabel;

        private IDisposable? Follow(string shareId, out SharedChartUpdate? current, out string? why) =>
            _shares.Follow(shareId,
                update => Enqueue(() => ShareChangedAsync(update)),
                said => Enqueue(() => ShareEndedAsync(shareId, said)),
                out current, out why);

        private void Unfollow(string shareId)
        {
            if (_follows.Remove(shareId, out var f)) f.Handle.Dispose();
            _last.Remove(shareId);
        }

        private async Task ShareChangedAsync(SharedChartUpdate update)
        {
            if (!_follows.TryGetValue(update.ShareId, out var followed)) return;
            followed.Owner = update.OwnerName;
            followed.ChangedAt = update.ChangedAt;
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
            var outcome = await _tabs.ApplyAsync(json);
            _last[shareId] = _tabs.CaptureFront();
            Notify();
            if (!outcome.Applied)
            {
                if (outcome.Problem != null) Say(outcome.Problem);
                return;
            }
            if (LinkedTabForm.Sentence(PlainName(followed.Owner), outcome.Differences) is { } sentence)
                Say(away ? $"While you were away, {sentence}" : sentence, SpeechChannel.Chart);
        }

        private Task ShareEndedAsync(string shareId, string said)
        {
            if (!_follows.ContainsKey(shareId)) return Task.CompletedTask;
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
            return Task.CompletedTask;
        }

        public IReadOnlyList<LinkedLogEntry> FrontLog() =>
            _tabs.FrontLink is { Role: TabLinkRole.SharedOwner or TabLinkRole.SharedViewer } link
                ? _shares.Log(link.Key).Select(l => new LinkedLogEntry(l.At, l.Sentence)).ToList()
                : Array.Empty<LinkedLogEntry>();

        public RemotePanel Remote => _stage == RemoteStage.None
            ? RemotePanel.Off
            : new RemotePanel(_stage, _helping,
                _helping || _sessionId == null ? null : RemoteAssistHub.Shown(_sessionId),
                _helping || _sessionId == null ? null : RemoteAssistHub.Spoken(_sessionId),
                _other);

        public async Task<string?> AskForHelpAsync()
        {
            if (_person.UserId is not { } me) return SignIn;
            string name = await _person.DisplayNameAsync() ?? "";
            ForgetRemote();
            string? id = _remote.Ask(me, name, this, out var why);
            if (id == null) return why;
            _sessionId = id;
            _helping = false;
            _stage = RemoteStage.WaitingForHelper;
            Notify();
            return null;
        }

        public async Task<string> HelpAsync(string typedId)
        {
            if (_person.UserId is not { } me) return SignIn;
            string name = await _person.DisplayNameAsync() ?? "";
            if (_sessionId is { } old) _remote.End(me, old);   // one at a time
            ForgetRemote();
            var result = _remote.Join(me, name, typedId, this);
            if (result.Waiting)
            {
                _sessionId = RemoteAssistHub.Normalize(typedId);
                _helping = true;
                _stage = RemoteStage.WaitingForAllow;
                Notify();
            }
            return result.Said;
        }

        public void Answer(bool allow)
        {
            if (_person.UserId is not { } me || _sessionId is not { } id || _helping || _stage != RemoteStage.AllowOrDeny)
                return;
            if (!_remote.Answer(me, id, allow))
            {
                ForgetRemote();
                Say(RemoteAssistHub.Expired);
                Notify();
                return;
            }
            if (!allow)
            {
                ForgetRemote();
                Say("Request for help declined.");
                Notify();
            }
        }

        public void EndRemote()
        {
            if (_sessionId is { } id && _person.UserId is { } me && _remote.End(me, id)) return; // Ended says the rest
            ForgetRemote();
            Notify();
        }

        /// <summary>Clears this page's remote assistance, closing a helper's remote tab.</summary>
        private void ForgetRemote()
        {
            if (_helping && _sessionId != null) _tabs.Close(_sessionId);
            _stage = RemoteStage.None;
            _helping = false;
            _sessionId = null;
            _other = null;
            _pendingRemote = null;
            _seeded = false;
            _last.Remove(RemoteKey);
            _tabsSent = null;
            _choiceAnswered = 0;
            _theirTabs = null;
            _choosing = null;
        }

        // ── IRemoteAssistSide: what the hub says, queued onto the page ─────────

        void IRemoteAssistSide.AskedToAllow(string helperName) => Enqueue(() =>
        {
            if (_helping || _sessionId == null) return Task.CompletedTask;
            _stage = RemoteStage.AllowOrDeny;
            _other = helperName;
            // Not said here: the dialog opens as an alertdialog whose description names the helper
            // and what they could do, so saying it too would be heard twice (accessibility lead).
            _bus.Publish(new OpenRemoteAssistEvent());
            Notify();
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.Connected(string otherName) => Enqueue(() =>
        {
            if (_sessionId == null) return Task.CompletedTask;
            _stage = RemoteStage.Connected;
            _other = otherName;
            if (_helping)
            {
                _ownTab = _tabs.FrontIndex;
                _tabs.OpenTab();
                _tabs.SetFrontLink(new TabLink(TabLinkRole.RemoteHelper, _sessionId, PlainName(otherName)));
                Say($"Connected to {otherName}. Their chart is in a new tab. Press Ctrl+Alt+Shift+R to switch "
                    + "between your chart and theirs. Press Ctrl+Alt+R to end it.");
            }
            else
            {
                Say($"{otherName} is connected and can control your chart. Press Ctrl+Alt+R to end it at any time.");
                SendRemote(force: true);
                SendTabs();
            }
            Notify();
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.Notice(string said) => Enqueue(() =>
        {
            Say(said);
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.FormArrived(string json, string? keyEcho) => Enqueue(async () =>
        {
            if (_stage != RemoteStage.Connected || _sessionId == null) return;
            if (_helping && _tabs.FrontLink?.Key != _sessionId)
            {
                _pendingRemote = json;   // applied when the remote tab comes to the front
                return;
            }
            if (!_helping && _tabs.FrontLink is { Role: TabLinkRole.SharedViewer })
            {
                // A read-only tab takes only its owner's changes; the helper is shown it as it is.
                SendRemote(force: true);
                return;
            }
            await ApplyRemoteAsync(json);
        });

        private async Task ApplyRemoteAsync(string json)
        {
            var outcome = await _tabs.ApplyAsync(json);
            _last[RemoteKey] = _tabs.CaptureFront();
            _seeded = true;
            if (!outcome.Applied)
            {
                if (outcome.Problem != null) Say(outcome.Problem);
                return;
            }
            if (LinkedTabForm.Sentence(PlainName(_other ?? ""), outcome.Differences) is { } sentence)
                Say(sentence, SpeechChannel.Chart);
        }

        void IRemoteAssistSide.CursorArrived(DateTime barTimeUtc) { /* the shared cursor is not built yet */ }

        void IRemoteAssistSide.TabStepAsked(int delta) => Enqueue(() =>
        {
            if (_helping || _stage != RemoteStage.Connected) return Task.CompletedTask;
            _tabs.Step(delta);   // the new front tab's form goes back through SyncFront
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.TabGoAsked(int index, string name, int choice) => Enqueue(() =>
        {
            if (_helping || _stage != RemoteStage.Connected) return Task.CompletedTask;
            _choiceAnswered = choice;
            // By the name the helper saw: a tab closed or opened in between never brings up another chart.
            var names = TabNames();
            if (index < names.Count && names[index] == name && index != _tabs.FrontIndex) _tabs.FrontAt(index);
            SendTabs();   // the answer: the new front, or the list as it is now
            return Task.CompletedTask;
        });

        void IRemoteAssistSide.TabsArrived(IReadOnlyList<string> names, int front, int answered) => Enqueue(() =>
        {
            if (!_helping || _stage != RemoteStage.Connected || front < 0 || front >= names.Count) return Task.CompletedTask;
            var was = _theirTabs;
            int wasFront = _theirFront;
            _theirTabs = names;
            _theirFront = front;
            var now = new RemoteTabList(PlainName(_other ?? ""), names, front);
            bool looking = _tabs.FrontLink is { Role: TabLinkRole.RemoteHelper } link && link.Key == _sessionId;
            if (_choosing is { } choosing)
            {
                if (answered < choosing.Choice)
                {
                    Notify();   // a list from before the choice: it is still on its way
                    return Task.CompletedTask;
                }
                _choosing = null;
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

        void IRemoteAssistSide.Ended(string why)
        {
            // Said about the session this page had when the hub spoke; a page that has since started
            // another (asking again ends the last one first) does not lose the new one.
            string? about = _sessionId;
            Enqueue(() => EndedAsync(about, why));
        }

        private Task EndedAsync(string? about, string why)
        {
            if (_stage == RemoteStage.None || _sessionId != about) return Task.CompletedTask;
            ForgetRemote();
            Say(why);
            Notify();
            return Task.CompletedTask;
        }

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
            foreach (var f in _follows.Values) f.Handle.Dispose();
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
