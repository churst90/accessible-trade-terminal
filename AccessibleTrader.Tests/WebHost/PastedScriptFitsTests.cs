using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// A pasted script reaches the server as one SignalR message carrying the text twice (the input event's
/// value and the field's). At SignalR's 32 KB default a 16 KB Pine script dropped the connection (seen on a
/// local server, 2026-12-27), on the desktop and the website. The real WebHost's Blazor hub must take the
/// website's largest script (200 KB) twice over, and stay bounded so one visitor cannot send without end.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class PastedScriptFitsTests : IDisposable
{
    private const long LargestWebsiteScript = 200 * 1024;
    private readonly string _dataRoot = TestTemp.NewDir("att-paste-");

    public void Dispose()
    {
        try { Directory.Delete(_dataRoot, recursive: true); } catch { /* best effort */ }
    }

    // ComponentHub is internal to ASP.NET Core, so its options are resolved by type name.
    private static long? BlazorHubMessageLimit(IServiceProvider services)
    {
        var hub = Type.GetType("Microsoft.AspNetCore.Components.Server.ComponentHub, Microsoft.AspNetCore.Components.Server", throwOnError: true)!;
        var options = services.GetRequiredService(typeof(IOptions<>).MakeGenericType(typeof(HubOptions<>).MakeGenericType(hub)));
        var value = (HubOptions)options.GetType().GetProperty("Value")!.GetValue(options)!;
        return value.MaximumReceiveMessageSize;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_largest_website_script_fits_in_one_message_on_both_heads(bool hosted)
    {
        // Booting a host assigns the process-wide PluginHostServices bridges; put them back or
        // every later provider test asks the real (empty) credential store.
        using var bridges = new PluginBridgeScope();
        using var factory = hosted ? WebHostIntegration.HostedFactory(_dataRoot) : WebHostIntegration.FullFactory();

        long? limit = BlazorHubMessageLimit(factory.Services);

        Assert.NotNull(limit);
        Assert.True(limit >= 2 * LargestWebsiteScript + 16 * 1024, $"the hub takes {limit} bytes, a 200 KB paste needs over {2 * LargestWebsiteScript}");
        Assert.True(limit <= 4 * 1024 * 1024, $"the hub takes {limit} bytes; keep it bounded");
    }
}
