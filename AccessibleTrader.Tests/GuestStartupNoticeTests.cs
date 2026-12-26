using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests;

/// <summary>
/// A guest on the hosted chart hears once, at startup, that their setup lasts until the browser
/// closes and that F12 has the way to sign in. Not on a reload, not for a signed-in user, and
/// never cutting across the chart's own startup speech.
/// </summary>
public class GuestStartupNoticeTests
{
    private static async Task<SpyEventBus> Start(VisitorSession? visitor)
    {
        var bus = new SpyEventBus();
        var services = new ServiceCollection();
        services.AddSingleton<IDataService>(Substitute.For<IDataService>());
        services.AddSingleton<IPluginLoaderService>(Substitute.For<IPluginLoaderService>());
        services.AddSingleton<IIndicatorService>(Substitute.For<IIndicatorService>());
        services.AddSingleton<IDataOrchestrationService>(Substitute.For<IDataOrchestrationService>());
        services.AddSingleton<IInputRouter>(Substitute.For<IInputRouter>());
        services.AddSingleton<IChartCommandManager>(Substitute.For<IChartCommandManager>());
        services.AddSingleton<IHistoryBufferCoordinator>(Substitute.For<IHistoryBufferCoordinator>());
        services.AddSingleton<IAccessibilityFeedbackCoordinator>(Substitute.For<IAccessibilityFeedbackCoordinator>());
        services.AddSingleton<IWorkspaceInitializer>(Substitute.For<IWorkspaceInitializer>());
        services.AddSingleton<IEventBus>(bus);
        if (visitor != null) services.AddSingleton(visitor);
        await new AppStartupService(services.BuildServiceProvider(), NullLogger<AppStartupService>.Instance)
            .InitializeAsync();
        return bus;
    }

    private static List<FeedbackRequestEvent> Notices(SpyEventBus bus) =>
        bus.Log.OfType<FeedbackRequestEvent>().Where(e => e.Message == VisitorSession.GuestStartupNotice).ToList();

    [Fact]
    public async Task A_guests_first_tab_hears_the_notice_without_interrupting_on_the_interface_channel()
    {
        var visitor = new VisitorSession();
        visitor.MarkGuest(announce: true);

        var notice = Assert.Single(Notices(await Start(visitor)));

        Assert.False(notice.Interrupt);
        Assert.False(notice.IsUserInitiated);
        Assert.Equal(SpeechChannel.Interface, notice.Channel);
    }

    [Fact]
    public async Task A_reload_a_signed_in_user_and_a_head_with_no_guests_hear_nothing()
    {
        var reload = new VisitorSession();
        reload.MarkGuest(announce: false);

        Assert.Empty(Notices(await Start(reload)));
        Assert.Empty(Notices(await Start(new VisitorSession())));
        Assert.Empty(Notices(await Start(null)));
    }
}
