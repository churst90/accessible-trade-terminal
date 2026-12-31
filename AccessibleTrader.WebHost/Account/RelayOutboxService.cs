using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// Delivers the notices in <c>RelayOutbox</c> (a user's devices signed out, an account deleted) to the
    /// relay, and keeps trying until the relay says it has them. Idle until <c>Relay:InternalUrl</c> and
    /// <c>Relay:InternalSecret</c> are both set, so a site with no relay does nothing and the rows wait.
    ///
    /// <para>
    /// Each notice is one POST to <c>{InternalUrl}/internal/{kind}</c> with the row's JSON as the body.
    /// It carries <c>X-Att-Notice</c> (the row id, so the relay can ignore a repeat), <c>X-Att-Timestamp</c>
    /// (unix seconds) and <c>X-Att-Signature</c>, the lower-case hex HMAC-SHA256 of
    /// <see cref="SignedText"/> under the secret. Any 2xx answer marks the row <c>SentUtc</c>. Anything else,
    /// or no answer, leaves it and tries again later: 30 seconds, doubling each time, never more than an hour
    /// apart. The attempt counts live in memory; a restart tries every waiting row again at once.
    /// </para>
    ///
    /// <para>The secret is never logged, and neither is a notice's body.</para>
    /// </summary>
    public sealed class RelayOutboxService : BackgroundService
    {
        public const string RevokeUserKind = "revoke-user";
        public static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(30);
        public static readonly TimeSpan LongestRetry = TimeSpan.FromHours(1);
        private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(15);

        private readonly IServiceScopeFactory _scopes;
        private readonly IConfiguration _config;
        private readonly TimeProvider _time;
        private readonly ILogger<RelayOutboxService> _log;
        private readonly HttpClient _http;
        private readonly Dictionary<long, (int Failures, DateTimeOffset Next)> _backoff = new();
        private bool _warnedNoSecret;

        public RelayOutboxService(
            IServiceScopeFactory scopes, IConfiguration config, ILogger<RelayOutboxService> log,
            TimeProvider? time = null, HttpMessageHandler? handler = null)
        {
            _scopes = scopes; _config = config; _log = log;
            _time = time ?? TimeProvider.System;
            _http = handler == null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
            _http.Timeout = TimeSpan.FromSeconds(10);
        }

        /// <summary>What the signature covers: the timestamp, the kind and the body, one to a line.</summary>
        public static string SignedText(string timestamp, string kind, string body) => timestamp + "\n" + kind + "\n" + body;

        public static string Sign(string secret, string timestamp, string kind, string body) =>
            Convert.ToHexString(HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(SignedText(timestamp, kind, body)))).ToLowerInvariant();

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try { await DeliverDueAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { _log.LogWarning(ex, "Relay notice delivery pass failed."); }
                try { await Task.Delay(PollEvery, _time, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }

        /// <summary>
        /// One pass: sends every unsent notice that is due. Returns how many the relay accepted. Does nothing
        /// when the relay is not configured.
        /// </summary>
        public async Task<int> DeliverDueAsync(CancellationToken ct = default)
        {
            string? url = _config["Relay:InternalUrl"];
            if (string.IsNullOrWhiteSpace(url)) return 0;
            string? secret = _config["Relay:InternalSecret"];
            if (string.IsNullOrEmpty(secret))
            {
                if (!_warnedNoSecret) { _warnedNoSecret = true; _log.LogWarning("Relay:InternalUrl is set but Relay:InternalSecret is not; relay notices wait."); }
                return 0;
            }

            using var scope = _scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            var now = _time.GetUtcNow();
            var unsent = (await db.RelayOutbox.Where(o => o.SentUtc == null).ToListAsync(ct)).OrderBy(o => o.Id).ToList();

            int accepted = 0;
            foreach (var row in unsent)
            {
                if (_backoff.TryGetValue(row.Id, out var b) && b.Next > now) continue;
                if (await SendAsync(url.TrimEnd('/'), secret, row, now, ct))
                {
                    row.SentUtc = _time.GetUtcNow();
                    await db.SaveChangesAsync(ct);
                    _backoff.Remove(row.Id);
                    accepted++;
                }
                else
                {
                    int failures = (_backoff.TryGetValue(row.Id, out var prev) ? prev.Failures : 0) + 1;
                    var wait = TimeSpan.FromTicks(Math.Min(LongestRetry.Ticks, FirstRetry.Ticks << Math.Min(failures - 1, 20)));
                    _backoff[row.Id] = (failures, now + wait);
                }
            }
            return accepted;
        }

        private async Task<bool> SendAsync(string baseUrl, string secret, RelayOutboxRow row, DateTimeOffset now, CancellationToken ct)
        {
            string stamp = now.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/internal/{row.Kind}")
            {
                Content = new StringContent(row.Payload, Encoding.UTF8, "application/json"),
            };
            req.Headers.Add("X-Att-Notice", row.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            req.Headers.Add("X-Att-Timestamp", stamp);
            req.Headers.Add("X-Att-Signature", Sign(secret, stamp, row.Kind, row.Payload));
            try
            {
                using var resp = await _http.SendAsync(req, ct);
                if (resp.IsSuccessStatusCode) return true;
                _log.LogWarning("Relay refused notice {Id} ({Kind}) with status {Status}; it will be tried again.", row.Id, row.Kind, (int)resp.StatusCode);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                _log.LogWarning("Relay notice {Id} ({Kind}) did not get through ({Type}); it will be tried again.", row.Id, row.Kind, ex.GetType().Name);
            }
            return false;
        }
    }
}
