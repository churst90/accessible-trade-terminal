using System.Reactive.Linq;
using System.Text;
using System.Text.Json;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Core.Services.Sharing.Relay;

/// <summary>
/// <b>Sharing a chart from the desktop app.</b> The desktop's <see cref="ILinkedCharts"/> and the panel
/// the Share dialog reads. One per window; the connection to the sharing service is the app's one
/// <see cref="RelayShareClient"/>. Remote assistance does not exist here (<see cref="CanRemoteAssist"/>).
///
/// <para><b>What goes out, and how often</b> (the snapshot policy; the service allows 30 changes in
/// 10 seconds for the whole account and every snapshot counts):</para>
/// <list type="bullet">
/// <item>A full snapshot on start, on a new link and on every reconnect.</item>
/// <item>A full snapshot when the chart's structure changed (its recipe, the series that are shared, its
/// instrument): once the change is 400 ms old, and at most one a second.</item>
/// <item>When only the bars moved: a small update at most once a second, and a full snapshot at most every
/// 15 seconds while anything changed, so someone who opens the link late sees a fresh chart.</item>
/// <item>The client itself never sends more than <see cref="RelayShareClient.Budget"/> in any 10 seconds;
/// updates stop at <see cref="RelayShareClient.UpdateBudget"/> so a structural snapshot always has room.
/// A change held back is sent by the next pass, or covered by the next full snapshot.</item>
/// </list>
/// </summary>
public sealed class RelayLinkedCharts : ILinkedCharts, ILinkedChartsPanel, IDisposable
{
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(400);
    public static readonly TimeSpan MinGap = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan SnapshotEvery = TimeSpan.FromSeconds(15);

    private const string OthersChart = "This is someone else's chart. Copy it to your charts first with Ctrl+Alt+Shift+D.";
    private const string HelpChart = "This is the chart of the person you are helping. Only they can share it.";
    private const string NoRecipe = "This chart is too big to share.";

    private readonly IWorkspaceStore _store;
    private readonly ILinkedTabSurface _tabs;
    private readonly LinkedTabApplier _applier;
    private readonly IIndicatorEngine _engine;
    private readonly DemoPolicy _policy;
    private readonly IRelayAccount _account;
    private readonly RelayShareClient _client;
    private readonly IEventBus _bus;
    private readonly TimeProvider _time;
    private readonly IRelaySpeaker _speaker;
    private readonly IDisposable _watch;
    private readonly ITimer _timer;
    private readonly object _gate = new();
    private readonly Dictionary<string, Pacing> _shares = new();
    private readonly Dictionary<string, ShareOptions> _options = new();
    private int _pumping;

    private sealed class Pacing
    {
        public string? StructKey, BarsKey;
        public DateTimeOffset LastSnapshot = DateTimeOffset.MinValue, LastUpdate = DateTimeOffset.MinValue, ChangedAt;
        public DateTimeOffset StructSince = DateTimeOffset.MinValue;
    }

    public RelayLinkedCharts(IWorkspaceStore store, ILinkedTabSurface tabs, LinkedTabApplier applier,
        IIndicatorEngine engine, DemoPolicy policy, IRelayAccount account, RelayShareClient client,
        IEventBus bus, TimeProvider? time = null)
    {
        _store = store; _tabs = tabs; _applier = applier; _engine = engine; _policy = policy;
        _account = account; _client = client; _bus = bus; _time = time ?? TimeProvider.System;
        _speaker = account.AttachSpeaker(text => _bus.Publish(new AnnouncementEvent(text, Interrupt: false, Channel: SpeechChannel.Interface)));
        _client.Ended += OnEnded;
        _watch = tabs.Changes(Quiet).Subscribe(_ => _ = PumpAsync());
        _timer = _time.CreateTimer(_ => _ = PumpAsync(), null, MinGap, MinGap);
    }

    public event Action? Changed;
    public bool CanRemoteAssist => false;
    public bool HasShareOptions => true;

    // ── ILinkedCharts ───────────────────────────────────────────────────────────

