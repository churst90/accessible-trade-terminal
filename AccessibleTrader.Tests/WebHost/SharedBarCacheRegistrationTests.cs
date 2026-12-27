using System.Reflection;
using AccessibleTrader.Core.Services;
using AccessibleTrader.WebHost.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// The shared bar cache is the hosted site's and nobody else's: the real hosted WebHost gives
/// every visitor's DataService the same cache and runs the warmer; the local (Full) head has
/// neither, so a desktop user's fetches are exactly what they were.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class SharedBarCacheRegistrationTests : IDisposable
{
    private readonly string _dataRoot = TestTemp.NewDir("att-shared-bars-");

    public void Dispose()
    {
        try { Directory.Delete(_dataRoot, recursive: true); } catch { /* best effort */ }
    }

    private static SharedBarCache? CacheOf(IDataService service) =>
        (SharedBarCache?)typeof(DataService)
            .GetField("_sharedBars", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(service);

    [Fact]
    public void The_hosted_head_gives_every_visitor_the_same_cache_and_runs_the_warmer()
    {
        using var bridges = new PluginBridgeScope();
        using var hosted = WebHostIntegration.HostedFactory(_dataRoot);

        var cache = hosted.Services.GetRequiredService<SharedBarCache>();
        using (var visitorA = hosted.Services.CreateScope())
        using (var visitorB = hosted.Services.CreateScope())
        {
            Assert.Same(cache, CacheOf(visitorA.ServiceProvider.GetRequiredService<IDataService>()));
            Assert.Same(cache, CacheOf(visitorB.ServiceProvider.GetRequiredService<IDataService>()));
        }
        Assert.Contains(hosted.Services.GetServices<IHostedService>(), s => s is HostedBarWarmer);
    }

    [Fact]
    public void The_local_head_has_no_shared_cache_and_no_warmer()
    {
        using var bridges = new PluginBridgeScope();
        using var full = WebHostIntegration.FullFactory();

        Assert.Null(full.Services.GetService<SharedBarCache>());
        using (var scope = full.Services.CreateScope())
            Assert.Null(CacheOf(scope.ServiceProvider.GetRequiredService<IDataService>()));
        Assert.DoesNotContain(full.Services.GetServices<IHostedService>(), s => s is HostedBarWarmer);
    }
}
