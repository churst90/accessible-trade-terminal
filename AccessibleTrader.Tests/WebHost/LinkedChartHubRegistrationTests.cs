using AccessibleTrader.WebHost.Services.Sharing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// Shared charts and remote assistance are the website's alone: the hosted WebHost has one hub of
/// each for every visitor and sweeps idle sessions; the download (Full head) has none of it.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class LinkedChartHubRegistrationTests : IDisposable
{
    private readonly string _dataRoot = TestTemp.NewDir("att-linked-hubs-");

    public void Dispose()
    {
        try { Directory.Delete(_dataRoot, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void The_hosted_head_has_one_hub_of_each_for_every_visitor_and_sweeps()
    {
        using var bridges = new PluginBridgeScope();
        using var hosted = WebHostIntegration.HostedFactory(_dataRoot);

        var shared = hosted.Services.GetRequiredService<SharedChartHub>();
        var remote = hosted.Services.GetRequiredService<RemoteAssistHub>();
        using (var visitor = hosted.Services.CreateScope())
        {
            Assert.Same(shared, visitor.ServiceProvider.GetRequiredService<SharedChartHub>());
            Assert.Same(remote, visitor.ServiceProvider.GetRequiredService<RemoteAssistHub>());
        }
        Assert.Contains(hosted.Services.GetServices<IHostedService>(), s => s is RemoteAssistSweeper);
        // Shares are kept in auth.db, so a link outlives a restart.
        Assert.IsType<AuthDbSharedChartStore>(hosted.Services.GetRequiredService<ISharedChartStore>());
    }

    [Fact]
    public void Each_hosted_page_has_its_own_attachment_and_the_keys_and_dialogs_reach_the_same_one()
    {
        using var bridges = new PluginBridgeScope();
        using var hosted = WebHostIntegration.HostedFactory(_dataRoot);

        // A circuit knows its user before it resolves anything per page (the paper account refuses otherwise).
        using var one = hosted.Services.CreateScope();
        using var two = hosted.Services.CreateScope();
        ((AccessibleTrader.WebHost.Account.CurrentUser)one.ServiceProvider.GetRequiredService<AccessibleTrader.WebHost.Account.ICurrentUser>()).Set("user-one");
        ((AccessibleTrader.WebHost.Account.CurrentUser)two.ServiceProvider.GetRequiredService<AccessibleTrader.WebHost.Account.ICurrentUser>()).Set("user-two");
        var attachment = one.ServiceProvider.GetRequiredService<LinkedChartsAttachment>();
        Assert.Same(attachment, one.ServiceProvider.GetRequiredService<AccessibleTrader.Core.Services.Sharing.ILinkedCharts>());
        Assert.Same(attachment, one.ServiceProvider.GetRequiredService<AccessibleTrader.Core.Services.Sharing.ILinkedChartsPanel>());
        Assert.NotSame(attachment, two.ServiceProvider.GetRequiredService<LinkedChartsAttachment>());
    }

    [Fact]
    public void The_download_has_neither_hub()
    {
        using var bridges = new PluginBridgeScope();
        using var full = WebHostIntegration.FullFactory();

        Assert.Null(full.Services.GetService<SharedChartHub>());
        Assert.Null(full.Services.GetService<RemoteAssistHub>());
        using var page = full.Services.CreateScope();
        // The download does share, through the relay (sharing slice S10), and cannot do remote assistance.
        var linked = page.ServiceProvider.GetRequiredService<AccessibleTrader.Core.Services.Sharing.ILinkedCharts>();
        Assert.IsType<AccessibleTrader.Core.Services.Sharing.Relay.RelayLinkedCharts>(linked);
        Assert.False(linked.CanRemoteAssist);
        Assert.Same(linked, page.ServiceProvider.GetRequiredService<AccessibleTrader.Core.Services.Sharing.ILinkedChartsPanel>());
        Assert.DoesNotContain(full.Services.GetServices<IHostedService>(), s => s is RemoteAssistSweeper);
    }
}
