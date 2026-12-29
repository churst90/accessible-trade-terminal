using System.Net;
using Microsoft.AspNetCore.Http;

namespace AccessibleTrader.WebHost.Services.Sharing
{
    /// <summary>
    /// The admin's takedown (shared charts piece 6, P6f): <c>POST /admin/shares/{link}/takedown</c>,
    /// run with curl on the server itself. Viewers already watching are told at once, and the link
    /// cannot be shared again. Anything that came through nginx is refused, whatever address it
    /// claims: the proxy adds X-Forwarded-For, and the forwarded-headers step that reads it leaves
    /// X-Original-For behind, so a request from the internet never looks local here.
    /// </summary>
    public static class SharedChartTakedown
    {
        public const string Path = "/admin/shares/{shareId}/takedown";

        /// <summary>True only for a request made on the server itself, not through the proxy.</summary>
        public static bool IsLocal(HttpContext ctx) =>
            ctx.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip)
            && !ctx.Request.Headers.ContainsKey("X-Forwarded-For")
            && !ctx.Request.Headers.ContainsKey("X-Original-For")
            && !ctx.Request.Headers.ContainsKey("Forwarded");

        public static IResult Handle(string shareId, HttpContext ctx, SharedChartHub hub)
        {
            // Not found rather than forbidden: from outside, the endpoint does not exist.
            if (!IsLocal(ctx)) return Results.NotFound();
            return hub.TakeDown(shareId)
                ? Results.Text("Taken down. Its viewers were told.\n")
                : Results.NotFound("No chart is shared under that link.\n");
        }
    }
}
