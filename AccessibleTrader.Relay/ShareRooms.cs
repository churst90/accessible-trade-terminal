using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using AccessibleTrader.Sharing.Contracts;
using L = AccessibleTrader.Sharing.Contracts.RelayShareLimits;
using P = AccessibleTrader.Sharing.Contracts.RelayShareProtocol;

namespace AccessibleTrader.Relay
{
    /// <summary>A refusal with a short code for programs and a sentence for people.</summary>
    public sealed record ShareFail(string Code, string Message);

    /// <summary>One connected owner socket: who it is, and the frames waiting to be sent to it.</summary>
    public sealed class OwnerConn
    {
        private readonly Channel<string> _out = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
        private readonly CancellationTokenSource _cts = new();
        public OwnerConn(DeviceAccessClaims claims) { Claims = claims; }
        public DeviceAccessClaims Claims { get; set; }
        public ChannelReader<string> Outgoing => _out.Reader;
        public CancellationToken Stopped => _cts.Token;
        public int CloseStatus { get; private set; }
        public void Send(string frame) => _out.Writer.TryWrite(frame);
        /// <summary>Asks the socket handler to close with this status (a WebSocket status number).</summary>
        public void Close(int status)
        {
            if (CloseStatus == 0) CloseStatus = status;
            _out.Writer.TryComplete();
            try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        }
    }

    /// <summary>One follower of a share (the website, one per process): frames waiting to go to it.</summary>
    public sealed class ShareFollower
    {
        // A follower that cannot keep up loses frames, and sees the gap in seq (then fetches the snapshot).
        private readonly Channel<string> _out = Channel.CreateBounded<string>(
            new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
        public ChannelReader<string> Outgoing => _out.Reader;
        internal bool Offer(string frame) => _out.Writer.TryWrite(frame);
        internal void Finish() => _out.Writer.TryComplete();
    }

    /// <summary>
    /// <b>The relay's share rooms.</b> A share is created by an owner over the owner socket, lives in
    /// relay.db (its recipe, its latest snapshot, its update log), is followed by the website over the
    /// internal follow socket, and ends for good when the owner stops it, the site takes it down, or the
    /// owner's account is deleted. Ids are made here (144 random bits), never chosen by a client, and no
    /// statement anywhere clears a share's stopped or taken-down mark, so an id that ended is never live
    /// again. The document and the update payloads are opaque JSON: their size is capped, a snapshot's
    /// <c>bars.time</c> length is capped, and nothing else about them is read.
    ///
    /// <para>"Only the owner" is decided here against the account the presented token names (its
    /// <c>sub</c>); a frame cannot name another owner.</para>
    ///
    /// <para>Nothing here logs a token, a share id in full, a snapshot or a payload.</para>
    /// </summary>
    public sealed class ShareRooms
    {
        /// <summary>The largest start or snapshot frame: the snapshot, the recipe and room for the envelope.</summary>
        public const int MaxBigFrameBytes = L.MaxSnapshotBytes + L.MaxRecipeBytes + 16 * 1024;

        private sealed class Room
        {
            public readonly object Gate = new();
            public readonly List<ShareFollower> Followers = new();
            public long Seq;
            public bool Ended;
        }

        private sealed class ChangeCounter { public DateTimeOffset WindowStart; public int Count; }

        private readonly RelayDb _db;
        private readonly TimeProvider _clock;
        private readonly ILogger _log;
        private readonly ConcurrentDictionary<string, Room> _rooms = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, ChangeCounter> _changes = new(StringComparer.Ordinal);
        private readonly object _startGate = new();
        private readonly object _ownerGate = new();
        private readonly List<OwnerConn> _owners = new();

        public ShareRooms(RelayDb db, TimeProvider clock, ILoggerFactory logs)
        {
            _db = db;
            _clock = clock;
            _log = logs.CreateLogger("AccessibleTrader.Relay.Shares");
            // A restart means no owner is connected, and a deletion notice recorded before its shares were
            // cleared is finished now.
            _db.ClearOnline();
            int cleared = _db.ClearSharesOfRevokedUsers().Count;
            if (cleared > 0) _log.LogInformation("Cleared {Count} shares of deleted accounts at start.", cleared);
        }

