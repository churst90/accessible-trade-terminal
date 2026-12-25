using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// Turns new requests away (503) once the server has started stopping. SignalR closes a
    /// tab's session when the stop begins, and the tab reconnects at once, while Kestrel is
    /// still listening. Nothing closed that second session, so Kestrel waited for it until the
    /// host's 30 second shutdown timeout: with a tab open, Exit, Ctrl+C and an update's restart
    /// each took 30 seconds (30.2 s measured, against 0.2 s with no tab), and the update's "did
    /// not close" sentence could be said while the server was still on its way out. Refused, the
    /// tab keeps retrying and reconnects to the server that comes back.
    /// </summary>
    public sealed class RefuseWhileStopping
    {
        private readonly RequestDelegate _next;
        private readonly IHostApplicationLifetime _lifetime;

        public RefuseWhileStopping(RequestDelegate next, IHostApplicationLifetime lifetime)
        {
            _next = next;
            _lifetime = lifetime;
        }

        public Task InvokeAsync(HttpContext context)
        {
            if (!_lifetime.ApplicationStopping.IsCancellationRequested)
                return _next(context);
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.Connection = "close";
            return Task.CompletedTask;
        }
    }
}
