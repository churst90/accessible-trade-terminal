using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AccessibleTrader.Relay;
using AccessibleTrader.Sharing.Contracts;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AccessibleTrader.Tests.Relay;

/// <summary>
/// The relay started in-process (a test server, no socket), with a key file the way the website
/// publishes it, a fixed clock and every log line captured. Not a real network listener: nothing here
/// leaves the process.
/// </summary>
internal sealed class RelayTestHost : IDisposable
{
    public const string Secret = "relay-test-secret-0123456789abcdefABCDEF";
    public const string Kid = "ktest0123456";
    public static readonly DateTimeOffset Start = new(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);

    public sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = Start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public sealed class CapturedLogs : ILoggerProvider
    {
        private readonly object _gate = new();
        private readonly List<string> _lines = new();
        public string Text { get { lock (_gate) return string.Join("\n", _lines); } }
        public ILogger CreateLogger(string categoryName) => new Capture(this, categoryName);
        public void Dispose() { }

        private sealed class Capture(CapturedLogs owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> formatter)
            {
                var sb = new StringBuilder($"[{level}] {category}: {formatter(state, ex)}");
                // A secret passed as a template argument is in the state even when the message hides it.
                if (state is IEnumerable<KeyValuePair<string, object?>> kv)
                    foreach (var p in kv) sb.Append(" | ").Append(p.Key).Append('=').Append(p.Value);
                if (ex != null) sb.Append(" :: ").Append(ex);
                lock (owner._gate) owner._lines.Add(sb.ToString());
            }
        }
    }

    public readonly string Dir = TestTemp.NewDir("att-relay-");
    public readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    public readonly Clock Time = new();
    public readonly CapturedLogs Logs = new();
    public readonly string KeyPath;
    public readonly WebApplicationFactory<RelayEntryPoint> Factory;

    public RelayTestHost(string? secret = Secret, bool writeKey = true)
    {
        KeyPath = Path.Combine(Dir, "device-signing.pub.json");
        if (writeKey) File.WriteAllText(KeyPath, PublicJwk(Key, Kid));
        _secret = secret;
        Factory = Build();
    }

    private readonly string? _secret;

    /// <summary>A second relay over the same data folder, key file and clock: what a restart gives.</summary>
    public WebApplicationFactory<RelayEntryPoint> Restart() => Build();

    private WebApplicationFactory<RelayEntryPoint> Build()
    {
        string? secret = _secret;
        return new WebApplicationFactory<RelayEntryPoint>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Production");
            b.UseSetting("Relay:DataRoot", Path.Combine(Dir, "data"));
            b.UseSetting("Relay:TokenPublicKeyPath", KeyPath);
            if (secret != null) b.UseSetting("Relay:InternalSecret", secret);
            b.ConfigureTestServices(s => s.AddSingleton<TimeProvider>(Time));
            b.ConfigureLogging(l => { l.SetMinimumLevel(LogLevel.Trace); l.AddProvider(Logs); });
        });
    }

    public HttpClient Client() => Factory.CreateClient();
    public RelayDb Db => Factory.Services.GetRequiredService<RelayDb>();

    /// <summary>The key in the form the website publishes: one JWK with its kid.</summary>
    public static string PublicJwk(ECDsa key, string kid)
    {
        var p = key.ExportParameters(false);
        return new JsonObject
        {
            ["kid"] = kid, ["alg"] = "ES256", ["kty"] = "EC", ["crv"] = "P-256", ["use"] = "sig",
            ["x"] = Base64Url.EncodeToString(p.Q.X!), ["y"] = Base64Url.EncodeToString(p.Q.Y!),
        }.ToJsonString();
    }

    /// <summary>A payload that is good at <see cref="Time"/>.</summary>
    public JsonObject Payload(string sub = "user-1", string? name = "Cody") => new()
    {
        ["v"] = 1, ["kid"] = Kid, ["iss"] = DeviceAccessToken.Issuer, ["aud"] = DeviceAccessToken.Audience,
        ["sub"] = sub, ["dev"] = "dev22charsABCDEFGHIJKL", ["name"] = name, ["ev"] = true,
        ["scope"] = new JsonArray("share"),
        ["iat"] = Time.Now.ToUnixTimeSeconds(), ["exp"] = Time.Now.ToUnixTimeSeconds() + 600,
        ["jti"] = Guid.NewGuid().ToString("N"),
    };

    /// <summary>A good token for <paramref name="sub"/>, made with the same code the website uses.</summary>
    public string Token(string sub = "user-1", string? name = "Cody") =>
        DeviceAccessToken.Issue(Key, Kid, sub, "dev22charsABCDEFGHIJKL", name, true, [DeviceAccessToken.ShareScope], Time.Now);

    public string Sign(JsonObject payload, ECDsa? key = null) =>
        DeviceAccessToken.Sign(key ?? Key, Encoding.UTF8.GetBytes(payload.ToJsonString()));

    public static HttpRequestMessage Get(string path, string? bearer)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, path);
        if (bearer != null) req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bearer);
        return req;
    }

    /// <summary>A correctly signed notice, as the website would send it, at the host's clock.</summary>
    public HttpRequestMessage Notice(string body, string kind = RelayNotice.RevokeUser, string noticeId = "7",
        string? secret = Secret, long? stampOffsetSeconds = null)
    {
        string stamp = (Time.Now.ToUnixTimeSeconds() + (stampOffsetSeconds ?? 0)).ToString();
        var req = new HttpRequestMessage(HttpMethod.Post, RelayNotice.PathFor(kind))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        req.Headers.Add(RelayNotice.NoticeHeader, noticeId);
        req.Headers.Add(RelayNotice.TimestampHeader, stamp);
        req.Headers.Add(RelayNotice.SignatureHeader, RelayNotice.Sign(secret ?? "x", noticeId, stamp, kind, body));
        return req;
    }

    public static string RevokeBody(string userId, bool deleteShares = true) =>
        JsonSerializer.Serialize(new { userId, deleteShares });

    public void Dispose()
    {
        Factory.Dispose();
        Key.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Dir, recursive: true); } catch { }
    }
}
