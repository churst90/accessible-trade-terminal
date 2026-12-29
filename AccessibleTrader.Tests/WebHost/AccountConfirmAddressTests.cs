using System.Net;
using System.Text.RegularExpressions;
using AccessibleTrader.WebHost.Account;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// Proving an account owns its address (<see cref="AccountEmailConfirmation"/>): the link goes
/// out at sign-up and from the account page, a scanner's GET confirms nothing, the POST does,
/// and the account page stops offering the link once it is done. Alerts while away wait on
/// this flag, so a regression here either mails strangers or never mails anyone.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class AccountConfirmAddressTests : IClassFixture<HostedEmailWebHostFixture>
{
    private const string Subject = "Confirm your Accessible Trader email address";
    private readonly HostedEmailWebHostFixture _host;

    public AccountConfirmAddressTests(HostedEmailWebHostFixture host) => _host = host;

    private static string ConfirmPathFrom(string body)
    {
        var m = Regex.Match(body,
            @"https://accessibletrader\.com/terminal(/account/confirmaddress\?[^\s]+)");
        Assert.True(m.Success, "the email contained no confirm-address link");
        return "/terminal" + m.Groups[1].Value;
    }

    private async Task<bool> ConfirmedAsync(string email)
    {
        using var scope = _host.Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByEmailAsync(email);
        Assert.NotNull(user);
        return user!.EmailConfirmed;
    }

    [Fact]
    public async Task Sign_up_mails_the_link_a_get_changes_nothing_and_the_post_confirms()
    {
        const string email = "confirm-addr-signup@example.test";
        using var client = WebHostIntegration.NewClient(_host.Factory);
        var reg = await WebHostIntegration.RegisterAsync(client, email,
            HostedAccountTestSupport.Password, clock: _host.Clock);
        Assert.Equal(HttpStatusCode.Found, reg.StatusCode);

        var mail = Assert.Single(_host.Email.Snapshot(), m => m.To == email && m.Subject == Subject);
        var path = ConfirmPathFrom(mail.Body);

        // A mail scanner following the link must not confirm anything.
        var get = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        var html = await get.Content.ReadAsStringAsync();
        Assert.Contains("Confirm my email address", html);
        Assert.False(await ConfirmedAsync(email));

        var post = await client.PostAsync(path, WebHostIntegration.Form(
            ("__RequestVerificationToken", WebHostIntegration.ExtractAntiforgeryToken(html)),
            ("UserId", WebHostIntegration.ExtractHiddenValue(html, "UserId")),
            ("Code", WebHostIntegration.ExtractHiddenValue(html, "Code"))));
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        var done = await post.Content.ReadAsStringAsync();
        Assert.Contains($"{email} is confirmed", done);
        Assert.Contains("<h1>Email address confirmed</h1>", done);
        Assert.True(await ConfirmedAsync(email));

        // The account page now says so and no longer offers the link.
        var manage = await (await client.GetAsync("/terminal/account/manage")).Content.ReadAsStringAsync();
        Assert.Contains("(confirmed)", manage);
        Assert.DoesNotContain("Confirm your email address", manage);
    }

    [Fact]
    public async Task The_account_page_sends_the_link_once_per_five_minutes()
    {
        const string email = "confirm-addr-manage@example.test";
        using var client = await HostedAccountTestSupport.SeedAndSignInAsync(_host.Factory, email);

        var page = await (await client.GetAsync("/terminal/account/manage")).Content.ReadAsStringAsync();
        Assert.Contains("Confirm your email address", page);
        Assert.Contains("(not confirmed yet)", page);

        var first = await HostedAccountTestSupport.PostManageAsync(client, "ConfirmAddress");
        Assert.Contains($"We sent a confirmation link to {email}.", await first.Content.ReadAsStringAsync());

        var second = await HostedAccountTestSupport.PostManageAsync(client, "ConfirmAddress");
        Assert.Contains("A link was sent in the last 5 minutes.", await second.Content.ReadAsStringAsync());
        Assert.Single(_host.Email.Snapshot(), m => m.To == email && m.Subject == Subject);

        _host.Clock.Advance(AccountEmailConfirmation.Window + TimeSpan.FromSeconds(1));
        await HostedAccountTestSupport.PostManageAsync(client, "ConfirmAddress");
        Assert.Equal(2, _host.Email.Snapshot().Count(m => m.To == email && m.Subject == Subject));
    }

    [Fact]
    public async Task A_bad_link_says_so_and_confirms_nothing()
    {
        const string email = "confirm-addr-bad@example.test";
        var user = await WebHostIntegration.SeedUserAsync(_host.Factory, email, HostedAccountTestSupport.Password);
        var path = $"/terminal/account/confirmaddress?userId={user.Id}&code=not-a-real-token";

        using var client = WebHostIntegration.NewClient(_host.Factory);
        var html = await (await client.GetAsync(path)).Content.ReadAsStringAsync();
        Assert.Contains("That confirmation link is invalid or has expired. Nothing was changed.", html);
        Assert.DoesNotContain("Confirm my email address", html);

        var antiforgery = await WebHostIntegration.GetAntiforgeryTokenAsync(client, "/terminal/account/login");
        var post = await client.PostAsync(path, WebHostIntegration.Form(
            ("__RequestVerificationToken", antiforgery),
            ("UserId", user.Id),
            ("Code", "not-a-real-token")));
        Assert.Contains("That confirmation link is invalid or has expired.",
            await post.Content.ReadAsStringAsync());
        Assert.False(await ConfirmedAsync(email));
    }
}