    public void Share() { _speaker.Claim(); _bus.Publish(new OpenShareDialogEvent()); }
    public void ShowLog() => Website("The list of changes to a shared chart");
    public void RemoteAssist() { }
    public void RemoteSwitch() { }
    public void RemoteTabStep(int delta) { }
    public void CopyToMyCharts() => Website("Copying a shared chart");
    public void Report() => Website("Reporting a shared chart");

    private void Website(string what) =>
        _bus.Publish(new AnnouncementEvent(what + " is on the website for now.", Interrupt: true, Channel: SpeechChannel.Interface));

    // ── The panel ───────────────────────────────────────────────────────────────

    public string FrontLabel => _tabs.FrontLabel;
    public IReadOnlyList<string> FrontLeftOut => _tabs.LeftOut();
    public LinkedFollowPanel? FrontFollowed => null;
    public RemotePanel Remote => RemotePanel.Off;
    public Task<string?> AskForHelpAsync() => Task.FromResult<string?>(null);
    public Task<string> HelpAsync(string typedId) => Task.FromResult("");
    public void Answer(bool allow) { }
    public void EndRemote() { }
    public Task<SharedOpen> OpenShareAsync(string shareId) => Task.FromResult(new SharedOpen(false, "Opening shared charts is on the website for now."));
    public IReadOnlyList<LinkedLogEntry> FrontLog() => [];

    public LinkedSharePanel? FrontShare
    {
        get
        {
            if (_tabs.FrontLink is not { Role: TabLinkRole.SharedOwner } link) return null;
            DateTimeOffset at;
            lock (_gate) at = _shares.TryGetValue(link.Key, out var p) && p.ChangedAt != default ? p.ChangedAt : _time.GetUtcNow();
            // Who is watching is not sent to the owner, so the count is "not known" (-1), not "nobody".
            var notes = Evaluate(_applier.FrontForm(), OptionsFor(link.Key)).Reasons
                .Where(r => !r.NeedsConfirmation).Select(r => r.Text).ToList();
            return new LinkedSharePanel(RelayEndpoint.LinkFor(_account.Site, link.Key), at, -1, notes);
        }
    }

    public ShareCheckResult? CheckShare(ShareOptions options) => Evaluate(_applier.FrontForm(), options);

    private ShareCheckResult Evaluate(TabConfiguration tab, ShareOptions options) =>
        ShareCheck.Evaluate(tab, options, _engine.OriginOf,
            p => _policy.HostedProviders.Contains(p, StringComparer.OrdinalIgnoreCase),
            p => p);

    public async Task<SharePrepared> PrepareShareAsync(ShareOptions options)
    {
        if (!_account.SignedIn) return Said(RelayShareClient.NeedsAccount);
        string? role = RoleProblem();
        if (role != null) return new SharePrepared(role, null);
        if (!await _client.EnsureConnectedAsync().ConfigureAwait(false)) return Said(RelayShareClient.Unavailable);
        return new SharePrepared(null, CheckShare(options));
    }

    /// <summary>A problem that stops a share: said here, once, because the dialog does not say what this panel returns.</summary>
    private string Fail(string text)
    {
        _account.Announce(text);
        return text;
    }

    private SharePrepared Said(string line)
    {
        _account.Announce(line);
        return new SharePrepared(line, null);
    }

    private string? RoleProblem() => _tabs.FrontLink?.Role switch
    {
        TabLinkRole.SharedViewer => OthersChart,
        TabLinkRole.RemoteHelper => HelpChart,
        _ => null,
    };

    public Task<string?> StartSharingAsync() => StartSharingAsync(new ShareOptions());

