using System.Text;
using System.Text.Json;
using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Relay
{
    /// <summary>
    /// The relay's internal path, <c>/internal/*</c>, which only the website calls, straight to the relay's
    /// own address. In order:
    /// <list type="number">
    /// <item>A request carrying any proxy header (<c>X-Forwarded-*</c>, <c>Forwarded</c>, <c>X-Real-IP</c>) is
    /// refused (403) before anything else, because the public proxy never forwards these paths and a
    /// request that came through it is not the website.</item>
    /// <item>With no usable <c>Relay:InternalSecret</c> the path is off (404, as if it did not exist).</item>
    /// <item>The body is read up to <see cref="RelayNotice.MaxBodyBytes"/>, and the notice's signature,
    /// number and timestamp are checked by <see cref="RelayNotice.Verify"/>. A failure is one bare 401.</item>
    /// <item>A signature already seen is a replay (409). A resend of a recorded notice is answered as
    /// already done (200, <c>duplicate</c>).</item>
    /// </list>
    /// Only then is the kind looked at and the body parsed. Nothing here logs the secret, a signature, a
    /// header value or a body.
    /// </summary>
    public static class InternalNotices
    {
        public static bool Guards(PathString path) => path.StartsWithSegments("/internal", StringComparison.OrdinalIgnoreCase);

        public static async Task Middleware(HttpContext ctx, Func<Task> next)
        {
            if (!Guards(ctx.Request.Path)) { await next(); return; }

            var log = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("AccessibleTrader.Relay.Internal");

            foreach (var h in ctx.Request.Headers.Keys)
            {
                if (RelayNotice.IsForwardingHeader(h))
                {
                    log.LogWarning("Internal request refused: it carries a proxy header.");
                    await Reply(ctx, 403, "forbidden");
                    return;
                }
            }

            var options = ctx.RequestServices.GetRequiredService<RelayOptions>();
            if (!options.InternalEnabled) { await Reply(ctx, 404, "not found"); return; }

            string path = ctx.Request.Path.Value ?? "";
            string kind = path.StartsWith("/internal/", StringComparison.Ordinal) ? path["/internal/".Length..] : "";
            // A read of a share (its snapshot, or the follow socket) is a GET signed with an empty body; a
            // notice is a POST. Nothing else is accepted.
            bool shareRead = HttpMethods.IsGet(ctx.Request.Method) && IsShareRead(kind);
            if (!shareRead && !HttpMethods.IsPost(ctx.Request.Method)) { await Reply(ctx, 401, "unauthorized"); return; }

            string? body = shareRead ? "" : await ReadBody(ctx.Request);
            if (body == null) { await Reply(ctx, 413, "too large"); return; }

            var time = ctx.RequestServices.GetRequiredService<TimeProvider>();
            string? id = ctx.Request.Headers[RelayNotice.NoticeHeader].FirstOrDefault();
            string? stamp = ctx.Request.Headers[RelayNotice.TimestampHeader].FirstOrDefault();
            string? sig = ctx.Request.Headers[RelayNotice.SignatureHeader].FirstOrDefault();
            if (!RelayNotice.Verify(options.InternalSecret, id, stamp, sig, kind, body, time.GetUtcNow(), out string failure))
            {
                log.LogWarning("Internal request refused: {Reason}.", failure);
                await Reply(ctx, 401, "unauthorized");
                return;
            }

            var db = ctx.RequestServices.GetRequiredService<RelayDb>();
            var now = time.GetUtcNow();
            if (shareRead)
            {
                if (!db.RememberSignature(sig!, now))
                {
                    log.LogWarning("Internal request refused: replay.");
                    await Reply(ctx, 409, "replay");
                    return;
                }
                ctx.Items[VerifiedKey] = true;
                await next();
                return;
            }

            // Signed by the website, so the kind and body can be trusted to be what it meant.
            if (!RelayNotice.Kinds.Contains(kind)) { await Reply(ctx, 404, "not found"); return; }

            var rooms = ctx.RequestServices.GetRequiredService<ShareRooms>();
            if (!TryParse(kind, body, out string? userId, out bool deleteShares, out string? deviceId, out string? shareId))
            {
                await Reply(ctx, 400, "bad notice");
                return;
            }

            // What happens after the notice is recorded (sockets and followers are told once it is safe).
            Action? after = null;
            IReadOnlyList<string> deleted = Array.Empty<string>();
            string? shareOwner = null;
            bool wasLive = false;
            if (kind == RelayNotice.Takedown)
            {
                var row = db.FindLive(shareId!);
                shareOwner = row?.OwnerUserId;
                wasLive = row != null;
            }

            var outcome = db.Accept(sig!, id!, kind, body, now, (c, tx) =>
            {
                switch (kind)
                {
                    case RelayNotice.RevokeUser:
                        RelayDb.RecordRevokedUser(c, tx, userId!, id!, deleteShares, now);
                        if (deleteShares) deleted = RelayDb.DeleteSharesOf(c, tx, userId!);
                        break;
                    case RelayNotice.RevokeDevice:
                        RelayDb.RecordRevokedDevice(c, tx, userId!, deviceId!, now);
                        break;
                    case RelayNotice.Takedown:
                        RelayDb.End(c, tx, shareId!, now, takenDown: true);
                        break;
                }
            });
            switch (outcome)
            {
                case RelayDb.NoticeOutcome.Replay:
                    log.LogWarning("Internal request refused: replay.");
                    await Reply(ctx, 409, "replay");
                    break;
                case RelayDb.NoticeOutcome.Duplicate:
                    await Reply(ctx, 200, "duplicate");
                    break;
                default:
                    switch (kind)
                    {
                        case RelayNotice.RevokeUser: after = () => rooms.UserRevoked(userId!, deleted); break;
                        case RelayNotice.RevokeDevice: after = () => rooms.DeviceRevoked(userId!, deviceId!); break;
                        case RelayNotice.Takedown: if (wasLive) after = () => rooms.Ended(shareId!, shareOwner, takenDown: true); break;
                    }
                    after?.Invoke();
                    log.LogInformation("Notice {Kind} recorded.", kind);
                    await Reply(ctx, 200, "recorded");
                    break;
            }
        }

        /// <summary>Set on a request whose signature was checked; the share endpoints refuse one without it.</summary>
        public static readonly object VerifiedKey = new();

        public static bool IsVerified(HttpContext ctx) => ctx.Items[VerifiedKey] is true;

        /// <summary><c>shares/{id}</c> or <c>shares/{id}/follow</c>, with an id of the shape the relay makes.</summary>
        public static bool IsShareRead(string kind)
        {
            if (!kind.StartsWith("shares/", StringComparison.Ordinal)) return false;
            string rest = kind["shares/".Length..];
            if (rest.EndsWith("/follow", StringComparison.Ordinal)) rest = rest[..^"/follow".Length];
            return ShareRooms.IsShareId(rest);
        }

        private static bool ValidId(string? s) =>
            s is { Length: > 0 and <= 64 } && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

        /// <summary>Reads the body of a notice of this kind. False when it is not the shape the kind needs.</summary>
        private static bool TryParse(string kind, string body, out string? userId, out bool deleteShares, out string? deviceId, out string? shareId)
        {
            userId = null; deleteShares = false; deviceId = null; shareId = null;
            try
            {
                using var doc = JsonDocument.Parse(body);
                var r = doc.RootElement;
                if (r.ValueKind != JsonValueKind.Object) return false;
                string? Str(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                switch (kind)
                {
                    case RelayNotice.RevokeUser:
                        userId = Str("userId");
                        if (!r.TryGetProperty("deleteShares", out var d) || d.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return false;
                        deleteShares = d.GetBoolean();
                        return ValidId(userId);
                    case RelayNotice.RevokeDevice:
                        userId = Str("userId"); deviceId = Str("deviceId");
                        return ValidId(userId) && ValidId(deviceId);
                    case RelayNotice.Takedown:
                        shareId = Str("shareId");
                        return ShareRooms.IsShareId(shareId);
                    default:
                        return false;
                }
            }
            catch (JsonException) { return false; }
        }

        private static async Task<string?> ReadBody(HttpRequest req)
        {
            if (req.ContentLength > RelayNotice.MaxBodyBytes) return null;
            var buf = new byte[RelayNotice.MaxBodyBytes + 1];
            int n = 0;
            while (n < buf.Length)
            {
                int got = await req.Body.ReadAsync(buf.AsMemory(n));
                if (got == 0) break;
                n += got;
            }
            return n > RelayNotice.MaxBodyBytes ? null : Encoding.UTF8.GetString(buf, 0, n);
        }

        private static async Task Reply(HttpContext ctx, int status, string word)
        {
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json";
            string key = status == 200 ? "status" : "error";
            await ctx.Response.WriteAsync("{\"" + key + "\":\"" + word + "\"}");
        }
    }
}
