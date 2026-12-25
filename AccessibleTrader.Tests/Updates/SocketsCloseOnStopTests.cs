using AccessibleTrader.WebHost.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// A tab's open session used to hold every stop of the server for the host's full 30 seconds,
/// so Exit and an update's restart waited that long and the update could say the terminal did
/// not close. The session is now closed when the stop begins.
/// </summary>
public sealed class SocketsCloseOnStopTests
{
    private sealed class Socket : IHttpWebSocketFeature
    {
        public bool IsWebSocketRequest { get; init; }
        public Task<System.Net.WebSockets.WebSocket> AcceptAsync(WebSocketAcceptContext context) => throw new NotSupportedException();
    }

    private sealed class Lifetime : IHttpRequestLifetimeFeature
    {
        public int Aborts;
        public CancellationToken RequestAborted { get; set; }
        public void Abort() => Aborts++;
    }

    private sealed class Rig
    {
        public readonly CancellationTokenSource Stopping = new();
        public readonly TaskCompletionSource Open = new();
        public readonly Lifetime Request = new();
        public readonly SocketsCloseOnStop Middleware;
        public readonly DefaultHttpContext Context = new();

        public Rig(bool socket)
        {
            var app = Substitute.For<IHostApplicationLifetime>();
            app.ApplicationStopping.Returns(Stopping.Token);
            Context.Features.Set<IHttpWebSocketFeature>(new Socket { IsWebSocketRequest = socket });
            Context.Features.Set<IHttpRequestLifetimeFeature>(Request);
            Middleware = new SocketsCloseOnStop(_ => Open.Task, app);
        }
    }

    [Fact]
    public async Task An_open_session_is_closed_when_the_server_starts_stopping()
    {
        var rig = new Rig(socket: true);
        var running = rig.Middleware.InvokeAsync(rig.Context);
        Assert.Equal(0, rig.Request.Aborts);

        rig.Stopping.Cancel();
        Assert.Equal(1, rig.Request.Aborts);
        rig.Open.SetResult();
        await running;
    }

    [Fact]
    public async Task A_session_that_opens_after_the_stop_began_is_closed_at_once()
    {
        var rig = new Rig(socket: true);
        rig.Stopping.Cancel();
        var running = rig.Middleware.InvokeAsync(rig.Context);
        Assert.Equal(1, rig.Request.Aborts);
        rig.Open.SetResult();
        await running;
    }

    [Fact]
    public async Task A_plain_request_finishes_on_its_own()
    {
        var rig = new Rig(socket: false);
        var running = rig.Middleware.InvokeAsync(rig.Context);
        rig.Stopping.Cancel();
        rig.Open.SetResult();
        await running;
        Assert.Equal(0, rig.Request.Aborts);
    }

    [Fact]
    public async Task A_session_that_has_ended_is_left_alone()
    {
        var rig = new Rig(socket: true);
        rig.Open.SetResult();
        await rig.Middleware.InvokeAsync(rig.Context);
        rig.Stopping.Cancel();
        Assert.Equal(0, rig.Request.Aborts);
    }
}
