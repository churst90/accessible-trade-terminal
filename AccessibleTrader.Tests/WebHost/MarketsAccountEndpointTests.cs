using System.Net;
using System.Text.Json;
using AccessibleTrader.Core.Services.MarketsBrief;
using AccessibleTrader.WebHost.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The website's signed-in markets pieces (MarketsAccountEndpoints and the "Your morning email" page):
/// what the PHP site reads with the visitor's cookie, the market pages' Follow button, and the email
/// settings, which write the same list of followed markets as the button.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class MarketsAccountEndpointTests : IClassFixture<HostedWebHostFixture>
{
    private const string StateUrl = "/terminal/account/markets";
    private const string TodayUrl = "/terminal/account/today";
    private const string FollowUrl = "/terminal/account/markets/follow";
    private const string EmailUrl = "/terminal/account/email";
    private const string SiteOrigin = "https://localhost";

    private readonly HostedWebHostFixture _host;

    public MarketsAccountEndpointTests(HostedWebHostFixture host) => _host = host;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("no-store", resp.Headers.CacheControl?.ToString() ?? "");
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    private static string[] Follows(JsonElement state)
        => state.GetProperty("follows").EnumerateArray().Select(e => e.GetString()!).ToArray();

    private static Task<HttpResponseMessage> FollowAsync(HttpClient client, string market, string follow, string? origin = SiteOrigin)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, FollowUrl)
        {
            Content = WebHostIntegration.Form(("market", market), ("follow", follow)),
        };
        if (origin != null) req.Headers.Add("Origin", origin);
        return client.SendAsync(req);
    }

    private static async Task<HttpResponseMessage> SaveEmailAsync(HttpClient client, params (string Key, string Value)[] fields)
    {
        var token = await WebHostIntegration.GetAntiforgeryTokenAsync(client, EmailUrl);
        return await client.PostAsync(EmailUrl,
            WebHostIntegration.Form(new[] { ("__RequestVerificationToken", token) }.Concat(fields).ToArray()));
    }

    private static readonly (string, string)[] ValidEmail =
    {
        ("Send", "yes"), ("Hour", "6"), ("TimeZone", "Europe/London"), ("Days", "every"),
        ("Length", "full"), ("Quiet", "line"), ("Changes", "true"), ("ComingUp", "true"),
    };

    [Fact]
    public async Task A_stranger_is_told_signed_out_on_both_reads()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);

        var state = await JsonAsync(await client.GetAsync(StateUrl));
        Assert.False(state.GetProperty("signedIn").GetBoolean());
        Assert.Empty(Follows(state));

        var today = await JsonAsync(await client.GetAsync(TodayUrl));
        Assert.False(today.GetProperty("signedIn").GetBoolean());
        Assert.False(today.TryGetProperty("today", out _));
    }

    [Fact]
    public async Task Following_from_a_market_page_is_saved_once_and_goes_back_to_the_notice()
    {
        using var client = await HostedAccountTestSupport.SeedAndSignInAsync(_host.Factory, "markets-follow@example.test");

        var first = await FollowAsync(client, "crypto", "yes");
        Assert.Equal(HttpStatusCode.SeeOther, first.StatusCode);
        Assert.Equal("/crypto?followed=1#follow-done", first.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.SeeOther, (await FollowAsync(client, "crypto", "yes")).StatusCode);
        Assert.Equal(HttpStatusCode.SeeOther, (await FollowAsync(client, "stocks", "yes")).StatusCode);

        var state = await JsonAsync(await client.GetAsync(StateUrl));
        Assert.True(state.GetProperty("signedIn").GetBoolean());
        Assert.Equal(new[] { "stocks", "crypto" }, Follows(state));
        Assert.False(state.GetProperty("emailOn").GetBoolean());

        var stop = await FollowAsync(client, "crypto", "no");
        Assert.Equal("/crypto?unfollowed=1#follow-done", stop.Headers.Location?.OriginalString);
        Assert.Equal(new[] { "stocks" }, Follows(await JsonAsync(await client.GetAsync(StateUrl))));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://evil.example")]
    [InlineData("http://localhost")]
    public async Task A_follow_without_this_sites_origin_is_refused_and_changes_nothing(string? origin)
    {
        string email = $"markets-origin-{(origin ?? "none").Replace("://", "-").Replace('.', '-')}@example.test";
        using var client = await HostedAccountTestSupport.SeedAndSignInAsync(_host.Factory, email);

        var resp = await FollowAsync(client, "bonds", "yes", origin);

        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        Assert.Null((await HostedAccountTestSupport.UserAsync(_host.Factory, email)).MarketsPreferences);
    }

    [Theory]
    [InlineData("gold", "yes")]
    [InlineData("stocks", "maybe")]
    [InlineData("", "")]
    public async Task A_follow_for_an_unknown_market_or_answer_is_a_bad_request(string market, string follow)
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await FollowAsync(client, market, follow)).StatusCode);
    }

    [Fact]
    public async Task A_signed_out_follow_goes_to_sign_in_and_back_to_the_markets_follow_section()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);

        var resp = await FollowAsync(client, "forex", "yes");

        Assert.Equal(HttpStatusCode.SeeOther, resp.StatusCode);
        Assert.Equal("/terminal/account/login?returnUrl=%2Fforex%23follow", resp.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Today_for_you_says_not_yet_before_the_first_fetch_and_shows_the_followed_markets_after()
    {
        using var client = await HostedAccountTestSupport.SeedAndSignInAsync(_host.Factory, "markets-today@example.test");
        await FollowAsync(client, "indices", "yes");

        var store = _host.Factory.Services.GetRequiredService<MarketsBriefStore>();
        if (store.Current is null)
        {
            var before = await JsonAsync(await client.GetAsync(TodayUrl));
            Assert.True(before.GetProperty("signedIn").GetBoolean());
            Assert.False(before.GetProperty("available").GetBoolean());

            var day = DateOnly.FromDateTime(_host.Clock.GetUtcNow().UtcDateTime);
            store.Save(new MarketsFetchResult(
                new MarketsSnapshot(day, new[] { new MacroSeries(MacroIds.Sofr, new[] { new MacroPoint(day.AddDays(-1), 3.9) }) }),
                new[] { new MarketsSourceStatus("nyfed-sofr", "New York Fed", MarketsSources.NewYorkFedCredit, true, null, day.AddDays(-1)) }));
        }

        var after = await JsonAsync(await client.GetAsync(TodayUrl));
        Assert.True(after.GetProperty("available").GetBoolean());
        var today = after.GetProperty("today");
        Assert.Equal(new[] { "indices" }, today.GetProperty("markets").EnumerateArray().Select(m => m.GetProperty("id").GetString()).ToArray());
        Assert.Equal("Your morning email is off.", today.GetProperty("email").GetString());
        // The visitor's email address never goes to the PHP site.
        Assert.DoesNotContain("@", after.ToString());
    }

    [Fact]
    public async Task The_email_page_needs_an_account()
    {
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var resp = await client.GetAsync(EmailUrl);
        Assert.Equal(HttpStatusCode.Redirect, resp.StatusCode);
        Assert.Contains("/account/login", resp.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task The_email_page_and_the_follow_button_share_one_list_of_markets()
    {
        const string email = "markets-sync@example.test";
        using var client = await HostedAccountTestSupport.SeedAndSignInAsync(_host.Factory, email);

        // A Follow button's market is ticked on the email page.
        await FollowAsync(client, "forex", "yes");
        string page = await (await client.GetAsync(EmailUrl)).Content.ReadAsStringAsync();
        // The website is Accessible Trader; Accessible Trade Terminal is the app (Cody, 2026-12-28).
        Assert.Contains("<a href=\"/\">Back to Accessible Trader</a>", page);
        Assert.DoesNotContain("Back to Accessible Trade Terminal", page);
        Assert.Contains("The macro summary, in three sentences</label>", page);
        Assert.DoesNotContain("The big picture</label>", page);
        Assert.Matches("id=\"market-forex\"[^>]*checked", page);
        Assert.DoesNotMatch("id=\"market-bonds\"[^>]*checked", page);

        // The email page's markets are what the market pages see.
        var saved = await SaveEmailAsync(client, ValidEmail.Append(("Markets", "bonds")).Append(("Markets", "stocks")).ToArray());
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Contains("Saved. Your morning email is on: 6 a.m. London time, every day.", await saved.Content.ReadAsStringAsync());
        var state = await JsonAsync(await client.GetAsync(StateUrl));
        Assert.Equal(new[] { "stocks", "bonds" }, Follows(state));
        Assert.True(state.GetProperty("emailOn").GetBoolean());

        var choices = MarketsPreferences.Parse((await HostedAccountTestSupport.UserAsync(_host.Factory, email)).MarketsPreferences).Email;
        Assert.Equal((true, 6, "Europe/London", true, false, true, true, false, false, true),
            (choices.Send, choices.Hour, choices.TimeZone, choices.EveryDay, choices.Short, choices.QuietOneLine,
             choices.Changes, choices.MarketLines, choices.BigPicture, choices.ComingUp));
    }

    [Fact]
    public async Task A_bad_value_on_the_email_page_is_listed_at_the_top_with_a_link_to_its_field_and_nothing_is_saved()
    {
        const string email = "markets-bad@example.test";
        using var client = await HostedAccountTestSupport.SeedAndSignInAsync(_host.Factory, email);

        var resp = await SaveEmailAsync(client, ValidEmail.Where(f => f.Item1 is not ("Hour" or "TimeZone" or "Days"))
            .Append(("Hour", "99")).Append(("TimeZone", "Mars/Olympus")).Append(("Days", "sometimes")).ToArray());

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        string html = await resp.Content.ReadAsStringAsync();
        // The box that takes focus is named by its heading.
        Assert.Matches("<div class=\"auth-error\"[^>]*role=\"group\"[^>]*aria-labelledby=\"problem-heading\"", html);
        Assert.Contains("<h2 id=\"problem-heading\" class=\"auth-error-heading\">There is a problem</h2>", html);
        Assert.Contains("<a href=\"#hour\">Choose an hour from the list.</a>", html);
        Assert.Contains("<a href=\"#time-zone\">Choose a time zone from the list.</a>", html);
        Assert.Contains("<a href=\"#days-weekdays\">Choose which days the email comes.</a>", html);
        Assert.Contains("aria-describedby=\"hour-hint hour-error\"", html);
        // Each radio of the group with the problem carries it; a group without one carries nothing.
        Assert.Matches("id=\"days-weekdays\" aria-describedby=\"days-weekdays-error\"", html);
        Assert.Matches("id=\"days-every\" aria-describedby=\"days-weekdays-error\"", html);
        Assert.Matches("id=\"length-short\" name=", html);
        Assert.DoesNotContain("Saved.", html);
        Assert.Null((await HostedAccountTestSupport.UserAsync(_host.Factory, email)).MarketsPreferences);
    }
}
