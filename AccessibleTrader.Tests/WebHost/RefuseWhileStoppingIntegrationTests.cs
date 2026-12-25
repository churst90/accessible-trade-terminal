using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// <see cref="AccessibleTrader.Tests.Updates.RefuseWhileStoppingTests"/> shows the turning-away
/// keeps a stop short; this shows <c>Program.cs</c> puts it in front of the browser's session
/// (<c>/_blazor</c>), so a tab reconnecting during a stop cannot hold the server for 30 seconds.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class RefuseWhileStoppingIntegrationTests : IDisposable
{
    private readonly PluginBridgeScope _bridges = new();
    public void Dispose() => _bridges.Dispose();

    [Fact]
    public async Task Once_the_server_starts_stopping_a_reconnecting_tab_is_turned_away()
    {
        using var factory = WebHostIntegration.FullFactory();
        using var client = WebHostIntegration.NewClient(factory);
        var negotiate = () => client.PostAsync("/_blazor/negotiate?negotiateVersion=1", content: null);

        var before = await negotiate();
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);

        factory.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();
        var during = await negotiate();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, during.StatusCode);
    }
}