    public async Task<string?> StartSharingAsync(ShareOptions options)
    {
        if (!_account.SignedIn) return Fail(RelayShareClient.NeedsAccount);
        if (_tabs.FrontLink?.Role == TabLinkRole.SharedOwner) return null;
        string? role = RoleProblem();
        if (role != null) return Fail(role);

        var tab = _applier.FrontForm();
        var check = Evaluate(tab, options);
        if (check.Blocked) return Fail(check.Reasons.FirstOrDefault()?.Text ?? "This chart cannot be shared.");
        string recipe = _applier.CaptureFront();
        if (Encoding.UTF8.GetByteCount(recipe) > RelayShareLimits.MaxRecipeBytes) return Fail(NoRecipe);

        var first = BuildSnapshot(tab, check, "pending", out string why);
        if (first == null) return Fail(why);
        var r = await _client.StartAsync(recipe, first, () => null).ConfigureAwait(false);
        if (!r.Ok || r.Id == null)
        {
            return Fail(r.Code == RelayShareClient.Down ? RelayShareClient.Unavailable : r.Message ?? RelayShareClient.Unavailable);
        }
        string id = r.Id;
        Adopt(id, options);
        _tabs.SetFrontLink(new TabLink(TabLinkRole.SharedOwner, id, ""));
        // The id is known only now, so the snapshot that carries it goes out right away.
        await SendSnapshotAsync(id).ConfigureAwait(false);
        Changed?.Invoke();
        return null;
    }

    public void StopSharing()
    {
        if (_tabs.FrontLink is not { Role: TabLinkRole.SharedOwner } link) return;
        string id = link.Key;
        Forget(id);
        _tabs.Unlink(id);
        _ = _client.StopAsync(id);
        Changed?.Invoke();
    }

    public async Task<string?> NewLinkAsync()
    {
        if (_tabs.FrontLink is not { Role: TabLinkRole.SharedOwner } link) return "This chart is not shared.";
        string old = link.Key;
        var options = OptionsFor(old);
        var r = await _client.NewLinkAsync(old, () => null).ConfigureAwait(false);
        if (!r.Ok || r.Id == null)
        {
            if (r.Code == RelayShareClient.Down) return Fail(RelayShareClient.Unavailable);
            if (r.Code == RelayShareProtocol.Codes.NotYours) { Forget(old); _tabs.Unlink(old); Changed?.Invoke(); }
            return Fail(r.Message ?? "Could not make a new link.");
        }
        Forget(old);
        Adopt(r.Id, options);
        _tabs.SetFrontLink(new TabLink(TabLinkRole.SharedOwner, r.Id, ""));
        await SendSnapshotAsync(r.Id).ConfigureAwait(false);
        Changed?.Invoke();
        return null;
    }

    /// <summary>The tabs came back from a saved workspace: shared tabs that are still live carry on, the others stop being shared.</summary>
    public void TabsRestored()
    {
        foreach (var key in _tabs.OwnedKeys())
        {
            if (!_account.SignedIn) { _tabs.Unlink(key); continue; }
            Adopt(key, OptionsFor(key));
        }
        Changed?.Invoke();
    }

    // ── Keeping a share fresh ───────────────────────────────────────────────────

    private ShareOptions OptionsFor(string id)
    {
        lock (_gate) return _options.TryGetValue(id, out var o) ? o : new ShareOptions();
    }

    private void Adopt(string id, ShareOptions options)
    {
        lock (_gate) { _options[id] = options; _shares[id] = new Pacing(); }
        _client.Adopt(id, () => SnapshotFor(id));
    }

    private void Forget(string id)
    {
        lock (_gate) { _options.Remove(id); _shares.Remove(id); }
        _client.Release(id);
    }

    private void OnEnded(string id, bool takenDown)
    {
        bool mine;
        lock (_gate) mine = _shares.ContainsKey(id);
        if (!mine) return;
        Forget(id);
        _tabs.Unlink(id);
        _account.Announce(takenDown ? "A chart you shared was taken down." : "A chart you shared is no longer shared.");
        Changed?.Invoke();
    }

    /// <summary>The current snapshot of the front chart for share <paramref name="id"/>, when that is the chart in front.</summary>
    private string? SnapshotFor(string id)
    {
        if (_tabs.FrontLink is not { Role: TabLinkRole.SharedOwner } l || l.Key != id) return null;
        var tab = _applier.FrontForm();
        return BuildSnapshot(tab, Evaluate(tab, OptionsFor(id)), id, out _);
    }

