using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// Desktop sign-in, the website's half (docs of the sharing plan, step 1). Browser flow (RFC 8252:
    /// authorization code, PKCE S256, loopback redirect): <c>GET /device/authorize</c> checks the
    /// request, sends the owner through sign-in if needed, and shows the Allow page (<c>Device.cshtml</c>).
    /// Typed-code flow (RFC 8628): <c>POST /api/device/code</c>, and the owner types the code on the
    /// same page. <c>POST /api/device/token</c> trades a code, a polled device code or a refresh token
    /// for an access token, and <c>POST /api/device/revoke</c> signs the app out. Answers use the OAuth
    /// error names. Secrets (codes, verifiers, tokens) are never logged; <see cref="Reference"/> is the
    /// only way one appears in a log, and it is a short fingerprint.
    /// </summary>
    public static class DeviceEndpoints
    {
        public const string AuthorizePath = "/device/authorize";
        public const string PagePath = "/device";
        public const string CodePath = "/api/device/code";
        public const string TokenPath = "/api/device/token";
        public const string RevokePath = "/api/device/revoke";
        public const string CallbackPath = "/account/callback";
        public const int AccessTokenSeconds = 600;

        public static void Map(IEndpointRouteBuilder app)
        {
            // Make the signing key now, not at the first request: "first start".
            app.ServiceProvider.GetRequiredService<DeviceSigningKeys>();

            // A browser GET; the owner must be signed in (an anonymous visitor goes to sign-in and comes back).
            app.MapGet(AuthorizePath, Authorize).RequireAuthorization();

            // The app, not a browser form: OAuth form posts with no cookie, so no antiforgery token can
            // exist. What protects them is that every secret they take is 128 to 256 random bits, single use.
            app.MapPost(CodePath, CodeAsync).AllowAnonymous().DisableAntiforgery();
            app.MapPost(TokenPath, TokenAsync).AllowAnonymous().DisableAntiforgery();
            app.MapPost(RevokePath, RevokeAsync).AllowAnonymous().DisableAntiforgery();
        }

        private static string Address(HttpContext ctx) => ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        /// <summary>A short fingerprint of a high-entropy secret, so a log line can be matched to a request without holding the secret.</summary>
        public static string Reference(string? secret) =>
            string.IsNullOrEmpty(secret) ? "none" : "ref-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)))[..8].ToLowerInvariant();

        // ── GET /device/authorize ──────────────────────────────────────────────────

        private static IResult Authorize(HttpContext ctx, DeviceAuthorizations auths)
        {
            ctx.Response.Headers.CacheControl = "no-store";
            var q = ctx.Request.Query;
            string pageBase = ctx.Request.PathBase + PagePath;

            string? host = DeviceAuthorizations.TryLoopback(q["redirect_host"].FirstOrDefault(), q["redirect_port"].FirstOrDefault(), out int port);
            string state = q["state"].FirstOrDefault() ?? "";
            string challenge = q["code_challenge"].FirstOrDefault() ?? "";
            string? method = q["code_challenge_method"].FirstOrDefault();
            string? userId = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (host == null || userId == null
                || !IsToken(state, 16, 128)
                || challenge.Length != 43 || !IsBase64Url(challenge)
                || (method != null && method != "S256"))
                return Results.Redirect(pageBase + "?problem=request");

            string? id = auths.BeginBrowser(userId,
                Clean(q["device_name"].FirstOrDefault(), DeviceSessionStore.DeviceNameMax, "Unnamed device"),
                Clean(q["platform"].FirstOrDefault(), DeviceSessionStore.PlatformMax, "Unknown"),
                host, port, state, challenge);
            if (id == null) return Results.Redirect(pageBase + "?problem=busy");
            return Results.Redirect(pageBase + "?request=" + Uri.EscapeDataString(id));
        }

        // ── POST /api/device/code ──────────────────────────────────────────────────

        private static async Task<IResult> CodeAsync(HttpContext ctx, DeviceAuthorizations auths, DeviceLimiters limits)
        {
            NoStore(ctx);
            if (!limits.Codes.TryTake(Address(ctx))) return Error("slow_down", "Too many sign-in codes asked for. Wait a few minutes.", 429);

            var form = await ReadForm(ctx);
            if (form == null) return Error("invalid_request", "Send the request as a form.");

            var started = auths.StartDevice(
                Clean(form["device_name"].FirstOrDefault(), DeviceSessionStore.DeviceNameMax, "Unnamed device"),
                Clean(form["platform"].FirstOrDefault(), DeviceSessionStore.PlatformMax, "Unknown"));
            if (started == null) return Error("temporarily_unavailable", "Too many sign-ins are waiting. Try again in a few minutes.", 503);

            string uri = $"{ctx.Request.Scheme}://{ctx.Request.Host}{ctx.Request.PathBase}{PagePath}";
            return Results.Json(new Dictionary<string, object?>
            {
                ["device_code"] = started.Value.DeviceCode,
                ["user_code"] = DeviceAuthorizations.Display(started.Value.UserCode),
                ["verification_uri"] = uri,
                ["expires_in"] = (int)DeviceAuthorizations.DeviceCodeLife.TotalSeconds,
                ["interval"] = DeviceAuthorizations.IntervalSeconds,
            });
        }

        // ── POST /api/device/token ─────────────────────────────────────────────────

        private static async Task<IResult> TokenAsync(
            HttpContext ctx, DeviceAuthorizations auths, DeviceSessionStore sessions, DeviceSigningKeys keys,
            DeviceLimiters limits, UserManager<AppUser> users, TimeProvider time, ILoggerFactory logs)
        {
            var log = logs.CreateLogger("AccessibleTrader.WebHost.Account.Device");
            NoStore(ctx);
            if (!limits.Tokens.TryTake(Address(ctx))) return Error("slow_down", "Too many requests. Wait a minute.", 429);

            var form = await ReadForm(ctx);
            if (form == null) return Error("invalid_request", "Send the request as a form.");
            string grant = form["grant_type"].FirstOrDefault() ?? "";

            IResult Refused(string error, string why, string? secret, int status = 400)
            {
                log.LogInformation("Device token request refused: {Grant} {Error} (credential {Ref}).", GrantLabel(grant), error, Reference(secret));
                return Error(error, why, status);
            }

            switch (grant)
            {
                case "authorization_code":
                {
                    string? code = form["code"].FirstOrDefault();
                    string? verifier = form["code_verifier"].FirstOrDefault();
                    var granted = auths.Redeem(code);
                    if (granted == null) return Refused("invalid_grant", "The sign-in code is wrong, used or expired.", code);
                    if (!VerifierMatches(verifier, granted.Challenge)) return Refused("invalid_grant", "The code verifier does not match.", code);
                    return await IssueNewAsync(ctx, sessions, keys, users, time, log, granted.UserId, granted.DeviceName, granted.Platform);
                }
                case "urn:ietf:params:oauth:grant-type:device_code" or "device_code":
                {
                    string? deviceCode = form["device_code"].FirstOrDefault();
                    var poll = auths.Poll(deviceCode);
                    switch (poll.Status)
                    {
                        case DevicePollStatus.Pending: return Error("authorization_pending", "Waiting for the owner to allow it.");
                        case DevicePollStatus.SlowDown: return Error("slow_down", "Ask less often.");
                        case DevicePollStatus.Denied: return Error("access_denied", "The owner said no.");
                        case DevicePollStatus.Expired: return Error("expired_token", "The code ran out. Start again.");
                        case DevicePollStatus.Unknown: return Refused("invalid_grant", "Not a sign-in code.", deviceCode);
                        default:
                            return await IssueNewAsync(ctx, sessions, keys, users, time, log, poll.UserId!, poll.DeviceName, poll.Platform);
                    }
                }
                case "refresh_token":
                {
                    string? token = form["refresh_token"].FirstOrDefault();
                    var r = sessions.Rotate(token);
                    if (r.Outcome == DeviceRefreshOutcome.LockedOut)
                        return Refused("temporarily_unavailable", "The account is locked for now. Try again later.", token, 503);
                    if (r.Outcome != DeviceRefreshOutcome.Refreshed)
                    {
                        string why = r.Outcome switch
                        {
                            DeviceRefreshOutcome.SecurityStampChanged => "Signed out because the account's security details changed.",
                            DeviceRefreshOutcome.Revoked => "This device was signed out on the website.",
                            DeviceRefreshOutcome.Expired => "This device was not used for 90 days and was signed out.",
                            DeviceRefreshOutcome.TokenReused => "This sign-in was used twice and was ended for safety.",
                            _ => "The refresh token is not valid.",
                        };
                        return Refused("invalid_grant", why, token);
                    }
                    var user = await users.FindByIdAsync(r.UserId!);
                    if (user == null) return Refused("invalid_grant", "The account is gone.", token);
                    return Tokens(keys, time, user, r.SessionId!, r.RefreshToken!);
                }
                default:
                    return Refused("unsupported_grant_type", "That grant type is not supported.", null);
            }
        }

        private static async Task<IResult> IssueNewAsync(
            HttpContext ctx, DeviceSessionStore sessions, DeviceSigningKeys keys, UserManager<AppUser> users,
            TimeProvider time, ILogger log, string userId, string deviceName, string platform)
        {
            var user = await users.FindByIdAsync(userId);
            if (user == null || await users.IsLockedOutAsync(user)) return Error("access_denied", "This account cannot sign in a device now.");
            var created = sessions.Create(userId, deviceName, platform);
            if (created == null) return Error("access_denied", "This account cannot sign in a device now.");
            log.LogInformation("Device {DeviceId} signed in.", created.SessionId);
            return Tokens(keys, time, user, created.SessionId, created.RefreshToken);
        }

        private static IResult Tokens(DeviceSigningKeys keys, TimeProvider time, AppUser user, string deviceId, string refreshToken)
        {
            string access = keys.IssueAccessToken(user.Id, deviceId, user.DisplayName, user.EmailConfirmed, time.GetUtcNow());
            return Results.Json(new Dictionary<string, object?>
            {
                ["access_token"] = access,
                ["token_type"] = "Bearer",
                ["expires_in"] = AccessTokenSeconds,
                ["refresh_token"] = refreshToken,
                ["device_id"] = deviceId,
                ["scope"] = "share",
                ["display_name"] = string.IsNullOrWhiteSpace(user.DisplayName) ? null : user.DisplayName,
            });
        }

        // ── POST /api/device/revoke ────────────────────────────────────────────────

        /// <summary>RFC 7009: always 200, so the answer says nothing about whether the token was real.</summary>
        private static async Task<IResult> RevokeAsync(HttpContext ctx, DeviceSessionStore sessions, DeviceLimiters limits, ILoggerFactory logs)
        {
            NoStore(ctx);
            if (!limits.Tokens.TryTake(Address(ctx))) return Error("slow_down", "Too many requests. Wait a minute.", 429);
            var form = await ReadForm(ctx);
            if (form == null) return Error("invalid_request", "Send the request as a form.");
            string? token = form["token"].FirstOrDefault();
            if (sessions.RevokeByToken(token))
                logs.CreateLogger("AccessibleTrader.WebHost.Account.Device").LogInformation("A device signed itself out (credential {Ref}).", Reference(token));
            return Results.Ok();
        }

        // ── plumbing ───────────────────────────────────────────────────────────────

        private static void NoStore(HttpContext ctx)
        {
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers.Pragma = "no-cache";
        }

        private static async Task<IFormCollection?> ReadForm(HttpContext ctx)
        {
            if (!ctx.Request.HasFormContentType) return null;
            try { return await ctx.Request.ReadFormAsync(); }
            catch (InvalidDataException) { return null; }
            catch (BadHttpRequestException) { return null; }
        }

        private static IResult Error(string error, string description, int status = 400) =>
            Results.Json(new Dictionary<string, object?> { ["error"] = error, ["error_description"] = description }, statusCode: status);

        /// <summary>Which grant, for a log line: never the raw value, which is the caller's to choose.</summary>
        private static string GrantLabel(string grant) => grant switch
        {
            "authorization_code" or "refresh_token" or "device_code" => grant,
            "urn:ietf:params:oauth:grant-type:device_code" => "device_code",
            _ => "other",
        };

        /// <summary>RFC 7636: the S256 challenge is the base64url of the SHA-256 of the verifier (43 to 128 unreserved characters).</summary>
        public static bool VerifierMatches(string? verifier, string challenge)
        {
            if (verifier is not { Length: >= 43 and <= 128 } || !verifier.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~'))
                return false;
            string computed = Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(challenge));
        }

        private static bool IsBase64Url(string s) => s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
        private static bool IsToken(string s, int min, int max) =>
            s.Length >= min && s.Length <= max && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~');

        /// <summary>Direction marks, embeddings, overrides and isolates: they can make a name read as another one.</summary>
        private static bool IsBidi(char c) => c is '\u200E' or '\u200F' or '\u061C' || (c >= '\u202A' && c <= '\u202E') || (c >= '\u2066' && c <= '\u2069');

        /// <summary>Control and direction characters out, runs of space folded, cut to <paramref name="max"/>.</summary>
        public static string Clean(string? value, int max, string fallback)
        {
            var sb = new StringBuilder();
            foreach (char c in value ?? "")
            {
                if (char.IsControl(c) || IsBidi(c)) continue;
                if (char.IsWhiteSpace(c)) { if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' '); continue; }
                sb.Append(c);
            }
            string s = sb.ToString().Trim();
            if (s.Length > max) s = s[..max].TrimEnd();
            return s.Length == 0 ? fallback : s;
        }
    }

    /// <summary>The per-address limits of the app-facing endpoints.</summary>
    public sealed class DeviceLimiters(TimeProvider time)
    {
        /// <summary>New typed codes: 10 per 10 minutes an address.</summary>
        public DeviceRequestLimiter Codes { get; } = new(time, 10, TimeSpan.FromMinutes(10));
        /// <summary>Token and revoke calls: 120 a minute an address (polling is one every 5 s a device).</summary>
        public DeviceRequestLimiter Tokens { get; } = new(time, 120, TimeSpan.FromMinutes(1));
    }
}
