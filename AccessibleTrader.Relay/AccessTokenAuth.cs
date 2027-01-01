using AccessibleTrader.Sharing.Contracts;

namespace AccessibleTrader.Relay
{
    /// <summary>
    /// Checks the bearer access token on every public (<c>/relay/v1/</c>) request except the health check.
    /// The token is the website's ES256 device access token; <see cref="DeviceAccessToken.Verify"/> does
    /// the work (signature against the published public keys, issuer, audience, expiry with 30 s of skew,
    /// lifetime). On top of that the relay refuses a token without the <c>share</c> scope and one whose
    /// account has been deleted. A refusal is always the same bare 401 (or 403 for a missing scope), and
    /// the reason goes to the log without the token.
    /// </summary>
    public static class AccessTokenAuth
    {
        public const string PublicPrefix = "/relay/v1/";
        public static readonly object ClaimsKey = new();

        public static bool Guards(PathString path) =>
            path.StartsWithSegments("/relay/v1", StringComparison.OrdinalIgnoreCase)
            && !path.Equals("/relay/v1/healthz", StringComparison.OrdinalIgnoreCase);

        public static async Task Middleware(HttpContext ctx, Func<Task> next)
        {
            if (!Guards(ctx.Request.Path)) { await next(); return; }

            var log = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("AccessibleTrader.Relay.Token");
            string? header = ctx.Request.Headers.Authorization.ToString();
            string? token = null;
            if (!string.IsNullOrEmpty(header) && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                token = header["Bearer ".Length..].Trim();

            var keys = ctx.RequestServices.GetRequiredService<TokenKeyStore>().Keys;
            var time = ctx.RequestServices.GetRequiredService<TimeProvider>();
            var claims = DeviceAccessToken.Verify(token, keys, time.GetUtcNow(), out string failure);
            if (claims == null)
            {
                log.LogInformation("Access token refused: {Reason}.", failure);
                await Refuse(ctx, 401);
                return;
            }
            if (ctx.RequestServices.GetRequiredService<RelayDb>().IsRevoked(claims.Subject))
            {
                log.LogInformation("Access token refused: account deleted.");
                await Refuse(ctx, 401);
                return;
            }
            if (!claims.Scope.Contains(DeviceAccessToken.ShareScope))
            {
                log.LogInformation("Access token refused: scope.");
                await Refuse(ctx, 403);
                return;
            }
            ctx.Items[ClaimsKey] = claims;
            await next();
        }

        public static DeviceAccessClaims? ClaimsOf(HttpContext ctx) => ctx.Items[ClaimsKey] as DeviceAccessClaims;

        private static async Task Refuse(HttpContext ctx, int status)
        {
            ctx.Response.StatusCode = status;
            if (status == 401) ctx.Response.Headers.WWWAuthenticate = "Bearer";
            ctx.Response.ContentType = "application/json";
            await ctx.Response.WriteAsync(status == 401 ? "{\"error\":\"unauthorized\"}" : "{\"error\":\"forbidden\"}");
        }
    }
}
