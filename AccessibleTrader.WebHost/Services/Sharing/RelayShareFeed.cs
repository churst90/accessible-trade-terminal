using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Core.Services.Sharing.Feed;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.WebHost.Services.Sharing
{
    /// <summary>The relay's answer to a signed read of a share.</summary>
    public sealed record RelayRead(int Status, string Body);

    /// <summary>The relay refused a read or a follow (404 = not live, 429 = full, others = trouble).</summary>
    public sealed class RelayRefusedException(int status) : Exception($"The relay answered {status}.")
    {
        public int Status { get; } = status;
    }

    /// <summary>One open follow socket, read a text frame at a time (null = it closed).</summary>
    public interface IRelayFollowSocket : IDisposable
    {
        Task<string?> ReceiveAsync(CancellationToken ct);
    }

    /// <summary>How the website reaches the relay. The real one uses HTTP and a web socket; the tests
    /// use an in-process relay. It never adds a forwarding header: the relay refuses any.</summary>
    public interface IRelayLink
    {
        Task<RelayRead> ReadAsync(string shareId, IReadOnlyDictionary<string, string> headers, CancellationToken ct);
        Task<IRelayFollowSocket> FollowAsync(string shareId, IReadOnlyDictionary<string, string> headers, CancellationToken ct);
    }

    /// <summary>The real link, to the relay's internal address.</summary>
    public sealed class HttpRelayLink : IRelayLink
    {
        private readonly Uri _baseUri;
        private readonly HttpClient _http;

        public HttpRelayLink(string internalUrl, HttpMessageHandler? handler = null)
        {
            _baseUri = new Uri(internalUrl.TrimEnd('/') + "/");
            _http = handler != null
                ? new HttpClient(handler, disposeHandler: false)
                : new HttpClient(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(15) };
        }

        public async Task<RelayRead> ReadAsync(string shareId, IReadOnlyDictionary<string, string> headers, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(_baseUri, "internal/shares/" + shareId));
            foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
            using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            string body = resp.StatusCode == HttpStatusCode.OK ? await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false) : "";
            return new RelayRead((int)resp.StatusCode, body);
        }

        public async Task<IRelayFollowSocket> FollowAsync(string shareId, IReadOnlyDictionary<string, string> headers, CancellationToken ct)
        {
            var ws = new ClientWebSocket();
            ws.Options.Proxy = null;
            foreach (var (k, v) in headers) ws.Options.SetRequestHeader(k, v);
            var uri = new UriBuilder(new Uri(_baseUri, "internal/shares/" + shareId + "/follow"))
            {
                Scheme = _baseUri.Scheme == "https" ? "wss" : "ws",
            }.Uri;
            try { await ws.ConnectAsync(uri, ct).ConfigureAwait(false); }
            catch (WebSocketException)
            {
                int status = (int)ws.HttpStatusCode;
                ws.Dispose();
                throw new RelayRefusedException(status);
            }
            return new ClientSocket(ws);
        }

        private sealed class ClientSocket(ClientWebSocket ws) : IRelayFollowSocket
        {
            public async Task<string?> ReceiveAsync(CancellationToken ct)
            {
                var buffer = new byte[64 * 1024];
                using var ms = new MemoryStream();
                while (true)
                {
                    var r = await ws.ReceiveAsync(buffer, ct).ConfigureAwait(false);
                    if (r.MessageType == WebSocketMessageType.Close) return null;
                    ms.Write(buffer, 0, r.Count);
                    // A frame over the snapshot cap and a little more is not ours to read.
                    if (ms.Length > RelayShareLimits.MaxSnapshotBytes + 64 * 1024) return null;
                    if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.ToArray());
                }
            }
            public void Dispose() { try { ws.Abort(); } catch { } ws.Dispose(); }
        }
    }

    /// <summary>What a viewer on this website hears about a desktop share.</summary>
    public sealed class RelayViewer
    {
        public required Action<SharedChartUpdate> OnUpdate { get; init; }
        /// <summary>The owner went offline (false) or came back (true).</summary>
        public required Action<bool> OnOwner { get; init; }
        public required Action<string> OnEnded { get; init; }
        /// <summary>The website lost its connection to the share after a chart was shown (false), or got
        /// it back (true). Said once per spell.</summary>
        public Action<bool> OnConnection { get; init; } = static _ => { };
        /// <summary>A document or update was refused after a good chart was shown; the chart stays as it
        /// was. Said once per spell.</summary>
        public Action OnRefused { get; init; } = static () => { };
    }

    public sealed record RelayFollowResult(IDisposable? Handle, SharedChartUpdate? Current, string? Why);

    /// <summary>
    /// <b>The website's reader of shares made from the desktop app.</b> Every viewer of one share on this
    /// website shares ONE signed follow to the relay; it is opened by the first viewer, closed when the
    /// last one leaves, and re-opened with a growing wait if it drops. Each document that arrives is
    /// read through <see cref="ShareDocumentCodec.TryRead"/> and kept only if it is good; a bad or
    /// oversized one is refused and the chart stays as it was. The bars of a
    /// <c>bars.upsert</c> update are applied to the last good document.
    ///
    /// <para>The shares' documents go into the <see cref="SharedFeedStore"/>, which the "Shared chart"
    /// data provider and the series provider draw from; a viewer is handed the chart as a form the
    /// ordinary tab applier reads. Nothing is worked out here.</para>
    ///
    /// <para>Configured by <c>Relay:InternalUrl</c> and <c>Relay:InternalSecret</c>; with either unset
    /// <see cref="Configured"/> is false and every follow answers that desktop shares are not available.</para>
    /// </summary>
    public sealed class RelayShareFeed : IDisposable
    {
        public const string NotAvailable = "Charts shared from the desktop app cannot be opened right now.";
        public const string NotShared = "This chart is no longer shared.";
        public const string Unreadable = "This shared chart could not be shown.";
        public static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(10);
        public static readonly TimeSpan[] Backoff =
            { TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30) };

        private readonly string? _secret;
        private readonly IRelayLink? _link;
        private readonly SharedFeedStore _store;
        private readonly TimeProvider _clock;
        private readonly ILogger<RelayShareFeed> _log;
        private readonly TimeSpan[] _backoff;
        private readonly Dictionary<string, Room> _rooms = new(StringComparer.Ordinal);
        private readonly object _gate = new();
        private long _notice = 0;
        private bool _disposed;

        public RelayShareFeed(IConfiguration config, SharedFeedStore store, TimeProvider clock, ILogger<RelayShareFeed> log,
            IRelayLink? link = null, TimeSpan[]? backoff = null)
        {
            _store = store;
            _clock = clock;
            _log = log;
            _backoff = backoff ?? Backoff;
            string? url = config["Relay:InternalUrl"];
            _secret = config["Relay:InternalSecret"];
            if (string.IsNullOrWhiteSpace(_secret) || (link == null && string.IsNullOrWhiteSpace(url))) return;
            _link = link ?? new HttpRelayLink(url!);
        }

        public bool Configured => _link != null;

        /// <summary>How many upstream follows are open (one per share being viewed).</summary>
        public int OpenFollows { get { lock (_gate) return _rooms.Count; } }

        /// <summary>The update log lines the relay sent with the share, oldest first.</summary>
        public IReadOnlyList<SharedChartLogLine> Log(string shareId)
        {
            lock (_gate) return _rooms.TryGetValue(shareId, out var r) ? r.Log : Array.Empty<SharedChartLogLine>();
        }

        private sealed class Room
        {
            public required string Id { get; init; }
            public CancellationTokenSource Cts { get; } = new();
            public List<RelayViewer> Viewers { get; } = new();
            public TaskCompletionSource<string?> Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public string OwnerName { get; set; } = "";
            public DateTimeOffset ChangedAt { get; set; }
            public bool OwnerOnline { get; set; } = true;
            public ShareDocument? Doc { get; set; }
            public SharedFeedEntry? Entry { get; set; }
            public string Json { get; set; } = "";
            public IReadOnlyList<SharedChartLogLine> Log { get; set; } = Array.Empty<SharedChartLogLine>();
            public long Seq { get; set; } = -1;
            public bool Ended { get; set; }
            public bool ConnectionLost { get; set; }
            public bool RefusedSaid { get; set; }
            /// <summary>The owner's recipe (their tab's form) as the relay sent it with a snapshot.</summary>
            public string? Recipe { get; set; }
        }

        /// <summary>The newest good document of a followed share and the owner's recipe, for a viewer
        /// that keeps a copy when the share ends.</summary>
        public (ShareDocument? Document, string? Recipe) Keep(string shareId)
        {
            lock (_gate) return _rooms.TryGetValue(shareId, out var r) ? (r.Doc, r.Recipe) : (null, null);
        }

        /// <summary>The key one page draws this share's bars and values by: the one it has when that still
        /// fits the owner's chart, otherwise a new one made for it (the old one is taken back). It is never
        /// the share's id, and another page's key opens nothing of this page's.</summary>
        public string? KeyFor(string shareId, string? have)
        {
            var (doc, _) = Keep(shareId);
            if (doc == null) return have;
            string display = SharedFeedStore.DisplayOf(doc), venue = SharedFeedStore.VenueName(doc);
            if (have != null && SharedFeedStore.Shown(have) == display && SharedFeedStore.VenueOf(have) == venue) return have;
            _store.Revoke(have);
            return _store.Grant(shareId, display, venue);
        }

        /// <summary>Takes a page's key back: it opens nothing from now on.</summary>
        public void Release(string? key) => _store.Revoke(key);

        /// <summary>Follows a desktop share. The handle's disposal is the viewer leaving.</summary>
        public async Task<RelayFollowResult> FollowAsync(string shareId, RelayViewer viewer, CancellationToken ct = default)
        {
            if (_link == null) return new(null, null, NotAvailable);
            if (!SharedChartAddress.IsRelayId(shareId)) return new(null, null, NotShared);

            Room room;
            lock (_gate)
            {
                if (_disposed) return new(null, null, NotAvailable);
                if (!_rooms.TryGetValue(shareId, out room!))
                {
                    room = new Room { Id = shareId };
                    _rooms[shareId] = room;
                    _ = Task.Run(() => RunAsync(room));
                }
                if (room.Viewers.Count >= SharedChartHub.MaxViewers)
                    return new(null, null, "Too many people are viewing this chart. Try again later.");
                room.Viewers.Add(viewer);
            }
            var handle = new Leave(this, room, viewer);

            string? problem;
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                wait.CancelAfter(FirstWait);
                try { problem = await room.Ready.Task.WaitAsync(wait.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { problem = NotAvailable; }
            }
            if (problem != null)
            {
                handle.Dispose();
                return new(null, null, problem);
            }
            lock (_gate)
                return new(handle, CurrentOf(room), null);
        }

        private SharedChartUpdate CurrentOf(Room room) =>
            new(room.Id, room.Json, room.OwnerName, room.ChangedAt, null, room.OwnerOnline);

        private sealed class Leave(RelayShareFeed feed, Room room, RelayViewer viewer) : IDisposable
        {
            private int _done;
            public void Dispose()
            {
                if (Interlocked.Exchange(ref _done, 1) == 0) feed.Left(room, viewer);
            }
        }

        private void Left(Room room, RelayViewer viewer)
        {
            bool close = false;
            lock (_gate)
            {
                room.Viewers.Remove(viewer);
                if (room.Viewers.Count == 0)
                {
                    if (_rooms.TryGetValue(room.Id, out var mine) && ReferenceEquals(mine, room)) _rooms.Remove(room.Id);
                    close = true;
                }
            }
            if (close) Close(room);
        }

        private void Close(Room room)
        {
            room.Ended = true;
            try { room.Cts.Cancel(); } catch (ObjectDisposedException) { }
            _store.Remove(room.Id);
            room.Ready.TrySetResult(NotShared);
        }

        // ── the one upstream follow of a share ──────────────────────────────────

        private async Task RunAsync(Room room)
        {
            int attempt = 0;
            var ct = room.Cts.Token;
            while (!ct.IsCancellationRequested && !room.Ended)
            {
                try
                {
                    using var socket = await _link!.FollowAsync(room.Id, SignedHeaders(room.Id, follow: true), ct).ConfigureAwait(false);
                    while (!ct.IsCancellationRequested)
                    {
                        string? text = await socket.ReceiveAsync(ct).ConfigureAwait(false);
                        if (text == null) { Lost(room); break; }
                        Frame outcome;
                        try { outcome = await HandleAsync(room, text, ct).ConfigureAwait(false); }
                        catch (Exception ex) when (ex is not OperationCanceledException and not WebSocketException
                            and not HttpRequestException and not IOException and not RelayRefusedException)
                        {
                            // One frame that could not be read is skipped; the follow goes on.
                            _log.LogWarning(ex, "A frame of a desktop share could not be read");
                            outcome = Frame.Ignored;
                        }
                        if (outcome == Frame.Good) { attempt = 0; Regained(room); }
                        else if (outcome == Frame.Stopped) return;
                    }
                }
                catch (OperationCanceledException) { return; }
                catch (RelayRefusedException ex) when (ex.Status == 404)
                {
                    End(room, NotShared, takenDown: false);
                    return;
                }
                catch (RelayRefusedException ex)
                {
                    _log.LogWarning("The relay refused a follow: {Status}", ex.Status);
                    Lost(room);
                    if (!room.Ready.Task.IsCompleted) room.Ready.TrySetResult(NotAvailable);
                }
                catch (Exception ex) when (ex is WebSocketException or HttpRequestException or IOException)
                {
                    _log.LogInformation("A follow of a desktop share dropped: {Kind}", ex.GetType().Name);
                    Lost(room);
                    if (!room.Ready.Task.IsCompleted) room.Ready.TrySetResult(NotAvailable);
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "A follow of a desktop share failed");
                    Lost(room);
                    if (!room.Ready.Task.IsCompleted) room.Ready.TrySetResult(NotAvailable);
                }
                try { await Task.Delay(_backoff[Math.Min(attempt, _backoff.Length - 1)], _clock, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { return; }
                attempt++;
            }
        }

        private enum Frame { Ignored, Good, Stopped }

        /// <summary>The connection to the share dropped: tells the viewers once per spell, and only once a
        /// chart has been shown (before that the waiting viewer gets the ordinary "not available").</summary>
        private void Lost(Room room)
        {
            RelayViewer[] heard;
            lock (_gate)
            {
                if (room.Doc == null || room.ConnectionLost || room.Ended) return;
                room.ConnectionLost = true;
                heard = room.Viewers.ToArray();
            }
            foreach (var v in heard) Tell(() => v.OnConnection(false));
        }

        private void Regained(Room room)
        {
            RelayViewer[] heard;
            lock (_gate)
            {
                if (!room.ConnectionLost) return;
                room.ConnectionLost = false;
                heard = room.Viewers.ToArray();
            }
            foreach (var v in heard) Tell(() => v.OnConnection(true));
        }

        /// <summary>A frame was refused after a good chart: the viewers hear once per spell; a good chart ends the spell.</summary>
        private void Refused(Room room)
        {
            RelayViewer[] heard;
            lock (_gate)
            {
                if (room.Doc == null || room.RefusedSaid) return;
                room.RefusedSaid = true;
                heard = room.Viewers.ToArray();
            }
            foreach (var v in heard) Tell(() => v.OnRefused());
        }

        private async Task<Frame> HandleAsync(Room room, string text, CancellationToken ct)
        {
            JsonDocument? parsed;
            try { parsed = JsonDocument.Parse(text); }
            catch (JsonException)
            {
                // Not a frame at all: before a first chart is drawn, the waiting viewer is told so.
                if (room.Doc == null) room.Ready.TrySetResult(Unreadable);
                return Frame.Ignored;
            }
            using (parsed)
            {
                var root = parsed.RootElement;
                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var t)) return Frame.Ignored;
                long seq = root.TryGetProperty("seq", out var sq) && sq.ValueKind == JsonValueKind.Number && sq.TryGetInt64(out long sv) ? sv : -1;
                switch (t.GetString())
                {
                    case "snapshot":
                        return TakeSnapshot(room, root, seq);

                    case "update":
                        {
                            if (room.Doc == null) return Frame.Ignored;
                            // A gap means an update was missed: read the whole chart again.
                            if (room.Seq >= 0 && seq != room.Seq + 1) return await RefetchAsync(room, ct).ConfigureAwait(false);
                            room.Seq = seq;
                            if (!root.TryGetProperty("payload", out var payload)
                                || !ShareBarsUpsert.TryApply(room.Doc, payload, out var next, out _))
                            { Refused(room); return Frame.Ignored; }   // refused; the owner's next full snapshot puts it right
                            if (root.TryGetProperty("changedAt", out var ca) && ca.ValueKind == JsonValueKind.Number && ca.TryGetInt64(out long ms))
                                room.ChangedAt = DateTimeOffset.FromUnixTimeMilliseconds(ms);
                            Publish(room, next);
                            return Frame.Good;
                        }

                    case "owner":
                        {
                            bool online = root.TryGetProperty("online", out var o) && o.ValueKind == JsonValueKind.True;
                            if (seq >= 0) room.Seq = seq;
                            RelayViewer[] heard;
                            lock (_gate)
                            {
                                if (room.OwnerOnline == online) return Frame.Good;
                                room.OwnerOnline = online;
                                heard = room.Viewers.ToArray();
                            }
                            foreach (var v in heard) Tell(() => v.OnOwner(online));
                            return Frame.Good;
                        }

                    case "stopped":
                        {
                            bool down = root.TryGetProperty("takenDown", out var d) && d.ValueKind == JsonValueKind.True;
                            string who = string.IsNullOrWhiteSpace(room.OwnerName) ? "" : LinkedTabForm.Plain(room.OwnerName, 30);
                            End(room, down ? SharedChartHub.TakenDownSaid
                                : who.Length > 0 ? $"{who} stopped sharing this chart." : NotShared, down);
                            return Frame.Stopped;
                        }
                }
            }
            return Frame.Ignored;
        }

        private Frame TakeSnapshot(Room room, JsonElement root, long seq)
        {
            if (!root.TryGetProperty("snapshot", out var snap)
                || !ShareDocumentCodec.TryRead(snap.GetRawText(), out var doc, out _))
            {
                // Bad or too big: never drawn. Before the first good one the viewer is told so.
                if (room.Doc == null) room.Ready.TrySetResult(Unreadable);
                else Refused(room);
                return Frame.Ignored;
            }
            if (seq >= 0) room.Seq = seq;
            if (root.TryGetProperty("recipe", out var rcp) && rcp.ValueKind == JsonValueKind.Object)
                lock (_gate) room.Recipe = rcp.GetRawText();
            string name = root.TryGetProperty("ownerName", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? "" : doc.Owner?.Name ?? "";
            bool online = !root.TryGetProperty("ownerOnline", out var o) || o.ValueKind != JsonValueKind.False;
            DateTimeOffset at = root.TryGetProperty("changedAt", out var ca) && ca.ValueKind == JsonValueKind.Number && ca.TryGetInt64(out long ms)
                ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : _clock.GetUtcNow();
            var lines = new List<SharedChartLogLine>();
            if (root.TryGetProperty("log", out var log) && log.ValueKind == JsonValueKind.Array)
                foreach (var l in log.EnumerateArray())
                    if (l.TryGetProperty("at", out var la) && la.TryGetInt64(out long lat)
                        && l.TryGetProperty("line", out var ll) && ll.ValueKind == JsonValueKind.String)
                        lines.Add(new SharedChartLogLine(DateTimeOffset.FromUnixTimeMilliseconds(lat),
                            LinkedTabForm.Plain(ll.GetString(), SharedChartHub.MaxLogLine)));
            RelayViewer[] heard = Array.Empty<RelayViewer>();
            bool ownerChanged;
            lock (_gate)
            {
                room.OwnerName = LinkedTabForm.Plain(name, 30);
                room.ChangedAt = at;
                ownerChanged = room.Doc != null && room.OwnerOnline != online;
                room.OwnerOnline = online;
                if (lines.Count > 0) room.Log = lines;
                if (ownerChanged) heard = room.Viewers.ToArray();
            }
            Publish(room, doc);
            foreach (var v in heard) Tell(() => v.OnOwner(online));
            return Frame.Good;
        }

        /// <summary>Keeps the document, makes the chart form from it, and tells the viewers when a chart
        /// would look different. The first good document also lets the waiting first viewer in.</summary>
        private void Publish(Room room, ShareDocument doc)
        {
            string id = room.Id;
            var entry = _store.Set(id, doc);
            string json;
            bool first;
            RelayViewer[] heard;
            bool changed;
            lock (_gate)
            {
                first = room.Doc == null;
                changed = room.Entry == null || room.Entry.Version != entry.Version;
                room.Doc = doc;
                room.Entry = entry;
                room.RefusedSaid = false;
                if (changed) room.Json = LinkedTabForm.Write(SharedFeedForm.Build(entry.Alias, doc));
                json = room.Json;
                heard = room.Viewers.ToArray();
            }
            if (first) { room.Ready.TrySetResult(null); return; }
            if (!changed) return;
            var update = new SharedChartUpdate(id, json, room.OwnerName, room.ChangedAt, null, room.OwnerOnline);
            foreach (var v in heard) Tell(() => v.OnUpdate(update));
        }

        private async Task<Frame> RefetchAsync(Room room, CancellationToken ct)
        {
            var read = await _link!.ReadAsync(room.Id, SignedHeaders(room.Id, follow: false), ct).ConfigureAwait(false);
            if (read.Status == 404) { End(room, NotShared, takenDown: false); return Frame.Stopped; }
            if (read.Status != 200) return Frame.Ignored;
            try
            {
                using var d = JsonDocument.Parse(read.Body);
                return TakeSnapshot(room, d.RootElement, d.RootElement.TryGetProperty("seq", out var s) && s.TryGetInt64(out long sv) ? sv : -1);
            }
            catch (JsonException) { return Frame.Ignored; }
        }

        private void End(Room room, string said, bool takenDown)
        {
            RelayViewer[] heard;
            lock (_gate)
            {
                if (room.Ended) return;
                room.Ended = true;
                heard = room.Viewers.ToArray();
                room.Viewers.Clear();
                if (_rooms.TryGetValue(room.Id, out var mine) && ReferenceEquals(mine, room)) _rooms.Remove(room.Id);
            }
            _store.Remove(room.Id);
            try { room.Cts.Cancel(); } catch (ObjectDisposedException) { }
            room.Ready.TrySetResult(takenDown ? SharedChartHub.TakenDownSaid : said);
            foreach (var v in heard) Tell(() => v.OnEnded(said));
        }

        private void Tell(Action a)
        {
            try { a(); }
            catch (Exception ex) { _log.LogWarning(ex, "A shared chart viewer could not be told of a change"); }
        }

        private Dictionary<string, string> SignedHeaders(string shareId, bool follow)
        {
            // 13 digits of the clock and 3 of a counter: unique, digits only, 16 long.
            long n = Interlocked.Increment(ref _notice) % 1000;
            string number = _clock.GetUtcNow().ToUnixTimeMilliseconds().ToString() + n.ToString("D3");
            string stamp = _clock.GetUtcNow().ToUnixTimeSeconds().ToString();
            return new Dictionary<string, string>
            {
                [RelayNotice.NoticeHeader] = number,
                [RelayNotice.TimestampHeader] = stamp,
                [RelayNotice.SignatureHeader] = RelayNotice.Sign(_secret!, number, stamp, RelayNotice.ShareReadKind(shareId, follow), ""),
            };
        }

        public void Dispose()
        {
            List<Room> rooms;
            lock (_gate)
            {
                _disposed = true;
                rooms = _rooms.Values.ToList();
                _rooms.Clear();
            }
            foreach (var r in rooms) Close(r);
        }
    }
}
