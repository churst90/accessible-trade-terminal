using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// A desktop app signed in to an account (docs/DESKTOP_SHARING). One row a device. The app
    /// holds the refresh token; only its SHA-256 hash is here, and the one before it, so a token
    /// used a second time can be told from a wrong one.
    /// </summary>
    public sealed class DeviceSessionRow
    {
        /// <summary>The first half of the refresh token (22 characters), so a row is found without a scan.</summary>
        public string Id { get; set; } = "";
        /// <summary>The account. The row goes when the account does (ON DELETE CASCADE).</summary>
        public string UserId { get; set; } = "";
        public string DeviceName { get; set; } = "";
        public string Platform { get; set; } = "";
        public DateTimeOffset CreatedUtc { get; set; }
        public DateTimeOffset LastUsedUtc { get; set; }
        /// <summary>Lower-case hex SHA-256 of the current refresh token.</summary>
        public string RefreshHash { get; set; } = "";
        /// <summary>The hash this one replaced; presenting that token again means it was copied.</summary>
        public string? PreviousRefreshHash { get; set; }
        /// <summary>The account's security stamp when the device was signed in.</summary>
        public string SecurityStamp { get; set; } = "";
        public DateTimeOffset? RevokedUtc { get; set; }
    }

    /// <summary>
    /// A notice for the relay that has not been delivered yet (a user's devices revoked, an account
    /// deleted), kept so it survives a restart and is retried until the relay confirms it.
    /// </summary>
    public sealed class RelayOutboxRow
    {
        public long Id { get; set; }
        public string Kind { get; set; } = "";
        public string Payload { get; set; } = "";
        public DateTimeOffset CreatedUtc { get; set; }
        public DateTimeOffset? SentUtc { get; set; }
    }

    /// <summary>A new device session. <see cref="RefreshToken"/> is shown once and never stored.</summary>
    public sealed record DeviceGrant(string SessionId, string RefreshToken);

    public enum DeviceRefreshOutcome
    {
        /// <summary>The token was good; <see cref="DeviceRefresh.RefreshToken"/> replaces it.</summary>
        Refreshed,
        /// <summary>Not a token this store made, or the wrong secret for its device.</summary>
        Invalid,
        /// <summary>The device was signed out (by the owner, or for a reason below).</summary>
        Revoked,
        /// <summary>Not used for 90 days. The device is signed out.</summary>
        Expired,
        /// <summary>The password (or another security change) came after the grant. The device is signed out.</summary>
        SecurityStampChanged,
        /// <summary>The previous token was shown again: a copy is in use. The device is signed out.</summary>
        TokenReused,
        /// <summary>The account is locked out right now. The device stays signed in.</summary>
        LockedOut,
    }

    /// <param name="RefreshToken">The replacement token; set only when <paramref name="Outcome"/> is Refreshed.</param>
    public sealed record DeviceRefresh(DeviceRefreshOutcome Outcome, string? RefreshToken, string? SessionId, string? UserId);

    /// <summary>What the account page shows for one device. No hashes.</summary>
    public sealed record DeviceSessionInfo(
        string Id, string DeviceName, string Platform, DateTimeOffset CreatedUtc, DateTimeOffset LastUsedUtc);

    /// <summary>
    /// The refresh tokens of signed-in desktop apps, in <c>auth.db</c> beside the accounts.
    ///
    /// <para>
    /// A token is <c>&lt;id&gt;.&lt;secret&gt;</c> (22 + 43 characters of base64url, 128 and 256 random
    /// bits). The id finds the row; the whole token's SHA-256 is compared in constant time. Using a
    /// token <b>replaces</b> it, and showing the replaced one again signs the device out, since only
    /// a copy would do that. (A real app that races itself, two refreshes at once, also looks like
    /// this and is signed out; the app does one refresh at a time.) A device unused for
    /// <see cref="IdleLife"/> is signed out, and so is one whose account's security stamp changed
    /// since the grant. Each call opens its own short-lived context.
    /// </para>
    /// </summary>
    public sealed class DeviceSessionStore(IServiceScopeFactory scopes, TimeProvider time)
    {
        public static readonly TimeSpan IdleLife = TimeSpan.FromDays(90);
        public const int DeviceNameMax = 60, PlatformMax = 30;

        private T With<T>(Func<AuthDbContext, T> work)
        {
            using var scope = scopes.CreateScope();
            return work(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
        }

        /// <summary>Signs <paramref name="userId"/>'s device in; null when there is no such account.</summary>
        public DeviceGrant? Create(string userId, string? deviceName, string? platform) => With(db =>
        {
            string? stamp = db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.SecurityStamp).FirstOrDefault();
            if (stamp == null) return null;

            var now = time.GetUtcNow();
            string id = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
            string token = id + "." + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
            db.DeviceSessions.Add(new DeviceSessionRow
            {
                Id = id, UserId = userId,
                DeviceName = Clean(deviceName, DeviceNameMax, "Unnamed device"),
                Platform = Clean(platform, PlatformMax, "Unknown"),
                CreatedUtc = now, LastUsedUtc = now,
                RefreshHash = Hash(token), SecurityStamp = stamp,
            });
            db.SaveChanges();
            return new DeviceGrant(id, token);
        });

        /// <summary>Spends <paramref name="refreshToken"/> and gives back its replacement, or says why not.</summary>
        public DeviceRefresh Rotate(string? refreshToken) => With(db =>
        {
            var invalid = new DeviceRefresh(DeviceRefreshOutcome.Invalid, null, null, null);
            if (!TryId(refreshToken, out string id)) return invalid;

            var row = db.DeviceSessions.FirstOrDefault(s => s.Id == id);
            if (row == null) return invalid;

            string presented = Hash(refreshToken!);
            bool isCurrent = SameHash(presented, row.RefreshHash);
            bool isPrevious = row.PreviousRefreshHash != null && SameHash(presented, row.PreviousRefreshHash);
            // A wrong secret changes nothing: anyone may guess, and guessing must not sign a device out.
            if (!isCurrent && !isPrevious) return invalid;

            DeviceRefresh Out(DeviceRefreshOutcome o) => new(o, null, row.Id, row.UserId);
            var now = time.GetUtcNow();

            if (row.RevokedUtc != null) return Out(DeviceRefreshOutcome.Revoked);
            if (isPrevious && !isCurrent)
            {
                row.RevokedUtc = now;
                db.SaveChanges();
                return Out(DeviceRefreshOutcome.TokenReused);
            }
            if (now - row.LastUsedUtc > IdleLife)
            {
                row.RevokedUtc = now;
                db.SaveChanges();
                return Out(DeviceRefreshOutcome.Expired);
            }

            var user = db.Users.AsNoTracking().Where(u => u.Id == row.UserId)
                .Select(u => new { u.SecurityStamp, u.LockoutEnabled, u.LockoutEnd }).FirstOrDefault();
            if (user == null) return invalid;
            if (user.SecurityStamp != row.SecurityStamp)
            {
                row.RevokedUtc = now;
                db.SaveChanges();
                return Out(DeviceRefreshOutcome.SecurityStampChanged);
            }
            if (user.LockoutEnabled && user.LockoutEnd > now) return Out(DeviceRefreshOutcome.LockedOut);

            string next = id + "." + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
            row.PreviousRefreshHash = row.RefreshHash;
            row.RefreshHash = Hash(next);
            row.LastUsedUtc = now;
            db.SaveChanges();
            return new DeviceRefresh(DeviceRefreshOutcome.Refreshed, next, row.Id, row.UserId);
        });

        /// <summary>
        /// Signs one device out. False when <paramref name="userId"/> has no such live device, so one
        /// account cannot sign another's out by id.
        /// </summary>
        public bool Revoke(string userId, string sessionId) => With(db =>
        {
            var row = db.DeviceSessions.FirstOrDefault(s => s.Id == sessionId && s.UserId == userId && s.RevokedUtc == null);
            if (row == null) return false;
            row.RevokedUtc = time.GetUtcNow();
            db.SaveChanges();
            return true;
        });

        /// <summary>
        /// Signs out the device that holds <paramref name="refreshToken"/> (the app signing itself out).
        /// True when the token was this device's current or previous one and it was live; a wrong
        /// secret changes nothing.
        /// </summary>
        public bool RevokeByToken(string? refreshToken) => With(db =>
        {
            if (!TryId(refreshToken, out string id)) return false;
            var row = db.DeviceSessions.FirstOrDefault(s => s.Id == id);
            if (row == null || row.RevokedUtc != null) return false;
            string presented = Hash(refreshToken!);
            if (!SameHash(presented, row.RefreshHash)
                && !(row.PreviousRefreshHash != null && SameHash(presented, row.PreviousRefreshHash)))
                return false;
            row.RevokedUtc = time.GetUtcNow();
            db.SaveChanges();
            return true;
        });

        /// <summary>Signs every device of <paramref name="userId"/> out; how many were live.</summary>
        public int RevokeAll(string userId) => With(db =>
        {
            var live = db.DeviceSessions.Where(s => s.UserId == userId && s.RevokedUtc == null).ToList();
            var now = time.GetUtcNow();
            foreach (var s in live) s.RevokedUtc = now;
            db.SaveChanges();
            return live.Count;
        });

        /// <summary>
        /// The name and whether it is signed out already, for a device of <paramref name="userId"/>;
        /// null when this account has no such device (an unknown id and another account's look the same).
        /// </summary>
        public (string Name, bool SignedOut)? Lookup(string userId, string sessionId) => With(db =>
        {
            var row = db.DeviceSessions.AsNoTracking()
                .Where(s => s.Id == sessionId && s.UserId == userId)
                .Select(s => new { s.DeviceName, s.RevokedUtc }).FirstOrDefault();
            return row == null ? ((string, bool)?)null : (row.DeviceName, row.RevokedUtc != null);
        });

        /// <summary>The devices still signed in, most recently used first.</summary>
        public IReadOnlyList<DeviceSessionInfo> List(string userId) => With(db =>
        {
            var now = time.GetUtcNow();
            return db.DeviceSessions.AsNoTracking().Where(s => s.UserId == userId && s.RevokedUtc == null).ToList()
                .Where(s => now - s.LastUsedUtc <= IdleLife)
                .OrderByDescending(s => s.LastUsedUtc)
                .Select(s => new DeviceSessionInfo(s.Id, s.DeviceName, s.Platform, s.CreatedUtc, s.LastUsedUtc))
                .ToList();
        });

        private static string Hash(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token))).ToLowerInvariant();

        /// <summary>Equal hashes, compared in constant time.</summary>
        private static bool SameHash(string a, string b) =>
            CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));

        /// <summary>The id half of a well-formed token (22 + '.' + 43 base64url characters).</summary>
        private static bool TryId(string? token, out string id)
        {
            id = "";
            if (token is not { Length: 66 } || token[22] != '.') return false;
            foreach (char c in token.AsSpan(0, 22)) if (!IsB64(c)) return false;
            foreach (char c in token.AsSpan(23)) if (!IsB64(c)) return false;
            id = token[..22];
            return true;
        }

        private static bool IsB64(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';

        /// <summary>Control characters out, runs of space folded, cut to <paramref name="max"/>; <paramref name="fallback"/> if nothing is left.</summary>
        private static string Clean(string? value, int max, string fallback)
        {
            var sb = new StringBuilder();
            foreach (char c in value ?? "")
            {
                if (char.IsControl(c)) continue;
                if (char.IsWhiteSpace(c)) { if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' '); continue; }
                sb.Append(c);
            }
            string s = sb.ToString().Trim();
            if (s.Length > max) s = s[..max].TrimEnd();
            return s.Length == 0 ? fallback : s;
        }
    }
}
