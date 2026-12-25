using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// Closes each open websocket (a browser tab's session) as soon as the server starts
    /// stopping. Nothing else closes one: Kestrel waited for it until the host's 30 second
    /// shutdown timeout, so with a tab open Exit, Ctrl+C and an update's restart each took 30
    /// seconds (30.2 s measured, against 0.2 s with no tab), and the update's "did not close"
    /// sentence could be said while the server was still on its way out. The tab sees the
    /// connection drop, as it did at the end of the 30 seconds, and reconnects to the server that
    /// comes back.
    /// </summary>
    public sealed class SocketsCloseOnStop
    {
        private readonly RequestDelegate _next;
        private readonly IHostApplicationLifetime _lifetime;

        public SocketsCloseOnStop(RequestDelegate next, IHostApplicationLifetime lifetime)
        {
            _next = next;
            _lifetime = lifetime;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                await _next(context);
                return;
            }
            // Runs at once for a socket that opens after the stop has begun.
            using var _ = _lifetime.ApplicationStopping.Register(context.Abort);
            await _next(context);
        }
    }
}
