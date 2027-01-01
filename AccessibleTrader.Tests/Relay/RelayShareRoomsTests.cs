using System.Net;
using System.Net.WebSockets;
using System.Text.Json.Nodes;
using AccessibleTrader.Relay;
using AccessibleTrader.Sharing.Contracts;
using AccessibleTrader.WebHost.Services.Sharing;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.Relay;

/// <summary>
/// The relay's share rooms (slice S8), started in-process: who may publish, the limits (the same numbers
/// as the website's <see cref="SharedChartHub"/>), that an id which ended is never live again, what
/// revoking an account does, what the website's internal reads need, and that nothing secret is logged.
/// Each refusal is paired with the request that works, so it is the one change that is refused.
/// </summary>
public sealed class RelayShareRoomsTests : IDisposable
{
    private readonly RelayTestHost _h = new();
    private readonly HttpClient _client;
    private readonly List<IDisposable> _open = new();

    public RelayShareRoomsTests() => _client = _h.Client();

    public void Dispose()
    {
        foreach (var d in _open) d.Dispose();
        _client.Dispose();
        _h.Dispose();
    }

    private async Task<OwnerPeer> Owner(string user = "user-1", string device = "dev22charsABCDEFGHIJKL", string? name = "Cody", bool ev = true)
    {
        var o = await _h.Owner(_h.TokenFor(user, device, name, ev));
        Assert.NotNull(o);
        _open.Add(o!);
        return o!;
    }

    private async Task<WsPeer> Follow(string id)
    {
        var w = await _h.Follow(id);
        _open.Add(w);
        return w;
    }

    // ── the owner socket and its first message ──────────────────────────────────

    [Fact]
    public async Task A_good_hello_says_who_the_owner_is_what_they_share_and_the_limits()
    {
        using var o = await _h.Owner();
        Assert.NotNull(o);
        Assert.True(o!.Hello["ok"]!.GetValue<bool>());
        Assert.Equal("Cody", o.Hello["name"]!.GetValue<string>());
        Assert.True(o.Hello["eligible"]!.GetValue<bool>());
        Assert.Empty(o.Hello["shares"]!.AsArray());
        Assert.Equal(RelayShareLimits.MaxSnapshotBars, o.Hello["limits"]!["maxSnapshotBars"]!.GetValue<int>());
    }

