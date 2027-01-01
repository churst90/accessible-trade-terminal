using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using AccessibleTrader.Sharing.Contracts;
using P = AccessibleTrader.Sharing.Contracts.RelayShareProtocol;

namespace AccessibleTrader.Core.Services.Sharing.Relay;

/// <summary>What one call to the sharing service came to.</summary>
/// <param name="Ok">True when the service accepted it.</param>
/// <param name="Id">The share's id, for a start or a new link.</param>
/// <param name="Code">The service's reason code, or <see cref="RelayShareClient.Down"/> or <see cref="RelayShareClient.Busy"/> when it was never answered.</param>
/// <param name="Message">A sentence to show, in the service's own words when it gave one.</param>
public sealed record RelayResult(bool Ok, string? Id, string? Code, string? Message)
{
    public static RelayResult Fine(string? id = null) => new(true, id, null, null);
}

/// <summary>
/// <b>The desktop's one connection to the sharing service, for every share this computer owns.</b>
/// It signs in with the account's token (<c>hello</c>, and <c>auth</c> before the token runs out),
/// matches each reply to its call by <c>seq</c>, keeps the connection alive, and when it drops
/// reconnects with a growing wait and sends every live share's chart again. It also owns the
/// service's rate limit: at most <see cref="Budget"/> chart changes in any ten seconds across all
/// shares, so the service's own limit of 30 is never reached.
///
/// <para><b>Speech.</b> It says three things itself, so they are heard with the Share dialog closed
/// (through <see cref="IRelayAccount.Announce"/>, on the Interface channel, never interrupting):
/// "Sharing paused, reconnecting." once per outage and only while a share is live;
/// "Sharing resumed." once when it is back, and only if paused was said; "Sharing is unavailable
/// right now." is said by the caller that asked for a connection and did not get one.</para>
/// </summary>
public sealed class RelayShareClient : IDisposable
{
    public const string Unavailable = "Sharing is unavailable right now.";
    public const string Paused = "Sharing paused, reconnecting.";
    public const string Resumed = "Sharing resumed.";
    public const string NeedsAccount = "Sharing needs an account. Sign in under Settings, then Account.";

    /// <summary>The result code when the service could not be reached.</summary>
    public const string Down = "down";
    /// <summary>The result code when the app held a change back to stay under the rate limit.</summary>
    public const string Busy = "busy";

    /// <summary>Chart changes allowed in any <see cref="Window"/>; the service allows 30.</summary>
    public const int Budget = 24;
    /// <summary>Of those, the most an update (not a full chart) may use, so a structural change always has room.</summary>
    public const int UpdateBudget = 20;
    public static readonly TimeSpan Window = RelayShareLimits.ChangeWindow;

