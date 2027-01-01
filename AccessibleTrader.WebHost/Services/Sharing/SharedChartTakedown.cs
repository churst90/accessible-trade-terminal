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

        public static async Task<IResult> Handle(string shareId, HttpContext ctx, SharedChartHub hub,
            AccessibleTrader.WebHost.Account.AuthDbContext db, TimeProvider clock)
        {
            // Not found rather than forbidden: from outside, the endpoint does not exist.
            if (!IsLocal(ctx)) return Results.NotFound();
            if (AccessibleTrader.Core.Services.Sharing.SharedChartAddress.IsRelayId(shareId))
            {
                // A chart shared from the desktop app lives on the relay: the notice goes out through
                // the outbox, which keeps it until the relay has it. The relay tells its viewers.
                await QueueForRelayAsync(db, clock, shareId);
                return Results.Text("Taken down. The notice is on its way to the relay.\n");
            }
            return hub.TakeDown(shareId)
                ? Results.Text("Taken down. Its viewers were told.\n")
                : Results.NotFound("No chart is shared under that link.\n");
        }

        /// <summary>Queues the signed takedown notice for a relay share (body <c>{"shareId":"..."}</c>).</summary>
        public static async Task QueueForRelayAsync(AccessibleTrader.WebHost.Account.AuthDbContext db, TimeProvider clock, string shareId)
        {
            db.RelayOutbox.Add(new AccessibleTrader.WebHost.Account.RelayOutboxRow
            {
                Kind = AccessibleTrader.Sharing.Contracts.RelayNotice.Takedown,
                Payload = System.Text.Json.JsonSerializer.Serialize(new { shareId }),
                CreatedUtc = clock.GetUtcNow(),
            });
            await db.SaveChangesAsync();
        }
    }
}
