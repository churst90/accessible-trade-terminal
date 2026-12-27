using AccessibleTrader.Core.Services.MarketsBrief;
using AccessibleTrader.WebHost.Services;
using Microsoft.AspNetCore.Identity;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// The website's signed-in markets pieces (docs/MARKETS_SITE_DESIGN.md, "For signed-in people"):
    /// what a visitor follows, their "Today for you", and the market pages' Follow button. The PHP site
    /// on the same machine reads the first two with the visitor's own cookie; the button is a plain
    /// form on the PHP page that posts here.
    ///
    /// <para>
    /// The Follow form comes from a PHP page, which has no antiforgery token to give it, so this one
    /// endpoint does without the token and is protected twice instead: the auth cookie is
    /// SameSite=Lax (a form on another site posts without it, so nothing is changed), and the
    /// browser's <c>Origin</c> header must name this site; a missing or foreign Origin is refused.
    /// </para>
    /// </summary>
    public static class MarketsAccountEndpoints
    {
        public const string StatePath = "/account/markets";
        public const string TodayPath = "/account/today";
        public const string FollowPath = "/account/markets/follow";

        public sealed record State(bool SignedIn, string? DisplayName, IReadOnlyList<string> Follows, bool EmailOn);

        /// <summary><c>GET /account/markets</c>: signed in or not, the markets followed, and whether the email is on.</summary>
        public static async Task<IResult> HandleStateAsync(HttpContext ctx, UserManager<AppUser> users)
        {
            ctx.Response.Headers.CacheControl = "no-store";
            if (await CurrentAsync(ctx, users) is not { } user)
                return Results.Json(new State(false, null, Array.Empty<string>(), false));
            var choices = MarketsPreferences.Parse(user.MarketsPreferences);
            return Results.Json(new State(true, user.DisplayName, choices.Follows, choices.Email.Send));
        }

        /// <summary>
        /// <c>GET /account/today</c>: "Today for you" for the signed-in visitor, from the same brief as
        /// the public pages. <c>available: false</c> before the first fetch.
        /// </summary>
        public static async Task<IResult> HandleTodayAsync(HttpContext ctx, UserManager<AppUser> users, MarketsBriefStore store, TimeProvider clock)
        {
            ctx.Response.Headers.CacheControl = "no-store";
            if (await CurrentAsync(ctx, users) is not { } user)
                return Results.Json(new { signedIn = false });
            if (store.Current is not { } current)
                return Results.Json(new { signedIn = true, displayName = user.DisplayName, available = false });
            var now = clock.GetUtcNow().UtcDateTime;
            var today = MarketsToday.Build(MarketsBriefModel.Build(current, now), MarketsPreferences.Parse(user.MarketsPreferences), now);
            return Results.Json(new { signedIn = true, displayName = user.DisplayName, available = true, today });
        }

        /// <summary>
        /// <c>POST /account/markets/follow</c> with <c>market</c> (a market page's id) and <c>follow</c>
        /// ("yes" or "no"). Back to the market page's Follow section with what happened, so the page can
        /// put focus on its notice: <c>?followed=1</c>, <c>?unfollowed=1</c> or <c>?followfailed=1</c>.
        /// Signed out (a session that ended), to sign-in and back to the section.
        /// </summary>
        public static async Task<IResult> HandleFollowAsync(HttpContext ctx, UserManager<AppUser> users, ILogger<AppUser> log)
        {
            if (!SameOrigin(ctx.Request))
                return Results.StatusCode(StatusCodes.Status403Forbidden);
            if (!ctx.Request.HasFormContentType)
                return Results.BadRequest();
            var form = await ctx.Request.ReadFormAsync();
            string market = form["market"].ToString();
            string answer = form["follow"].ToString();
            if (!MarketsMarketPages.Ids.Contains(market) || answer is not ("yes" or "no"))
                return Results.BadRequest();

            if (await CurrentAsync(ctx, users) is not { } user)
                return SeeOther(ctx, ctx.Request.PathBase + "/account/login?returnUrl=" + Uri.EscapeDataString("/" + market + "#follow"));

            bool follow = answer == "yes";
            user.MarketsPreferences = MarketsPreferences.Parse(user.MarketsPreferences).WithFollow(market, follow).ToJson();
            bool saved;
            try
            {
                saved = (await users.UpdateAsync(user)).Succeeded;
            }
            catch (Exception ex)
            {
                log.LogWarning("Markets: a follow choice was not saved. {Error}", ex.GetType().Name);
                saved = false;
            }
            string result = !saved ? "followfailed" : follow ? "followed" : "unfollowed";
            return SeeOther(ctx, "/" + market + "?" + result + "=1#follow-done");
        }

        /// <summary>The browser's Origin is this site's own scheme and host. A missing Origin is refused.</summary>
        internal static bool SameOrigin(HttpRequest request)
        {
            string origin = request.Headers.Origin.ToString();
            return origin.Length > 0
                && string.Equals(origin, request.Scheme + "://" + request.Host.Value, StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<AppUser?> CurrentAsync(HttpContext ctx, UserManager<AppUser> users)
            => ctx.User.Identity?.IsAuthenticated == true ? await users.GetUserAsync(ctx.User) : null;

        /// <summary>303, so the browser follows with a GET and a reload does not post again.</summary>
        private static IResult SeeOther(HttpContext ctx, string location)
        {
            ctx.Response.Headers.Location = location;
            return Results.StatusCode(StatusCodes.Status303SeeOther);
        }
    }
}