        /// <summary>A link as the log names it: enough to find it, not enough to open it.</summary>
        public static string LogMark(string id) => id.Length <= 6 ? "..." : id[..6] + "...";

        /// <summary>Whether <paramref name="id"/> has the shape of an id made here (24 URL-safe characters).</summary>
        public static bool IsShareId(string? id) =>
            id is { Length: 24 } && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

        internal static string NewId()
        {
            Span<byte> bytes = stackalloc byte[18];
            RandomNumberGenerator.Fill(bytes);
            return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_');
        }

        /// <summary>Text as the relay will pass it on: no control characters, trimmed, cut to length.</summary>
        public static string Plain(string? s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(Math.Min(s.Length, max));
            foreach (char ch in s)
            {
                if (char.IsControl(ch)) { if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' '); continue; }
                sb.Append(ch);
                if (sb.Length >= max) break;
            }
            return sb.ToString().Trim();
        }

        // ── owner connections ───────────────────────────────────────────────────

        public OwnerConn Attach(DeviceAccessClaims claims)
        {
            var conn = new OwnerConn(claims);
            bool first;
            IReadOnlyList<string> changed = Array.Empty<string>();
            lock (_ownerGate)
            {
                first = !_owners.Any(o => o.Claims.Subject == claims.Subject);
                _owners.Add(conn);
                if (first) changed = _db.SetOnline(claims.Subject, true);
            }
            foreach (var id in changed) AnnounceOwner(id, true);
            return conn;
        }

        public void Detach(OwnerConn conn)
        {
            bool last;
            IReadOnlyList<string> changed = Array.Empty<string>();
            lock (_ownerGate)
            {
                _owners.Remove(conn);
                last = !_owners.Any(o => o.Claims.Subject == conn.Claims.Subject);
                if (last) changed = _db.SetOnline(conn.Claims.Subject, false);
            }
            foreach (var id in changed) AnnounceOwner(id, false);
        }

        private void AnnounceOwner(string id, bool online)
        {
            var room = _rooms.GetOrAdd(id, _ => new Room());
            lock (room.Gate)
            {
                if (room.Ended) return;
                room.Seq++;
                Broadcast(room, Build(w =>
                {
                    w.WriteString("type", P.Owner);
                    w.WriteNumber("seq", room.Seq);
                    w.WriteBoolean("online", online);
                    w.WriteNumber("since", _clock.GetUtcNow().ToUnixTimeMilliseconds());
                }));
            }
        }

        private OwnerConn[] OwnersOf(string userId)
        {
            lock (_ownerGate) return _owners.Where(o => o.Claims.Subject == userId).ToArray();
        }

        public bool IsOnline(string userId) { lock (_ownerGate) return _owners.Any(o => o.Claims.Subject == userId); }

        // ── the owner's frames ──────────────────────────────────────────────────

        /// <summary>The hello reply: who the token is, whether they may share, and what they share now.</summary>
        public string HelloReply(OwnerConn conn, long seq)
        {
            var c = conn.Claims;
            var live = _db.LiveOf(c.Subject);
            return Build(w =>
            {
                w.WriteString("type", P.Hello);
                w.WriteNumber("seq", seq);
                w.WriteBoolean("ok", true);
                w.WriteString("name", Plain(c.Name, L.MaxOwnerName));
                w.WriteBoolean("eligible", Plain(c.Name, L.MaxOwnerName).Length > 0 && c.EmailConfirmed);
                w.WriteStartArray("shares");
                foreach (var s in live) w.WriteStringValue(s.Id);
                w.WriteEndArray();
                w.WriteStartObject("limits");
                w.WriteNumber("maxShares", L.MaxSharesPerOwner);
                w.WriteNumber("maxSnapshotBars", L.MaxSnapshotBars);
                w.WriteNumber("maxSnapshotBytes", L.MaxSnapshotBytes);
                w.WriteNumber("maxUpdateBytes", L.MaxUpdateFrameBytes);
                w.WriteNumber("maxChangesPerWindow", L.MaxChangesPerWindow);
                w.WriteNumber("changeWindowSeconds", (int)L.ChangeWindow.TotalSeconds);
                w.WriteEndObject();
            });
        }

