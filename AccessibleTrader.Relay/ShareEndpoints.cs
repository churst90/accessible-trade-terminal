using System.Net.WebSockets;
using System.Text;
using AccessibleTrader.Sharing.Contracts;
using L = AccessibleTrader.Sharing.Contracts.RelayShareLimits;
using P = AccessibleTrader.Sharing.Contracts.RelayShareProtocol;

namespace AccessibleTrader.Relay
{
    /// <summary>
    /// The sockets and the snapshot read of the share rooms.
    /// <list type="bullet">
    /// <item><c>wss /relay/v1/owner</c> (public): the owner publishes. The first frame is
    /// <c>hello</c> with the bearer access token, sent within <see cref="HelloWait"/>; anything else, or a
    /// token that fails, closes the socket (1008) with no reason given.</item>
    /// <item><c>wss /internal/shares/{id}/follow</c> and <c>GET /internal/shares/{id}</c>: the website, signed
    /// (see <see cref="InternalNotices"/>, which only lets a verified request reach these).</item>
    /// </list>
    /// </summary>
    public static class ShareEndpoints
    {
        public static readonly TimeSpan HelloWait = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan CloseWait = TimeSpan.FromSeconds(2);

        public static void Map(WebApplication app)
        {
            app.Map(AccessTokenAuth.OwnerSocketPath, OwnerSocket);
            app.MapGet("/internal/shares/{id}", SnapshotGet);
            app.Map("/internal/shares/{id}/follow", FollowSocket);
        }

        // ── owner ───────────────────────────────────────────────────────────────

        private static async Task OwnerSocket(HttpContext ctx)
        {
            if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
            var rooms = ctx.RequestServices.GetRequiredService<ShareRooms>();
            var log = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("AccessibleTrader.Relay.Owner");
            using var ws = await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { DangerousEnableCompression = true });

            DeviceAccessClaims? Verify(string? token) => AccessTokenAuth.Check(ctx.RequestServices, token, out _);

            // The first message: hello with the token.
            string? first;
            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted))
            {
                wait.CancelAfter(HelloWait);
                first = await ReadText(ws, L.MaxHelloBytes, wait.Token);
            }
            DeviceAccessClaims? claims = null;
            long helloSeq = 0;
            if (first != null)
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(first);
                    var r = doc.RootElement;
                    if (r.ValueKind == System.Text.Json.JsonValueKind.Object
                        && r.TryGetProperty("type", out var t) && t.ValueKind == System.Text.Json.JsonValueKind.String && t.GetString() == P.Hello
                        && r.TryGetProperty("token", out var tok) && tok.ValueKind == System.Text.Json.JsonValueKind.String)
                    {
                        claims = Verify(tok.GetString());
                        if (r.TryGetProperty("seq", out var sq) && sq.ValueKind == System.Text.Json.JsonValueKind.Number) sq.TryGetInt64(out helloSeq);
                    }
                }
                catch (System.Text.Json.JsonException) { }
            }
            if (claims == null)
            {
                log.LogInformation("Owner socket refused: no good hello.");
                await Close(ws, WebSocketCloseStatus.PolicyViolation);
                return;
            }

            var conn = rooms.Attach(claims);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, conn.Stopped);
            conn.Send(rooms.HelloReply(conn, helloSeq));
            var writer = WriteLoop(ws, conn.Outgoing, linked.Token);
            try
            {
                while (!linked.IsCancellationRequested && ws.State == WebSocketState.Open)
                {
                    string? text = await ReadText(ws, ShareRooms.MaxBigFrameBytes, linked.Token);
                    if (text == null) break;
                    rooms.HandleOwnerFrame(conn, text, Verify);
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            finally
            {
                rooms.Detach(conn);
                conn.Close(conn.CloseStatus == 0 ? 1000 : conn.CloseStatus);
                try { await writer.WaitAsync(CloseWait); } catch { }
                await Close(ws, conn.CloseStatus == 1008 ? WebSocketCloseStatus.PolicyViolation : WebSocketCloseStatus.NormalClosure);
            }
        }

        // ── the website ─────────────────────────────────────────────────────────

        private static async Task SnapshotGet(HttpContext ctx, string id)
        {
            if (!InternalNotices.IsVerified(ctx)) { ctx.Response.StatusCode = 401; return; }
            string? body = ctx.RequestServices.GetRequiredService<ShareRooms>().SnapshotBody(id);
            if (body == null) { ctx.Response.StatusCode = 404; return; }
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync(body);
        }

        private static async Task FollowSocket(HttpContext ctx, string id)
        {
            if (!InternalNotices.IsVerified(ctx)) { ctx.Response.StatusCode = 401; return; }
            if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
            var rooms = ctx.RequestServices.GetRequiredService<ShareRooms>();
            var follower = rooms.Follow(id, out int status);
            if (follower == null) { ctx.Response.StatusCode = status; return; }

            using var ws = await ctx.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext { DangerousEnableCompression = true });
            try
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted);
                var writer = WriteLoop(ws, follower.Outgoing, linked.Token);
                // The website sends nothing; reading only notices that it left.
                var reader = Task.Run(async () =>
                {
                    try { while (await ReadText(ws, 1024, linked.Token) != null) { } } catch { }
                    linked.Cancel();
                });
                await writer;
                linked.Cancel();
                await reader;
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            finally
            {
                rooms.Unfollow(id, follower);
                await Close(ws, WebSocketCloseStatus.NormalClosure);
            }
        }

        // ── socket plumbing ─────────────────────────────────────────────────────

        private static async Task WriteLoop(WebSocket ws, System.Threading.Channels.ChannelReader<string> from, CancellationToken ct)
        {
            try
            {
                await foreach (string frame in from.ReadAllAsync(ct))
                {
                    if (ws.State != WebSocketState.Open) break;
                    await ws.SendAsync(Encoding.UTF8.GetBytes(frame), WebSocketMessageType.Text, true, ct);
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
        }

        /// <summary>
        /// One whole text message, or null when the peer closed, sent binary, or sent more than
        /// <paramref name="maxBytes"/> (the socket is then closed with 1009).
        /// </summary>
        private static async Task<string?> ReadText(WebSocket ws, int maxBytes, CancellationToken ct)
        {
            var buffer = new byte[16 * 1024];
            using var ms = new MemoryStream();
            while (true)
            {
                var r = await ws.ReceiveAsync(buffer, ct);
                if (r.MessageType == WebSocketMessageType.Close) return null;
                if (r.MessageType != WebSocketMessageType.Text)
                {
                    await Close(ws, WebSocketCloseStatus.InvalidMessageType);
                    return null;
                }
                if (ms.Length + r.Count > maxBytes)
                {
                    await Close(ws, WebSocketCloseStatus.MessageTooBig);
                    return null;
                }
                ms.Write(buffer, 0, r.Count);
                if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
            }
        }

        private static async Task Close(WebSocket ws, WebSocketCloseStatus status)
        {
            if (ws.State is not (WebSocketState.Open or WebSocketState.CloseReceived)) return;
            try
            {
                using var cts = new CancellationTokenSource(CloseWait);
                await ws.CloseOutputAsync(status, null, cts.Token);
            }
            catch { }
        }
    }
}
