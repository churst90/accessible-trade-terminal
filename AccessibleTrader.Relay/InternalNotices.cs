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
            if (!HttpMethods.IsPost(ctx.Request.Method)) { await Reply(ctx, 401, "unauthorized"); return; }

            string? body = await ReadBody(ctx.Request);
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

            // Signed by the website, so the kind and body can be trusted to be what it meant.
            if (!RelayNotice.Kinds.Contains(kind)) { await Reply(ctx, 404, "not found"); return; }

            string? userId = null; bool deleteShares = false;
            try
            {
                using var doc = JsonDocument.Parse(body);
                var r = doc.RootElement;
                if (r.ValueKind == JsonValueKind.Object
                    && r.TryGetProperty("userId", out var u) && u.ValueKind == JsonValueKind.String
                    && r.TryGetProperty("deleteShares", out var d) && d.ValueKind is JsonValueKind.True or JsonValueKind.False)
                { userId = u.GetString(); deleteShares = d.GetBoolean(); }
            }
            catch (JsonException) { }
            if (userId is not { Length: > 0 and <= 64 } || !userId.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            {
                await Reply(ctx, 400, "bad notice");
                return;
            }

            var db = ctx.RequestServices.GetRequiredService<RelayDb>();
            var now = time.GetUtcNow();
            var outcome = db.Accept(sig!, id!, kind, body, now,
                (c, tx) => RelayDb.RecordRevokedUser(c, tx, userId, id!, deleteShares, now));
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
                    log.LogInformation("Notice {Kind} recorded.", kind);
                    await Reply(ctx, 200, "recorded");
                    break;
            }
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
