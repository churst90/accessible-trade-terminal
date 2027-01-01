// The desktop's relay client against the real relay, in process: publish, update, stop, new link,
// reconnect (which resends the chart), the change budget, and the three status lines.

using System.Net.WebSockets;
using AccessibleTrader.Core.Services.Sharing.Relay;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Tests.Relay;

public sealed class RelayShareClientTests : IDisposable
{
    private sealed class Account(RelayTestHost host) : IRelayAccount
    {
        public bool SignedIn { get; set; } = true;
        public string? DisplayName => "Cody";
        public Uri Site { get; } = new("https://accounts.example.test/");
        public Task<string?> GetAccessTokenAsync(CancellationToken ct) => Task.FromResult<string?>(host.Token());
        public List<string> Lines { get; } = new();
        public void Announce(string text) { lock (Lines) Lines.Add(text); }
        public IRelaySpeaker AttachSpeaker(Action<string> say) => new Speaker();
        public event Action? Changed { add { } remove { } }
        public List<string> Said() { lock (Lines) return Lines.ToList(); }
        private sealed class Speaker : IRelaySpeaker { public void Claim() { } public void Dispose() { } }
    }

    private readonly RelayTestHost _h = new();
    private readonly Account _account;
    private readonly List<WebSocket> _sockets = new();
    private bool _down;
    private RelayShareClient? _client;

    public RelayShareClientTests() { _account = new Account(_h); }

    private RelayShareClient Client()
    {
        var web = _h.Factory.Server.CreateWebSocketClient();
        return _client = new RelayShareClient(_account, new Uri("ws://localhost/relay/v1/owner"),
            connect: async (u, ct) =>
            {
                if (_down) throw new HttpRequestException("relay down");
                var ws = await web.ConnectAsync(u, ct);
                lock (_sockets) _sockets.Add(ws);
                return ws;
            },
            delay: async (_, ct) => await Task.Delay(10, ct),
            time: _h.Time);
    }

    private int Connections { get { lock (_sockets) return _sockets.Count; } }

    private void Cut() { lock (_sockets) _sockets[^1].Abort(); }

    private static bool Until(Func<bool> done, int ms = 10000) => SpinWait.SpinUntil(done, ms);

    private async Task<string?> SnapMark(string id)
    {
        using var http = _h.Client();
        var s = await _h.Snapshot(http, id);
        return s?["snapshot"]?["mark"]?.GetValue<string>() ?? s?["mark"]?.GetValue<string>();
    }

    private static string Snap(string mark) => OwnerPeer.Snapshot(mark: mark);
    private const string Recipe = "{\"mark\":\"r\"}";

    // ── Calls ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Publish_update_new_link_and_stop_work_against_the_relay()
    {
        using var c = Client();
        var started = await c.StartAsync(Recipe, Snap("ONE"), () => Snap("ONE"));
        Assert.True(started.Ok, started.Code);
        string id = started.Id!;
        Assert.Contains(id, c.LiveIds);
        Assert.Equal("ONE", await SnapMark(id));

        var upd = await c.PublishUpdateAsync(id, "{\"kind\":\"bars.upsert\",\"bars\":[]}");
        Assert.True(upd.Ok, upd.Code);
        var snap = await c.PublishSnapshotAsync(id, Snap("TWO"));
        Assert.True(snap.Ok, snap.Code);
        Assert.Equal("TWO", await SnapMark(id));

        var fresh = await c.NewLinkAsync(id, () => Snap("TWO"));
        Assert.True(fresh.Ok, fresh.Code);
        Assert.NotEqual(id, fresh.Id);
        Assert.DoesNotContain(id, c.LiveIds);
        Assert.Contains(fresh.Id!, c.LiveIds);

        await c.StopAsync(fresh.Id!);
        Assert.Empty(c.LiveIds);
        Assert.Null(await SnapMark(fresh.Id!));
    }

    // ── Reconnect ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_reconnect_sends_the_current_chart_again()
    {
        using var c = Client();
        string current = "BEFORE";
        var started = await c.StartAsync(Recipe, Snap("BEFORE"), () => Snap(current));
        string id = started.Id!;
        Assert.Equal(1, Connections);

        current = "AFTER-THE-OUTAGE";
        Cut();
        Assert.True(Until(() => Connections == 2 && c.IsConnected), "reconnected");
        Assert.True(Until(() => SnapMark(id).GetAwaiter().GetResult() == "AFTER-THE-OUTAGE"), "the chart was sent again");
    }

