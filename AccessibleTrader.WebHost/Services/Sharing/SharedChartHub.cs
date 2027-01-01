using System.Collections.Concurrent;
using System.Security.Cryptography;
using AccessibleTrader.Core.Services.Sharing;

namespace AccessibleTrader.WebHost.Services.Sharing
{
    /// <summary>
    /// One change to a shared chart, as it reaches a viewer: the chart, who shares it, when it
    /// changed, and the update log's sentence for it (null when nothing a person would notice changed).
    /// </summary>
    public sealed record SharedChartUpdate(string ShareId, string Json, string OwnerName, DateTimeOffset ChangedAt,
        string? Sentence = null, bool OwnerOnline = true);

    /// <summary>
    /// <b>The server's side of shared charts: one owner writes, anyone with the link reads.</b>
    ///
    /// <para>One instance for the whole server (hosted only). A browser session reaches it only
    /// through its own attachment, which passes the signed-in user id the server already holds for
    /// that session; nothing here takes an id from the page. So "only the owner can change it" is
    /// checked here, against the id the share was started with, and no viewer has a way to write.</para>
    ///
    /// <para>Every form is read through <see cref="LinkedTabForm.TryRead"/> before it is kept or
    /// passed on, cut to the series that may cross, and written back out in the server's own words,
    /// so what a viewer receives is never the sender's text. Each viewer's side checks it again
    /// against its own indicator list. The update log's sentences are the server's too, made from
    /// the forms it kept.</para>
    ///
    /// <para>Shares are kept in <see cref="ISharedChartStore"/> (auth.db on the server), so a link
    /// works after a restart: a share not in memory is loaded the first time anyone asks for it.</para>
    ///
    /// <para>Limits: a display name and a confirmed email address to share;
    /// <see cref="MaxSharesPerOwner"/> live shares an owner, <see cref="MaxViewers"/> viewers a
    /// share, and <see cref="MaxChangesPerWindow"/> changes per <see cref="ChangeWindow"/> from one
    /// owner (the page sends a change once the person stops, so ordinary use stays well under).</para>
    /// </summary>
    public sealed class SharedChartHub
    {
        public const int MaxSharesPerOwner = 20;
        public const int MaxViewers = 200;
        public const int MaxChangesPerWindow = 30;
        public static readonly TimeSpan ChangeWindow = TimeSpan.FromSeconds(10);
        /// <summary>Update log lines kept for each shared chart; older ones go.</summary>
        public const int LogLinesKept = 300;
        /// <summary>The longest log line kept (the column's size).</summary>
        public const int MaxLogLine = 500;
        /// <summary>What every viewer of a chart taken down is told; the page closes the tab on it.</summary>
        public const string TakenDownSaid = "This chart was taken down.";

        /// <summary>
        /// A link as the server's log names it: enough to find it in the database, not enough to open
        /// it. Whoever reads the log must not be able to follow the chart (piece 6).
        /// </summary>
        public static string LogMark(string id) => id.Length <= 6 ? "…" : id[..6] + "…";

        private readonly TimeProvider _clock;
        private readonly ILogger<SharedChartHub> _log;
        private readonly ISharedChartStore _store;
        private readonly ConcurrentDictionary<string, Share> _shares = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, ChangeCounter> _changes = new(StringComparer.Ordinal);
        private readonly object _startGate = new();

        public SharedChartHub(TimeProvider clock, ILogger<SharedChartHub> log, ISharedChartStore store)
        {
            _clock = clock;
            _log = log;
            _store = store;
        }

        private sealed class Share
        {
            public required string Id { get; init; }
            public required string OwnerUserId { get; init; }
            public required string OwnerName { get; set; }
            public required string Json { get; set; }
            public DateTimeOffset ChangedAt { get; set; }
            public bool Ended { get; set; }
            public List<Viewer> Viewers { get; } = new();
            public object Gate { get; } = new();
        }

        private sealed class Viewer
        {
            public required Action<SharedChartUpdate> OnUpdate { get; init; }
            public required Action<string> OnEnded { get; init; }
        }

        private sealed class ChangeCounter
        {
            public DateTimeOffset WindowStart;
            public int Count;
        }

