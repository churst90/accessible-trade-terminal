using System.Net;
using AccessibleTrader.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The demo head (<c>--demo</c>, <c>Demo:Enabled</c>, served under <c>/app/</c>) was removed on
/// 2026-12-26; one chart at <c>/terminal/</c> serves everyone. A copy of an old service unit or a
/// habit may still pass the switch, so it must change NOTHING: the host starts as it would
/// without it (Full, or Hosted with accounts), is served at the root, and has no <c>/app/</c>.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class RetiredDemoSwitchIntegrationTests : IDisposable
{
    private readonly PluginBridgeScope _bridges = new();
    public void Dispose() => _bridges.Dispose();

    [Fact]
    public async Task The_retired_demo_switch_leaves_a_plain_host_Full_and_served_at_the_root()
    {
        using var factory = WebHostIntegration.RetiredDemoSwitchFactory();
        using var client = WebHostIntegration.NewClient(factory);

        var policy = factory.Services.GetRequiredService<DemoPolicy>();
        Assert.Equal(HostMode.Full, policy.Mode);
        Assert.True(policy.AllowLiveTrading);
        Assert.True(policy.AllowSettingsModal);

        var root = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, root.StatusCode);
        string html = await root.Content.ReadAsStringAsync();
        Assert.Contains("<base href=\"/\"", html);

        var negotiate = await client.PostAsync("/_blazor/negotiate?negotiateVersion=1", new StringContent(""));
        Assert.Equal(HttpStatusCode.OK, negotiate.StatusCode);

        var app = await client.GetAsync("/app/healthz");
        Assert.NotEqual(HttpStatusCode.OK, app.StatusCode);   // there is no /app/ path base any more
    }

    [Fact]
    public void The_retired_demo_switch_does_not_make_an_accounts_host_anything_but_Hosted()
    {
        string dataRoot = TestTemp.NewDir("att-retired-demo-");
        try
        {
            using var factory = WebHostIntegration.HostedFactory(dataRoot)
                .WithWebHostBuilder(b => b.UseSetting("Demo:Enabled", "true"));
            var policy = factory.Services.GetRequiredService<DemoPolicy>();
            Assert.Equal(HostMode.Hosted, policy.Mode);
        }
        finally { try { Directory.Delete(dataRoot, true); } catch { } }
    }
}
