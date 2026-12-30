using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>What the central account system vouched for in a sign-in token.</summary>
    public sealed record SsoClaims(
        string Subject, string Username, string? Nick, string? Email, bool EmailVerified);

    /// <summary>
    /// Checks the token the central account system hands the browser:
    /// <c>&lt;payloadB64url&gt;.&lt;sigB64url&gt;</c>, where the signature is HMAC-SHA256 over the
    /// ASCII bytes of the payload part, keyed by the shared secret. The payload is JSON
    /// (<c>v, iss, aud, sub, usr, nick, email, ev, iat, exp, jti</c>).
    ///
    /// <para>
    /// The token is the only protection on the callback (a cross-site form post cannot carry an
    /// antiforgery token), so every check is strict: signature in constant time, version,
    /// audience, issuer, a window of 120 seconds at most with a little clock slack, a numeric
    /// subject, and a <c>jti</c> that has not been seen. A replay cache is enough because there is
    /// one instance; it remembers each id until its token would have expired anyway.
    /// </para>
    ///
    /// <para>The reason a token failed is for the log. It never contains the token itself.</para>
    /// </summary>
    public sealed class SsoTokenValidator
    {
        public const int MaxTokenLength = 4096;
        public static readonly TimeSpan ExpirySlack = TimeSpan.FromSeconds(5);
        public static readonly TimeSpan IssuedAtSlack = TimeSpan.FromSeconds(30);
        public const long MaxLifetimeSeconds = 120;

        private readonly byte[] _key;
        private readonly string _issuer;
        private readonly string _audience;
        private readonly TimeProvider _time;
        private readonly ConcurrentDictionary<string, long> _seen = new(StringComparer.Ordinal);

        public SsoTokenValidator(SsoOptions options, TimeProvider time)
        {
            _key = options.Key ?? throw new InvalidOperationException("SSO is not configured.");
            _issuer = options.Issuer;
            _audience = options.Audience;
            _time = time;
        }

        /// <summary>The claims when the token is good (and marks it used); null with a reason otherwise.</summary>
        public SsoClaims? Validate(string? token, out string failure) =>
            Check(token, _audience, signIn: true, out failure);

        /// <summary>The audience of the token the central site sends when an account is deleted there.</summary>
        public const string AccountDeletedAudience = "terminal-account-deleted";

        /// <summary>
        /// The claims of a "central account deleted" token: same format, secret, issuer, lifetime and
        /// replay rules, but only the audience <see cref="AccountDeletedAudience"/>, and no username
        /// or email is needed (only <c>sub</c> is used).
        /// </summary>
        public SsoClaims? ValidateAccountDeleted(string? token, out string failure) =>
            Check(token, AccountDeletedAudience, signIn: false, out failure);

        private SsoClaims? Check(string? token, string audience, bool signIn, out string failure)
        {
            failure = "";
            if (string.IsNullOrEmpty(token) || token.Length > MaxTokenLength) { failure = "malformed"; return null; }

            int dot = token.IndexOf('.');
            if (dot <= 0 || dot != token.LastIndexOf('.') || dot == token.Length - 1)
            { failure = "malformed"; return null; }

            string payloadPart = token[..dot];
            string sigPart = token[(dot + 1)..];

            byte[] sig, payload;
            try
            {
                sig = Base64Url.DecodeFromChars(sigPart);
                payload = Base64Url.DecodeFromChars(payloadPart);
            }
            catch (FormatException) { failure = "malformed"; return null; }

            byte[] expected = HMACSHA256.HashData(_key, Encoding.ASCII.GetBytes(payloadPart));
            if (!CryptographicOperations.FixedTimeEquals(sig, expected)) { failure = "bad signature"; return null; }

            JsonDocument doc;
            try { doc = JsonDocument.Parse(payload); }
            catch (JsonException) { failure = "malformed"; return null; }

            using (doc)
            {
                var r = doc.RootElement;
                if (r.ValueKind != JsonValueKind.Object) { failure = "malformed"; return null; }

                if (!TryInt(r, "v", out long v) || v != 1) { failure = "version"; return null; }
                // A token minted for any other purpose is never a sign-in, whatever its audience says.
                if (signIn && r.TryGetProperty("purpose", out _)) { failure = "purpose"; return null; }
                if (Str(r, "aud") != audience) { failure = "audience"; return null; }
                if (Str(r, "iss") != _issuer) { failure = "issuer"; return null; }
                if (!TryInt(r, "iat", out long iat) || !TryInt(r, "exp", out long exp)) { failure = "malformed"; return null; }

                long now = _time.GetUtcNow().ToUnixTimeSeconds();
                if (exp < now - (long)ExpirySlack.TotalSeconds) { failure = "expired"; return null; }
                if (iat > now + (long)IssuedAtSlack.TotalSeconds) { failure = "issued in the future"; return null; }
                if (exp < iat || exp - iat > MaxLifetimeSeconds) { failure = "lifetime"; return null; }

                string? sub = Str(r, "sub");
                if (sub is not { Length: > 0 and <= 18 } || !sub.All(char.IsAsciiDigit)) { failure = "subject"; return null; }
                string? usr = Str(r, "usr");
                if (signIn && string.IsNullOrWhiteSpace(usr)) { failure = "malformed"; return null; }
                string? jti = Str(r, "jti");
                if (jti is not { Length: 32 } || !jti.All(c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f'))
                { failure = "malformed"; return null; }

                bool ev = r.TryGetProperty("ev", out var evEl) && evEl.ValueKind == JsonValueKind.True;

                // Last, so a token that fails for any other reason is not spent. TryAdd is atomic:
                // of two simultaneous posts of one token exactly one wins.
                Sweep(now);
                if (!_seen.TryAdd(jti, exp)) { failure = "replayed"; return null; }

                return new SsoClaims(sub, usr ?? "", Str(r, "nick"), Str(r, "email"), ev);
            }
        }

        private void Sweep(long now)
        {
            foreach (var kv in _seen)
                if (kv.Value < now - ExpirySlack.TotalSeconds)
                    _seen.TryRemove(kv.Key, out _);
        }

        private static string? Str(JsonElement o, string name)
            => o.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

        private static bool TryInt(JsonElement o, string name, out long value)
        {
            value = 0;
            return o.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out value);
        }
    }

    /// <summary>
    /// Where single sign-on may send a browser. Two open-redirect doors, both closed here:
    /// the <c>return_to</c> that follows a sign-in, and the <c>next</c> that follows a sign-out.
    /// </summary>
    public static class SsoReturnPolicy
    {
        /// <summary>
        /// <paramref name="returnTo"/> when it is a plain path inside the terminal (under the path
        /// base, no <c>//</c>, no backslash, no control characters); the terminal's root otherwise.
        /// </summary>
        public static string LocalReturn(string? returnTo, PathString pathBase)
        {
            string prefix = (pathBase.Value ?? "") + "/";
            if (string.IsNullOrEmpty(returnTo)
                || !returnTo.StartsWith(prefix, StringComparison.Ordinal)
                || returnTo.Contains("//", StringComparison.Ordinal)
                || returnTo.Contains('\\')
                || returnTo.Any(char.IsControl))
                return prefix;
            return returnTo;
        }

        /// <summary>
        /// <paramref name="next"/> when it is an https address on codyhurst.com itself (no
        /// credentials, no odd port); <paramref name="fallback"/> otherwise.
        /// </summary>
        public static string LogoutNext(string? next, string fallback)
        {
            if (!string.IsNullOrEmpty(next)
                && next.Length <= 2048
                && !next.Any(char.IsControl)
                && Uri.TryCreate(next, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && uri.IsDefaultPort
                && uri.UserInfo.Length == 0
                && string.Equals(uri.Host, "codyhurst.com", StringComparison.OrdinalIgnoreCase))
                return uri.AbsoluteUri;
            return fallback;
        }
    }
}
