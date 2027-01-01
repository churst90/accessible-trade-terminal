using AccessibleTrader.Relay;
using AccessibleTrader.Sharing.Contracts;

// The sharing relay. A separate process from the website; see AccessibleTrader.Relay.csproj.
// It listens on a loopback address only (the public proxy forwards /relay/v1/ to it; /internal/ is
// reached only by the website, directly), and never opens the website's account database.
var builder = WebApplication.CreateBuilder(args);

var options = RelayOptions.From(builder.Configuration);
if (builder.Configuration["urls"] == null && builder.Configuration["ASPNETCORE_URLS"] == null
    && !builder.Configuration.GetSection("Kestrel:Endpoints").Exists())
    builder.WebHost.UseUrls($"http://127.0.0.1:{options.Port}");

// The framework's request log prints the whole URL, and a share link's id is in it: keep it to warnings.
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.Services.AddSingleton(options);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RelayDb>();
builder.Services.AddSingleton<TokenKeyStore>();
builder.Services.AddSingleton<ShareRooms>();

var app = builder.Build();

// Protocol pings every 20 s keep the sockets alive through the proxy (its read timeout is an hour).
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

app.Use(async (ctx, next) => { await InternalNotices.Middleware(ctx, () => next()); });
app.Use(async (ctx, next) => { await AccessTokenAuth.Middleware(ctx, () => next()); });

// Says only whether the relay is up. 503 when it has no token key to check tokens with.
app.MapGet("/healthz", HealthBody);
app.MapGet("/relay/v1/healthz", HealthBody);

// Who the presented token belongs to, for the app to ask "can I share?". Name and eligibility only.
app.MapGet("/relay/v1/session", (HttpContext ctx) =>
{
    var c = AccessTokenAuth.ClaimsOf(ctx)!;
    return Results.Json(new { name = c.Name, eligible = c.Name != null && c.EmailConfirmed });
});

ShareEndpoints.Map(app);

// Built now, not on first use, so a restart clears the online marks and finishes any pending share deletion.
app.Services.GetRequiredService<ShareRooms>();

app.Run();

static IResult HealthBody(TokenKeyStore keys) =>
    keys.HasKey ? Results.Json(new { status = "ok" }) : Results.Json(new { status = "degraded" }, statusCode: 503);

/// <summary>The marker the tests start the relay with (the generated Program class is internal).</summary>
public sealed class RelayEntryPoint { }
