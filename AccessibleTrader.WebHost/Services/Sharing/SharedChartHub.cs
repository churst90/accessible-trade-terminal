using System.Collections.Concurrent;
using System.Security.Cryptography;
using AccessibleTrader.Core.Services.Sharing;

namespace AccessibleTrader.WebHost.Services.Sharing
{
    /// <summary>One change to a shared chart, as it reaches a viewer.</summary>
    public sealed record SharedChartUpdate(string ShareId, string Json, string OwnerName, DateTimeOffset ChangedAt);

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
    /// against its own indicator list.</para>
    ///
    /// <para>Limits: <see cref="MaxSharesPerOwner"/> live shares an owner, <see cref="MaxViewers"/>
    /// viewers a share, and <see cref="MaxChangesPerWindow"/> changes per
    /// <see cref="ChangeWindow"/> from one owner (the page sends a change once the person stops,
    /// so ordinary use stays well under).</para>
    /// </summary>
    public sealed class SharedChartHub
    {
        public const int MaxSharesPerOwner = 20;
        public const int MaxViewers = 200;
        public const int MaxChangesPerWindow = 30;
        public static readonly TimeSpan ChangeWindow = TimeSpan.FromSeconds(10);

        private readonly TimeProvider _clock;
        private readonly ILogger<SharedChartHub> _log;
        private readonly ConcurrentDictionary<string, Share> _shares = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, ChangeCounter> _changes = new(StringComparer.Ordinal);
        private readonly object _startGate = new();

        public SharedChartHub(TimeProvider clock, ILogger<SharedChartHub> log)
        {
            _clock = clock;
            _log = log;
        }

        private sealed class Share
        {
            public required string Id { get; init; }
            public required string OwnerUserId { get; init; }
            public required string OwnerName { get; set; }
            public required string Json { get; set; }
            public DateTimeOffset ChangedAt { get; set; }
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
        /// the form is refused or the owner already shares <see cref="MaxSharesPerOwner"/> charts.
        /// </summary>
        public string? Start(string ownerUserId, string ownerName, string json, out string? why)
        {
            why = null;
            if (string.IsNullOrEmpty(ownerUserId)) { why = "Sign in to share a chart."; return null; }
            if (!Clean(json, out var clean, out why)) return null;

            var share = new Share
            {
                Id = NewLinkId(),
                OwnerUserId = ownerUserId,
                OwnerName = LinkedTabForm.Plain(ownerName, 30),
                Json = clean,
                ChangedAt = _clock.GetUtcNow(),
            };
            // Counted and added together, so two pages starting at once cannot pass the limit.
            lock (_startGate)
            {
                if (_shares.Values.Count(s => s.OwnerUserId == ownerUserId) >= MaxSharesPerOwner)
                {
                    why = $"You are already sharing {MaxSharesPerOwner} charts. Stop sharing one first.";
                    return null;
                }
                _shares[share.Id] = share;
            }
            _log.LogInformation("Shared chart {ShareId} started by {UserId}", share.Id, ownerUserId);
            return share.Id;
        }

        /// <summary>
        /// The owner's change, passed to every viewer. False, with the reason, for anyone but the
        /// owner, a link that ended, a refused form, or changes coming too fast.
        /// </summary>
        public bool Publish(string ownerUserId, string shareId, string json, out string? why)
        {
            why = null;
            if (!_shares.TryGetValue(shareId ?? "", out var share) || share.OwnerUserId != ownerUserId)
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
                if (string.Equals(share.Json, clean, StringComparison.Ordinal)) return true;
                share.Json = clean;
                share.ChangedAt = _clock.GetUtcNow();
                update = new SharedChartUpdate(share.Id, clean, share.OwnerName, share.ChangedAt);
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
            if (!_shares.TryGetValue(shareId ?? "", out var share))
            {
                why = "This chart is no longer shared.";
                return null;
            }
            var viewer = new Viewer { OnUpdate = onUpdate, OnEnded = onEnded };
            lock (share.Gate)
            {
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
            if (!_shares.TryGetValue(shareId ?? "", out var share) || share.OwnerUserId != ownerUserId) return false;
            if (!_shares.TryRemove(new KeyValuePair<string, Share>(share.Id, share))) return false;
            Viewer[] viewers;
            lock (share.Gate)
            {
                viewers = share.Viewers.ToArray();
                share.Viewers.Clear();
            }
            string said = $"{share.OwnerName} stopped sharing this chart.";
            foreach (var v in viewers) Tell(() => v.OnEnded(said));
            _log.LogInformation("Shared chart {ShareId} stopped by {UserId}", share.Id, ownerUserId);
            return true;
        }

        /// <summary>A new link for the same chart; the old one stops working, as <see cref="Stop"/>.</summary>
        public string? NewLink(string ownerUserId, string shareId, out string? why)
        {
            why = null;
            if (!_shares.TryGetValue(shareId ?? "", out var share) || share.OwnerUserId != ownerUserId)
            {
                why = "This chart is not shared by you.";
                return null;
            }
            string json, name;
            lock (share.Gate) { json = share.Json; name = share.OwnerName; }
            Stop(ownerUserId, shareId!);
            return Start(ownerUserId, name, json, out why);
        }

        /// <summary>The owner's live shares, for the Share dialog after a reload.</summary>
        public IReadOnlyList<string> SharesOf(string ownerUserId) =>
            _shares.Values.Where(s => s.OwnerUserId == ownerUserId).Select(s => s.Id).ToList();

        /// <summary>How many people are viewing a share now (the owner's dialog says it).</summary>
        public int ViewerCount(string ownerUserId, string shareId)
        {
            if (!_shares.TryGetValue(shareId ?? "", out var share) || share.OwnerUserId != ownerUserId) return 0;
            lock (share.Gate) return share.Viewers.Count;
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
