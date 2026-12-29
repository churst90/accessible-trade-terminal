using System.Net;
using AccessibleTrader.Sdk.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// The two addresses single sign-on adds, and nothing else:
    /// <c>POST /sso/callback</c> (the central site's auto-submitting form lands here with a signed
    /// token) and <c>GET /sso/logout</c> (the central sign-out chains back through here to end the
    /// terminal's own session). Mapped only when <see cref="SsoOptions.Enabled"/>.
    /// </summary>
    public static class SsoEndpoints
    {
        public const string CallbackPath = "/sso/callback";
        public const string LogoutPath = "/sso/logout";

        public const string FailureText = "Sign-in link expired or invalid. Go back and try again.";

        public static void Map(IEndpointRouteBuilder app)
        {
            // No antiforgery token can come from another site's form; the signed, single-use,
            // two-minute token is the protection. Opted out of antiforgery on this endpoint only.
            app.MapPost(CallbackPath, CallbackAsync).AllowAnonymous().DisableAntiforgery();
            app.MapGet(LogoutPath, LogoutAsync).AllowAnonymous();
        }

        private static async Task<IResult> CallbackAsync(
            HttpContext ctx, SsoOptions sso, SsoTokenValidator validator,
            UserManager<AppUser> users, SignInManager<AppUser> signIn,
            ISecurityEventLog audit, ILoggerFactory logs)
        {
            var log = logs.CreateLogger("AccessibleTrader.WebHost.Account.Sso");
            ctx.Response.Headers.CacheControl = "no-store";

            string? token = null, returnTo = null;
            if (ctx.Request.HasFormContentType)
            {
                var form = await ctx.Request.ReadFormAsync();
                token = form["token"].FirstOrDefault();
                returnTo = form["return_to"].FirstOrDefault();
            }

            var claims = validator.Validate(token, out string why);
            if (claims == null)
            {
                log.LogWarning("SSO callback refused: {Reason}.", why);
                return Failure(sso);
            }

            var user = await ResolveUserAsync(users, claims, log);
            if (user == null) return Failure(sso);

            // Identity's own lockout stays the authority on this side (an admin can lock an
            // account here without touching the central one).
            if (await users.IsLockedOutAsync(user))
            {
                log.LogWarning("SSO sign-in refused: account is locked out.");
                return Failure(sso);
            }

            await UpdateProfileAsync(users, user, claims);

            // Not persistent, and the cookie's lifetime is absolute (AddHostedAccounts), so the
            // session ends within hours of a ban on the central side and then renews silently.
            await signIn.SignInAsync(user, isPersistent: false);

            audit.Record(new SecurityEvent(
                DateTime.UtcNow, SecurityEventKind.AuthLoginSucceeded, "auth",
                "Sign-in succeeded (single sign-on).",
                new Dictionary<string, string>
                {
                    ["ip"] = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    ["sub"] = claims.Subject,
                }));

            return Results.Redirect(SsoReturnPolicy.LocalReturn(returnTo, ctx.Request.PathBase));
        }

        private static async Task<IResult> LogoutAsync(
            HttpContext ctx, SsoOptions sso, SignInManager<AppUser> signIn)
        {
            await signIn.SignOutAsync();
            ctx.Response.Headers.CacheControl = "no-store";
            string? next = ctx.Request.Query["next"].FirstOrDefault();
            return Results.Redirect(SsoReturnPolicy.LogoutNext(next, sso.AccountUrl));
        }

        /// <summary>
        /// The Identity user for this central account, made or linked as needed; null when it
        /// cannot be done safely. Matched by the external-login row first (so a changed email or
        /// username never splits an account); an existing local account is linked by email only
        /// when the central side says the address is verified and that account has no central
        /// link yet, so nobody can claim someone else's data folder with an unverified address.
        /// </summary>
        internal static async Task<AppUser?> ResolveUserAsync(
            UserManager<AppUser> users, SsoClaims c, ILogger log)
        {
            var linked = await users.FindByLoginAsync(SsoOptions.LoginProvider, c.Subject);
            if (linked != null) return linked;

            if (string.IsNullOrWhiteSpace(c.Email))
            {
                log.LogWarning("SSO sign-in refused: the account has no email address.");
                return null;
            }

            var byEmail = await users.FindByEmailAsync(c.Email);
            if (byEmail != null)
            {
                bool free = c.EmailVerified
                    && !(await users.GetLoginsAsync(byEmail)).Any(l => l.LoginProvider == SsoOptions.LoginProvider);
                if (!free)
                {
                    log.LogWarning("SSO sign-in refused: a different local account already has this email address.");
                    return null;
                }
                var link = await users.AddLoginAsync(byEmail, NewLogin(c));
                if (!link.Succeeded)
                {
                    log.LogWarning("SSO could not link an existing account: {Errors}", Describe(link));
                    return null;
                }
                return byEmail;
            }

            string userName = await users.FindByNameAsync(c.Email) == null ? c.Email : $"codyhurst-{c.Subject}";
            var fresh = new AppUser
            {
                UserName = userName,
                Email = c.Email,
                EmailConfirmed = c.EmailVerified,
                CreatedUtc = DateTime.UtcNow,
                Tier = "free",
            };
            var created = await users.CreateAsync(fresh);
            if (!created.Succeeded)
            {
                log.LogWarning("SSO could not create an account: {Errors}", Describe(created));
                return null;
            }
            var added = await users.AddLoginAsync(fresh, NewLogin(c));
            if (!added.Succeeded)
            {
                // Do not leave an unlinked orphan that would block the next attempt's email match.
                await users.DeleteAsync(fresh);
                log.LogWarning("SSO could not link a new account: {Errors}", Describe(added));
                return null;
            }
            return fresh;
        }

        /// <summary>
        /// Keeps the leaderboard name in step with the central nickname. A name that breaks the
        /// local rule or is already taken is skipped (the username is tried next) rather than
        /// failing a sign-in over a cosmetic field; an existing name is never cleared.
        /// </summary>
        private static async Task UpdateProfileAsync(UserManager<AppUser> users, AppUser user, SsoClaims c)
        {
            foreach (var candidate in new[] { c.Nick, c.Username })
            {
                if (!DisplayNameRules.TryNormalize(candidate, out var name, out _) || name == null) continue;
                if (string.Equals(user.DisplayName, name, StringComparison.Ordinal)) return;
                bool taken = users.Users.Any(u => u.DisplayName == name && u.Id != user.Id);
                if (taken) continue;
                user.DisplayName = name;
                await users.UpdateAsync(user);
                return;
            }
        }

        private static UserLoginInfo NewLogin(SsoClaims c)
            => new(SsoOptions.LoginProvider, c.Subject, SsoOptions.LoginProviderDisplayName);

        private static string Describe(IdentityResult r) => string.Join("; ", r.Errors.Select(e => e.Code));

        private static IResult Failure(SsoOptions sso)
        {
            string html = "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\" />"
                + "<title>Sign-in problem</title></head><body><main><h1>Sign-in problem</h1>"
                + $"<p>{FailureText}</p>"
                + $"<p><a href=\"{WebUtility.HtmlEncode(sso.LoginUrl)}\">Try signing in again</a></p>"
                + "</main></body></html>";
            return Results.Content(html, "text/html", System.Text.Encoding.UTF8, StatusCodes.Status400BadRequest);
        }
    }

    /// <summary>
    /// With single sign-on on, the terminal's own account forms are not the place to sign in, so
    /// these pages hand the visitor to the central account system instead of rendering (the identity pages; the account page's terminal sections stay). Pages
    /// reached from an emailed link (confirm address, stop alert, confirm email) are untouched.
    /// </summary>
    public sealed class SsoPageRedirectFilter : IPageFilter
    {
        private readonly SsoOptions _sso;
        public SsoPageRedirectFilter(SsoOptions sso) => _sso = sso;

        public void OnPageHandlerSelected(PageHandlerSelectedContext context) { }

        public void OnPageHandlerExecuting(PageHandlerExecutingContext context)
        {
            var http = context.HttpContext;
            string page = (context.ActionDescriptor.ViewEnginePath ?? "").ToLowerInvariant();
            string? target = page switch
            {
                "/account/login" or "/account/loginwith2fa" or "/account/loginwithrecovery"
                    => _sso.LoginRedirect(SsoReturnPolicy.LocalReturn(
                        http.Request.Query["returnUrl"].FirstOrDefault(), http.Request.PathBase), GuestsFull(http)),
                "/account/register" => _sso.RegisterRedirect(),
                "/account/logout" => _sso.LogoutRedirect(),
                "/account/forgotpassword" or "/account/resetpassword"
                    or "/account/security" or "/account/enableauthenticator"
                    => _sso.AccountUrl,
                _ => null,
            };
            // /account/manage keeps its terminal sections (display name, leaderboard, data export
            // and delete, address confirmation); only its password and email forms are identity.
            if (page == "/account/manage"
                && context.HandlerMethod?.MethodInfo.Name is { } m
                && (m.StartsWith("OnPostPassword", StringComparison.Ordinal)
                    || m.StartsWith("OnPostEmail", StringComparison.Ordinal)))
                target = _sso.AccountUrl;
            if (target != null) context.Result = new Microsoft.AspNetCore.Mvc.RedirectResult(target);
        }

        public void OnPageHandlerExecuted(PageHandlerExecutedContext context) { }

        // The guest gate sends ?full=1 (the places are full) or ?network=1 (three guests already use
        // it from this network); like the terminal's own sign-in page, only a server with guests on
        // passes them on, so typing one in elsewhere says nothing about a guest chart.
        private static string? GuestsFull(HttpContext http)
        {
            if (http.RequestServices.GetService(typeof(GuestSessions)) == null) return null;
            if (http.Request.Query["full"] == "1") return SsoOptions.GuestFullReason;
            return http.Request.Query["network"] == "1" ? SsoOptions.GuestNetworkReason : null;
        }
    }
}
