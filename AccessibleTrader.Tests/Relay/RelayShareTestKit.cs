using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AccessibleTrader.Relay;
using AccessibleTrader.Sharing.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AccessibleTrader.Tests.Relay;

/// <summary>One end of a relay socket in a test: JSON frames out, JSON frames in, with a timeout on every wait.</summary>
internal sealed class WsPeer : IDisposable
{
    public readonly WebSocket Socket;
    public WsPeer(WebSocket socket) { Socket = socket; }

    public async Task Send(JsonObject frame) => await SendRaw(frame.ToJsonString());

    public async Task SendRaw(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        await Socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
    }

    /// <summary>The next frame, or null when the socket closed (or nothing came in <paramref name="ms"/>).</summary>
    public async Task<JsonObject?> Recv(int ms = 5000)
    {
        using var cts = new CancellationTokenSource(ms);
        var buf = new byte[64 * 1024];
        using var all = new MemoryStream();
        try
        {
            while (true)
            {
                var r = await Socket.ReceiveAsync(buf, cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) return null;
                all.Write(buf, 0, r.Count);
                if (r.EndOfMessage) break;
            }
        }
        catch (OperationCanceledException) { return null; }
        catch (WebSocketException) { return null; }
        return JsonNode.Parse(all.ToArray())!.AsObject();
    }

    public async Task<JsonObject> Expect(string type, int ms = 5000)
    {
        var f = await Recv(ms);
        Assert.NotNull(f);
        Assert.Equal(type, f!["type"]!.GetValue<string>());
        return f;
    }

    /// <summary>Reads until the peer closes; the close status (null if it never did).</summary>
    public async Task<WebSocketCloseStatus?> Closed(int ms = 5000)
    {
        using var cts = new CancellationTokenSource(ms);
        var buf = new byte[64 * 1024];
        try
        {
            while (Socket.State is WebSocketState.Open or WebSocketState.CloseSent)
            {
                var r = await Socket.ReceiveAsync(buf, cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) break;
            }
        }
        catch (OperationCanceledException) { return null; }
        catch (WebSocketException) { return Socket.CloseStatus ?? WebSocketCloseStatus.InternalServerError; }
        return Socket.CloseStatus;
    }

    public void Dispose() { try { Socket.Abort(); } catch { } Socket.Dispose(); }
}

/// <summary>The owner's socket, past hello.</summary>
internal sealed class OwnerPeer : IDisposable
{
    public readonly WsPeer Ws;
    public readonly JsonObject Hello;
    private long _seq;
    public OwnerPeer(WsPeer ws, JsonObject hello) { Ws = ws; Hello = hello; }

    public static string Snapshot(int bars = 3, string mark = "SNAP-MARK-XYZ") =>
        "{\"format\":\"accessibletrader.share\",\"version\":1,\"bars\":{\"time\":[" + string.Join(",", Enumerable.Range(1, bars)) + "]},\"mark\":\"" + mark + "\"}";

    public async Task<JsonObject> Call(JsonObject frame)
    {
        frame["seq"] = ++_seq;
        await Ws.Send(frame);
        var reply = await Ws.Recv();
        Assert.NotNull(reply);
        return reply!;
    }

    public async Task<JsonObject> StartRaw(string? snapshot = null, string? recipe = null) =>
        await Call(new JsonObject
        {
            ["type"] = "start",
            ["recipe"] = JsonNode.Parse(recipe ?? "{\"mark\":\"RECIPE-MARK-XYZ\"}"),
            ["snapshot"] = JsonNode.Parse(snapshot ?? Snapshot()),
        });

    public async Task<string> Start(string? snapshot = null)
    {
        var r = await StartRaw(snapshot);
        Assert.Equal("started", r["type"]!.GetValue<string>());
        return r["id"]!.GetValue<string>();
    }

    public async Task<JsonObject> PublishSnapshot(string id, string? snapshot = null, string? line = null)
    {
        var f = new JsonObject { ["type"] = "snapshot", ["id"] = id, ["snapshot"] = JsonNode.Parse(snapshot ?? Snapshot()) };
        if (line != null) f["line"] = line;
        return await Call(f);
    }

    public async Task<JsonObject> PublishUpdate(string id, string payload = "{\"kind\":\"bars.upsert\"}", string? line = null)
    {
        var f = new JsonObject { ["type"] = "update", ["id"] = id, ["payload"] = JsonNode.Parse(payload) };
        if (line != null) f["line"] = line;
        return await Call(f);
    }

    public async Task<JsonObject> Stop(string id) => await Call(new JsonObject { ["type"] = "stop", ["id"] = id });
    public async Task<JsonObject> NewLink(string id) => await Call(new JsonObject { ["type"] = "new-link", ["id"] = id });

    public static string Code(JsonObject reply) => reply["type"]!.GetValue<string>() == "error" ? reply["code"]!.GetValue<string>() : "";

    public void Dispose() => Ws.Dispose();
}

internal static class RelayShareKit
{
    private static long _counter = 1000;
    public static string NextNotice() => Interlocked.Increment(ref _counter).ToString();