        /// <summary>Handles one frame from an owner's socket (after hello). Replies go to <paramref name="conn"/>.</summary>
        public void HandleOwnerFrame(OwnerConn conn, string text, Func<string?, DeviceAccessClaims?> verify)
        {
            long bytes = Encoding.UTF8.GetByteCount(text);
            JsonDocument doc;
            try { doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 64 }); }
            catch (JsonException) { Reply(conn, 0, Fail(P.Codes.BadFrame, "That message could not be read.")); return; }
            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || Str(root, "type") is not { } type)
                { Reply(conn, 0, Fail(P.Codes.BadFrame, "That message could not be read.")); return; }
                long seq = root.TryGetProperty("seq", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out long sv) ? sv : 0;

                if (type == P.Auth) { Renew(conn, root, seq, verify); return; }

                // A token is good for 10 minutes. A socket that outlives it must renew, so a device that
                // signed out cannot keep publishing on a connection opened before.
                if (_clock.GetUtcNow().ToUnixTimeSeconds() > conn.Claims.ExpiresAt + (long)DeviceAccessToken.ClockSkew.TotalSeconds)
                {
                    _log.LogInformation("Owner socket closed: token expired.");
                    conn.Close(1008);
                    return;
                }
                if (type == P.Ping) { conn.Send(Build(w => { w.WriteString("type", P.Pong); w.WriteNumber("seq", seq); })); return; }

                bool big = type is P.Start or P.Snapshot;
                if (bytes > (big ? MaxBigFrameBytes : L.MaxUpdateFrameBytes))
                { Reply(conn, seq, Fail(P.Codes.TooLarge, big ? "That chart is too large to share." : "That change is too large to send.")); return; }

                switch (type)
                {
                    case P.Start: OnStart(conn, root, seq); break;
                    case P.Snapshot: OnSnapshot(conn, root, seq); break;
                    case P.Update: OnUpdate(conn, root, seq); break;
                    case P.Stop: OnStop(conn, root, seq); break;
                    case P.NewLink: OnNewLink(conn, root, seq); break;
                    default: Reply(conn, seq, Fail(P.Codes.BadFrame, "That message is not known.")); break;
                }
            }
        }

        private void Renew(OwnerConn conn, JsonElement root, long seq, Func<string?, DeviceAccessClaims?> verify)
        {
            var claims = verify(Str(root, "token"));
            if (claims == null || claims.Subject != conn.Claims.Subject || claims.DeviceId != conn.Claims.DeviceId)
            {
                _log.LogInformation("Owner socket closed: renewal refused.");
                conn.Close(1008);
                return;
            }
            conn.Claims = claims;
            conn.Send(Build(w => { w.WriteString("type", P.Auth); w.WriteNumber("seq", seq); w.WriteBoolean("ok", true); }));
        }

        private void OnStart(OwnerConn conn, JsonElement root, long seq)
        {
            if (!ObjectText(root, "recipe", L.MaxRecipeBytes, out string recipe, out var fail)
                || !SnapshotText(root, "snapshot", out string snapshot, out fail))
            { Reply(conn, seq, fail!); return; }
            var c = conn.Claims;
            string name = Plain(c.Name, L.MaxOwnerName);
            if (name.Length == 0)
            { Reply(conn, seq, Fail(P.Codes.NotEligible, "Choose a display name first, on your account page. It is shown on every chart you share.")); return; }
            if (!c.EmailConfirmed)
            { Reply(conn, seq, Fail(P.Codes.NotEligible, "Confirm your email address first. Your account page sends the link.")); return; }

            string id;
            // Counted and added together, so two sockets starting at once cannot pass the limit.
            lock (_startGate)
            {
                if (_db.CountLive(c.Subject) >= L.MaxSharesPerOwner)
                { Reply(conn, seq, Fail(P.Codes.LimitShares, $"You are already sharing {L.MaxSharesPerOwner} charts. Stop sharing one first.")); return; }
                id = NewId();
                _db.InsertShare(id, c.Subject, name, recipe, snapshot, _clock.GetUtcNow(), IsOnline(c.Subject), $"{name} started sharing this chart.");
            }
            _log.LogInformation("Share {Share} started.", LogMark(id));
            conn.Send(Build(w => { w.WriteString("type", P.Started); w.WriteNumber("seq", seq); w.WriteString("id", id); }));
        }

        private void OnSnapshot(OwnerConn conn, JsonElement root, long seq)
        {
            if (!OwnedLive(conn, root, seq, out string id)) return;
            if (!TakeChange(conn.Claims.Subject))
            { Reply(conn, seq, Fail(P.Codes.LimitRate, "Changes are coming too fast. The last one was not sent.")); return; }
            if (!SnapshotText(root, "snapshot", out string snapshot, out var fail)) { Reply(conn, seq, fail!); return; }
            string? line = LineOf(root);

            var room = RoomOf(id);
            lock (room.Gate)
            {
                var now = _clock.GetUtcNow();
                if (room.Ended || !_db.UpdateSnapshot(id, snapshot, now, line))
                { Reply(conn, seq, Fail(P.Codes.NotYours, "This chart is not shared by you.")); return; }
                room.Seq++;
                Broadcast(room, SnapshotFrame(P.Snapshot, room.Seq, _db.ReadLive(id, 0)!, includeLog: false));
            }
            conn.Send(Build(w => { w.WriteString("type", P.Ack); w.WriteNumber("seq", seq); }));
        }

        private void OnUpdate(OwnerConn conn, JsonElement root, long seq)
        {
            if (!OwnedLive(conn, root, seq, out string id)) return;
            if (!TakeChange(conn.Claims.Subject))
            { Reply(conn, seq, Fail(P.Codes.LimitRate, "Changes are coming too fast. The last one was not sent.")); return; }
            if (!root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object)
            { Reply(conn, seq, Fail(P.Codes.BadFrame, "That change could not be read.")); return; }
            string? line = LineOf(root);
            string raw = payload.GetRawText();

            var room = RoomOf(id);
            lock (room.Gate)
            {
                var now = _clock.GetUtcNow();
                if (room.Ended || !_db.Touch(id, now, line))
                { Reply(conn, seq, Fail(P.Codes.NotYours, "This chart is not shared by you.")); return; }
                room.Seq++;
                long at = now.ToUnixTimeMilliseconds();
                Broadcast(room, Build(w =>
                {
                    w.WriteString("type", P.Update);
                    w.WriteNumber("seq", room.Seq);
                    w.WriteNumber("changedAt", at);
                    w.WritePropertyName("payload");
                    w.WriteRawValue(raw, skipInputValidation: true);
                    if (line != null) w.WriteString("line", line);
                }));
            }
            conn.Send(Build(w => { w.WriteString("type", P.Ack); w.WriteNumber("seq", seq); }));
        }

        private void OnStop(OwnerConn conn, JsonElement root, long seq)
        {
            if (!OwnedLive(conn, root, seq, out string id)) return;
            if (!EndShare(id, takenDown: false))
            { Reply(conn, seq, Fail(P.Codes.NotYours, "This chart is not shared by you.")); return; }
            conn.Send(Build(w => { w.WriteString("type", P.Stopped); w.WriteNumber("seq", seq); w.WriteString("id", id); }));
        }

        private void OnNewLink(OwnerConn conn, JsonElement root, long seq)
        {
            if (!OwnedLive(conn, root, seq, out string id)) return;
            var c = conn.Claims;
            string fresh;
            lock (_startGate)
            {
                var full = _db.ReadLive(id, 0);
                if (full == null || full.Row.OwnerUserId != c.Subject)
                { Reply(conn, seq, Fail(P.Codes.NotYours, "This chart is not shared by you.")); return; }
                // The old link ends first (as the website's hub does), then the same chart starts under a new one.
                if (!EndShare(id, takenDown: false))
                { Reply(conn, seq, Fail(P.Codes.NotYours, "This chart is not shared by you.")); return; }
                fresh = NewId();
                _db.InsertShare(fresh, c.Subject, full.Row.OwnerName, full.RecipeJson, full.SnapshotJson, _clock.GetUtcNow(),
                    IsOnline(c.Subject), $"{full.Row.OwnerName} started sharing this chart.");
            }
            _log.LogInformation("Share {Share} replaced by {New}.", LogMark(id), LogMark(fresh));
            conn.Send(Build(w => { w.WriteString("type", P.Started); w.WriteNumber("seq", seq); w.WriteString("id", fresh); w.WriteString("replaces", id); }));
        }

        /// <summary>The frame names a share that is live and is this token's own; otherwise replies and returns false.</summary>
        private bool OwnedLive(OwnerConn conn, JsonElement root, long seq, out string id)
        {
            id = Str(root, "id") ?? "";
            var row = IsShareId(id) ? _db.FindLive(id) : null;
            if (row == null || row.OwnerUserId != conn.Claims.Subject)
            {
                Reply(conn, seq, Fail(P.Codes.NotYours, "This chart is not shared by you."));
                return false;
            }
            return true;
        }

        private bool TakeChange(string ownerUserId)
        {
            var now = _clock.GetUtcNow();
            var c = _changes.GetOrAdd(ownerUserId, _ => new ChangeCounter { WindowStart = now });
            lock (c)
            {
                if (now - c.WindowStart >= L.ChangeWindow) { c.WindowStart = now; c.Count = 0; }
                if (c.Count >= L.MaxChangesPerWindow) return false;
                c.Count++;
                return true;
            }
        }

        private static string? LineOf(JsonElement root)
        {
            string? l = Plain(Str(root, "line"), L.MaxLogLine);
            return string.IsNullOrEmpty(l) ? null : l;
        }

        private static bool ObjectText(JsonElement root, string name, int maxBytes, out string text, out ShareFail? fail)
        {
            text = ""; fail = null;
            if (!root.TryGetProperty(name, out var el) || el.ValueKind != JsonValueKind.Object)
            { fail = Fail(P.Codes.BadFrame, "That chart could not be read."); return false; }
            text = el.GetRawText();
            if (Encoding.UTF8.GetByteCount(text) > maxBytes)
            { fail = Fail(P.Codes.TooLarge, "That chart is too large to share."); return false; }
            return true;
        }

        /// <summary>A snapshot: an object, at most 8 MB, and at most 5,000 bars (the length of <c>bars.time</c>).</summary>
        private static bool SnapshotText(JsonElement root, string name, out string text, out ShareFail? fail)
        {
            if (!ObjectText(root, name, L.MaxSnapshotBytes, out text, out fail)) return false;
            var el = root.GetProperty(name);
            if (el.TryGetProperty("bars", out var bars) && bars.ValueKind == JsonValueKind.Object
                && bars.TryGetProperty("time", out var time) && time.ValueKind == JsonValueKind.Array
                && time.GetArrayLength() > L.MaxSnapshotBars)
            { fail = Fail(P.Codes.TooLarge, $"A shared chart can hold at most {L.MaxSnapshotBars} bars."); return false; }
            return true;
        }

        private static string? Str(JsonElement o, string name) =>
            o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static ShareFail Fail(string code, string message) => new(code, message);

        private static void Reply(OwnerConn conn, long seq, ShareFail f) =>
            conn.Send(Build(w => { w.WriteString("type", P.Error); w.WriteNumber("seq", seq); w.WriteString("code", f.Code); w.WriteString("message", f.Message); }));

        // ── ending a share ──────────────────────────────────────────────────────

        private bool EndShare(string id, bool takenDown)
        {
            var row = _db.FindLive(id);
            if (row == null) return false;
            var room = RoomOf(id);
            bool ended;
            lock (room.Gate) ended = _db.End(id, _clock.GetUtcNow(), takenDown);
            if (ended) Ended(id, row.OwnerUserId, takenDown);
            return ended;
        }

        /// <summary>
        /// Called after the database says a share ended (stopped, taken down, or deleted with its owner):
        /// tells its followers and closes them, and tells the owner's sockets if the site did it.
        /// </summary>
        public void Ended(string id, string? ownerUserId, bool takenDown)
        {
            if (_rooms.TryRemove(id, out var room))
            {
                lock (room.Gate)
                {
                    room.Ended = true;
                    room.Seq++;
                    Broadcast(room, Build(w => { w.WriteString("type", P.Stopped); w.WriteNumber("seq", room.Seq); w.WriteBoolean("takenDown", takenDown); }));
                    foreach (var f in room.Followers) f.Finish();
                    room.Followers.Clear();
                }
            }
            if (takenDown && ownerUserId != null)
            {
                string frame = Build(w => { w.WriteString("type", P.Ended); w.WriteString("id", id); w.WriteBoolean("takenDown", true); });
                foreach (var o in OwnersOf(ownerUserId)) o.Send(frame);
            }
            _log.LogInformation("Share {Share} ended{Down}.", LogMark(id), takenDown ? " (taken down)" : "");
        }

        /// <summary>The website deleted this account: its sockets close, and (already deleted in the database) its shares end.</summary>
        public void UserRevoked(string userId, IReadOnlyList<string> endedShares)
        {
            foreach (var o in OwnersOf(userId)) o.Close(1008);
            foreach (var id in endedShares) Ended(id, userId, takenDown: false);
            _log.LogInformation("Sockets of a deleted account closed; {Count} shares ended.", endedShares.Count);
        }

        public void DeviceRevoked(string userId, string deviceId)
        {
            foreach (var o in OwnersOf(userId).Where(o => o.Claims.DeviceId == deviceId)) o.Close(1008);
        }

        // ── followers (the website) ─────────────────────────────────────────────

        /// <summary>The share as the snapshot endpoint returns it, or null when it is not live.</summary>
        public string? SnapshotBody(string id)
        {
            if (!IsShareId(id)) return null;
            var room = RoomOf(id);
            lock (room.Gate)
            {
                var full = _db.ReadLive(id, L.LogLinesKept);
                return full == null ? null : SnapshotFrame(P.Snapshot, room.Seq, full, includeLog: true);
            }
        }

        /// <summary>
        /// Starts following a live share. Null with status 404 when it is not live (stopped, taken down,
        /// deleted or never was) and 429 when it already has the most followers. The follower's first frame
        /// is the snapshot.
        /// </summary>
        public ShareFollower? Follow(string id, out int status)
        {
            status = 404;
            if (!IsShareId(id)) return null;
            var room = RoomOf(id);
            lock (room.Gate)
            {
                if (room.Ended) return null;
                var full = _db.ReadLive(id, L.LogLinesKept);
                if (full == null) return null;
                if (room.Followers.Count >= L.MaxViewers) { status = 429; return null; }
                var f = new ShareFollower();
                f.Offer(SnapshotFrame(P.Snapshot, room.Seq, full, includeLog: true));
                room.Followers.Add(f);
                status = 200;
                return f;
            }
        }

        public void Unfollow(string id, ShareFollower f)
        {
            if (!_rooms.TryGetValue(id, out var room)) return;
            lock (room.Gate) room.Followers.Remove(f);
        }

        public int FollowerCount(string id) =>
            _rooms.TryGetValue(id, out var room) ? Locked(room, r => r.Followers.Count) : 0;

        private static T Locked<T>(Room room, Func<Room, T> f) { lock (room.Gate) return f(room); }

        private Room RoomOf(string id) => _rooms.GetOrAdd(id, _ => new Room());

        private static void Broadcast(Room room, string frame)
        {
            foreach (var f in room.Followers) f.Offer(frame);
        }

        // ── frames ──────────────────────────────────────────────────────────────

        private static string SnapshotFrame(string type, long seq, ShareFull full, bool includeLog) =>
            Build(w =>
            {
                w.WriteString("type", type);
                w.WriteNumber("seq", seq);
                w.WriteString("id", full.Row.Id);
                w.WriteString("ownerName", full.Row.OwnerName);
                w.WriteBoolean("ownerOnline", full.Row.OwnerOnline);
                w.WriteNumber("createdAt", full.Row.CreatedUtc);
                w.WriteNumber("changedAt", full.Row.ChangedUtc);
                w.WritePropertyName("snapshot");
                w.WriteRawValue(full.SnapshotJson, skipInputValidation: true);
                if (includeLog)
                {
                    w.WritePropertyName("recipe");
                    w.WriteRawValue(full.RecipeJson, skipInputValidation: true);
                    w.WriteStartArray("log");
                    foreach (var (at, line) in full.Log)
                    {
                        w.WriteStartObject();
                        w.WriteNumber("at", at);
                        w.WriteString("line", line);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
            });

        internal static string Build(Action<Utf8JsonWriter> body)
        {
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms))
            {
                w.WriteStartObject();
                body(w);
                w.WriteEndObject();
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }
}