        /// <summary>
        /// Starts sharing <paramref name="json"/> under a new link id. Null, with the reason, when
        /// the person has no display name or confirmed email, the form is refused, or the owner
        /// already shares <see cref="MaxSharesPerOwner"/> charts.
        /// </summary>
        public string? Start(string ownerUserId, string ownerName, string json, out string? why)
        {
            why = null;
            if (string.IsNullOrEmpty(ownerUserId)) { why = "Sign in to share a chart."; return null; }
            string name = LinkedTabForm.Plain(ownerName, 30).Trim();
            if (name.Length == 0)
            {
                why = "Choose a display name first, on your account page. It is shown on every chart you share.";
                return null;
            }
            if (!_store.MayShare(ownerUserId))
            {
                why = "Confirm your email address first. Your account page sends the link.";
                return null;
            }
            if (!Clean(json, out var clean, out why)) return null;

            var share = new Share
            {
                Id = NewLinkId(),
                OwnerUserId = ownerUserId,
                OwnerName = name,
                Json = clean,
                ChangedAt = _clock.GetUtcNow(),
            };
            // Counted and added together, so two pages starting at once cannot pass the limit.
            lock (_startGate)
            {
                if (_store.LiveCount(ownerUserId) >= MaxSharesPerOwner)
                {
                    why = $"You are already sharing {MaxSharesPerOwner} charts. Stop sharing one first.";
                    return null;
                }
                _store.Started(new StoredShare(share.Id, ownerUserId, name, clean, share.ChangedAt));
                _shares[share.Id] = share;
            }
            _store.Changed(share.Id, clean, share.ChangedAt, $"{name} started sharing this chart.");
            _log.LogInformation("Shared chart {ShareId} started by {UserId}", LogMark(share.Id), ownerUserId);
            return share.Id;
        }

        /// <summary>
        /// The owner's change, passed to every viewer. False, with the reason, for anyone but the
        /// owner, a link that ended, a refused form, or changes coming too fast.
        /// </summary>
        public bool Publish(string ownerUserId, string shareId, string json, out string? why)
        {
            why = null;
            var share = Find(shareId);
            if (share == null || share.OwnerUserId != ownerUserId)
            {
                why = "This chart is not shared by you.";
                return false;
            }
            if (!TakeChange(ownerUserId))
            {
                why = "Changes are coming too fast. The last one was not sent.";
                return false;
            }
            if (!Clean(json, out var clean, out why)) return false;

            SharedChartUpdate update;
            Viewer[] viewers;
            lock (share.Gate)
            {
                if (share.Ended) { why = "This chart is not shared by you."; return false; }
                if (string.Equals(share.Json, clean, StringComparison.Ordinal)) return true;
                var differences = DifferencesOf(share.Json, clean);
                string? sentence = LinkedTabForm.Sentence(share.OwnerName, differences);
                share.Json = clean;
                share.ChangedAt = _clock.GetUtcNow();
                // Kept under the share's lock, so the store has the changes in the order viewers do.
                _store.Changed(share.Id, clean, share.ChangedAt, LogLine(share.OwnerName, differences));
                update = new SharedChartUpdate(share.Id, clean, share.OwnerName, share.ChangedAt, sentence);
                viewers = share.Viewers.ToArray();
            }
            foreach (var v in viewers) Tell(() => v.OnUpdate(update));
            return true;
        }

        /// <summary>
        /// Follows a shared chart: <paramref name="current"/> is the chart as it is now, with when it
        /// last changed; <paramref name="onUpdate"/> hears every change after, and
        /// <paramref name="onEnded"/> hears the owner stopping. Dispose to stop following. Null when
        /// the link is not shared (any more) or has too many viewers.
        /// </summary>
        public IDisposable? Follow(string shareId, Action<SharedChartUpdate> onUpdate, Action<string> onEnded,
            out SharedChartUpdate? current, out string? why)
        {
            current = null;
            why = null;
            var share = Find(shareId);
            if (share == null)
            {
                why = "This chart is no longer shared.";
                return null;
            }
            var viewer = new Viewer { OnUpdate = onUpdate, OnEnded = onEnded };
            lock (share.Gate)
            {
                if (share.Ended)
                {
                    why = "This chart is no longer shared.";
                    return null;
                }
                if (share.Viewers.Count >= MaxViewers)
                {
                    why = "Too many people are viewing this chart. Try again later.";
                    return null;
                }
                share.Viewers.Add(viewer);
                current = new SharedChartUpdate(share.Id, share.Json, share.OwnerName, share.ChangedAt);
            }
            return new Unfollow(share, viewer);
        }

