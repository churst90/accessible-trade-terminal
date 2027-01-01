using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AccessibleTrader.Sharing.Contracts;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests.Relay;

/// <summary>
/// The relay's first slice, started in-process: who may call the public path (a valid website token),
/// who may call the internal path (only the website, signed, fresh, once, and never through the proxy),
/// what the health check says, and that nothing secret reaches a log. Each refusal starts from a request
/// that a test in the same class proves good, and changes one thing.
/// </summary>
public sealed class RelaySkeletonTests : IDisposable
{
    private readonly RelayTestHost _h = new();
    private readonly HttpClient _client;

    public RelaySkeletonTests() => _client = _h.Client();

    public void Dispose() { _client.Dispose(); _h.Dispose(); }

    private async Task<HttpResponseMessage> Send(HttpRequestMessage req) => await _client.SendAsync(req);

    private async Task<HttpStatusCode> Session(string? token) =>
        (await Send(RelayTestHost.Get("/relay/v1/session", token))).StatusCode;

    // ── the public path: access tokens ──────────────────────────────────────────

    [Fact]
    public async Task A_good_token_is_accepted_and_the_session_names_its_owner()
    {
        var resp = await Send(RelayTestHost.Get("/relay/v1/session", _h.Token(name: "Cody")));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("Cody", doc.RootElement.GetProperty("name").GetString());
        Assert.True(doc.RootElement.GetProperty("eligible").GetBoolean());
    }

    [Fact]
    public async Task A_token_for_an_account_with_no_name_is_accepted_but_not_eligible()
    {
        var resp = await Send(RelayTestHost.Get("/relay/v1/session", _h.Token(name: null)));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.False(doc.RootElement.GetProperty("eligible").GetBoolean());
    }