    [Fact]
    public async Task A_socket_whose_first_message_is_not_a_good_hello_is_closed_with_no_reason()
    {
        async Task<WebSocketCloseStatus?> Try(string first)
        {
            var client = _h.Factory.Server.CreateWebSocketClient();
            using var ws = new WsPeer(await client.ConnectAsync(new Uri("ws://localhost/relay/v1/owner"), CancellationToken.None));
            await ws.SendRaw(first);
            Assert.Null(await ws.Recv());
            Assert.True(string.IsNullOrEmpty(ws.Socket.CloseStatusDescription));
            return ws.Socket.CloseStatus;
        }
        string good = _h.Token();
        var expired = _h.Payload(); expired["exp"] = _h.Time.Now.ToUnixTimeSeconds() - 100; expired["iat"] = expired["exp"]!.GetValue<long>() - 600;
        var noScope = _h.Payload(); noScope["scope"] = new JsonArray();

        Assert.Equal(WebSocketCloseStatus.PolicyViolation, await Try("{\"type\":\"hello\",\"seq\":1,\"token\":\"not.a.token\"}"));
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, await Try("{\"type\":\"hello\",\"seq\":1}"));
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, await Try("{\"type\":\"start\",\"seq\":1,\"token\":\"" + good + "\"}"));
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, await Try("not json"));
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, await Try("{\"type\":\"hello\",\"token\":\"" + _h.Sign(expired) + "\"}"));
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, await Try("{\"type\":\"hello\",\"token\":\"" + _h.Sign(noScope) + "\"}"));
        // And the same socket with a good hello works, so it was the hello that was refused.
        using var o = await _h.Owner();
        Assert.NotNull(o);
    }

    [Fact]
    public async Task The_token_is_never_read_from_the_url_or_a_header_and_the_owner_path_is_only_a_socket()
    {
        var client = _h.Factory.Server.CreateWebSocketClient();
        client.ConfigureRequest = r => r.Headers.Authorization = "Bearer " + _h.Token();
        using var ws = new WsPeer(await client.ConnectAsync(new Uri("ws://localhost/relay/v1/owner?token=" + _h.Token()), CancellationToken.None));
        await ws.SendRaw("{\"type\":\"hello\",\"seq\":1}");
        Assert.Null(await ws.Recv());
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, ws.Socket.CloseStatus);

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/relay/v1/owner")).StatusCode);
        // Every other public path still needs its header.
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.GetAsync("/relay/v1/session")).StatusCode);
    }

    // ── starting, and who may share ─────────────────────────────────────────────

    [Fact]
    public async Task Starting_makes_a_24_character_id_and_the_website_can_read_the_share()
    {
        using var o = await Owner();
        string id = await o.Start();

        Assert.Equal(24, id.Length);
        Assert.True(ShareRooms.IsShareId(id));
        var snap = await _h.Snapshot(_client, id);
        Assert.NotNull(snap);
        Assert.Equal("Cody", snap!["ownerName"]!.GetValue<string>());
        Assert.True(snap["ownerOnline"]!.GetValue<bool>());
        Assert.Equal("SNAP-MARK-XYZ", snap["snapshot"]!["mark"]!.GetValue<string>());
        Assert.Equal("RECIPE-MARK-XYZ", snap["recipe"]!["mark"]!.GetValue<string>());
        Assert.Equal("Cody started sharing this chart.", snap["log"]![0]!["line"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_account_with_no_name_or_no_confirmed_email_cannot_start_a_share()
    {
        using var noName = await Owner("user-n", name: null);
        Assert.Equal("not-eligible", OwnerPeer.Code(await noName.StartRaw()));
        using var noMail = await Owner("user-m", ev: false);
        Assert.Equal("not-eligible", OwnerPeer.Code(await noMail.StartRaw()));
        using var fine = await Owner("user-f");
        Assert.Equal("started", (await fine.StartRaw())["type"]!.GetValue<string>());
        Assert.Empty(_h.Db.LiveOf("user-n"));
        Assert.Empty(_h.Db.LiveOf("user-m"));
    }

    [Fact]
    public async Task Ids_are_made_by_the_relay_and_never_repeat()
    {
        using var o = await Owner();
        var ids = new HashSet<string>();
        for (int i = 0; i < 12; i++) ids.Add(await o.Start());
        Assert.Equal(12, ids.Count);
        // A frame cannot pick its own id.
        var r = await o.Call(new JsonObject { ["type"] = "start", ["id"] = "chosen-by-the-client-00", ["recipe"] = new JsonObject(), ["snapshot"] = JsonNode.Parse(OwnerPeer.Snapshot()) });
        Assert.DoesNotContain("chosen-by-the-client-00", r.ToJsonString());
    }

    // ── only the owner ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Only_the_owner_can_publish_update_stop_or_replace_a_share()
    {
        using var alice = await Owner("alice");
        using var mallory = await Owner("mallory", "devMalloryABCDEFGHIJKL", "Mallory");
        string id = await alice.Start();
        using var follower = await Follow(id);
        await follower.Expect("snapshot");

        Assert.Equal("not-yours", OwnerPeer.Code(await mallory.PublishSnapshot(id, OwnerPeer.Snapshot(mark: "MALLORY-WAS-HERE"))));
        Assert.Equal("not-yours", OwnerPeer.Code(await mallory.PublishUpdate(id)));
        Assert.Equal("not-yours", OwnerPeer.Code(await mallory.Stop(id)));
        Assert.Equal("not-yours", OwnerPeer.Code(await mallory.NewLink(id)));
        // Naming the owner in the frame changes nothing: the token says who is asking.
        var claimed = await mallory.Call(new JsonObject { ["type"] = "stop", ["id"] = id, ["owner"] = "alice", ["sub"] = "alice" });
        Assert.Equal("not-yours", OwnerPeer.Code(claimed));

        var snap = await _h.Snapshot(_client, id);
        Assert.Equal("SNAP-MARK-XYZ", snap!["snapshot"]!["mark"]!.GetValue<string>());
        Assert.Null(await follower.Recv(300));   // nothing reached the viewers
        Assert.Single(_h.Db.LiveOf("alice"));

        // The owner's own frames are fine.
        Assert.Equal("ack", (await alice.PublishSnapshot(id, OwnerPeer.Snapshot(mark: "ALICE-NEW")))["type"]!.GetValue<string>());
        Assert.Equal("ALICE-NEW", (await follower.Expect("snapshot"))["snapshot"]!["mark"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_frame_for_an_id_that_is_not_a_live_share_of_anyone_is_refused()
    {
        using var o = await Owner();
        foreach (var bad in new[] { "", "short", new string('A', 24), new string('A', 25), "../../etc/passwd" })
            Assert.Equal("not-yours", OwnerPeer.Code(await o.PublishUpdate(bad)));
    }

    // ── the limits, against the website's own ───────────────────────────────────

    [Fact]
    public void The_limits_are_the_websites_limits()
    {
        Assert.Equal(SharedChartHub.MaxSharesPerOwner, RelayShareLimits.MaxSharesPerOwner);
        Assert.Equal(SharedChartHub.MaxViewers, RelayShareLimits.MaxViewers);
        Assert.Equal(SharedChartHub.MaxChangesPerWindow, RelayShareLimits.MaxChangesPerWindow);
        Assert.Equal(SharedChartHub.ChangeWindow, RelayShareLimits.ChangeWindow);
        Assert.Equal(SharedChartHub.LogLinesKept, RelayShareLimits.LogLinesKept);
        Assert.Equal(SharedChartHub.MaxLogLine, RelayShareLimits.MaxLogLine);
        // The plan's own: a snapshot of 5,000 bars and 8 MB, an update frame of 256 KB.
        Assert.Equal(5000, RelayShareLimits.MaxSnapshotBars);
        Assert.Equal(8 * 1024 * 1024, RelayShareLimits.MaxSnapshotBytes);
        Assert.Equal(256 * 1024, RelayShareLimits.MaxUpdateFrameBytes);
    }

    [Fact]
    public async Task An_owner_can_share_the_websites_maximum_and_not_one_more_until_one_is_stopped()
    {
        using var o = await Owner();
        var ids = new List<string>();
        for (int i = 0; i < SharedChartHub.MaxSharesPerOwner; i++) ids.Add(await o.Start());

        var over = await o.StartRaw();
        Assert.Equal("limit-shares", OwnerPeer.Code(over));
        Assert.Equal($"You are already sharing {SharedChartHub.MaxSharesPerOwner} charts. Stop sharing one first.", over["message"]!.GetValue<string>());
        Assert.Equal(SharedChartHub.MaxSharesPerOwner, _h.Db.CountLive("user-1"));

        // It is a limit on live shares: another person is not held to it, and stopping one frees a place.
        using var other = await Owner("user-2");
        Assert.Equal("started", (await other.StartRaw())["type"]!.GetValue<string>());
        await o.Stop(ids[0]);
        Assert.Equal("started", (await o.StartRaw())["type"]!.GetValue<string>());
        // A new link replaces one share with one, so it is allowed at the limit.
        Assert.Equal("started", (await o.NewLink(ids[1]))["type"]!.GetValue<string>());
        Assert.Equal(SharedChartHub.MaxSharesPerOwner, _h.Db.CountLive("user-1"));
    }

    [Fact]
    public async Task Changes_are_limited_per_window_as_on_the_website_and_the_window_reopens()
    {
        using var o = await Owner();
        string id = await o.Start();
        for (int i = 0; i < SharedChartHub.MaxChangesPerWindow; i++)
            Assert.Equal("ack", (await o.PublishUpdate(id))["type"]!.GetValue<string>());

        var over = await o.PublishUpdate(id);
        Assert.Equal("limit-rate", OwnerPeer.Code(over));
        Assert.Equal("Changes are coming too fast. The last one was not sent.", over["message"]!.GetValue<string>());
        Assert.Equal("limit-rate", OwnerPeer.Code(await o.PublishSnapshot(id)));   // snapshots count too

        _h.Time.Now += SharedChartHub.ChangeWindow;
        Assert.Equal("ack", (await o.PublishUpdate(id))["type"]!.GetValue<string>());
        // The limit is per owner, not per share or per socket.
        using var second = await Owner("user-2");
        string id2 = await second.Start();
        Assert.Equal("ack", (await second.PublishUpdate(id2))["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_share_has_the_websites_maximum_of_followers_and_not_one_more()
    {
        using var o = await Owner();
        string id = await o.Start();
        var followers = new List<WsPeer>();
        for (int i = 0; i < SharedChartHub.MaxViewers; i++)
        {
            var f = await _h.Follow(id);
            followers.Add(f);
            _open.Add(f);
        }
        Assert.Equal((HttpStatusCode)429, await _h.FollowStatus(id));

        // One leaving makes room.
        followers[0].Dispose();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        HttpStatusCode again;
        do { await Task.Delay(50); again = await _h.FollowStatus(id); } while (again != HttpStatusCode.SwitchingProtocols && DateTime.UtcNow < deadline);
        Assert.Equal(HttpStatusCode.SwitchingProtocols, again);
    }

    [Fact]
    public async Task The_update_log_keeps_the_websites_number_of_lines_and_cuts_a_long_one()
    {
        using var o = await Owner();
        string id = await o.Start();
        int total = SharedChartHub.LogLinesKept + 5;
        for (int i = 1; i <= total; i++)
        {
            if (i % SharedChartHub.MaxChangesPerWindow == 0) _h.Time.Now += SharedChartHub.ChangeWindow;
            string line = i == 3 ? new string('x', SharedChartHub.MaxLogLine + 200) + "\n\tmore" : $"line {i}";
            Assert.Equal("ack", (await o.PublishUpdate(id, line: line))["type"]!.GetValue<string>());
        }
        var log = (await _h.Snapshot(_client, id))!["log"]!.AsArray();
        Assert.Equal(SharedChartHub.LogLinesKept, log.Count);
        Assert.Equal($"line {total}", log[^1]!["line"]!.GetValue<string>());
        Assert.DoesNotContain("started sharing", log.ToJsonString());   // the oldest lines went
        Assert.DoesNotContain(log, l => l!["line"]!.GetValue<string>().Length > SharedChartHub.MaxLogLine);
    }

    [Fact]
    public async Task The_change_log_is_trimmed_in_the_file_not_only_when_read()
    {
        using var o = await Owner();
        string id = await o.Start();
        string other = await o.Start();
        int total = SharedChartHub.LogLinesKept + 40;
        for (int i = 1; i <= total; i++)
        {
            if (i % SharedChartHub.MaxChangesPerWindow == 0) _h.Time.Now += SharedChartHub.ChangeWindow;
            Assert.Equal("ack", (await o.PublishUpdate(id, line: $"line {i}"))["type"]!.GetValue<string>());
        }

        // Count the rows in relay.db itself: a read that caps at 300 would hide a file that grows for ever.
        var cs = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_h.Dir, "data", "relay.db"), Pooling = false,
        }.ToString();
        using var conn = new Microsoft.Data.Sqlite.SqliteConnection(cs);
        conn.Open();
        long Rows(string share)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM RelayShareChanges WHERE ShareId=$i";
            cmd.Parameters.AddWithValue("$i", share);
            return (long)cmd.ExecuteScalar()!;
        }
        Assert.True(Rows(id) <= SharedChartHub.LogLinesKept, $"{Rows(id)} rows kept");
        Assert.True(Rows(id) >= SharedChartHub.LogLinesKept - 1, "the newest lines are kept, not everything cleared");
        Assert.Equal(1, Rows(other));   // trimming one share leaves another's log alone
    }

    [Fact]
    public async Task A_log_line_has_no_control_characters_and_is_cut_to_the_websites_length()
    {
        using var o = await Owner();
        string id = await o.Start();
        await o.PublishUpdate(id, line: "first\r\nsecond\u0007 " + new string('y', SharedChartHub.MaxLogLine + 50));
        var log = (await _h.Snapshot(_client, id))!["log"]!.AsArray();
        string last = log[^1]!["line"]!.GetValue<string>();
        Assert.Equal(SharedChartHub.MaxLogLine, last.Length);
        Assert.StartsWith("first second", last);
        Assert.DoesNotContain(last, c => char.IsControl(c));
    }

    [Fact]
    public async Task A_snapshot_of_5000_bars_is_kept_and_5001_is_refused_and_the_socket_stays_open()
    {
        using var o = await Owner();
        string id = await o.Start();
        Assert.Equal("ack", (await o.PublishSnapshot(id, OwnerPeer.Snapshot(RelayShareLimits.MaxSnapshotBars)))["type"]!.GetValue<string>());

        var over = await o.PublishSnapshot(id, OwnerPeer.Snapshot(RelayShareLimits.MaxSnapshotBars + 1, mark: "TOO-MANY"));
        Assert.Equal("too-large", OwnerPeer.Code(over));
        var start = await o.StartRaw(OwnerPeer.Snapshot(RelayShareLimits.MaxSnapshotBars + 1));
        Assert.Equal("too-large", OwnerPeer.Code(start));

        var snap = await _h.Snapshot(_client, id);
        Assert.Equal(RelayShareLimits.MaxSnapshotBars, snap!["snapshot"]!["bars"]!["time"]!.AsArray().Count);
        Assert.Equal(1, _h.Db.CountLive("user-1"));
    }

    [Fact]
    public async Task A_snapshot_of_8_MB_is_kept_and_one_byte_more_is_refused()
    {
        using var o = await Owner();
        string id = await o.Start();
        // The snapshot object's own text is exactly the limit.
        string head = "{\"pad\":\"";
        string tail = "\"}";
        string Of(int bytes) => head + new string('z', bytes - head.Length - tail.Length) + tail;

        var ok = await o.PublishSnapshot(id, Of(RelayShareLimits.MaxSnapshotBytes));
        Assert.Equal("ack", ok["type"]!.GetValue<string>());
        var over = await o.PublishSnapshot(id, Of(RelayShareLimits.MaxSnapshotBytes + 1));
        Assert.Equal("too-large", OwnerPeer.Code(over));
        Assert.Equal(RelayShareLimits.MaxSnapshotBytes, (await _h.Snapshot(_client, id))!["snapshot"]!.ToJsonString().Length);
    }

    [Fact]
    public async Task An_update_frame_of_256_KB_is_passed_on_and_one_byte_more_is_refused()
    {
        using var o = await Owner();
        string id = await o.Start();
        using var follower = await Follow(id);
        await follower.Expect("snapshot");

        await o.Ws.SendRaw(RelayShareKit.UpdateFrameOfSize(id, RelayShareLimits.MaxUpdateFrameBytes));
        Assert.Equal("ack", (await o.Ws.Expect("ack"))["type"]!.GetValue<string>());
        Assert.Equal("update", (await follower.Expect("update"))["type"]!.GetValue<string>());

        await o.Ws.SendRaw(RelayShareKit.UpdateFrameOfSize(id, RelayShareLimits.MaxUpdateFrameBytes + 1));
        var refused = await o.Ws.Expect("error");
        Assert.Equal("too-large", refused["code"]!.GetValue<string>());
        Assert.Null(await follower.Recv(300));
    }

    [Fact]
    public async Task A_frame_far_over_the_largest_allowed_closes_the_socket()
    {
        using var o = await Owner();
        string id = await o.Start();
        await o.Ws.SendRaw(RelayShareKit.UpdateFrameOfSize(id, ShareRooms.MaxBigFrameBytes + 1));
        Assert.Equal(WebSocketCloseStatus.MessageTooBig, await o.Ws.Closed());
    }

    // ── stopped and taken down: never live again ────────────────────────────────

    private async Task AssertNeverLive(string id, OwnerPeer owner, HttpClient? client = null)
    {
        client ??= _client;
        Assert.Equal("not-yours", OwnerPeer.Code(await owner.PublishSnapshot(id)));
        Assert.Equal("not-yours", OwnerPeer.Code(await owner.PublishUpdate(id)));
        Assert.Equal("not-yours", OwnerPeer.Code(await owner.NewLink(id)));
        Assert.Equal("not-yours", OwnerPeer.Code(await owner.Stop(id)));
        Assert.Equal(HttpStatusCode.NotFound, await _h.SnapshotStatus(client, id));
        Assert.Equal(HttpStatusCode.NotFound, await _h.FollowStatus(id));
        Assert.Null(_h.Db.FindLive(id));
        Assert.DoesNotContain(id, _h.Db.LiveOf("user-1").Select(r => r.Id));
    }

    [Fact]
    public async Task A_stopped_share_is_never_live_again_and_its_viewers_are_told_and_closed()
    {
        using var o = await Owner();
        string id = await o.Start();
        string keep = await o.Start();
        using var follower = await Follow(id);
        await follower.Expect("snapshot");

        Assert.Equal("stopped", (await o.Stop(id))["type"]!.GetValue<string>());

        var told = await follower.Expect("stopped");
        Assert.False(told["takenDown"]!.GetValue<bool>());
        Assert.NotNull(await follower.Closed());
        await AssertNeverLive(id, o);
        // Its sibling is untouched, and a hello no longer lists the stopped one.
        Assert.Equal(HttpStatusCode.OK, await _h.SnapshotStatus(_client, keep));
        using var again = await Owner();
        Assert.Equal(new[] { keep }, again.Hello["shares"]!.AsArray().Select(n => n!.GetValue<string>()));
    }

    [Fact]
    public async Task A_stopped_or_replaced_share_leaves_no_chart_or_update_log_in_the_file()
    {
        using var o = await Owner();
        string stopped = await o.Start(OwnerPeer.Snapshot(mark: "STOPPED-CHART"));
        string replaced = await o.Start(OwnerPeer.Snapshot(mark: "REPLACED-CHART"));
        string keep = await o.Start(OwnerPeer.Snapshot(mark: "KEPT-CHART"));
        foreach (var id in new[] { stopped, replaced, keep })
            Assert.Equal("ack", (await o.PublishUpdate(id, line: $"line for {id}"))["type"]!.GetValue<string>());

        await o.Stop(stopped);
        string fresh = (await o.NewLink(replaced))["id"]!.GetValue<string>();

        // Read relay.db itself: a stopped share is already unreadable through the relay, so only the
        // file shows whether someone's chart is still kept on the server (the website clears its own).
        var cs = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(_h.Dir, "data", "relay.db"), Pooling = false,
        }.ToString();
        using var conn = new Microsoft.Data.Sqlite.SqliteConnection(cs);
        conn.Open();
        string Scalar(string sql, string share)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$i", share);
            return Convert.ToString(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture)!;
        }
        string Content(string share) => Scalar("SELECT SnapshotJson || RecipeJson FROM RelayShares WHERE Id=$i", share);
        string LogRows(string share) => Scalar("SELECT COUNT(*) FROM RelayShareChanges WHERE ShareId=$i", share);

        foreach (var gone in new[] { stopped, replaced })
        {
            Assert.Equal("{}{}", Content(gone));
            Assert.Equal("0", LogRows(gone));
        }
        // The live ones keep theirs, the new link carrying the replaced chart over.
        Assert.Contains("KEPT-CHART", Content(keep));
        Assert.NotEqual("0", LogRows(keep));
        Assert.Contains("REPLACED-CHART", Content(fresh));
    }

    [Fact]
    public async Task A_stopped_share_stays_stopped_after_the_relay_restarts_and_no_new_share_gets_its_id()
    {
        using var o = await Owner();
        string id = await o.Start();
        await o.Stop(id);
        for (int i = 0; i < 5; i++) Assert.NotEqual(id, await o.Start());

        using var restarted = _h.Restart();
        using var client2 = restarted.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, await _h.SnapshotStatus(client2, id));
        using var o2 = await _h.Owner(factory: restarted);
        Assert.NotNull(o2);
        Assert.Equal("not-yours", OwnerPeer.Code(await o2!.PublishUpdate(id)));
        Assert.DoesNotContain(id, o2.Hello["shares"]!.AsArray().Select(n => n!.GetValue<string>()));
        Assert.Equal(5, o2.Hello["shares"]!.AsArray().Count);
    }

    [Fact]
    public async Task A_new_link_ends_the_old_one_for_good_and_keeps_the_chart()
    {
        using var o = await Owner();
        string id = await o.Start(OwnerPeer.Snapshot(mark: "CARRIED-OVER"));
        using var follower = await Follow(id);
        await follower.Expect("snapshot");

        var r = await o.NewLink(id);
        string fresh = r["id"]!.GetValue<string>();

        Assert.NotEqual(id, fresh);
        Assert.Equal(id, r["replaces"]!.GetValue<string>());
        Assert.Equal("stopped", (await follower.Expect("stopped"))["type"]!.GetValue<string>());
        Assert.Equal("CARRIED-OVER", (await _h.Snapshot(_client, fresh))!["snapshot"]!["mark"]!.GetValue<string>());
        Assert.Equal("RECIPE-MARK-XYZ", (await _h.Snapshot(_client, fresh))!["recipe"]!["mark"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NotFound, await _h.SnapshotStatus(_client, id));
        Assert.Equal("not-yours", OwnerPeer.Code(await o.NewLink(id)));
    }

    [Fact]
    public async Task A_taken_down_share_is_never_live_again_and_everyone_is_told()
    {
        using var o = await Owner();
        string id = await o.Start();
        using var follower = await Follow(id);
        await follower.Expect("snapshot");

        Assert.Equal(HttpStatusCode.OK, await _h.Post(_client, "takedown", new { shareId = id }));

        var told = await follower.Expect("stopped");
        Assert.True(told["takenDown"]!.GetValue<bool>());
        Assert.NotNull(await follower.Closed());
        var ended = await o.Ws.Expect("ended");
        Assert.Equal(id, ended["id"]!.GetValue<string>());
        Assert.True(ended["takenDown"]!.GetValue<bool>());
        await AssertNeverLive(id, o);
    }

    [Fact]
    public async Task A_takedown_of_a_share_already_stopped_still_marks_it_and_an_unknown_id_is_accepted()
    {
        using var o = await Owner();
        string id = await o.Start();
        await o.Stop(id);

        Assert.Equal(HttpStatusCode.OK, await _h.Post(_client, "takedown", new { shareId = id }));
        Assert.Equal(HttpStatusCode.OK, await _h.Post(_client, "takedown", new { shareId = new string('Q', 24) }));
        await AssertNeverLive(id, o);
    }

    [Fact]
    public async Task A_takedown_notice_that_is_not_a_share_id_is_a_bad_request()
    {
        foreach (var body in new object[] { new { }, new { shareId = "short" }, new { shareId = 5 }, new { shareId = new string('!', 24) } })
            Assert.Equal(HttpStatusCode.BadRequest, await _h.Post(_client, "takedown", body));
    }

    // ── revoking ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Revoking_an_account_deletes_its_shares_and_closes_its_sockets_and_leaves_others_alone()
    {
        using var a1 = await Owner("alice", "devAliceOneABCDEFGHIJ");
        using var a2 = await Owner("alice", "devAliceTwoABCDEFGHIJ");
        using var bob = await Owner("bob", "devBobOneABCDEFGHIJKL", "Bob");
        string s1 = await a1.Start(), s2 = await a2.Start(), s3 = await a1.Start();
        string bobs = await bob.Start();
        await a1.Stop(s3);   // an ended one is deleted too
        using var viewer = await Follow(s1);
        await viewer.Expect("snapshot");

        Assert.Equal(HttpStatusCode.OK, await _h.Post(_client, "revoke-user", new { userId = "alice", deleteShares = true }));

        Assert.NotNull(await a1.Ws.Closed());
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, a1.Ws.Socket.CloseStatus);
        Assert.NotNull(await a2.Ws.Closed());
        Assert.Equal("stopped", (await viewer.Expect("stopped"))["type"]!.GetValue<string>());
        foreach (var id in new[] { s1, s2, s3 })
        {
            Assert.Equal(HttpStatusCode.NotFound, await _h.SnapshotStatus(_client, id));
            Assert.Equal(HttpStatusCode.NotFound, await _h.FollowStatus(id));
        }
        Assert.Empty(_h.Db.LiveOf("alice"));
        Assert.Empty(_h.Db.RevokedUsersAwaitingShareDeletion());   // and they are marked as done
        Assert.True(_h.Db.IsRevoked("alice"));
        // She cannot come back with a token she already holds.
        Assert.Null(await _h.Owner(_h.TokenFor("alice")));
        // Bob's socket and share are as they were.
        Assert.Equal(HttpStatusCode.OK, await _h.SnapshotStatus(_client, bobs));
        Assert.Equal("ack", (await bob.PublishUpdate(bobs))["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task Revoking_without_delete_shares_closes_the_sockets_but_keeps_the_shares()
    {
        using var a = await Owner("alice");
        string id = await a.Start();

        Assert.Equal(HttpStatusCode.OK, await _h.Post(_client, "revoke-user", new { userId = "alice", deleteShares = false }));

        Assert.NotNull(await a.Ws.Closed());
        Assert.Equal(HttpStatusCode.OK, await _h.SnapshotStatus(_client, id));
        Assert.Single(_h.Db.LiveOf("alice"));
    }

    [Fact]
    public async Task A_deletion_recorded_before_its_shares_were_cleared_is_finished_when_the_relay_starts()
    {
        using var a = await Owner("alice");
        string id = await a.Start();
        // As an older relay recorded it: the user revoked, the shares left behind.
        var outcome = _h.Db.Accept(new string('a', 64), "999", RelayNotice.RevokeUser, "{}", _h.Time.Now,
            (c, tx) => RelayDb.RecordRevokedUser(c, tx, "alice", "999", true, _h.Time.Now));
        Assert.Equal(RelayDb.NoticeOutcome.Recorded, outcome);
        Assert.Equal(new[] { "alice" }, _h.Db.RevokedUsersAwaitingShareDeletion());

        using var restarted = _h.Restart();
        using var client2 = restarted.CreateClient();   // starts the host, and with it the sweep

        Assert.Equal(HttpStatusCode.NotFound, await _h.SnapshotStatus(client2, id));
        Assert.Empty(_h.Db.RevokedUsersAwaitingShareDeletion());
        Assert.Empty(_h.Db.LiveOf("alice"));
    }

    [Fact]
    public async Task Revoking_a_device_closes_that_devices_sockets_and_refuses_its_tokens_but_not_the_others()
    {
        using var phone = await Owner("alice", "devPhoneABCDEFGHIJKLMN");
        using var desktop = await Owner("alice", "devDesktopABCDEFGHIJKL");
        string id = await desktop.Start();

        Assert.Equal(HttpStatusCode.OK, await _h.Post(_client, "revoke-device", new { userId = "alice", deviceId = "devPhoneABCDEFGHIJKLMN" }));

        Assert.NotNull(await phone.Ws.Closed());
        Assert.Null(await _h.Owner(_h.TokenFor("alice", "devPhoneABCDEFGHIJKLMN")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(RelayTestHost.Get("/relay/v1/session", _h.TokenFor("alice", "devPhoneABCDEFGHIJKLMN")))).StatusCode);
        Assert.Equal("ack", (await desktop.PublishUpdate(id))["type"]!.GetValue<string>());
        Assert.NotNull(await _h.Owner(_h.TokenFor("alice", "devDesktopABCDEFGHIJKL")));
    }

    // ── the token on a socket that stays open ───────────────────────────────────

    [Fact]
    public async Task A_socket_that_outlives_its_token_is_closed_unless_it_renewed()
    {
        using var stale = await Owner();
        using var renewed = await Owner("user-2");
        string id = await renewed.Start();

        _h.Time.Now += TimeSpan.FromMinutes(9);
        var ok = await renewed.Call(new JsonObject { ["type"] = "auth", ["token"] = _h.TokenFor("user-2") });
        Assert.Equal("auth", ok["type"]!.GetValue<string>());
        _h.Time.Now += TimeSpan.FromMinutes(5);   // 14 min: past the first token, inside the renewed one
        Assert.Equal("ack", (await renewed.PublishUpdate(id))["type"]!.GetValue<string>());

        await stale.Ws.Send(new JsonObject { ["type"] = "ping", ["seq"] = 5 });
        Assert.Null(await stale.Ws.Recv());
        Assert.Equal(WebSocketCloseStatus.PolicyViolation, stale.Ws.Socket.CloseStatus);
    }

    [Fact]
    public async Task A_renewal_for_another_account_or_device_or_with_a_bad_token_closes_the_socket()
    {
        foreach (var token in new Func<string>[]
        {
            () => _h.TokenFor("someone-else"),
            () => _h.TokenFor("user-1", "devSomeOtherABCDEFGHIJ"),
            () => "not.a.token",
        })
        {
            using var o = await Owner();
            await o.Ws.Send(new JsonObject { ["type"] = "auth", ["token"] = token() });
            Assert.Null(await o.Ws.Recv());
            Assert.Equal(WebSocketCloseStatus.PolicyViolation, o.Ws.Socket.CloseStatus);
        }
    }

    // ── following: the website's side ───────────────────────────────────────────

    [Fact]
    public async Task A_follower_gets_the_snapshot_then_every_change_in_order_with_a_seq()
    {
        using var o = await Owner();
        string id = await o.Start();
        using var f1 = await Follow(id);
        using var f2 = await Follow(id);
        var first = await f1.Expect("snapshot");
        await f2.Expect("snapshot");
        Assert.Equal("Cody", first["ownerName"]!.GetValue<string>());
        Assert.Equal(id, first["id"]!.GetValue<string>());
        long seq = first["seq"]!.GetValue<long>();

        await o.PublishUpdate(id, "{\"kind\":\"bars.upsert\",\"bars\":{\"close\":[1.5]}}", "Cody added a bar.");
        await o.PublishSnapshot(id, OwnerPeer.Snapshot(mark: "LATER"));
        await o.PublishUpdate(id, "{\"kind\":\"view\"}");

        foreach (var f in new[] { f1, f2 })
        {
            var u = await f.Expect("update");
            Assert.Equal(seq + 1, u["seq"]!.GetValue<long>());
            Assert.Equal("bars.upsert", u["payload"]!["kind"]!.GetValue<string>());
            Assert.Equal(1.5, u["payload"]!["bars"]!["close"]![0]!.GetValue<double>());
            Assert.Equal("Cody added a bar.", u["line"]!.GetValue<string>());
            var s = await f.Expect("snapshot");
            Assert.Equal(seq + 2, s["seq"]!.GetValue<long>());
            Assert.Equal("LATER", s["snapshot"]!["mark"]!.GetValue<string>());
            Assert.Equal(seq + 3, (await f.Expect("update"))["seq"]!.GetValue<long>());
        }
        // A viewer who joins later sees the latest snapshot and the log.
        var late = await _h.Snapshot(_client, id);
        Assert.Equal("LATER", late!["snapshot"]!["mark"]!.GetValue<string>());
        Assert.Equal("Cody added a bar.", late["log"]!.AsArray()[^1]!["line"]!.GetValue<string>());
    }

    [Fact]
    public async Task The_owner_going_offline_and_coming_back_is_told_to_followers_and_kept_in_the_snapshot()
    {
        var o = await Owner();
        string id = await o.Start();
        using var f = await Follow(id);
        Assert.True((await f.Expect("snapshot"))["ownerOnline"]!.GetValue<bool>());

        // A second socket of the same person keeps them online when the first goes.
        using var second = await Owner();
        o.Dispose();
        Assert.Null(await f.Recv(400));
        second.Dispose();

        var off = await f.Expect("owner");
        Assert.False(off["online"]!.GetValue<bool>());
        Assert.False((await _h.Snapshot(_client, id))!["ownerOnline"]!.GetValue<bool>());

        using var back = await Owner();
        var on = await f.Expect("owner");
        Assert.True(on["online"]!.GetValue<bool>());
        Assert.True((await _h.Snapshot(_client, id))!["ownerOnline"]!.GetValue<bool>());
        Assert.Equal(id, back.Hello["shares"]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task After_a_restart_every_share_starts_offline_and_keeps_its_last_snapshot()
    {
        using var o = await Owner();
        string id = await o.Start(OwnerPeer.Snapshot(mark: "BEFORE-RESTART"));

        using var restarted = _h.Restart();
        using var client2 = restarted.CreateClient();
        var resp = await client2.SendAsync(_h.SnapshotRequest(id));
        var snap = System.Text.Json.Nodes.JsonNode.Parse(await resp.Content.ReadAsStringAsync())!;
        Assert.False(snap["ownerOnline"]!.GetValue<bool>());
        Assert.Equal("BEFORE-RESTART", snap["snapshot"]!["mark"]!.GetValue<string>());
    }

    // ── the website's internal reads keep S7's protections ──────────────────────

    [Fact]
    public async Task A_signed_read_works_once_and_the_same_request_again_is_a_replay()
    {
        using var o = await Owner();
        string id = await o.Start();
        var headers = _h.ReadHeaders(id, follow: false);

        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(_h.SnapshotRequest(id, headers))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(_h.SnapshotRequest(id, headers))).StatusCode);

        var followHeaders = _h.ReadHeaders(id, follow: true);
        Assert.Equal(HttpStatusCode.SwitchingProtocols, await _h.FollowStatus(id, followHeaders));
        Assert.Equal(HttpStatusCode.Conflict, await _h.FollowStatus(id, followHeaders));
    }

    [Fact]
    public async Task An_unsigned_or_wrongly_signed_read_is_refused_for_the_snapshot_and_the_follow_socket()
    {
        using var o = await Owner();
        string id = await o.Start();
        string other = await o.Start();

        var cases = new (string Name, Func<bool, Dictionary<string, string>> Make)[]
        {
            ("no headers", _ => new Dictionary<string, string>()),
            ("wrong secret", f => _h.ReadHeaders(id, f, secret: "another-secret-another-secret-another")),
            ("stale", f => _h.ReadHeaders(id, f, stampOffset: -301)),
            ("future", f => _h.ReadHeaders(id, f, stampOffset: 301)),
            ("signed for another share", f => _h.ReadHeaders(other, f)),
            ("signed for the other route", f => _h.ReadHeaders(id, !f)),
            ("signed with a body", f => _h.ReadHeaders(id, f, kindOverride: "revoke-user")),
        };
        foreach (var (name, make) in cases)
        {
            var snap = await _client.SendAsync(_h.SnapshotRequest(id, make(false)));
            Assert.True(snap.StatusCode == HttpStatusCode.Unauthorized, $"snapshot, {name}: {snap.StatusCode}");
            Assert.True(await _h.FollowStatus(id, make(true)) == HttpStatusCode.Unauthorized, $"follow, {name}");
        }
        // A good access token is no substitute for the signature.
        var bearer = new HttpRequestMessage(HttpMethod.Get, "/internal/shares/" + id);
        bearer.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _h.Token());
        Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(bearer)).StatusCode);
        // And the same headers built correctly are fine.
        Assert.Equal(HttpStatusCode.OK, await _h.SnapshotStatus(_client, id));
        Assert.Equal(HttpStatusCode.SwitchingProtocols, await _h.FollowStatus(id));
    }

    [Theory]
    [InlineData("X-Forwarded-For", "203.0.113.9")]
    [InlineData("X-Forwarded-Host", "example.com")]
    [InlineData("Forwarded", "for=203.0.113.9")]
    [InlineData("X-Real-IP", "203.0.113.9")]
    public async Task A_read_that_came_through_a_proxy_is_refused_even_when_perfectly_signed(string header, string value)
    {
        using var o = await Owner();
        string id = await o.Start();

        var snap = _h.SnapshotRequest(id);
        snap.Headers.TryAddWithoutValidation(header, value);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(snap)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await _h.FollowStatus(id, null, r => r.Headers[header] = value));
        // Without it, the same signed requests work.
        Assert.Equal(HttpStatusCode.OK, await _h.SnapshotStatus(_client, id));
        Assert.Equal(HttpStatusCode.SwitchingProtocols, await _h.FollowStatus(id));
    }

    [Fact]
    public async Task The_internal_reads_are_off_without_a_secret_and_a_read_of_a_share_that_is_not_an_id_is_refused()
    {
        using var noSecret = new RelayTestHost(secret: null);
        using var client = noSecret.Client();
        Assert.Equal(HttpStatusCode.NotFound, (await client.SendAsync(noSecret.SnapshotRequest(new string('A', 24)))).StatusCode);

        foreach (var path in new[] { "/internal/shares/short", "/internal/shares/" + new string('A', 25), "/internal/shares/", "/internal/shares/" + new string('A', 24) + "/other" })
        {
            var req = new HttpRequestMessage(HttpMethod.Get, path);
            Assert.Equal(HttpStatusCode.Unauthorized, (await _client.SendAsync(req)).StatusCode);
        }
        // A signed read of an id that is not live is simply not found.
        Assert.Equal(HttpStatusCode.NotFound, await _h.SnapshotStatus(_client, new string('A', 24)));
    }

    [Fact]
    public async Task A_follow_request_that_is_not_a_websocket_is_a_bad_request()
    {
        using var o = await Owner();
        string id = await o.Start();
        var req = new HttpRequestMessage(HttpMethod.Get, "/internal/shares/" + id + "/follow");
        foreach (var (k, v) in _h.ReadHeaders(id, true)) req.Headers.TryAddWithoutValidation(k, v);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(req)).StatusCode);
    }

    // ── nothing secret in the logs ──────────────────────────────────────────────

    [Fact]
    public async Task No_token_secret_signature_share_id_or_chart_content_reaches_a_log()
    {
        string token = _h.TokenFor("log-user-1", name: "LogName");
        var expired = _h.Payload("log-user-2"); expired["exp"] = _h.Time.Now.ToUnixTimeSeconds() - 100; expired["iat"] = expired["exp"]!.GetValue<long>() - 600;
        string badToken = _h.Sign(expired);

        var secrets = new List<string> { RelayTestHost.Secret, token, badToken, "RECIPE-MARK-XYZ", "SNAP-MARK-XYZ", "LOG-LINE-MARK", "PAYLOAD-MARK", "203.0.113.77" };

        using var o = await _h.Owner(token);
        Assert.NotNull(o);
        string id = await o!.Start();
        string gone = await o.Start();
        secrets.Add(id); secrets.Add(gone);
        await o.PublishUpdate(id, "{\"mark\":\"PAYLOAD-MARK\"}", "LOG-LINE-MARK");
        await o.PublishSnapshot(id);
        await o.Stop(gone);
        await o.NewLink(id);
        await o.PublishUpdate(gone);                       // refused
        (await _h.Owner(badToken))?.Dispose();             // refused
        using var w = await _h.Follow(id).ContinueWith(t => t.Exception != null ? null : t.Result);   // the replaced one: refused

        var headers = _h.ReadHeaders(id, false);
        secrets.AddRange(headers[RelayNotice.SignatureHeader].Split());
        var good = _h.Snapshot(_client, id);
        await _client.SendAsync(_h.SnapshotRequest(id, headers));
        await _client.SendAsync(_h.SnapshotRequest(id, headers));   // a replay
        var proxied = _h.SnapshotRequest(id);
        proxied.Headers.TryAddWithoutValidation("X-Forwarded-For", "203.0.113.77");
        await _client.SendAsync(proxied);
        await _h.Post(_client, "takedown", new { shareId = gone });
        await _h.Post(_client, "revoke-user", new { userId = "log-user-1", deleteShares = true });
        await Task.Delay(300);

        string logs = _h.Logs.Text;
        Assert.Contains("Share ", logs);       // the log is not empty, so the absence below means something
        Assert.Contains("refused", logs);
        foreach (var s in secrets.Distinct())
            Assert.DoesNotContain(s, logs);
        // A link may appear only as its first six characters.
        Assert.DoesNotContain(id[..12], logs);
    }
}