        /// <summary>
        /// Whether one more viewer could follow this link now: it is shared and a place is free.
        /// The guest gate lets a guest past the guest limit only for such a link.
        /// </summary>
        public bool HasRoomToFollow(string? shareId)
        {
            var share = Find(shareId);
            if (share == null) return false;
            lock (share.Gate) return !share.Ended && share.Viewers.Count < MaxViewers;
        }

        private sealed class Unfollow(Share share, Viewer viewer) : IDisposable
        {
            public void Dispose()
            {
                lock (share.Gate) share.Viewers.Remove(viewer);
            }
        }

        /// <summary>The owner stops sharing: the link stops working and every viewer is told.</summary>
        public bool Stop(string ownerUserId, string shareId)
        {
            var share = Find(shareId);
            if (share == null || share.OwnerUserId != ownerUserId) return false;
            return End(share, $"{share.OwnerName} stopped sharing this chart.", takenDown: false);
        }

        /// <summary>
        /// Takedown: hides a shared chart at once, whoever shares it, and it cannot be shared under
        /// that link again. For the site's admin only; nothing a visitor's page reaches calls it.
        /// </summary>
        /// <summary>Whose account shares this link while it is shared, for a report; null otherwise.</summary>
        public string? OwnerOf(string shareId) => Find(shareId)?.OwnerUserId;

        public bool TakeDown(string shareId)
        {
            var share = Find(shareId);
            if (share == null) return false;
            bool ended = End(share, TakenDownSaid, takenDown: true);
            if (ended) _log.LogWarning("Shared chart {ShareId} of {UserId} taken down", LogMark(share.Id), share.OwnerUserId);
            return ended;
        }

        private bool End(Share share, string said, bool takenDown)
        {
            Viewer[] viewers;
            lock (share.Gate)
            {
                if (share.Ended) return false;
                share.Ended = true;
                viewers = share.Viewers.ToArray();
                share.Viewers.Clear();
                _store.Stopped(share.Id, _clock.GetUtcNow(), takenDown);
            }
            _shares.TryRemove(new KeyValuePair<string, Share>(share.Id, share));
            foreach (var v in viewers) Tell(() => v.OnEnded(said));
            _log.LogInformation("Shared chart {ShareId} ended", LogMark(share.Id));
            return true;
        }

        /// <summary>A new link for the same chart; the old one stops working, as <see cref="Stop"/>.</summary>
        public string? NewLink(string ownerUserId, string shareId, out string? why)
        {
            why = null;
            var share = Find(shareId);
            if (share == null || share.OwnerUserId != ownerUserId)
            {
                why = "This chart is not shared by you.";
                return null;
            }
            string json, name;
            lock (share.Gate) { json = share.Json; name = share.OwnerName; }
            Stop(ownerUserId, shareId);
            return Start(ownerUserId, name, json, out why);
        }

        /// <summary>The owner's live shares, for the Share dialog after a reload.</summary>
        public IReadOnlyList<string> SharesOf(string ownerUserId) => _store.LiveOf(ownerUserId);

        // Open pages holding a tab that sends to a share, by share id. A page that restores its
        // tabs without one of its owner's shares stops it only when no open page holds it: the
        // same person may have the chart open elsewhere, or the page before a reload may not
        // have closed yet.
        private readonly Dictionary<string, int> _held = new();

        /// <summary>An open page has a tab that sends to this share.</summary>
        public void Hold(string shareId)
        {
            lock (_held) _held[shareId] = _held.GetValueOrDefault(shareId) + 1;
        }

        /// <summary>That page's tab is gone, or the page closed.</summary>
        public void Release(string shareId)
        {
            lock (_held)
            {
                if (!_held.TryGetValue(shareId, out int n)) return;
                if (n <= 1) _held.Remove(shareId);
                else _held[shareId] = n - 1;
            }
        }