    private string? BuildSnapshot(TabConfiguration tab, ShareCheckResult check, string id, out string why)
    {
        var state = _store.State;
        var data = new Dictionary<string, SeriesDataBuffer>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in state.ActiveSeries) data[s.Id] = s.Data;
        var input = new ShareBuildInput
        {
            Tab = tab,
            Bars = state.Data,
            SeriesData = data,
            Check = check,
            ShareId = id,
            OwnerName = _account.DisplayName ?? "",
            ChangedAt = _time.GetUtcNow(),
        };
        if (!ShareDocumentWriter.TryWrite(input, out string json, out why, out _)) return null;
        return json;
    }

    private async Task<bool> SendSnapshotAsync(string id)
    {
        string? json = SnapshotFor(id);
        if (json == null) return true;
        var r = await _client.PublishSnapshotAsync(id, json).ConfigureAwait(false);
        var now = _time.GetUtcNow();
        if (r.Ok)
            lock (_gate)
                if (_shares.TryGetValue(id, out var p))
                {
                    p.LastSnapshot = now; p.ChangedAt = now;
                    (p.StructKey, p.BarsKey) = Keys();
                    p.StructSince = DateTimeOffset.MinValue;
                }
        return r.Ok;
    }

    private (string Struct, string Bars) Keys()
    {
        var st = _store.State;
        string structure = _applier.CaptureFront() + "|" + string.Join(",", st.ActiveSeries.Select(s => s.Id));
        int n = st.Data.Count;
        string bars = n == 0 ? "0" : $"{n}|{st.Data[n - 1].Date.Ticks}|{st.Data[n - 1].Open}|{st.Data[n - 1].High}|{st.Data[n - 1].Low}|{st.Data[n - 1].Close}|{st.Data[n - 1].Volume}";
        return (structure, bars);
    }

    /// <summary>One pass over the front share: sends what the policy allows. Public so a test can drive it.</summary>
    public async Task PumpAsync()
    {
        if (Interlocked.Exchange(ref _pumping, 1) == 1) return;
        try
        {
            if (_tabs.IsApplying || !_client.IsConnected) return;
            if (_tabs.FrontLink is not { Role: TabLinkRole.SharedOwner } link) return;
            string id = link.Key;
            Pacing? p;
            lock (_gate) _shares.TryGetValue(id, out p);
            if (p == null) return;
            var now = _time.GetUtcNow();
            var (sk, bk) = Keys();

            if (sk != p.StructKey)
            {
                if (p.StructSince == DateTimeOffset.MinValue) { p.StructSince = now; return; }
                if (now - p.StructSince < Quiet || now - p.LastSnapshot < MinGap) return;
                await SendSnapshotAsync(id).ConfigureAwait(false);
                return;
            }
            if (bk == p.BarsKey) return;
            if (now - p.LastSnapshot >= SnapshotEvery) { await SendSnapshotAsync(id).ConfigureAwait(false); return; }
            if (now - p.LastUpdate < MinGap) return;
            var r = await _client.PublishUpdateAsync(id, BarsPayload()).ConfigureAwait(false);
            if (r.Ok) lock (_gate) { p.LastUpdate = now; p.BarsKey = bk; p.ChangedAt = now; }
        }
        catch (Exception) { /* the next pass tries again */ }
        finally { Interlocked.Exchange(ref _pumping, 0); }
    }

    private string BarsPayload()
    {
        var d = _store.State.Data;
        int from = Math.Max(0, d.Count - 2);
        var bars = new List<object>();
        for (int i = from; i < d.Count; i++)
            bars.Add(new { t = d[i].Date.ToString("O"), o = d[i].Open, h = d[i].High, l = d[i].Low, c = d[i].Close, v = d[i].Volume });
        return JsonSerializer.Serialize(new { kind = "bars.upsert", bars });
    }

    public void Dispose()
    {
        _watch.Dispose();
        _timer.Dispose();
        _client.Ended -= OnEnded;
        // The shares stay live at the service; this window just stops feeding them.
        string[] ids;
        lock (_gate) ids = _shares.Keys.ToArray();
        foreach (var id in ids) _client.Release(id);
        _speaker.Dispose();
    }
}
