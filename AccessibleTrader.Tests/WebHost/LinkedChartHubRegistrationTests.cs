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
    public void The_download_has_neither_hub()
    {
        using var bridges = new PluginBridgeScope();
        using var full = WebHostIntegration.FullFactory();

        Assert.Null(full.Services.GetService<SharedChartHub>());
        Assert.Null(full.Services.GetService<RemoteAssistHub>());
        Assert.DoesNotContain(full.Services.GetServices<IHostedService>(), s => s is RemoteAssistSweeper);
    }
}