    /// <summary>Opens the owner socket and sends hello with <paramref name="token"/>; null when the relay refused.</summary>
    public static async Task<OwnerPeer?> Owner(this RelayTestHost h, string? token = null, WebApplicationFactory<RelayEntryPoint>? factory = null)
    {
        var client = (factory ?? h.Factory).Server.CreateWebSocketClient();
        var ws = new WsPeer(await client.ConnectAsync(new Uri("ws://localhost/relay/v1/owner"), CancellationToken.None));
        await ws.Send(new JsonObject { ["type"] = "hello", ["seq"] = 1, ["token"] = token ?? h.Token() });
        var reply = await ws.Recv();
        if (reply == null || reply["type"]?.GetValue<string>() != "hello") { ws.Dispose(); return null; }
        return new OwnerPeer(ws, reply);
    }

    /// <summary>The signed headers for a share read, as the website would send them.</summary>
    public static Dictionary<string, string> ReadHeaders(this RelayTestHost h, string id, bool follow, string? secret = null,
        long stampOffset = 0, string? kindOverride = null)
    {
        string kind = kindOverride ?? RelayNotice.ShareReadKind(id, follow);
        string number = NextNotice();
        string stamp = (h.Time.Now.ToUnixTimeSeconds() + stampOffset).ToString();
        return new Dictionary<string, string>
        {
            [RelayNotice.NoticeHeader] = number,
            [RelayNotice.TimestampHeader] = stamp,
            [RelayNotice.SignatureHeader] = RelayNotice.Sign(secret ?? RelayTestHost.Secret, number, stamp, kind, ""),
        };
    }

    public static HttpRequestMessage SnapshotRequest(this RelayTestHost h, string id, Dictionary<string, string>? headers = null)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, "/internal/shares/" + id);
        foreach (var (k, v) in headers ?? h.ReadHeaders(id, false)) req.Headers.TryAddWithoutValidation(k, v);
        return req;
    }

    public static async Task<JsonObject?> Snapshot(this RelayTestHost h, HttpClient client, string id)
    {
        var resp = await client.SendAsync(h.SnapshotRequest(id));
        if (resp.StatusCode != HttpStatusCode.OK) return null;
        return JsonNode.Parse(await resp.Content.ReadAsStringAsync())!.AsObject();
    }

    public static async Task<HttpStatusCode> SnapshotStatus(this RelayTestHost h, HttpClient client, string id) =>
        (await client.SendAsync(h.SnapshotRequest(id))).StatusCode;

    /// <summary>Follows a share as the website would. Throws the handshake refusal as <see cref="FollowRefused"/>.</summary>
    public static async Task<WsPeer> Follow(this RelayTestHost h, string id, Dictionary<string, string>? headers = null,
        WebApplicationFactory<RelayEntryPoint>? factory = null, Action<Microsoft.AspNetCore.Http.HttpRequest>? more = null)
    {
        var client = (factory ?? h.Factory).Server.CreateWebSocketClient();
        var hs = headers ?? h.ReadHeaders(id, true);
        client.ConfigureRequest = r =>
        {
            foreach (var (k, v) in hs) r.Headers[k] = v;
            more?.Invoke(r);
        };
        try { return new WsPeer(await client.ConnectAsync(new Uri("ws://localhost/internal/shares/" + id + "/follow"), CancellationToken.None)); }
        catch (InvalidOperationException ex) { throw new FollowRefused(ex.Message); }
    }

    public static async Task<HttpStatusCode> FollowStatus(this RelayTestHost h, string id, Dictionary<string, string>? headers = null,
        Action<Microsoft.AspNetCore.Http.HttpRequest>? more = null)
    {
        try { using var w = await h.Follow(id, headers, null, more); return HttpStatusCode.SwitchingProtocols; }
        catch (FollowRefused f) { return f.Status; }
    }

    public static HttpRequestMessage SignedNotice(this RelayTestHost h, string kind, object body) =>
        h.Notice(JsonSerializer.Serialize(body), kind, RelayShareKit.NextNotice());

    public static async Task<HttpStatusCode> Post(this RelayTestHost h, HttpClient client, string kind, object body) =>
        (await client.SendAsync(h.SignedNotice(kind, body))).StatusCode;

    /// <summary>A token for <paramref name="sub"/> on <paramref name="device"/>, with the eligibility asked for.</summary>
    public static string TokenFor(this RelayTestHost h, string sub, string device = "dev22charsABCDEFGHIJKL", string? name = "Cody", bool ev = true) =>
        DeviceAccessToken.Issue(h.Key, RelayTestHost.Kid, sub, device, name, ev, [DeviceAccessToken.ShareScope], h.Time.Now);

    /// <summary>Exactly <paramref name="target"/> bytes of an update frame for <paramref name="id"/>.</summary>
    public static string UpdateFrameOfSize(string id, int target)
    {
        string Frame(int pad) => "{\"type\":\"update\",\"seq\":1,\"id\":\"" + id + "\",\"payload\":{\"pad\":\"" + new string('a', pad) + "\"}}";
        int pad0 = target - Encoding.UTF8.GetByteCount(Frame(0));
        return Frame(pad0);
    }
}

internal sealed class FollowRefused : Exception
{
    public HttpStatusCode Status { get; }
    public FollowRefused(string message) : base(message)
    {
        // "Incomplete handshake, status code: 401"
        var digits = new string(message.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());
        Status = int.TryParse(digits, out int n) ? (HttpStatusCode)n : 0;
    }
}
