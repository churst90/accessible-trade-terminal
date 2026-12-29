using System.Collections.Concurrent;
using AccessibleTrader.WebHost.Account;
using Microsoft.EntityFrameworkCore;

namespace AccessibleTrader.WebHost.Services.Sharing
{
    /// <summary>A shared chart as it is kept: the chart, who shares it, and when it last changed.</summary>
    public sealed record StoredShare(string Id, string OwnerUserId, string OwnerName, string Json, DateTimeOffset ChangedAt);

    /// <summary>One line of a shared chart's update log, in the server's own words.</summary>
    public sealed record SharedChartLogLine(DateTimeOffset At, string Sentence);

    /// <summary>
    /// Where <see cref="SharedChartHub"/> keeps shared charts, so a link keeps working after the
    /// server restarts. Only shares that are live (not stopped, not taken down) are found.
    /// </summary>
    public interface ISharedChartStore
    {
        /// <summary>Whether this account may share: its email address is confirmed.</summary>
        bool MayShare(string ownerUserId);
        StoredShare? Find(string shareId);
        int LiveCount(string ownerUserId);
        IReadOnlyList<string> LiveOf(string ownerUserId);
        void Started(StoredShare share);
        void Changed(string shareId, string json, DateTimeOffset at, string? sentence);
        void Stopped(string shareId, DateTimeOffset at, bool takenDown);
        /// <summary>The newest <paramref name="max"/> lines, oldest first.</summary>
        IReadOnlyList<SharedChartLogLine> Log(string shareId, int max);
    }

    /// <summary>In memory, for tests: everything goes when the process does.</summary>
    public sealed class MemorySharedChartStore : ISharedChartStore
    {
        private readonly ConcurrentDictionary<string, StoredShare> _live = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, List<SharedChartLogLine>> _log = new(StringComparer.Ordinal);

        /// <summary>Accounts whose email is not confirmed (all are, unless named here).</summary>
        public HashSet<string> Unconfirmed { get; } = new(StringComparer.Ordinal);

        public bool MayShare(string ownerUserId) => !Unconfirmed.Contains(ownerUserId);
        public StoredShare? Find(string shareId) => _live.TryGetValue(shareId, out var s) ? s : null;
        public int LiveCount(string ownerUserId) => _live.Values.Count(s => s.OwnerUserId == ownerUserId);
        public IReadOnlyList<string> LiveOf(string ownerUserId) =>
            _live.Values.Where(s => s.OwnerUserId == ownerUserId).Select(s => s.Id).ToList();
        public void Started(StoredShare share) => _live[share.Id] = share;

        public void Changed(string shareId, string json, DateTimeOffset at, string? sentence)
        {
            if (_live.TryGetValue(shareId, out var s)) _live[shareId] = s with { Json = json, ChangedAt = at };
            if (sentence == null) return;
            var log = _log.GetOrAdd(shareId, _ => new());
            lock (log)
            {
                log.Add(new(at, sentence));
                if (log.Count > SharedChartHub.LogLinesKept) log.RemoveRange(0, log.Count - SharedChartHub.LogLinesKept);
            }
        }

        public void Stopped(string shareId, DateTimeOffset at, bool takenDown) => _live.TryRemove(shareId, out _);

        public IReadOnlyList<SharedChartLogLine> Log(string shareId, int max)
        {
            if (!_log.TryGetValue(shareId, out var log)) return Array.Empty<SharedChartLogLine>();
            lock (log) return log.Skip(Math.Max(0, log.Count - max)).ToList();
        }
    }