        /// <summary>True while an open page has a tab that sends to this share.</summary>
        public bool IsHeld(string shareId)
        {
            lock (_held) return _held.ContainsKey(shareId);
        }

        /// <summary>A live shared chart's update log, oldest first (anyone who can view it can read it).</summary>
        public IReadOnlyList<SharedChartLogLine> Log(string shareId) =>
            Find(shareId) == null ? Array.Empty<SharedChartLogLine>() : _store.Log(shareId, LogLinesKept);

        /// <summary>How many people are viewing a share now (the owner's dialog says it).</summary>
        public int ViewerCount(string ownerUserId, string shareId)
        {
            if (!_shares.TryGetValue(shareId ?? "", out var share) || share.OwnerUserId != ownerUserId) return 0;
            lock (share.Gate) return share.Viewers.Count;
        }

        /// <summary>The live share in memory, or loaded from the store the first time it is asked for.</summary>
        private Share? Find(string? shareId)
        {
            if (string.IsNullOrEmpty(shareId) || shareId.Length > 32) return null;
            if (_shares.TryGetValue(shareId, out var share)) return share;
            var stored = _store.Find(shareId);
            if (stored == null) return null;
            return _shares.GetOrAdd(shareId, _ => new Share
            {
                Id = stored.Id,
                OwnerUserId = stored.OwnerUserId,
                OwnerName = stored.OwnerName,
                Json = stored.Json,
                ChangedAt = stored.ChangedAt,
            });
        }

        /// <summary>What changed between the two forms the server kept, as phrases.</summary>
        private static IReadOnlyList<string> DifferencesOf(string beforeJson, string afterJson)
        {
            if (!LinkedTabForm.TryRead(beforeJson, out var before, out _)
                || !LinkedTabForm.TryRead(afterJson, out var after, out _))
                return Array.Empty<string>();
            return LinkedTabForm.Differences(before, after);
        }

        /// <summary>
        /// The update log's line for a change. Unlike the spoken sentence, which counts more than
        /// three changes, it lists every one ("the update log has them all").
        /// </summary>
        internal static string? LogLine(string owner, IReadOnlyList<string> differences)
        {
            if (differences.Count == 0) return null;
            if (differences.Count <= 3) return LinkedTabForm.Plain(LinkedTabForm.Sentence(owner, differences), MaxLogLine);
            string joined = string.Join(", ", differences.Take(differences.Count - 1)) + " and " + differences[^1];
            return LinkedTabForm.Plain($"{owner} {joined}.", MaxLogLine);
        }

        /// <summary>
        /// The form as the server will pass it on: read, cleaned, without the series that never
        /// cross, and written out again.
        /// </summary>
        internal static bool Clean(string? json, out string clean, out string? why)
        {
            clean = "";
            if (!LinkedTabForm.TryRead(json, out var form, out why)) return false;
            // The server has no indicator list of its own (each browser session has one); the
            // scripts and data that never cross go here by their names, and each viewer drops
            // anything else it does not build in.
            clean = LinkedTabForm.Write(LinkedTabForm.KeepCrossing(form, _ => true, out _));
            return true;
        }

        private bool TakeChange(string ownerUserId)
        {
            var now = _clock.GetUtcNow();
            var c = _changes.GetOrAdd(ownerUserId, _ => new ChangeCounter { WindowStart = now });
            lock (c)
            {
                if (now - c.WindowStart >= ChangeWindow) { c.WindowStart = now; c.Count = 0; }
                if (c.Count >= MaxChangesPerWindow) return false;
                c.Count++;
                return true;
            }
        }

        /// <summary>A viewer's trouble is its own: one broken session never stops the others hearing.</summary>
        private void Tell(Action a)
        {
            try { a(); }
            catch (Exception ex) { _log.LogWarning(ex, "A shared chart viewer could not be told of a change"); }
        }

        /// <summary>128 random bits, URL-safe: a link cannot be guessed, only given.</summary>
        internal static string NewLinkId()
        {
            Span<byte> bytes = stackalloc byte[16];
            RandomNumberGenerator.Fill(bytes);
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