    public static readonly TimeSpan ReplyTimeout = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan KeepAlive = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan[] Backoff =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8),
         TimeSpan.FromSeconds(16), TimeSpan.FromSeconds(30)];

    private readonly IRelayAccount _account;
    private readonly Uri _endpoint;
    private readonly Func<Uri, CancellationToken, Task<WebSocket>> _connect;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly TimeProvider _time;

    private readonly object _gate = new();
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private readonly SemaphoreSlim _sendGate = new(1, 1);
    private readonly Dictionary<long, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly Dictionary<string, Func<string?>> _live = new();
    private readonly HashSet<string> _pendingStops = new();
    private readonly Queue<DateTimeOffset> _changes = new();
    private readonly CancellationTokenSource _life = new();

    private WebSocket? _ws;
    private CancellationTokenSource? _conn;
    private volatile bool _connected;
    private long _seq;
    private string? _sentToken;
    private bool _pausedSaid;
    private bool _looping;
    private bool _disposed;
    private HashSet<string> _relayLive = new();

    public RelayShareClient(IRelayAccount account, Uri endpoint,
        Func<Uri, CancellationToken, Task<WebSocket>>? connect = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null, TimeProvider? time = null)
    {
        _account = account;
        _endpoint = endpoint;
        _connect = connect ?? (async (u, ct) =>
        {
            var ws = new ClientWebSocket();
            try { await ws.ConnectAsync(u, ct).ConfigureAwait(false); return ws; }
            catch { ws.Dispose(); throw; }
        });
        _delay = delay ?? ((span, ct) => Task.Delay(span, ct));
        _time = time ?? TimeProvider.System;
        _account.Changed += OnAccountChanged;
    }

    /// <summary>A share of this person's ended at the service (taken down, or gone while the app was away).</summary>
    public event Action<string, bool>? Ended;

    public bool IsConnected => _connected;

    /// <summary>The ids this app is keeping live, for tests and the panel.</summary>
    public IReadOnlyCollection<string> LiveIds { get { lock (_gate) return _live.Keys.ToList(); } }

    /// <summary>The service's own list of this person's live shares, as of the last hello.</summary>
    public IReadOnlyCollection<string> LiveAtService { get { lock (_gate) return _relayLive.ToList(); } }

    // ── Public calls ────────────────────────────────────────────────────────────

    /// <summary>True when connected, connecting now if not. False when the service cannot be reached or nobody is signed in.</summary>
    public async Task<bool> EnsureConnectedAsync(CancellationToken ct = default)
    {
        if (_connected) return true;
        return await ConnectOnceAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Starts a share. <paramref name="recipe"/> and <paramref name="snapshot"/> are JSON objects as text.</summary>
    public async Task<RelayResult> StartAsync(string recipe, string snapshot, Func<string?> provider, CancellationToken ct = default)
    {
        if (!await EnsureConnectedAsync(ct).ConfigureAwait(false)) return Failed();
        var r = await CallAsync(seq => "{\"type\":\"start\",\"seq\":" + seq + ",\"recipe\":" + recipe + ",\"snapshot\":" + snapshot + "}", ct)
            .ConfigureAwait(false);
        if (r.Ok && r.Id != null) { Keep(r.Id, provider); lock (_gate) _relayLive.Add(r.Id); }
        return r;
    }

    /// <summary>A new link for <paramref name="id"/>; the old one stops working. Returns the new id.</summary>
    public async Task<RelayResult> NewLinkAsync(string id, Func<string?> provider, CancellationToken ct = default)
    {
        if (!await EnsureConnectedAsync(ct).ConfigureAwait(false)) return Failed();
        var r = await CallAsync(seq => "{\"type\":\"new-link\",\"seq\":" + seq + ",\"id\":" + Q(id) + "}", ct).ConfigureAwait(false);
        if (r.Ok && r.Id != null)
        {
            Drop(id);
            Keep(r.Id, provider);
            lock (_gate) { _relayLive.Remove(id); _relayLive.Add(r.Id); }
        }
        return r;
    }

    /// <summary>
    /// Stops a share. Works offline too: the share is forgotten here at once and the stop is sent when
    /// the connection is back, so the link never outlives the person's choice for long.
    /// </summary>
    public async Task StopAsync(string id, CancellationToken ct = default)
    {
        Drop(id);
        if (_connected)
        {
            var r = await CallAsync(seq => "{\"type\":\"stop\",\"seq\":" + seq + ",\"id\":" + Q(id) + "}", ct).ConfigureAwait(false);
            if (r.Ok || r.Code == P.Codes.NotYours) { CloseIfIdle(); return; }
        }
        lock (_gate) _pendingStops.Add(id);
        StartLoopIfNeeded();
    }

    /// <summary>Starts keeping a share that already exists at the service (a restored tab). Sends its chart once connected.</summary>
    public void Adopt(string id, Func<string?> provider)
    {
        Keep(id, provider);
        // A share made on this connection is already known to the service: no pass to check it is needed.
        bool known;
        lock (_gate) known = _connected && _relayLive.Contains(id);
        if (!known) StartLoopIfNeeded();
    }

    /// <summary>Forgets a share here without stopping it (the window that owned it closed).</summary>
    public void Release(string id) => Drop(id);

    /// <summary>The full chart of a share. Counts against the rate limit; "busy" means try again shortly.</summary>
    public async Task<RelayResult> PublishSnapshotAsync(string id, string snapshot, CancellationToken ct = default)
    {
        if (!_connected) return new RelayResult(false, null, Down, Unavailable);
        if (!TakeChange(priority: true)) return new RelayResult(false, null, Busy, null);
        return await CallAsync(seq => "{\"type\":\"snapshot\",\"seq\":" + seq + ",\"id\":" + Q(id) + ",\"snapshot\":" + snapshot + "}", ct)
            .ConfigureAwait(false);
    }

    /// <summary>A small change to a share. Counts against the rate limit; "busy" means it was held back.</summary>
    public async Task<RelayResult> PublishUpdateAsync(string id, string payload, CancellationToken ct = default)
    {
        if (!_connected) return new RelayResult(false, null, Down, Unavailable);
        if (!TakeChange(priority: false)) return new RelayResult(false, null, Busy, null);
        return await CallAsync(seq => "{\"type\":\"update\",\"seq\":" + seq + ",\"id\":" + Q(id) + ",\"payload\":" + payload + "}", ct)
            .ConfigureAwait(false);
    }

    /// <summary>Changes left in the current window, for the pacer and tests.</summary>
    public int ChangesInWindow { get { lock (_gate) { Trim(); return _changes.Count; } } }

    // ── The rate limit ──────────────────────────────────────────────────────────

    private bool TakeChange(bool priority)
    {
        lock (_gate)
        {
            Trim();
            if (_changes.Count >= (priority ? Budget : UpdateBudget)) return false;
            _changes.Enqueue(_time.GetUtcNow());
            return true;
        }
    }

    private void Trim()
    {
        var now = _time.GetUtcNow();
        while (_changes.Count > 0 && now - _changes.Peek() >= Window) _changes.Dequeue();
    }

    // ── Connection ──────────────────────────────────────────────────────────────

    private async Task<bool> ConnectOnceAsync(CancellationToken ct)
    {
        if (_disposed || !_account.SignedIn) return false;
        await _connectGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_connected) return true;
            if (_disposed || !_account.SignedIn) return false;
            string? token;
            try { token = await _account.GetAccessTokenAsync(ct).ConfigureAwait(false); }
            catch (Exception) { return false; }
            if (string.IsNullOrEmpty(token)) return false;

            WebSocket? ws = null;
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, _life.Token);
                limit.CancelAfter(ConnectTimeout);
                ws = await _connect(_endpoint, limit.Token).ConfigureAwait(false);
                long seq = Interlocked.Increment(ref _seq);
                await SendTextAsync(ws, "{\"type\":\"hello\",\"seq\":" + seq + ",\"token\":" + Q(token) + "}", limit.Token).ConfigureAwait(false);
                var hello = await ReceiveAsync(ws, limit.Token).ConfigureAwait(false);
                if (hello is not { } h || Str(h, "type") != P.Hello
                    || !(h.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True))
                {
                    Abort(ws);
                    return false;
                }
                var shares = new HashSet<string>();
                if (h.TryGetProperty("shares", out var list) && list.ValueKind == JsonValueKind.Array)
                    foreach (var e in list.EnumerateArray())
                        if (e.ValueKind == JsonValueKind.String && e.GetString() is { } sid) shares.Add(sid);

                var conn = CancellationTokenSource.CreateLinkedTokenSource(_life.Token);
                lock (_gate)
                {
                    _ws = ws; _conn = conn; _relayLive = shares; _sentToken = token; _connected = true;
                }
                _ = Task.Run(() => ReceiveLoopAsync(ws, conn.Token));
                _ = Task.Run(() => KeepAliveLoopAsync(ws, conn.Token));
                return true;
            }
            catch (Exception)
            {
                if (ws != null) Abort(ws);
                return false;
            }
        }
        finally { _connectGate.Release(); }
    }

    private async Task ReceiveLoopAsync(WebSocket ws, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                var frame = await ReceiveAsync(ws, ct).ConfigureAwait(false);
                if (frame is not { } f) break;
                string? type = Str(f, "type");
                long seq = f.TryGetProperty("seq", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out long sv) ? sv : 0;
                if (type == P.Ended)
                {
                    string? id = Str(f, "id");
                    bool taken = f.TryGetProperty("takenDown", out var td) && td.ValueKind == JsonValueKind.True;
                    if (id != null) { Drop(id); Ended?.Invoke(id, taken); CloseIfIdle(); }
                    continue;
                }
                TaskCompletionSource<JsonElement>? waiter;
                lock (_gate) _pending.Remove(seq, out waiter);
                waiter?.TrySetResult(f.Clone());
            }
        }
        catch (Exception) { /* a dropped connection is handled below */ }
        OnDisconnected(ws);
    }

    private async Task KeepAliveLoopAsync(WebSocket ws, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await _delay(KeepAlive, ct).ConfigureAwait(false);
                string? token = await _account.GetAccessTokenAsync(ct).ConfigureAwait(false);
                if (!_connected) return;
                if (!string.IsNullOrEmpty(token) && token != _sentToken)
                {
                    var r = await CallAsync(seq => "{\"type\":\"auth\",\"seq\":" + seq + ",\"token\":" + Q(token) + "}", ct).ConfigureAwait(false);
                    if (r.Ok) _sentToken = token;
                }
                else
                {
                    await CallAsync(seq => "{\"type\":\"ping\",\"seq\":" + seq + "}", ct).ConfigureAwait(false);
                }
            }
        }
        catch (Exception) { /* cancelled, or the connection is gone */ }
    }

    private void OnDisconnected(WebSocket ws)
    {
        bool mine;
        List<TaskCompletionSource<JsonElement>> waiting;
        lock (_gate)
        {
            mine = ReferenceEquals(_ws, ws);
            if (!mine) { Abort(ws); return; }
            _connected = false;
            _ws = null;
            try { _conn?.Cancel(); } catch { }
            waiting = _pending.Values.ToList();
            _pending.Clear();
        }
        Abort(ws);
        foreach (var w in waiting) w.TrySetCanceled();
        if (_disposed) return;

        bool anything;
        lock (_gate) anything = _live.Count > 0 || _pendingStops.Count > 0;
        if (!anything) return;
        bool say;
        lock (_gate) { say = _live.Count > 0 && !_pausedSaid; if (say) _pausedSaid = true; }
        if (say) Say(Paused);
        StartLoopIfNeeded();
    }

    private void StartLoopIfNeeded()
    {
        lock (_gate)
        {
            if (_looping || _disposed) return;
            if (_live.Count == 0 && _pendingStops.Count == 0) return;
            _looping = true;
        }
        _ = Task.Run(ReconnectLoopAsync);
    }

    private async Task ReconnectLoopAsync()
    {
        try
        {
            int attempt = 0;
            while (!_disposed && !_life.IsCancellationRequested)
            {
                lock (_gate) { if (_live.Count == 0 && _pendingStops.Count == 0) break; }
                if (_account.SignedIn && !_connected)
                {
                    if (await ConnectOnceAsync(_life.Token).ConfigureAwait(false)) attempt = 0;
                    else
                    {
                        var wait = Backoff[Math.Min(attempt, Backoff.Length - 1)];
                        attempt++;
                        await _delay(wait, _life.Token).ConfigureAwait(false);
                        continue;
                    }
                }
                else if (!_account.SignedIn)
                {
                    break;
                }
                if (_connected && await ResumeAsync(_life.Token).ConfigureAwait(false)) break;
                if (!_connected)
                {
                    var wait = Backoff[Math.Min(attempt, Backoff.Length - 1)];
                    attempt++;
                    await _delay(wait, _life.Token).ConfigureAwait(false);
                }
            }
        }
        catch (Exception) { /* cancelled */ }
        finally
        {
            lock (_gate)
            {
                _looping = false;
                // Nothing is shared any more (the person stopped during the outage): the next outage is a new one.
                if (_live.Count == 0) _pausedSaid = false;
            }
        }
    }

    /// <summary>After a connection: send the stops that were waiting, then each live share's chart again. True when done.</summary>
    private async Task<bool> ResumeAsync(CancellationToken ct)
    {
        string[] stops;
        lock (_gate) stops = _pendingStops.ToArray();
        foreach (var id in stops)
        {
            var r = await CallAsync(seq => "{\"type\":\"stop\",\"seq\":" + seq + ",\"id\":" + Q(id) + "}", ct).ConfigureAwait(false);
            if (r.Ok || r.Code == P.Codes.NotYours) lock (_gate) _pendingStops.Remove(id);
            else if (!_connected) return false;
        }

        KeyValuePair<string, Func<string?>>[] mine;
        HashSet<string> atService;
        lock (_gate) { mine = _live.ToArray(); atService = _relayLive; }
        foreach (var (id, provider) in mine)
        {
            if (!atService.Contains(id))
            {
                // Stopped somewhere else, or taken down while the app was away.
                Drop(id);
                Ended?.Invoke(id, false);
                continue;
            }
            string? snapshot = SafeSnapshot(provider);
            if (snapshot == null) continue;
            while (true)
            {
                var r = await PublishSnapshotAsync(id, snapshot, ct).ConfigureAwait(false);
                if (r.Ok) break;
                if (r.Code == Busy) { await _delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false); continue; }
                if (r.Code == P.Codes.NotYours) { Drop(id); Ended?.Invoke(id, false); break; }
                if (!_connected) return false;
                break;   // the service refused this one (too large, rate): the next change sends it again
            }
            if (!_connected) return false;
        }

        bool said;
        lock (_gate) { said = _pausedSaid; _pausedSaid = false; }
        bool any;
        lock (_gate) any = _live.Count > 0;
        if (said && any) Say(Resumed);
        CloseIfIdle();
        return true;
    }

    private static string? SafeSnapshot(Func<string?> provider)
    {
        try { return provider(); } catch (Exception) { return null; }
    }

    private void CloseIfIdle()
    {
        WebSocket? ws;
        lock (_gate)
        {
            if (_live.Count > 0 || _pendingStops.Count > 0 || !_connected) return;
            ws = _ws;
        }
        if (ws != null) _ = Task.Run(async () =>
        {
            try { await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "idle", CancellationToken.None).ConfigureAwait(false); }
            catch (Exception) { Abort(ws); }
        });
    }

    private void OnAccountChanged()
    {
        if (_account.SignedIn) return;
        // Signed out: nothing here may go on publishing under the old account.
        WebSocket? ws;
        lock (_gate) { _live.Clear(); _pendingStops.Clear(); _pausedSaid = false; ws = _ws; }
        if (ws != null) Abort(ws);
    }

    // ── Frames ──────────────────────────────────────────────────────────────────

    private async Task<RelayResult> CallAsync(Func<long, string> build, CancellationToken ct)
    {
        WebSocket? ws;
        lock (_gate) ws = _ws;
        if (ws == null || !_connected) return Failed();
        long seq = Interlocked.Increment(ref _seq);
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate) _pending[seq] = tcs;
        try
        {
            await _sendGate.WaitAsync(ct).ConfigureAwait(false);
            try { await SendTextAsync(ws, build(seq), ct).ConfigureAwait(false); }
            finally { _sendGate.Release(); }
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(ReplyTimeout);
            JsonElement reply;
            try { reply = await tcs.Task.WaitAsync(limit.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                // No answer in time: the connection is not to be trusted.
                Abort(ws);
                return Failed();
            }
            return Read(reply);
        }
        catch (OperationCanceledException) { return Failed(); }
        catch (WebSocketException) { return Failed(); }
        finally { lock (_gate) _pending.Remove(seq); }
    }

    private static RelayResult Read(JsonElement reply)
    {
        string? type = Str(reply, "type");
        if (type == P.Error)
            return new RelayResult(false, null, Str(reply, "code") ?? P.Codes.BadFrame, Str(reply, "message"));
        return new RelayResult(true, Str(reply, "id"), null, null);
    }

    private static RelayResult Failed() => new(false, null, Down, Unavailable);

    private static async Task SendTextAsync(WebSocket ws, string text, CancellationToken ct) =>
        await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, ct).ConfigureAwait(false);

    private static async Task<JsonElement?> ReceiveAsync(WebSocket ws, CancellationToken ct)
    {
        var buf = new byte[16 * 1024];
        using var all = new MemoryStream();
        while (true)
        {
            var r = await ws.ReceiveAsync(buf, ct).ConfigureAwait(false);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            all.Write(buf, 0, r.Count);
            if (all.Length > 1024 * 1024) return null;
            if (r.EndOfMessage) break;
        }
        try { return JsonDocument.Parse(all.ToArray()).RootElement.Clone(); }
        catch (JsonException) { return null; }
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string Q(string s) => JsonSerializer.Serialize(s);

    private static void Abort(WebSocket ws)
    {
        try { ws.Abort(); } catch { }
        try { ws.Dispose(); } catch { }
    }

    private void Keep(string id, Func<string?> provider) { lock (_gate) _live[id] = provider; }
    private void Drop(string id) { lock (_gate) _live.Remove(id); }

    private void Say(string text)
    {
        try { _account.Announce(text); } catch (Exception) { /* a window going away must not stop sharing */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _account.Changed -= OnAccountChanged;
        try { _life.Cancel(); } catch { }
        WebSocket? ws;
        lock (_gate) ws = _ws;
        if (ws != null) Abort(ws);
    }
}
