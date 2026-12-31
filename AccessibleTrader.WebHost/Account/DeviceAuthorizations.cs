using System.Buffers.Text;
using System.Security.Cryptography;
using AccessibleTrader.WebHost.Services.Sharing;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// What is waiting for the account owner to press Allow or Deny. <see cref="Host"/> is set for the
    /// browser sign-in (the loopback address the answer goes to) and null for the typed-code one.
    /// </summary>
    public sealed record DeviceApproval(
        string Id, string UserId, string DeviceName, string Platform, DateTimeOffset Created, DateTimeOffset Expires,
        string? Host, int Port, string? State, string? Challenge, string? UserCode)
    {
        public bool IsBrowser => Host != null;
        /// <summary>The page the answer goes to: only ever a loopback address (see <see cref="DeviceAuthorizations.TryLoopback"/>).</summary>
        public string Origin => $"http://{Host}:{Port}";
    }

    /// <summary>An authorization code that was issued after Allow and is waiting to be traded for tokens.</summary>
    public sealed record DeviceCodeGrant(string UserId, string Challenge, string DeviceName, string Platform);

    public enum DevicePollStatus { Unknown, Expired, Pending, SlowDown, Denied, Approved }

    public sealed record DevicePoll(DevicePollStatus Status, string? UserId, string DeviceName, string Platform);

    /// <summary><c>BadShape</c> is a code that cannot be one (a vowel, a digit, the wrong length): refused, not counted.</summary>
    public enum UserCodeResult { Ok, Wrong, Locked, BadShape }

    /// <summary>
    /// The short-lived, in-memory half of desktop sign-in (like <see cref="RemoteAssistHub"/>'s
    /// pending state): requests waiting for Allow, authorization codes (single use, 2 minutes), and
    /// the typed-code flow (RFC 8628). Nothing here is written to disk; a restart ends every sign-in
    /// that was under way, and the app just starts it again.
    ///
    /// <para>
    /// Wrong typed codes: <see cref="MaxWrongCodes"/> a sign-in and the same for an address, then both
    /// are locked for <see cref="LockLife"/>. While locked even the right code is refused, so a lock
    /// cannot be waited out by guessing through it.
    /// </para>
    /// </summary>
    public sealed class DeviceAuthorizations(TimeProvider time)
    {
        public static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(2);
        public static readonly TimeSpan RequestLife = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan DeviceCodeLife = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan LockLife = TimeSpan.FromMinutes(15);
        public const int IntervalSeconds = 5;
        public const int MaxWrongCodes = 5;
        public const int MaxOpen = 2000;
        public const int UserCodeLength = 8;
        /// <summary>Twenty consonants: no vowels, digits or Y, so a code is spelled out one way and never forms a word (about 34 bits for eight).</summary>
        public const string CodeAlphabet = "BCDFGHJKLMNPQRSTVWXZ";

        private sealed class DeviceEntry
        {
            public string UserCode = "", DeviceName = "", Platform = "";
            public DateTimeOffset Expires, LastPoll;
            public int Interval = IntervalSeconds;
            public DevicePollStatus Status = DevicePollStatus.Pending;
            public string? UserId;
        }

        private sealed class Misses { public int Count; public DateTimeOffset Since; public DateTimeOffset LockedUntil; }

        private readonly object _gate = new();
        private readonly Dictionary<string, DeviceApproval> _approvals = new();
        private readonly Dictionary<string, (DeviceCodeGrant Grant, DateTimeOffset Expires)> _codes = new();
        private readonly Dictionary<string, DeviceEntry> _devices = new();   // by device_code
        private readonly Dictionary<string, Misses> _misses = new();
        private readonly Dictionary<string, DateTimeOffset> _answered = new();   // approval id -> when to forget it

        /// <summary>
        /// The host to send the browser back to, or null. Only the two literal loopback addresses
        /// are ever accepted, never a name, never anything else; the port must be 1024 to 65535.
        /// </summary>
        public static string? TryLoopback(string? host, string? port, out int portNumber)
        {
            portNumber = 0;
            if (!int.TryParse(port, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out portNumber)
                || portNumber < 1024 || portNumber > 65535)
                return null;
            return host switch
            {
                null or "" or "127.0.0.1" => "127.0.0.1",
                "[::1]" or "::1" => "[::1]",
                _ => null,
            };
        }

        private static string Random256() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

        // ── Browser sign-in ────────────────────────────────────────────────────────

        /// <summary>Remembers a valid sign-in request for <paramref name="userId"/>; the id goes in the page's address.</summary>
        public string? BeginBrowser(string userId, string deviceName, string platform, string host, int port, string state, string challenge)
        {
            lock (_gate)
            {
                Sweep();
                if (_approvals.Count >= MaxOpen) return null;
                var now = time.GetUtcNow();
                string id = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
                _approvals[id] = new DeviceApproval(id, userId, deviceName, platform, now, now + RequestLife,
                    host, port, state, challenge, null);
                return id;
            }
        }

        /// <summary>The waiting request, only for the account it was made for.</summary>
        public DeviceApproval? Find(string? id, string userId)
        {
            lock (_gate)
            {
                Sweep();
                return id != null && _approvals.TryGetValue(id, out var a) && a.UserId == userId ? a : null;
            }
        }

        /// <summary>True when this request was already answered (so the page can say "already used", not "expired").</summary>
        public bool WasAnswered(string? id)
        {
            lock (_gate) { Sweep(); return id != null && _answered.ContainsKey(id); }
        }

        /// <summary>Takes the request off the list (an answer is given once); null when it is not there for this account.</summary>
        public DeviceApproval? Take(string? id, string userId)
        {
            lock (_gate)
            {
                Sweep();
                if (id == null || !_approvals.TryGetValue(id, out var a) || a.UserId != userId) return null;
                _approvals.Remove(id);
                _answered[id] = a.Expires + TimeSpan.FromHours(1);
                return a;
            }
        }

        /// <summary>The authorization code for an allowed browser request. Valid once, for <see cref="CodeLife"/>.</summary>
        public string IssueCode(DeviceApproval a)
        {
            lock (_gate)
            {
                string code = Random256();
                _codes[code] = (new DeviceCodeGrant(a.UserId, a.Challenge!, a.DeviceName, a.Platform), time.GetUtcNow() + CodeLife);
                return code;
            }
        }

        /// <summary>
        /// Spends an authorization code. It is gone after this call whatever follows (a wrong
        /// verifier does not leave it to be tried again); null when it is unknown, used or expired.
        /// </summary>
        public DeviceCodeGrant? Redeem(string? code)
        {
            lock (_gate)
            {
                Sweep();
                if (code == null || !_codes.Remove(code, out var entry)) return null;
                return entry.Expires > time.GetUtcNow() ? entry.Grant : null;
            }
        }

        // ── Typed code (RFC 8628) ──────────────────────────────────────────────────

        /// <summary>A new typed-code sign-in; null when the server is already holding too many.</summary>
        public (string DeviceCode, string UserCode, DateTimeOffset Expires)? StartDevice(string deviceName, string platform)
        {
            lock (_gate)
            {
                Sweep();
                if (_devices.Count >= MaxOpen) return null;
                var now = time.GetUtcNow();
                string userCode;
                do
                {
                    var c = new char[UserCodeLength];
                    for (int i = 0; i < c.Length; i++) c[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
                    userCode = new string(c);
                } while (_devices.Values.Any(d => d.UserCode == userCode));
                string deviceCode = Random256();
                _devices[deviceCode] = new DeviceEntry
                {
                    UserCode = userCode, DeviceName = deviceName, Platform = platform,
                    Expires = now + DeviceCodeLife, LastPoll = DateTimeOffset.MinValue,
                };
                return (deviceCode, userCode, now + DeviceCodeLife);
            }
        }

        /// <summary><c>BCDF-GHJK</c> for <c>BCDFGHJK</c>.</summary>
        public static string Display(string userCode) => userCode.Length == UserCodeLength ? userCode[..4] + "-" + userCode[4..] : userCode;

        /// <summary>Upper case, no spaces or dashes; null when it cannot be a code.</summary>
        public static string? Normalize(string? typed)
        {
            if (typed == null || typed.Length > 40) return null;
            var sb = new System.Text.StringBuilder();
            foreach (char c in typed)
            {
                if (c is ' ' or '-' or '\t') continue;
                sb.Append(char.ToUpperInvariant(c));
            }
            string s = sb.ToString();
            return s.Length == UserCodeLength && s.All(c => CodeAlphabet.Contains(c)) ? s : null;
        }

        /// <summary>
        /// Looks up a typed code for the signed-in account at <paramref name="address"/>. A wrong one
        /// counts against both; five wrong and both are locked.
        /// </summary>
        public UserCodeResult BindUserCode(string? typed, string userId, string address, out string? approvalId,
            out int triesLeft, out int lockedMinutes)
        {
            approvalId = null; triesLeft = MaxWrongCodes; lockedMinutes = 0;
            lock (_gate)
            {
                Sweep();
                var now = time.GetUtcNow();
                string ku = "user:" + userId, ka = "addr:" + address;
                if (Locked(ku, now) || Locked(ka, now)) { lockedMinutes = MinutesLeft(ku, ka, now); return UserCodeResult.Locked; }

                string? code = Normalize(typed);
                if (code == null)
                {
                    triesLeft = TriesLeft(ku, ka);
                    return UserCodeResult.BadShape;
                }
                var found = _devices.Values.FirstOrDefault(d =>
                    d.Status == DevicePollStatus.Pending && d.Expires > now && d.UserCode == code);
                if (found == null)
                {
                    Miss(ku, now); Miss(ka, now);
                    if (Locked(ku, now) || Locked(ka, now)) { lockedMinutes = MinutesLeft(ku, ka, now); return UserCodeResult.Locked; }
                    triesLeft = TriesLeft(ku, ka);
                    return UserCodeResult.Wrong;
                }

                string id = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
                _approvals[id] = new DeviceApproval(id, userId, found.DeviceName, found.Platform, now, found.Expires,
                    null, 0, null, null, found.UserCode);
                approvalId = id;
                return UserCodeResult.Ok;
            }
        }

        /// <summary>Records the owner's answer to a typed-code sign-in.</summary>
        public void Answer(DeviceApproval a, bool allow)
        {
            lock (_gate)
            {
                var entry = _devices.Values.FirstOrDefault(d => d.UserCode == a.UserCode);
                if (entry == null || entry.Status != DevicePollStatus.Pending) return;
                entry.Status = allow ? DevicePollStatus.Approved : DevicePollStatus.Denied;
                entry.UserId = allow ? a.UserId : null;
            }
        }

        /// <summary>
        /// What the app's poll gets: pending, slow_down (polled before the interval; the interval
        /// grows by 5 s as RFC 8628 says), denied or approved. An approved or denied answer is given
        /// once and the entry goes.
        /// </summary>
        public DevicePoll Poll(string? deviceCode)
        {
            lock (_gate)
            {
                Sweep();
                var now = time.GetUtcNow();
                if (deviceCode == null || !_devices.TryGetValue(deviceCode, out var d))
                    return new DevicePoll(DevicePollStatus.Unknown, null, "", "");
                if (d.Expires <= now)
                {
                    _devices.Remove(deviceCode);
                    return new DevicePoll(DevicePollStatus.Expired, null, "", "");
                }
                if (d.Status != DevicePollStatus.Pending)
                {
                    _devices.Remove(deviceCode);
                    return new DevicePoll(d.Status, d.UserId, d.DeviceName, d.Platform);
                }
                bool tooSoon = now - d.LastPoll < TimeSpan.FromSeconds(d.Interval);
                d.LastPoll = now;
                if (tooSoon) { d.Interval += 5; return new DevicePoll(DevicePollStatus.SlowDown, null, "", ""); }
                return new DevicePoll(DevicePollStatus.Pending, null, "", "");
            }
        }

        // ── Wrong-code lock ────────────────────────────────────────────────────────

        private int TriesLeft(string ku, string ka) =>
            Math.Max(0, MaxWrongCodes - Math.Max(_misses.TryGetValue(ku, out var a) ? a.Count : 0, _misses.TryGetValue(ka, out var b) ? b.Count : 0));

        private int MinutesLeft(string ku, string ka, DateTimeOffset now)
        {
            var until = new[] { ku, ka }.Where(_misses.ContainsKey).Select(k => _misses[k].LockedUntil).DefaultIfEmpty(now).Max();
            return Math.Max(1, (int)Math.Ceiling((until - now).TotalMinutes));
        }

        private bool Locked(string key, DateTimeOffset now) => _misses.TryGetValue(key, out var m) && m.LockedUntil > now;

        private void Miss(string key, DateTimeOffset now)
        {
            if (!_misses.TryGetValue(key, out var m) || now - m.Since > LockLife && m.LockedUntil <= now)
                _misses[key] = m = new Misses { Since = now };
            if (++m.Count >= MaxWrongCodes) m.LockedUntil = now + LockLife;
        }

        /// <summary>Drops what has run out. Called with the lock held.</summary>
        private void Sweep()
        {
            var now = time.GetUtcNow();
            foreach (var k in _approvals.Where(p => p.Value.Expires <= now).Select(p => p.Key).ToList()) _approvals.Remove(k);
            foreach (var k in _answered.Where(p => p.Value <= now).Select(p => p.Key).ToList()) _answered.Remove(k);
            foreach (var k in _codes.Where(p => p.Value.Expires <= now).Select(p => p.Key).ToList()) _codes.Remove(k);
            // An expired typed code is kept for an hour so the app is told "expired", not "unknown".
            foreach (var k in _devices.Where(p => p.Value.Expires + TimeSpan.FromHours(1) <= now).Select(p => p.Key).ToList()) _devices.Remove(k);
            foreach (var k in _misses.Where(p => p.Value.LockedUntil <= now && now - p.Value.Since > LockLife).Select(p => p.Key).ToList()) _misses.Remove(k);
        }
    }

    /// <summary>A small fixed-window counter per key, for the endpoints that have no sign-in to count against.</summary>
    public sealed class DeviceRequestLimiter(TimeProvider time, int limit, TimeSpan window)
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, (DateTimeOffset Start, int Count)> _seen = new();

        /// <summary>True when this call is allowed.</summary>
        public bool TryTake(string key)
        {
            lock (_gate)
            {
                var now = time.GetUtcNow();
                if (_seen.Count > 5000)
                    foreach (var k in _seen.Where(p => now - p.Value.Start > window).Select(p => p.Key).ToList()) _seen.Remove(k);
                if (!_seen.TryGetValue(key, out var e) || now - e.Start > window) e = (now, 0);
                e.Count++;
                _seen[key] = e;
                return e.Count <= limit;
            }
        }
    }
}