    // ── The status lines ────────────────────────────────────────────────────────

    [Fact]
    public async Task Paused_is_said_once_per_outage_and_resumed_once_after_it()
    {
        using var c = Client();
        await c.StartAsync(Recipe, Snap("A"), () => Snap("A"));
        _down = true;
        Cut();
        Assert.True(Until(() => _account.Said().Contains(RelayShareClient.Paused)), "paused said");
        Thread.Sleep(300);                      // several failed attempts at 10 ms each
        Assert.Single(_account.Said(), RelayShareClient.Paused);
        Assert.DoesNotContain(RelayShareClient.Resumed, _account.Said());

        _down = false;
        Assert.True(Until(() => _account.Said().Contains(RelayShareClient.Resumed)), "resumed said");
        Thread.Sleep(200);
        Assert.Single(_account.Said(), RelayShareClient.Resumed);
        Assert.Equal([RelayShareClient.Paused, RelayShareClient.Resumed], _account.Said().ToArray());
    }

    [Fact]
    public async Task Giving_up_a_share_during_an_outage_does_not_make_the_next_outage_silent()
    {
        using var c = Client();
        var first = await c.StartAsync(Recipe, Snap("A"), () => Snap("A"));
        _down = true;
        Cut();
        Assert.True(Until(() => _account.Said().Contains(RelayShareClient.Paused)), "paused said");
        c.Release(first.Id!);                         // nothing is shared any more while the service is away
        Thread.Sleep(300);                            // the reconnect loop sees nothing is left and ends
        _down = false;
        Assert.Empty(c.LiveIds);

        var second = await c.StartAsync(Recipe, Snap("B"), () => Snap("B"));
        Assert.True(second.Ok, second.Code);
        lock (_account.Lines) _account.Lines.Clear();
        _down = true;
        Cut();
        Assert.True(Until(() => _account.Said().Contains(RelayShareClient.Paused)), "paused said again");
        _down = false;
        Assert.True(Until(() => _account.Said().Contains(RelayShareClient.Resumed)), "resumed said");
        Assert.Equal([RelayShareClient.Paused, RelayShareClient.Resumed], _account.Said().ToArray());
    }

    [Fact]
    public async Task A_second_drop_before_the_share_is_back_does_not_say_paused_again()
    {
        using var c = Client();
        using var gate = new ManualResetEventSlim(false);
        int calls = 0;
        await c.StartAsync(Recipe, Snap("A"), () =>
        {
            if (Interlocked.Increment(ref calls) == 1) gate.Wait(10000);   // held while the share is being sent again
            return Snap("A");
        });
        Cut();
        Assert.True(Until(() => Connections == 2 && c.IsConnected), "back once");
        Assert.True(Until(() => Volatile.Read(ref calls) >= 1), "the chart is being gathered again");
        Cut();                                                              // dropped again before it was sent
        Assert.True(Until(() => !c.IsConnected), "the second drop was noticed");
        gate.Set();
        Assert.True(Until(() => _account.Said().Contains(RelayShareClient.Resumed)), "resumed said");
        Thread.Sleep(200);
        Assert.Equal([RelayShareClient.Paused, RelayShareClient.Resumed], _account.Said().ToArray());
    }

    [Fact]
    public async Task A_share_taken_up_after_a_restart_connects_without_saying_resumed()
    {
        string id;
        using (var other = await _h.Owner()) { id = await other!.Start(); }   // the share from before the app closed
        using var c = Client();
        c.Adopt(id, () => Snap("BACK"));
        Assert.True(Until(() => Connections == 1 && c.IsConnected));
        Assert.True(Until(() => SnapMark(id).GetAwaiter().GetResult() == "BACK"), "the chart was sent");
        Thread.Sleep(200);
        Assert.Empty(_account.Said());
    }

    [Fact]
    public async Task With_no_share_live_a_dropped_connection_says_nothing()
    {
        using var c = Client();
        Assert.True(await c.EnsureConnectedAsync());
        Cut();
        Assert.True(Until(() => !c.IsConnected));
        Thread.Sleep(300);
        Assert.Empty(_account.Said());
    }

