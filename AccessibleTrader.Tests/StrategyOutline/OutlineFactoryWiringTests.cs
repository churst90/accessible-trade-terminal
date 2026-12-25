using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.WebHost;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace AccessibleTrader.Tests.StrategyOutlineTests;

/// <summary>
/// The factory takes the outline library as an optional constructor argument, so a host that
/// built it without the library would quietly keep every strategy on the old engine. The unit
/// tests build the factory by hand; this one asks the hosted container for it. HostParityTests
/// keeps the desktop registration the same.
/// </summary>
public class OutlineFactoryWiringTests
{
    [Fact]
    public void The_hosted_factory_is_given_the_outline_library()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton(new DemoPolicy(isDemo: false));
        services.AddAccessibleTraderWebHostServices();
        // A stand-in, so the test never reads or writes a real strategies.json.
        var outlines = Substitute.For<IOutlineLibrary>();
        services.AddScoped(_ => outlines);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var factory = scope.ServiceProvider.GetRequiredService<IConfigurableStrategyFactory>();

        var field = typeof(ConfigurableStrategyFactory).GetField("_outlines",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        Assert.Same(outlines, field.GetValue(Assert.IsType<ConfigurableStrategyFactory>(factory)));
    }

    [Fact]
    public void The_hosted_coordinator_and_auto_loader_are_given_the_outline_library()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton(new DemoPolicy(isDemo: false));
        services.AddAccessibleTraderWebHostServices();
        var outlines = Substitute.For<IOutlineLibrary>();
        services.AddScoped(_ => outlines);
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = provider.CreateScope();

        var coordinator = scope.ServiceProvider.GetRequiredService<IStrategyModalCoordinator>();
        var loader = scope.ServiceProvider.GetRequiredService<StrategyAutoLoader>();

        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        Assert.Same(outlines, typeof(StrategyModalCoordinator).GetField("_outlines", flags)!
            .GetValue(Assert.IsType<StrategyModalCoordinator>(coordinator)));
        Assert.Same(outlines, typeof(StrategyAutoLoader).GetField("_outlines", flags)!.GetValue(loader));
    }
}
