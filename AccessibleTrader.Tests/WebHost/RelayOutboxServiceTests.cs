using System.Net;
using System.Security.Cryptography;
using System.Text;
using AccessibleTrader.WebHost.Account;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Tests.WebHost
{
    /// <summary>
    /// The notices for the relay (a user's devices signed out, an account deleted). A fake handler stands in for the relay (the
    /// round trip to the real relay is in RelaySkeletonTests): what is checked is that a notice is sent once it can be,
    /// signed, kept until accepted, retried with a growing wait, and that nothing secret is logged.
    /// </summary>
    public sealed class RelayOutboxServiceTests : IDisposable
    {
        private const string Secret = "relay-shared-secret-for-tests";
        private readonly string _dir = TestTemp.NewDir("att-outbox-");
        private readonly ServiceProvider _services;
        private readonly Clock _clock = new();
        private readonly FakeRelay _relay = new();
        private readonly LogSink _logs = new();

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = new(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);
            public override DateTimeOffset GetUtcNow() => Now;
        }

        private sealed class FakeRelay : HttpMessageHandler
        {
            public List<(HttpRequestMessage Request, string Body)> Calls { get; } = new();
            public Func<HttpRequestMessage, HttpResponseMessage> Reply { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Calls.Add((request, await request.Content!.ReadAsStringAsync(ct)));
                return Reply(request);
            }
        }

        private sealed class LogSink : ILoggerProvider, ILogger<RelayOutboxService>
        {
            public List<string> Lines { get; } = new();
            public ILogger CreateLogger(string categoryName) => this;
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> f) =>
                Lines.Add(f(state, ex) + (ex?.ToString() ?? ""));
            public void Dispose() { }
        }

        public RelayOutboxServiceTests()
        {
            _services = new ServiceCollection()
                .AddDbContext<AuthDbContext>(o => o.UseSqlite($"Data Source={Path.Combine(_dir, "auth.db")}"))
                .BuildServiceProvider();
            using var scope = _services.CreateScope();
            AuthDbSchema.BringUpToDate(scope.ServiceProvider.GetRequiredService<AuthDbContext>());
        }

        public void Dispose()
        {
            _services.Dispose();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(_dir, recursive: true); } catch { }
        }

        private RelayOutboxService Service(string? url = "https://relay.test", string? secret = Secret)
        {
            var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Relay:InternalUrl"] = url, ["Relay:InternalSecret"] = secret,
            }).Build();
            return new RelayOutboxService(_services.GetRequiredService<IServiceScopeFactory>(), cfg, _logs, _clock, _relay);
        }

        private long Queue(string kind = "revoke-user", string payload = "{\"userId\":\"u1\",\"deleteShares\":true}")
        {
            using var scope = _services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            var row = new RelayOutboxRow { Kind = kind, Payload = payload, CreatedUtc = _clock.Now };
            db.RelayOutbox.Add(row);
            db.SaveChanges();
            return row.Id;
        }

        private DateTimeOffset? SentOf(long id)
        {
            using var scope = _services.CreateScope();
            return scope.ServiceProvider.GetRequiredService<AuthDbContext>().RelayOutbox.AsNoTracking().Single(o => o.Id == id).SentUtc;
        }

        [Fact]
        public async Task With_no_relay_address_nothing_is_sent_and_the_notice_waits()
        {
            long id = Queue();

            Assert.Equal(0, await Service(url: null).DeliverDueAsync());
            Assert.Equal(0, await Service(url: "  ").DeliverDueAsync());

            Assert.Empty(_relay.Calls);
            Assert.Null(SentOf(id));
        }

        [Fact]
        public async Task With_an_address_but_no_secret_nothing_is_sent_and_one_warning_is_logged()
        {
            long id = Queue();
            var service = Service(secret: null);

            await service.DeliverDueAsync();
            await service.DeliverDueAsync();

            Assert.Empty(_relay.Calls);
            Assert.Null(SentOf(id));
            Assert.Single(_logs.Lines);
        }

        [Fact]
        public async Task A_notice_is_posted_to_the_relay_signed_and_then_marked_sent()
        {
            string payload = "{\"userId\":\"u1\",\"deleteShares\":true}";
            long id = Queue(payload: payload);

            int sent = await Service("https://relay.test/").DeliverDueAsync();

            Assert.Equal(1, sent);
            var (req, body) = Assert.Single(_relay.Calls);
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("https://relay.test/internal/revoke-user", req.RequestUri!.ToString());
            Assert.Equal(payload, body);
            Assert.Equal("application/json", req.Content!.Headers.ContentType!.MediaType);
            Assert.Equal(id.ToString(), req.Headers.GetValues("X-Att-Notice").Single());
            string stamp = req.Headers.GetValues("X-Att-Timestamp").Single();
            Assert.Equal(_clock.Now.ToUnixTimeSeconds().ToString(), stamp);
            string expected = Convert.ToHexString(HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes("att-notice-v1\n" + id + "\n" + stamp + "\nrevoke-user\n" + payload))).ToLowerInvariant();
            Assert.Equal(expected, req.Headers.GetValues("X-Att-Signature").Single());
            Assert.Equal(_clock.Now, SentOf(id));
        }

        [Fact]
        public async Task A_sent_notice_is_never_sent_again()
        {
            Queue();
            var service = Service();
            await service.DeliverDueAsync();

            _clock.Now += TimeSpan.FromHours(3);
            Assert.Equal(0, await service.DeliverDueAsync());

            Assert.Single(_relay.Calls);
        }

        [Fact]
        public async Task A_refusal_keeps_the_notice_and_retries_after_a_growing_wait_capped_at_an_hour()
        {
            long id = Queue();
            _relay.Reply = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
            var service = Service();

            Assert.Equal(0, await service.DeliverDueAsync());                     // try 1
            Assert.Null(SentOf(id));
            _clock.Now += TimeSpan.FromSeconds(29);
            await service.DeliverDueAsync();
            Assert.Single(_relay.Calls);                                           // 29 s: too soon
            _clock.Now += TimeSpan.FromSeconds(1);
            await service.DeliverDueAsync();
            Assert.Equal(2, _relay.Calls.Count);                                   // 30 s: try 2, next wait 60 s
            _clock.Now += TimeSpan.FromSeconds(59);
            await service.DeliverDueAsync();
            Assert.Equal(2, _relay.Calls.Count);
            _clock.Now += TimeSpan.FromSeconds(1);
            await service.DeliverDueAsync();
            Assert.Equal(3, _relay.Calls.Count);                                   // 60 s: try 3
            for (int i = 0; i < 10; i++)                                           // keep failing until the cap
            {
                _clock.Now += TimeSpan.FromHours(1);
                await service.DeliverDueAsync();
            }
            int before = _relay.Calls.Count;
            _clock.Now += TimeSpan.FromMinutes(59);
            await service.DeliverDueAsync();
            Assert.Equal(before, _relay.Calls.Count);                              // never longer than an hour, never sooner
            _clock.Now += TimeSpan.FromMinutes(1);
            await service.DeliverDueAsync();
            Assert.Equal(before + 1, _relay.Calls.Count);

            _relay.Reply = _ => new HttpResponseMessage(HttpStatusCode.NoContent);
            _clock.Now += TimeSpan.FromHours(1);
            Assert.Equal(1, await service.DeliverDueAsync());
            Assert.Equal(_clock.Now, SentOf(id));
        }

        [Fact]
        public async Task A_relay_that_cannot_be_reached_is_retried_the_same_way()
        {
            long id = Queue();
            _relay.Reply = _ => throw new HttpRequestException("connection refused");
            var service = Service();

            Assert.Equal(0, await service.DeliverDueAsync());
            Assert.Null(SentOf(id));
            _relay.Reply = _ => new HttpResponseMessage(HttpStatusCode.OK);
            await service.DeliverDueAsync();
            Assert.Single(_relay.Calls);
            _clock.Now += RelayOutboxService.FirstRetry;
            Assert.Equal(1, await service.DeliverDueAsync());
            Assert.NotNull(SentOf(id));
        }

        [Fact]
        public async Task One_failing_notice_does_not_hold_back_the_next_and_they_go_in_order()
        {
            long first = Queue(payload: "{\"userId\":\"a\"}");
            long second = Queue(payload: "{\"userId\":\"b\"}");
            _relay.Reply = r => r.Headers.GetValues("X-Att-Notice").Single() == first.ToString()
                ? new HttpResponseMessage(HttpStatusCode.BadGateway) : new HttpResponseMessage(HttpStatusCode.OK);

            Assert.Equal(1, await Service().DeliverDueAsync());

            Assert.Null(SentOf(first));
            Assert.NotNull(SentOf(second));
            Assert.Equal(new[] { "{\"userId\":\"a\"}", "{\"userId\":\"b\"}" }, _relay.Calls.Select(c => c.Body));
        }

        [Fact]
        public async Task Neither_the_secret_nor_a_notices_body_is_ever_logged()
        {
            Queue(payload: "{\"userId\":\"secret-user-id\"}");
            _relay.Reply = _ => new HttpResponseMessage(HttpStatusCode.Forbidden);
            var service = Service();
            await service.DeliverDueAsync();
            _relay.Reply = _ => throw new HttpRequestException("boom " + Secret);
            _clock.Now += TimeSpan.FromMinutes(5);
            await service.DeliverDueAsync();

            Assert.NotEmpty(_logs.Lines);
            Assert.All(_logs.Lines, l => { Assert.DoesNotContain(Secret, l); Assert.DoesNotContain("secret-user-id", l); });
        }
    }
}
