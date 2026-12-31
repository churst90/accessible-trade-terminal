using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AccessibleTrader.Sharing.Contracts
{
    /// <summary>What a verified device access token vouches for.</summary>
    /// <param name="KeyId">Which signing key made it.</param>
    /// <param name="Subject">The account (<c>AppUser.Id</c>).</param>
    /// <param name="DeviceId">The signed-in device the token was issued to.</param>
    /// <param name="Name">The account's display name; null when it has none.</param>
    /// <param name="EmailConfirmed">Whether the account's email address is confirmed.</param>
    /// <param name="Scope">What the token may be used for (<c>share</c> today).</param>
    /// <param name="IssuedAt">Unix seconds.</param>
    /// <param name="ExpiresAt">Unix seconds.</param>
    /// <param name="TokenId">Unique per token.</param>
    public sealed record DeviceAccessClaims(
        string KeyId, string Subject, string DeviceId, string? Name, bool EmailConfirmed,
        IReadOnlyList<string> Scope, long IssuedAt, long ExpiresAt, string TokenId);

    /// <summary>
    /// The short-lived token a signed-in desktop app presents to the relay:
    /// <c>&lt;payloadB64url&gt;.&lt;sigB64url&gt;</c>, the same shape as the single sign-on token, but
    /// signed with <b>ES256</b> (ECDSA on P-256 with SHA-256, the signature as the 64-byte
    /// <c>r||s</c> form) over the ASCII bytes of the payload part. The website holds the private key
    /// and signs; the relay holds only public keys, so it can check a token but never make one.
    /// The payload is JSON: <c>v, kid, iss, aud, sub, dev, name, ev, scope, iat, exp, jti</c>.
    ///
    /// <para>
    /// The payload names its own key (<c>kid</c>) and the verifier takes a set of public keys by
    /// that id, so a key can be retired by adding its successor first. A <c>kid</c> that is not in
    /// the set is refused before any signature is tried. Everything else is strict: signature in
    /// the right form, version 1, audience, issuer, a lifetime of at most
    /// <see cref="MaxLifetimeSeconds"/>, a well-formed subject, device, token id and scope.
    /// </para>
    ///
    /// <para>
    /// Clock skew: a token is accepted up to <see cref="ClockSkew"/> (30 s) after its <c>exp</c>
    /// and up to 30 s before its <c>iat</c>, so two machines a few seconds apart still agree.
    /// </para>
    ///
    /// <para>
    /// Not checked here, on purpose: replay. An access token is meant to be shown many times in its
    /// 10 minutes; theft is limited by that short life and by revoking the device's refresh token.
    /// The reason a token failed is for the log. It never contains the token itself.
    /// </para>
    /// </summary>
    public static class DeviceAccessToken
    {
        public const string Issuer = "att-terminal";
        public const string Audience = "att-relay";
        public const int MaxTokenLength = 4096;
        /// <summary>The longest life a verifier accepts, whatever the issuer meant.</summary>
        public const long MaxLifetimeSeconds = 15 * 60;
        /// <summary>The life <see cref="Issue"/> gives a token.</summary>
        public static readonly TimeSpan DefaultLifetime = TimeSpan.FromMinutes(10);
        public static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

        /// <summary>The scope that lets the app publish shares.</summary>
        public const string ShareScope = "share";

        /// <summary>
        /// A signed token for <paramref name="subject"/>'s device, valid for <paramref name="lifetime"/>
        /// (<see cref="DefaultLifetime"/> when null; never more than <see cref="MaxLifetimeSeconds"/>).
        /// <paramref name="key"/> must be a P-256 key with its private half.
        /// </summary>
        public static string Issue(
            ECDsa key, string keyId, string subject, string deviceId, string? name, bool emailConfirmed,
            IReadOnlyList<string> scope, DateTimeOffset now, TimeSpan? lifetime = null)
        {
            var life = lifetime ?? DefaultLifetime;
            if (life <= TimeSpan.Zero || life.TotalSeconds > MaxLifetimeSeconds)
                throw new ArgumentOutOfRangeException(nameof(lifetime), "An access token lives at most 15 minutes.");
            long iat = now.ToUnixTimeSeconds();

            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms))
            {
                w.WriteStartObject();
                w.WriteNumber("v", 1);
                w.WriteString("kid", keyId);
                w.WriteString("iss", Issuer);
                w.WriteString("aud", Audience);
                w.WriteString("sub", subject);
                w.WriteString("dev", deviceId);
                if (name == null) w.WriteNull("name"); else w.WriteString("name", name);
                w.WriteBoolean("ev", emailConfirmed);
                w.WriteStartArray("scope");
                foreach (var s in scope) w.WriteStringValue(s);
                w.WriteEndArray();
                w.WriteNumber("iat", iat);
                w.WriteNumber("exp", iat + (long)life.TotalSeconds);
                w.WriteString("jti", Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant());
                w.WriteEndObject();
            }
            return Sign(key, ms.ToArray());
        }

        /// <summary>Signs a payload as it is (no checks): the format's one place that makes a signature.</summary>
        internal static string Sign(ECDsa key, byte[] payloadJson)
        {
            string payloadPart = Base64Url.EncodeToString(payloadJson);
            byte[] sig = key.SignData(Encoding.ASCII.GetBytes(payloadPart), HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
            return payloadPart + "." + Base64Url.EncodeToString(sig);
        }

        /// <summary>
        /// The claims when <paramref name="token"/> is good at <paramref name="now"/>; null with a
        /// reason in <paramref name="failure"/> otherwise. <paramref name="publicKeys"/> maps each
        /// <c>kid</c> the verifier trusts to its public key.
        /// </summary>
        public static DeviceAccessClaims? Verify(
            string? token, IReadOnlyDictionary<string, ECDsa> publicKeys, DateTimeOffset now, out string failure)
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

            JsonDocument doc;
            try { doc = JsonDocument.Parse(payload); }
            catch (JsonException) { failure = "malformed"; return null; }

            using (doc)
            {
                var r = doc.RootElement;
                if (r.ValueKind != JsonValueKind.Object) { failure = "malformed"; return null; }

                // The payload is not trusted yet; all it may do before the signature is checked is
                // say which key to check it with.
                string? kid = Str(r, "kid");
                if (!IsId(kid) || !publicKeys.TryGetValue(kid!, out var key)) { failure = "unknown key"; return null; }

                // ES256 in the r||s form is exactly 64 bytes; a DER-wrapped signature is another format.
                bool signed = sig.Length == 64 && key.VerifyData(Encoding.ASCII.GetBytes(payloadPart), sig,
                    HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
                if (!signed) { failure = "bad signature"; return null; }

                if (!TryInt(r, "v", out long v) || v != 1) { failure = "version"; return null; }
                if (Str(r, "aud") != Audience) { failure = "audience"; return null; }
                if (Str(r, "iss") != Issuer) { failure = "issuer"; return null; }
                if (!TryInt(r, "iat", out long iat) || !TryInt(r, "exp", out long exp)) { failure = "malformed"; return null; }

                long nowSec = now.ToUnixTimeSeconds();
                if (exp < nowSec - (long)ClockSkew.TotalSeconds) { failure = "expired"; return null; }
                if (iat > nowSec + (long)ClockSkew.TotalSeconds) { failure = "issued in the future"; return null; }
                if (exp <= iat || exp - iat > MaxLifetimeSeconds) { failure = "lifetime"; return null; }

                string? sub = Str(r, "sub");
                if (!IsId(sub)) { failure = "subject"; return null; }
                string? dev = Str(r, "dev");
                if (!IsId(dev)) { failure = "device"; return null; }
                string? jti = Str(r, "jti");
                if (!IsId(jti)) { failure = "malformed"; return null; }

                string? name = null;
                if (!r.TryGetProperty("name", out var nameEl)) { failure = "malformed"; return null; }
                if (nameEl.ValueKind == JsonValueKind.String)
                {
                    name = nameEl.GetString();
                    if (string.IsNullOrWhiteSpace(name) || name.Length > 30) { failure = "malformed"; return null; }
                }
                else if (nameEl.ValueKind != JsonValueKind.Null) { failure = "malformed"; return null; }

                if (!r.TryGetProperty("ev", out var evEl) || evEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                { failure = "malformed"; return null; }

                if (!r.TryGetProperty("scope", out var scopeEl) || scopeEl.ValueKind != JsonValueKind.Array
                    || scopeEl.GetArrayLength() is 0 or > 8)
                { failure = "malformed"; return null; }
                var scope = new List<string>();
                foreach (var s in scopeEl.EnumerateArray())
                {
                    string? one = s.ValueKind == JsonValueKind.String ? s.GetString() : null;
                    if (one is not { Length: > 0 and <= 16 } || !one.All(char.IsAsciiLetterLower)) { failure = "malformed"; return null; }
                    scope.Add(one);
                }

                return new DeviceAccessClaims(kid!, sub!, dev!, name, evEl.ValueKind == JsonValueKind.True,
                    scope, iat, exp, jti!);
            }
        }

        /// <summary>A key id, subject, device or token id: 1 to 64 of letters, digits, '-' and '_'.</summary>
        private static bool IsId(string? s) =>
            s is { Length: > 0 and <= 64 } && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

        private static string? Str(JsonElement o, string name)
            => o.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

        private static bool TryInt(JsonElement o, string name, out long value)
        {
            value = 0;
            return o.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out value);
        }
    }
}
