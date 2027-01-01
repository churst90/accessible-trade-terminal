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

        /// <summary>The owner's socket. Its token comes in the first message (so it stays out of logs and
        /// proxies' URLs), checked by <see cref="Check"/> in the socket handler, not by the header check.</summary>
        public const string OwnerSocketPath = "/relay/v1/owner";

        public static bool Guards(PathString path) =>
            path.StartsWithSegments("/relay/v1", StringComparison.OrdinalIgnoreCase)
            && !path.Equals("/relay/v1/healthz", StringComparison.OrdinalIgnoreCase)
            && !path.Equals(OwnerSocketPath, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Whether <paramref name="token"/> is good now: the signature and lifetime, an account that was not
        /// deleted, a device that did not sign out, and the share scope. On failure <paramref name="status"/>
        /// is 401 (or 403 for a missing scope); nothing about the reason leaves the relay but the log.
        /// </summary>
        public static DeviceAccessClaims? Check(IServiceProvider services, string? token, out int status)
        {
            status = 0;
            var log = services.GetRequiredService<ILoggerFactory>().CreateLogger("AccessibleTrader.Relay.Token");
            var keys = services.GetRequiredService<TokenKeyStore>().Keys;
            var time = services.GetRequiredService<TimeProvider>();
            var claims = DeviceAccessToken.Verify(token, keys, time.GetUtcNow(), out string failure);
            if (claims == null)
            {
                log.LogInformation("Access token refused: {Reason}.", failure);
                status = 401;
                return null;
            }
            var db = services.GetRequiredService<RelayDb>();
            if (db.IsRevoked(claims.Subject))
            {
                log.LogInformation("Access token refused: account deleted.");
                status = 401;
                return null;
            }
            if (db.IsDeviceRevoked(claims.DeviceId))
            {
                log.LogInformation("Access token refused: device signed out.");
                status = 401;
                return null;
            }
            if (!claims.Scope.Contains(DeviceAccessToken.ShareScope))
            {
                log.LogInformation("Access token refused: scope.");
                status = 403;
                return null;
            }
            return claims;
        }

        public static async Task Middleware(HttpContext ctx, Func<Task> next)
        {
            if (!Guards(ctx.Request.Path)) { await next(); return; }

            string? header = ctx.Request.Headers.Authorization.ToString();
            string? token = null;
            if (!string.IsNullOrEmpty(header) && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                token = header["Bearer ".Length..].Trim();

            var claims = Check(ctx.RequestServices, token, out int status);
            if (claims == null) { await Refuse(ctx, status); return; }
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
