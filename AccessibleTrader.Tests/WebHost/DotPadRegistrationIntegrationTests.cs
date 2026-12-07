using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Accessibility.Canute;
using AccessibleTrader.Core.Services.Accessibility.Dotpad;
using AccessibleTrader.Core.Services.Accessibility.Dotpad.Serial;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// Which Dot Pad driver the real WebHost builds. On Linux the local (Full) head gets the
/// serial driver, because the Dot Pad is plugged into the machine it runs on; the hosted
/// and demo heads never do, because that machine is a server and its USB ports are not
/// the user's. Resolving it also proves the container can construct it.
/// </summary>
[Collection("ProviderCredentialBridge")]
public sealed class DotPadRegistrationIntegrationTests : IDisposable
{
    private readonly string _dataRoot = TestTemp.NewDir("att-dotpad-di-");

    public void Dispose()
    {
        try { Directory.Delete(_dataRoot, recursive: true); } catch { /* best effort */ }
    }

    private static IDotPadNative Resolve(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<WebHostDemoMode> factory)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IDotPadNative>();
    }

    private static ITactileDriver ResolveDriver(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<WebHostDemoMode> factory)
    {
        using var scope = factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<ITactileDriver>();
    }

    [Fact]
    public void FullMode_OnLinux_DrivesTheDotPadThroughTheSerialDriver()
    {
        if (!OperatingSystem.IsLinux()) return;
        // Booting a host assigns the process-wide PluginHostServices bridges; put them back or
        // every later provider test asks the real (empty) credential store.
        using var bridges = new PluginBridgeScope();
        using var factory = WebHostIntegration.FullFactory();
        Assert.IsType<SerialDotPadNative>(Resolve(factory));
    }

    [Fact]
    public void TheDemoAndHostedHeads_NeverGetTheSerialDriver()
    {
        // Booting a host assigns the process-wide PluginHostServices bridges; put them back or
        // every later provider test asks the real (empty) credential store.
        using var bridges = new PluginBridgeScope();
        using var demo = WebHostIntegration.DemoFactory();
        Assert.IsNotType<SerialDotPadNative>(Resolve(demo));
        using var hosted = WebHostIntegration.HostedFactory(_dataRoot);
        Assert.IsNotType<SerialDotPadNative>(Resolve(hosted));
    }

    [Fact]
    public void FullMode_OnLinux_TriesTheDotPadThenTheCanute()
    {
        if (!OperatingSystem.IsLinux()) return;
        // Booting a host assigns the process-wide PluginHostServices bridges; put them back or
        // every later provider test asks the real (empty) credential store.
        using var bridges = new PluginBridgeScope();
        using var factory = WebHostIntegration.FullFactory();
        var any = Assert.IsType<FirstConnectedTactileDriver>(ResolveDriver(factory));
        Assert.Equal(new[] { typeof(DotpadTactileDriver), typeof(CanuteTactileDriver) },
            any.Drivers.Select(d => d.GetType()));
    }

    [Fact]
    public void TheDemoAndHostedHeads_NeverLookForACanute()
    {
        // Booting a host assigns the process-wide PluginHostServices bridges; put them back or
        // every later provider test asks the real (empty) credential store.
        using var bridges = new PluginBridgeScope();
        using var demo = WebHostIntegration.DemoFactory();
        Assert.IsNotType<FirstConnectedTactileDriver>(ResolveDriver(demo));
        using var hosted = WebHostIntegration.HostedFactory(_dataRoot);
        Assert.IsNotType<FirstConnectedTactileDriver>(ResolveDriver(hosted));
    }
}