    [Fact]
    public async Task No_token_or_a_header_that_is_not_a_bearer_token_is_refused()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(null));
        var basic = RelayTestHost.Get("/relay/v1/session", null);
        basic.Headers.TryAddWithoutValidation("Authorization", "Basic " + _h.Token());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(basic)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await Session("not.a.token"));
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(""));
    }

    [Fact]
    public async Task An_unsigned_token_is_refused()
    {
        string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(_h.Payload().ToJsonString())).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(payload + "."));
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(payload));
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(payload + "." + new string('A', 86)));   // a 64-byte signature that is not one
    }

    [Fact]
    public async Task A_token_signed_by_another_key_or_naming_an_unknown_key_is_refused()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(_h.Sign(_h.Payload(), other)));
        var unknown = _h.Payload(); unknown["kid"] = "knotpublished";
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(_h.Sign(unknown)));
    }

    [Fact]
    public async Task An_expired_token_is_refused_but_a_few_seconds_of_clock_skew_are_allowed()
    {
        var p = _h.Payload();
        p["iat"] = _h.Time.Now.ToUnixTimeSeconds() - 700; p["exp"] = _h.Time.Now.ToUnixTimeSeconds() - 100;
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(_h.Sign(p)));

        var skewed = _h.Payload();
        skewed["iat"] = _h.Time.Now.ToUnixTimeSeconds() - 610; skewed["exp"] = _h.Time.Now.ToUnixTimeSeconds() - 10;
        Assert.Equal(HttpStatusCode.OK, await Session(_h.Sign(skewed)));

        string good = _h.Token();
        _h.Time.Now += TimeSpan.FromMinutes(11);
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(good));
    }

    [Fact]
    public async Task A_token_for_another_audience_or_issuer_is_refused()
    {
        var aud = _h.Payload(); aud["aud"] = "att-something-else";
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(_h.Sign(aud)));
        var iss = _h.Payload(); iss["iss"] = "someone-else";
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(_h.Sign(iss)));
    }

    [Fact]
    public async Task A_token_in_another_algorithm_is_refused()
    {
        // The classic confusions: an unsecured JWT ("alg":"none"), and an HS256 JWT whose HMAC key is
        // the published public key. Neither is our two-part ES256 form, so both fail as malformed.
        static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        string payload = B64(Encoding.UTF8.GetBytes(_h.Payload().ToJsonString()));
        string none = B64(Encoding.UTF8.GetBytes("{\"alg\":\"none\",\"typ\":\"JWT\"}")) + "." + payload + ".";
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(none));

        string head = B64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        byte[] mac = HMACSHA256.HashData(_h.Key.ExportSubjectPublicKeyInfo(), Encoding.ASCII.GetBytes(head + "." + payload));
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(head + "." + payload + "." + B64(mac)));

        // ES256 but the signature in the DER form instead of the fixed 64 bytes.
        string signed = payload;
        byte[] der = _h.Key.SignData(Encoding.ASCII.GetBytes(signed), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(signed + "." + B64(der)));
    }

    [Fact]
    public async Task A_token_without_the_share_scope_is_forbidden()
    {
        var p = _h.Payload(); p["scope"] = new JsonArray("other");
        Assert.Equal(HttpStatusCode.Forbidden, await Session(_h.Sign(p)));
    }

    [Fact]
    public async Task A_refusal_says_nothing_about_why()
    {
        var expired = _h.Payload(); expired["exp"] = _h.Time.Now.ToUnixTimeSeconds() - 100; expired["iat"] = expired["exp"]!.GetValue<long>() - 600;
        var bad = await Send(RelayTestHost.Get("/relay/v1/session", _h.Sign(expired)));
        var none = await Send(RelayTestHost.Get("/relay/v1/session", null));

        Assert.Equal(await none.Content.ReadAsStringAsync(), await bad.Content.ReadAsStringAsync());
        Assert.Equal("{\"error\":\"unauthorized\"}", await bad.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_key_file_the_website_really_publishes_is_the_one_the_relay_reads()
    {
        // The website's own key class makes the file and the token; the relay must take both as they are.
        string dir = TestTemp.NewDir("att-relay-sitekey-");
        using var site = new DeviceSigningKeys(dir, new EphemeralDataProtectionProvider(), NullLogger<DeviceSigningKeys>.Instance);
        File.Copy(Path.Combine(dir, DeviceSigningKeys.PublicFileName), _h.KeyPath, overwrite: true);
        File.SetLastWriteTimeUtc(_h.KeyPath, DateTime.UtcNow.AddMinutes(1));   // the relay notices a changed file

        string token = site.IssueAccessToken("user-77", "dev22charsABCDEFGHIJKL", "Cody", true, _h.Time.Now);

        Assert.Equal(HttpStatusCode.OK, await Session(token));
        Assert.Equal(HttpStatusCode.Unauthorized, await Session(_h.Token()));   // the old test key is gone
    }

    [Fact]
    public async Task With_no_key_file_every_token_is_refused_and_health_says_degraded()
    {
        using var host = new RelayTestHost(writeKey: false);
        using var client = host.Client();

        var resp = await client.SendAsync(RelayTestHost.Get("/relay/v1/session", host.Token()));
        var health = await client.GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
    }

    // ── health ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Health_needs_no_token_and_says_nothing_secret()
    {
        foreach (var path in new[] { "/healthz", "/relay/v1/healthz" })
        {
            var resp = await _client.GetAsync(path);
            string body = await resp.Content.ReadAsStringAsync();

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Equal("{\"status\":\"ok\"}", body);
            Assert.DoesNotContain(RelayTestHost.Secret, body);
            Assert.DoesNotContain(RelayTestHost.Kid, body);
            Assert.DoesNotContain(_h.Dir, body);
            Assert.All(resp.Headers.Select(h => h.Key), k => Assert.DoesNotContain("Server", k, StringComparison.OrdinalIgnoreCase));
        }
    }

    // ── the internal path ───────────────────────────────────────────────────────

    [Fact]
    public async Task A_signed_notice_is_accepted_and_records_the_revoke()
    {
        var resp = await Send(_h.Notice(RelayTestHost.RevokeBody("user-9")));

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("{\"status\":\"recorded\"}", await resp.Content.ReadAsStringAsync());
        Assert.True(_h.Db.IsRevoked("user-9"));
        Assert.False(_h.Db.IsRevoked("user-8"));
        // S8 deletes the shares at once, so nothing is left waiting.
        Assert.DoesNotContain("user-9", _h.Db.RevokedUsersAwaitingShareDeletion());
    }

    [Fact]
    public async Task A_revoked_users_token_is_refused_afterwards()
    {
        string token = _h.Token("user-9");
        Assert.Equal(HttpStatusCode.OK, await Session(token));

        await Send(_h.Notice(RelayTestHost.RevokeBody("user-9")));

        Assert.Equal(HttpStatusCode.Unauthorized, await Session(token));
        Assert.Equal(HttpStatusCode.OK, await Session(_h.Token("user-10")));
    }

    [Fact]
    public async Task A_notice_with_no_signature_headers_is_refused()
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/internal/revoke-user")
        { Content = new StringContent(RelayTestHost.RevokeBody("user-9"), Encoding.UTF8, "application/json") };
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(req)).StatusCode);
        Assert.False(_h.Db.IsRevoked("user-9"));
    }

    [Fact]
    public async Task A_valid_access_token_is_no_substitute_for_the_signature()
    {
        var req = new HttpRequestMessage(HttpMethod.Post, "/internal/revoke-user")
        { Content = new StringContent(RelayTestHost.RevokeBody("user-9"), Encoding.UTF8, "application/json") };
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + _h.Token());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(req)).StatusCode);
        Assert.False(_h.Db.IsRevoked("user-9"));
    }

    [Fact]
    public async Task A_wrong_secret_or_a_signature_that_is_not_hex_is_refused()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(_h.Notice(RelayTestHost.RevokeBody("user-9"), secret: "another-secret-another-secret-another"))).StatusCode);
        var junk = _h.Notice(RelayTestHost.RevokeBody("user-9"));
        junk.Headers.Remove(RelayNotice.SignatureHeader);
        junk.Headers.Add(RelayNotice.SignatureHeader, new string('z', 64));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(junk)).StatusCode);
        var shortSig = _h.Notice(RelayTestHost.RevokeBody("user-9"));
        shortSig.Headers.Remove(RelayNotice.SignatureHeader);
        shortSig.Headers.Add(RelayNotice.SignatureHeader, "abcd");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(shortSig)).StatusCode);
        Assert.False(_h.Db.IsRevoked("user-9"));
    }

    [Fact]
    public async Task Changing_the_body_the_number_or_the_kind_after_signing_is_refused()
    {
        string body = RelayTestHost.RevokeBody("user-9");

        var otherBody = _h.Notice(body);
        otherBody.Content = new StringContent(RelayTestHost.RevokeBody("user-8"), Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(otherBody)).StatusCode);

        var otherNumber = _h.Notice(body, noticeId: "7");
        otherNumber.Headers.Remove(RelayNotice.NoticeHeader);
        otherNumber.Headers.Add(RelayNotice.NoticeHeader, "8");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(otherNumber)).StatusCode);

        // Signed as one kind and posted to another path.
        var otherKind = _h.Notice(body);
        otherKind.RequestUri = new Uri("/internal/takedown", UriKind.Relative);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(otherKind)).StatusCode);

        Assert.False(_h.Db.IsRevoked("user-9"));
        Assert.False(_h.Db.IsRevoked("user-8"));
    }

    [Fact]
    public async Task A_notice_with_an_old_or_future_timestamp_is_refused_but_a_small_drift_is_not()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(_h.Notice(RelayTestHost.RevokeBody("user-1"), noticeId: "1", stampOffsetSeconds: -301))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(_h.Notice(RelayTestHost.RevokeBody("user-2"), noticeId: "2", stampOffsetSeconds: 301))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(_h.Notice(RelayTestHost.RevokeBody("user-3"), noticeId: "3", stampOffsetSeconds: -290))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(_h.Notice(RelayTestHost.RevokeBody("user-4"), noticeId: "4", stampOffsetSeconds: 290))).StatusCode);
        Assert.False(_h.Db.IsRevoked("user-1"));
        Assert.False(_h.Db.IsRevoked("user-2"));
    }

    [Fact]
    public async Task A_signed_notice_replayed_exactly_is_refused_for_as_long_as_its_timestamp_would_pass()
    {
        var first = _h.Notice(RelayTestHost.RevokeBody("user-9"));
        string sig = first.Headers.GetValues(RelayNotice.SignatureHeader).Single();
        Assert.Equal(HttpStatusCode.OK, (await Send(first)).StatusCode);

        // The identical request again (same number, timestamp and signature).
        var again = _h.Notice(RelayTestHost.RevokeBody("user-9"));
        Assert.Equal(sig, again.Headers.GetValues(RelayNotice.SignatureHeader).Single());
        var resp = await Send(again);

        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        // Still refused a little later, inside the window.
        _h.Time.Now += TimeSpan.FromSeconds(200);
        var late = _h.Notice(RelayTestHost.RevokeBody("user-9"), stampOffsetSeconds: -200);
        Assert.Equal(sig, late.Headers.GetValues(RelayNotice.SignatureHeader).Single());
        Assert.Equal(HttpStatusCode.Conflict, (await Send(late)).StatusCode);
    }

    [Fact]
    public async Task A_replay_is_remembered_across_a_relay_restart()
    {
        var first = _h.Notice(RelayTestHost.RevokeBody("user-9"));
        Assert.Equal(HttpStatusCode.OK, (await Send(first)).StatusCode);

        using var restarted = _h.Restart();
        using var client = restarted.CreateClient();
        var replay = _h.Notice(RelayTestHost.RevokeBody("user-9"));
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(replay)).StatusCode);
    }

    [Fact]
    public async Task The_websites_own_resend_of_a_notice_is_answered_as_done_not_as_a_replay()
    {
        string body = RelayTestHost.RevokeBody("user-9");
        Assert.Equal(HttpStatusCode.OK, (await Send(_h.Notice(body, noticeId: "12"))).StatusCode);

        _h.Time.Now += TimeSpan.FromSeconds(30);   // the website retries after 30 s, with a fresh timestamp
        var resend = await Send(_h.Notice(body, noticeId: "12"));

        Assert.Equal(HttpStatusCode.OK, resend.StatusCode);
        Assert.Equal("{\"status\":\"duplicate\"}", await resend.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_reused_notice_number_with_different_content_is_not_swallowed_as_a_resend()
    {
        // If the website's database were ever reset its numbers would start again; a new notice must still count.
        Assert.Equal(HttpStatusCode.OK, (await Send(_h.Notice(RelayTestHost.RevokeBody("user-1"), noticeId: "5"))).StatusCode);
        _h.Time.Now += TimeSpan.FromSeconds(1);
        var resp = await Send(_h.Notice(RelayTestHost.RevokeBody("user-2"), noticeId: "5"));

        Assert.Equal("{\"status\":\"recorded\"}", await resp.Content.ReadAsStringAsync());
        Assert.True(_h.Db.IsRevoked("user-2"));
    }

    [Theory]
    [InlineData("X-Forwarded-For", "203.0.113.9")]
    [InlineData("X-Forwarded-Proto", "https")]
    [InlineData("X-Forwarded-Host", "example.test")]
    [InlineData("Forwarded", "for=203.0.113.9")]
    [InlineData("X-Real-IP", "203.0.113.9")]
    [InlineData("x-real-ip", "203.0.113.9")]
    public async Task Any_proxy_header_refuses_an_otherwise_perfect_notice(string header, string value)
    {
        var good = _h.Notice(RelayTestHost.RevokeBody("user-9"));
        good.Headers.TryAddWithoutValidation(header, value);

        var resp = await Send(good);

        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        Assert.False(_h.Db.IsRevoked("user-9"));
        // The same notice without it is fine, so it was the header and nothing else.
        Assert.Equal(HttpStatusCode.OK, (await Send(_h.Notice(RelayTestHost.RevokeBody("user-9")))).StatusCode);
    }

    [Fact]
    public async Task The_proxy_header_refusal_covers_every_internal_path_and_method()
    {
        foreach (var (method, path) in new[] { ("GET", "/internal/shares/abc"), ("POST", "/internal/takedown"), ("GET", "/internal"), ("POST", "/internal/revoke-user") })
        {
            var req = new HttpRequestMessage(new HttpMethod(method), path);
            req.Headers.TryAddWithoutValidation("X-Forwarded-For", "203.0.113.9");
            Assert.Equal(HttpStatusCode.Forbidden, (await Send(req)).StatusCode);
        }
    }

    [Fact]
    public async Task A_signed_notice_of_a_kind_the_relay_does_not_know_is_not_found_and_a_get_is_refused()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Send(_h.Notice("{}", kind: "launch-missiles"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Send(new HttpRequestMessage(HttpMethod.Get, "/internal/revoke-user"))).StatusCode);
    }

    [Fact]
    public async Task A_signed_notice_with_a_body_that_is_not_a_revoke_is_a_bad_request()
    {
        foreach (var body in new[] { "{}", "[]", "not json", "{\"userId\":5,\"deleteShares\":true}", "{\"userId\":\"a b\",\"deleteShares\":true}", "{\"userId\":\"u\"}" })
        {
            _h.Time.Now += TimeSpan.FromSeconds(1);
            Assert.Equal(HttpStatusCode.BadRequest, (await Send(_h.Notice(body, noticeId: "20"))).StatusCode);
        }
    }

    [Fact]
    public async Task An_oversize_body_is_refused_before_it_is_checked()
    {
        var resp = await Send(_h.Notice(new string('x', RelayNotice.MaxBodyBytes + 1)));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
    }

    [Fact]
    public async Task With_no_secret_or_a_short_one_the_internal_path_is_off()
    {
        foreach (var secret in new string?[] { null, "short" })
        {
            using var host = new RelayTestHost(secret);
            using var client = host.Client();
            var resp = await client.SendAsync(host.Notice(RelayTestHost.RevokeBody("user-9"), secret: secret ?? "none"));
            Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
            Assert.False(host.Db.IsRevoked("user-9"));
        }
    }

    // ── the website's real sender talking to the real relay ─────────────────────

    [Fact]
    public async Task The_websites_outbox_service_delivers_a_notice_the_relay_accepts()
    {
        string dir = TestTemp.NewDir("att-relay-outbox-");
        using var services = new ServiceCollection()
            .AddDbContext<AuthDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(dir, "auth.db")}"))
            .BuildServiceProvider();
        long id;
        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            AuthDbSchema.BringUpToDate(db);
            var row = new RelayOutboxRow
            {
                Kind = RelayNotice.RevokeUser,
                Payload = JsonSerializer.Serialize(new { userId = "user-55", deleteShares = true }),
                CreatedUtc = _h.Time.Now,
            };
            db.RelayOutbox.Add(row);
            db.SaveChanges();
            id = row.Id;
        }
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Relay:InternalUrl"] = "http://relay.test", ["Relay:InternalSecret"] = RelayTestHost.Secret,
        }).Build();
        var service = new RelayOutboxService(services.GetRequiredService<IServiceScopeFactory>(), cfg,
            NullLogger<RelayOutboxService>.Instance, _h.Time, _h.Factory.Server.CreateHandler());

        int accepted = await service.DeliverDueAsync();

        Assert.Equal(1, accepted);
        Assert.True(_h.Db.IsRevoked("user-55"));
        using (var scope = services.CreateScope())
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<AuthDbContext>().RelayOutbox.AsNoTracking().Single(o => o.Id == id).SentUtc);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    [Fact]
    public async Task The_outbox_service_with_the_wrong_secret_is_refused_and_keeps_the_notice()
    {
        string dir = TestTemp.NewDir("att-relay-outbox-");
        using var services = new ServiceCollection()
            .AddDbContext<AuthDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(dir, "auth.db")}"))
            .BuildServiceProvider();
        using (var scope = services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            AuthDbSchema.BringUpToDate(db);
            db.RelayOutbox.Add(new RelayOutboxRow { Kind = RelayNotice.RevokeUser, Payload = RelayTestHost.RevokeBody("user-56"), CreatedUtc = _h.Time.Now });
            db.SaveChanges();
        }
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Relay:InternalUrl"] = "http://relay.test", ["Relay:InternalSecret"] = "a-different-secret-a-different-secret",
        }).Build();
        var service = new RelayOutboxService(services.GetRequiredService<IServiceScopeFactory>(), cfg,
            NullLogger<RelayOutboxService>.Instance, _h.Time, _h.Factory.Server.CreateHandler());

        Assert.Equal(0, await service.DeliverDueAsync());
        Assert.False(_h.Db.IsRevoked("user-56"));
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    // ── logs ────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Neither_the_secret_nor_a_token_nor_a_signature_nor_a_body_reaches_a_log()
    {
        string goodToken = _h.Token("log-user-1");
        var expired = _h.Payload("log-user-2"); expired["exp"] = _h.Time.Now.ToUnixTimeSeconds() - 100; expired["iat"] = expired["exp"]!.GetValue<long>() - 600;
        string badToken = _h.Sign(expired);
        var sent = new List<HttpRequestMessage>
        {
            RelayTestHost.Get("/relay/v1/session", goodToken),
            RelayTestHost.Get("/relay/v1/session", badToken),
            RelayTestHost.Get("/relay/v1/session", "garbage.garbage"),
            _h.Notice(RelayTestHost.RevokeBody("log-user-3"), noticeId: "31"),
            _h.Notice(RelayTestHost.RevokeBody("log-user-3"), noticeId: "31"),                       // a replay
            _h.Notice(RelayTestHost.RevokeBody("log-user-4"), secret: "another-secret-another-secret-another", noticeId: "32"),   // bad HMAC
            _h.Notice(RelayTestHost.RevokeBody("log-user-5"), noticeId: "33", stampOffsetSeconds: -1000),   // stale
        };
        var proxied = _h.Notice(RelayTestHost.RevokeBody("log-user-6"), noticeId: "34");
        proxied.Headers.TryAddWithoutValidation("X-Forwarded-For", "203.0.113.77");
        sent.Add(proxied);

        var secrets = new List<string> { RelayTestHost.Secret, goodToken, badToken, "203.0.113.77", "log-user-3", "log-user-4", "log-user-6" };
        foreach (var req in sent)
        {
            if (req.Headers.TryGetValues(RelayNotice.SignatureHeader, out var sigs)) secrets.AddRange(sigs);
            if (req.Headers.TryGetValues(RelayNotice.TimestampHeader, out _)) { /* a timestamp is not secret */ }
            await Send(req);
        }
        await _client.GetAsync("/healthz");

        string logs = _h.Logs.Text;
        Assert.Contains("refused", logs);   // the log is not empty, so the absence below means something
        Assert.Contains("recorded", logs);
        foreach (var s in secrets.Distinct())
            Assert.DoesNotContain(s, logs);
    }
}