    [Fact]
    public async Task Resumed_is_not_said_unless_paused_was()
    {
        using var c = Client();
        await c.StartAsync(Recipe, Snap("A"), () => Snap("A"));
        Cut();
        // Back at once (the relay is up): paused is said because a share is live, and resumed follows.
        Assert.True(Until(() => _account.Said().Contains(RelayShareClient.Resumed)));
        Assert.Equal([RelayShareClient.Paused, RelayShareClient.Resumed], _account.Said().ToArray());

        // A share stopped before the next drop: no paused, so never a resumed.
        var ids = c.LiveIds.ToList();
        foreach (var id in ids) await c.StopAsync(id);
        int before = _account.Said().Count;
        Cut();
        Thread.Sleep(300);
        Assert.Equal(before, _account.Said().Count);
    }

    [Fact]
    public async Task A_relay_that_cannot_be_reached_fails_the_start_with_the_unavailable_line()
    {
        _down = true;
        using var c = Client();
        var r = await c.StartAsync(Recipe, Snap("A"), () => Snap("A"));
        Assert.False(r.Ok);
        Assert.Equal(RelayShareClient.Unavailable, r.Message);
        Assert.Empty(c.LiveIds);
        Assert.Equal(0, Connections);
    }

    [Fact]
    public async Task Signed_out_never_connects()
    {
        _account.SignedIn = false;
        using var c = Client();
        Assert.False(await c.EnsureConnectedAsync());
        Assert.Equal(0, Connections);
    }

    // ── The change budget ───────────────────────────────────────────────────────

    [Fact]
    public async Task Changes_stay_under_the_relays_limit_and_are_held_back_not_refused()
    {
        using var c = Client();
        var started = await c.StartAsync(Recipe, Snap("A"), () => Snap("A"));
        string id = started.Id!;
        int ok = 0, busy = 0;
        for (int i = 0; i < 60; i++)
        {
            var r = await c.PublishUpdateAsync(id, "{\"kind\":\"bars.upsert\",\"bars\":[]}");
            if (r.Ok) ok++;
            else if (r.Code == RelayShareClient.Busy) busy++;
            else Assert.Fail("the relay refused a change: " + r.Code);
        }
        Assert.True(ok + 0 <= RelayShareClient.UpdateBudget, $"{ok} updates in one window");
        Assert.True(busy > 0);
        Assert.True(RelayShareClient.Budget < RelayShareLimits.MaxChangesPerWindow);
        // A full chart can still go after updates are held back, up to the larger budget.
        Assert.True((await c.PublishSnapshotAsync(id, Snap("B"))).Ok);

        // The next window opens the door again (the client and the relay share this clock).
        _h.Time.Now += RelayShareLimits.ChangeWindow + TimeSpan.FromSeconds(1);
        Assert.True((await c.PublishUpdateAsync(id, "{\"kind\":\"bars.upsert\",\"bars\":[]}")).Ok);
    }

    // ── The address ─────────────────────────────────────────────────────────────

    [Fact]
    public void The_relay_address_comes_from_the_site_unless_a_safe_override_is_given()
    {
        var site = new Uri("https://accounts.example.test/");
        Assert.Equal("wss://accounts.example.test/relay/v1/owner", RelayEndpoint.Resolve(site, _ => null).AbsoluteUri);
        Assert.Equal("wss://relay.example.test/relay/v1/owner", RelayEndpoint.Resolve(site, _ => "wss://relay.example.test/relay/v1/owner").AbsoluteUri);
        Assert.Equal("ws://127.0.0.1:9/x", RelayEndpoint.Resolve(site, _ => "ws://127.0.0.1:9/x").AbsoluteUri);
        // Plain ws to another computer, or any other scheme, is ignored.
        Assert.Equal("wss://accounts.example.test/relay/v1/owner", RelayEndpoint.Resolve(site, _ => "ws://evil.example.test/x").AbsoluteUri);
        Assert.Equal("wss://accounts.example.test/relay/v1/owner", RelayEndpoint.Resolve(site, _ => "http://127.0.0.1/x").AbsoluteUri);
        Assert.Equal("ws://localhost/relay/v1/owner", RelayEndpoint.Resolve(new Uri("http://localhost/"), _ => null).AbsoluteUri);
        Assert.Equal("https://accounts.example.test/s/abc", RelayEndpoint.LinkFor(site, "abc"));
    }

    public void Dispose() { _client?.Dispose(); _h.Dispose(); }
}