    /// <summary>
    /// In <c>auth.db</c>, beside the accounts (tables <c>SharedCharts</c> and <c>SharedChartChanges</c>).
    /// Each call opens its own short-lived context.
    /// </summary>
    public sealed class AuthDbSharedChartStore(IServiceScopeFactory scopes) : ISharedChartStore
    {
        private T With<T>(Func<AuthDbContext, T> work)
        {
            using var scope = scopes.CreateScope();
            return work(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
        }

        public bool MayShare(string ownerUserId) =>
            With(db => db.Users.AsNoTracking().Any(u => u.Id == ownerUserId && u.EmailConfirmed));

        public StoredShare? Find(string shareId) => With(db =>
            db.SharedCharts.AsNoTracking()
                .Where(s => s.Id == shareId && s.StoppedUtc == null && !s.TakenDown)
                .Select(s => new StoredShare(s.Id, s.OwnerId, s.OwnerName, s.FormJson, s.ChangedUtc))
                .FirstOrDefault());

        public int LiveCount(string ownerUserId) => With(db =>
            db.SharedCharts.Count(s => s.OwnerId == ownerUserId && s.StoppedUtc == null && !s.TakenDown));

        public IReadOnlyList<string> LiveOf(string ownerUserId) => With(db =>
            db.SharedCharts.AsNoTracking()
                .Where(s => s.OwnerId == ownerUserId && s.StoppedUtc == null && !s.TakenDown)
                .Select(s => s.Id).ToList());

        public void Started(StoredShare share) => With(db =>
        {
            db.SharedCharts.Add(new SharedChartRow
            {
                Id = share.Id, OwnerId = share.OwnerUserId, OwnerName = share.OwnerName, FormJson = share.Json,
                CreatedUtc = share.ChangedAt, ChangedUtc = share.ChangedAt,
            });
            return db.SaveChanges();
        });

        public void Changed(string shareId, string json, DateTimeOffset at, string? sentence) => With(db =>
        {
            var row = db.SharedCharts.Find(shareId);
            if (row == null) return 0;
            row.FormJson = json;
            row.ChangedUtc = at;
            if (sentence != null)
            {
                db.SharedChartChanges.Add(new SharedChartChangeRow { ShareId = shareId, AtUtc = at, Sentence = sentence });
                db.SaveChanges();
                // The newest lines are kept; older ones go.
                var old = db.SharedChartChanges.Where(c => c.ShareId == shareId)
                    .OrderByDescending(c => c.Id).Skip(SharedChartHub.LogLinesKept).Select(c => c.Id).ToList();
                if (old.Count > 0) db.SharedChartChanges.Where(c => old.Contains(c.Id)).ExecuteDelete();
                return 0;
            }
            return db.SaveChanges();
        });

        public void Stopped(string shareId, DateTimeOffset at, bool takenDown) => With(db =>
        {
            var row = db.SharedCharts.Find(shareId);
            if (row == null) return 0;
            row.StoppedUtc ??= at;
            row.TakenDown |= takenDown;
            // A stopped chart's form and log are not needed again.
            row.FormJson = "";
            db.SharedChartChanges.Where(c => c.ShareId == shareId).ExecuteDelete();
            return db.SaveChanges();
        });

        public IReadOnlyList<SharedChartLogLine> Log(string shareId, int max) => With(db =>
            db.SharedChartChanges.AsNoTracking().Where(c => c.ShareId == shareId)
                .OrderByDescending(c => c.Id).Take(max)
                .Select(c => new SharedChartLogLine(c.AtUtc, c.Sentence)).ToList()
                .AsEnumerable().Reverse().ToList());
    }
}

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>A shared chart in auth.db. The link id is 128 random bits; nothing lists them publicly.</summary>
    public sealed class SharedChartRow
    {
        public string Id { get; set; } = "";
        public string OwnerId { get; set; } = "";
        public string OwnerName { get; set; } = "";
        public string FormJson { get; set; } = "";
        public DateTimeOffset CreatedUtc { get; set; }
        public DateTimeOffset ChangedUtc { get; set; }
        public DateTimeOffset? StoppedUtc { get; set; }
        public bool TakenDown { get; set; }
    }

    /// <summary>One line of a shared chart's update log.</summary>
    public sealed class SharedChartChangeRow
    {
        public long Id { get; set; }
        public string ShareId { get; set; } = "";
        public DateTimeOffset AtUtc { get; set; }
        public string Sentence { get; set; } = "";
    }
}
