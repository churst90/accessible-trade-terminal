using System.Security.Cryptography;
using System.Text;

namespace AccessibleTrader.Sharing.Contracts
{
    /// <summary>
    /// The notice the website sends the relay on its internal path (a user's account was deleted, and
    /// later a device signed out or a share taken down). One definition, used by the sender
    /// (<c>RelayOutboxService</c>) and the receiver (the relay), so the two cannot drift apart.
    ///
    /// <para>
    /// A notice is <c>POST /internal/{kind}</c> with a small JSON body, sent straight from the website to
    /// the relay, never through the public proxy. It carries three headers:
    /// <see cref="NoticeHeader"/> (the outbox row's number, so a resend of the same notice is told apart
    /// from a new one), <see cref="TimestampHeader"/> (unix seconds) and <see cref="SignatureHeader"/>,
    /// the lower-case hex HMAC-SHA256 of <see cref="SignedText"/> under the shared internal secret.
    /// </para>
    ///
    /// <para>
    /// The signature covers the notice number and a version line as well as the timestamp, kind and body,
    /// so none of them can be changed in flight. The receiver refuses a timestamp more than
    /// <see cref="Window"/> from its clock and a signature it has already seen (a replay). A resend of the
    /// same notice number with a new timestamp is not a replay; the receiver answers it as already done.
    /// </para>
    ///
    /// <para>The secret, the signatures and the bodies are never logged by either end.</para>
    /// </summary>
    public static class RelayNotice
    {
        public const string NoticeHeader = "X-Att-Notice";
        public const string TimestampHeader = "X-Att-Timestamp";
        public const string SignatureHeader = "X-Att-Signature";

        /// <summary>The first line of <see cref="SignedText"/>; a change to the format changes this.</summary>
        public const string Version = "att-notice-v1";

        /// <summary>The kind for an account deleted: body <c>{"userId":"...","deleteShares":true}</c>.</summary>
        public const string RevokeUser = "revoke-user";

        /// <summary>A device signed out: body <c>{"userId":"...","deviceId":"..."}</c>. Its sockets close and its tokens are refused.</summary>
        public const string RevokeDevice = "revoke-device";

        /// <summary>A share taken down by the site's admin: body <c>{"shareId":"..."}</c>. It is never live again.</summary>
        public const string Takedown = "takedown";

        /// <summary>Every kind the relay accepts as a POST.</summary>
        public static readonly IReadOnlyList<string> Kinds = [RevokeUser, RevokeDevice, Takedown];

        /// <summary>How far the timestamp may be from the receiver's clock, either way.</summary>
        public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

        /// <summary>
        /// A read of a share (<c>GET /internal/shares/{id}</c>, or the follow socket at
        /// <c>/internal/shares/{id}/follow</c>) is signed the same way with an empty body and the path after
        /// <c>/internal/</c> as its kind, so a signature for one path is no good for another. Each request
        /// needs its own notice number (a counter will do): a signature is good once.
        /// </summary>
        public static string ShareReadKind(string shareId, bool follow) => "shares/" + shareId + (follow ? "/follow" : "");

        /// <summary>The largest body the receiver reads.</summary>
        public const int MaxBodyBytes = 4096;

        /// <summary>Where a notice of this kind is posted, on the relay's own address.</summary>
        public static string PathFor(string kind) => "/internal/" + kind;

        /// <summary>What the signature covers: the version, number, timestamp, kind and body, one to a line.</summary>
        public static string SignedText(string noticeId, string timestamp, string kind, string body) =>
            Version + "\n" + noticeId + "\n" + timestamp + "\n" + kind + "\n" + body;

        public static string Sign(string secret, string noticeId, string timestamp, string kind, string body) =>
            Convert.ToHexString(HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(SignedText(noticeId, timestamp, kind, body)))).ToLowerInvariant();

        /// <summary>
        /// A request that came through a proxy carries one of these. Notices never do, so the receiver
        /// refuses the request whole when it sees any of them. Compared without regard to case.
        /// </summary>
        public static bool IsForwardingHeader(string name) =>
            name.Equals("Forwarded", StringComparison.OrdinalIgnoreCase)
            || name.Equals("X-Real-IP", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Whether a notice's headers and body are right at <paramref name="now"/>. The reason, for the
        /// log, is in <paramref name="failure"/>; it never holds the secret, a signature or the body.
        /// Replay is not decided here: the receiver remembers the signatures it has seen.
        /// </summary>
        public static bool Verify(
            string secret, string? noticeId, string? timestamp, string? signature, string kind, string body,
            DateTimeOffset now, out string failure)
        {
            failure = "";
            if (string.IsNullOrEmpty(secret)) { failure = "no secret"; return false; }
            if (!IsNoticeId(noticeId)) { failure = "notice number"; return false; }
            if (string.IsNullOrEmpty(timestamp) || timestamp.Length > 12
                || !long.TryParse(timestamp, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out long stamp))
            { failure = "timestamp"; return false; }
            long skew = Math.Abs(now.ToUnixTimeSeconds() - stamp);
            if (skew > (long)Window.TotalSeconds) { failure = "stale timestamp"; return false; }
            if (string.IsNullOrEmpty(signature) || signature.Length != 64) { failure = "signature"; return false; }

            byte[] expected = Encoding.ASCII.GetBytes(Sign(secret, noticeId!, timestamp, kind, body));
            if (!CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(signature.ToLowerInvariant())))
            { failure = "signature"; return false; }
            return true;
        }

        /// <summary>The notice number: 1 to 18 digits.</summary>
        public static bool IsNoticeId(string? s) => s is { Length: > 0 and <= 18 } && s.All(char.IsAsciiDigit);
    }
}
