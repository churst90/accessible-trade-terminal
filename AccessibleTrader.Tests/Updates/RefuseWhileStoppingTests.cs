using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using AccessibleTrader.WebHost.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// With a tab open, every stop of the server (Exit, Ctrl+C, an update's restart) took the host's
/// full 30 second shutdown timeout. SignalR closes the tab's session when the stop begins, the tab
/// reconnects at once, and Kestrel then waited for the new session. The terminal now turns
/// requests away once the stop has begun.
///
/// A real Kestrel server on a loopback port, as in the terminal: sessions open when the stop
/// begins are closed (as SignalR does), the client reconnects as soon as its session drops (as a
/// Blazor tab does), and other stopping work leaves time for the reconnect to arrive (as the
/// terminal's services do; the log of a real stop shows the reconnect getting in).
/// </summary>
public sealed class RefuseWhileStoppingTests
{
    private static readonly TimeSpan HostTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_tab_that_reconnects_while_the_server_stops_does_not_hold_the_stop()
    {
        var builder = WebApplication.CreateSlimBuilder();
        // The test folder's appsettings name the terminal's own port; this server takes any free one.
        builder.Configuration.Sources.Clear();
        builder.Configuration.AddInMemoryCollection();
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = HostTimeout);
        builder.Logging.ClearProviders();
        await using var app = builder.Build();

        var stopping = app.Lifetime.ApplicationStopping;
        // Registered first, so it runs last: the rest of the terminal still stopping.
        stopping.Register(() => Thread.Sleep(1000));
        var sessions = new ConcurrentDictionary<WebSocket, bool>();
        var opened = 0;
        stopping.Register(() => { foreach (var s in sessions.Keys) s.Abort(); });

        app.UseMiddleware<RefuseWhileStopping>();
        app.UseWebSockets();
        app.Map("/session", async (HttpContext ctx) =>
        {
            using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
            sessions[socket] = true;
            Interlocked.Increment(ref opened);
            try { await socket.ReceiveAsync(new byte[16], CancellationToken.None); }
            catch (WebSocketException) { }
            catch (OperationCanceledException) { }
            sessions.TryRemove(socket, out _);
        });
        await app.StartAsync();
        var url = new Uri(app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.First().Replace("http", "ws") + "/session");

        var refusedWith = new ConcurrentBag<System.Net.HttpStatusCode>();
        using var end = new CancellationTokenSource();
        var tab = Task.Run(async () =>
        {
            while (!end.IsCancellationRequested)
            {
                using var ws = new ClientWebSocket();
                ws.Options.CollectHttpResponseDetails = true;
                try
                {
                    await ws.ConnectAsync(url, end.Token);
                    await ws.ReceiveAsync(new byte[16], end.Token);
                }
                catch (Exception) when (!end.IsCancellationRequested)
                {
                    if (ws.HttpStatusCode != 0 && ws.HttpStatusCode != System.Net.HttpStatusCode.SwitchingProtocols)
                        refusedWith.Add(ws.HttpStatusCode);
                }
                catch (Exception) { }
            }
        });
        for (var i = 0; i < 200 && Volatile.Read(ref opened) == 0; i++) await Task.Delay(25);
        Assert.Equal(1, Volatile.Read(ref opened));

        var clock = Stopwatch.StartNew();
        await app.StopAsync();
        clock.Stop();
        end.Cancel();
        await tab;

        // The reconnect reached the server; without that this test proves nothing.
        Assert.Contains(System.Net.HttpStatusCode.ServiceUnavailable, refusedWith);
        Assert.Equal(1, Volatile.Read(ref opened));
        Assert.True(clock.Elapsed < HostTimeout / 2, $"The stop took {clock.Elapsed.TotalSeconds:F1} s.");
    }

    [Fact]
    public async Task Requests_before_the_stop_go_through()
    {
        using var stoppingSource = new CancellationTokenSource();
        var lifetime = Substitute.For<IHostApplicationLifetime>();
        lifetime.ApplicationStopping.Returns(stoppingSource.Token);
        var reached = 0;
        var middleware = new RefuseWhileStopping(_ => { reached++; return Task.CompletedTask; }, lifetime);

        var before = new DefaultHttpContext();
        await middleware.InvokeAsync(before);
        stoppingSource.Cancel();
        var after = new DefaultHttpContext();
        await middleware.InvokeAsync(after);

        Assert.Equal(1, reached);
        Assert.Equal(StatusCodes.Status200OK, before.Response.StatusCode);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, after.Response.StatusCode);
    }
}
