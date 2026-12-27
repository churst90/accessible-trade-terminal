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
/// <b>Startup says one thing, once: the startup greeting.</b>
///
/// <para>
/// A first visit's sentence and a guest's notice are composed into ONE utterance, handed to the
/// layout to say after its first render (accessibility lead 2026-12-26: "Ready.", the first-visit
/// sentence and the guest notice went out as three assertive lines inside 23 ms, and a live
/// region keeps only the last). The guest part is said once per browser session, never on a
/// reload and never to a signed-in user. Startup itself publishes none of it.
/// </para>
/// </summary>
public class GuestStartupNoticeTests
{
    private static async Task<(SpyEventBus Bus, AppStartupService Startup)> Start(
        VisitorSession? visitor, FirstVisitOutcome firstVisit = FirstVisitOutcome.None, bool resumed = false)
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
        var orchestrator = Substitute.For<IMarketOrchestrator>();
        orchestrator.OpenFirstVisitChartAsync().Returns(Task.FromResult(firstVisit));
        services.AddSingleton(orchestrator);
        if (visitor != null) services.AddSingleton(visitor);
        if (resumed)
        {
            var autosave = Substitute.For<AccessibleTrader.Core.Services.Workspace.ISessionAutosaveService>();
            autosave.TryResumeAtStartup().Returns(true);
            services.AddSingleton(autosave);
        }
        var startup = new AppStartupService(services.BuildServiceProvider(), NullLogger<AppStartupService>.Instance);
        await startup.InitializeAsync();
        return (bus, startup);
    }

    // Everything startup said, less the settings-file warning: CorruptFileQuarantine's reports
    // are process-wide, and a persistence test running alongside this class fills them, so
    // AnnounceQuarantinedFiles could say it here too (a flake seen 2026-12-27, 3 runs in 4).
    private static IEnumerable<FeedbackRequestEvent> SaidAtStartup(SpyEventBus bus) =>
        bus.Log.OfType<FeedbackRequestEvent>().Where(e =>
            !(e.Message is { } m && m.StartsWith("Warning: ") && m.EndsWith("Defaults are in use.")));

    private static VisitorSession Guest(bool announce, double idleHours = 2)
    {
        var visitor = new VisitorSession();
        visitor.MarkGuest(announce, idleHours);
        return visitor;
    }

    private const string Opened =
        "Opened BTC USD on Bitstamp, daily chart. Press Alt+G for the Go bar to open another.";

    private const string GuestNotice =
        "Guest session. Your setup is kept until you close the browser, or after 2 hours with no tab open. Press F12 for Settings to sign in.";

    [Fact]
    public async Task A_guests_first_visit_is_one_greeting_that_opens_the_chart_and_says_the_session()
    {
        var (bus, startup) = await Start(Guest(announce: true), FirstVisitOutcome.Opened);

        var greeting = startup.TakeGreeting();

        Assert.NotNull(greeting);
        Assert.Equal(Opened + " " + GuestNotice, greeting!.Text);
        Assert.True(greeting.FocusChart);
        // Handed over once, and startup said none of it itself.
        Assert.Null(startup.TakeGreeting());
        Assert.Empty(SaidAtStartup(bus));
    }

    [Fact]
    public async Task A_signed_in_or_desktop_first_visit_hears_only_the_chart()
    {
        foreach (var visitor in new[] { new VisitorSession(), null })
        {
            var (bus, startup) = await Start(visitor, FirstVisitOutcome.Opened);

            Assert.Equal(new StartupGreeting(Opened, FocusChart: true), startup.TakeGreeting());
            Assert.Empty(SaidAtStartup(bus));
        }
    }

    [Fact]
    public async Task When_the_default_chart_is_not_on_offer_the_greeting_gives_the_key_and_focus_stays()
    {
        var (_, startup) = await Start(Guest(announce: true), FirstVisitOutcome.NotOffered);

        Assert.Equal(new StartupGreeting(
            "No chart is open. Press Alt+G for the Go bar to open one. " + GuestNotice, FocusChart: false),
            startup.TakeGreeting());
    }

    [Fact]
    public async Task A_guest_reload_says_neither_and_a_guest_with_a_resumed_chart_hears_only_the_notice()
    {
        var (_, reload) = await Start(Guest(announce: false), FirstVisitOutcome.None);
        Assert.Null(reload.TakeGreeting());

        var (_, resumed) = await Start(Guest(announce: true), FirstVisitOutcome.None);
        Assert.Equal(new StartupGreeting(GuestNotice, FocusChart: false), resumed.TakeGreeting());

        var (_, nobody) = await Start(null, FirstVisitOutcome.None);
        Assert.Null(nobody.TakeGreeting());
    }

    [Fact]
    public async Task A_resumed_session_puts_focus_on_the_chart_and_adds_no_words_of_its_own()
    {
        // A reload resumes the session, which says "Resumed ..." and "Ready." itself; focus was
        // left on the page, so the arrows did nothing until the user tabbed (lead 2026-12-26).
        var (_, reload) = await Start(Guest(announce: false), resumed: true);
        Assert.Equal(new StartupGreeting("", FocusChart: true), reload.TakeGreeting());

        var (_, desktop) = await Start(null, resumed: true);
        Assert.Equal(new StartupGreeting("", FocusChart: true), desktop.TakeGreeting());

        var (_, guest) = await Start(Guest(announce: true), resumed: true);
        Assert.Equal(new StartupGreeting(GuestNotice, FocusChart: true), guest.TakeGreeting());
    }

    [Theory]
    [InlineData(2, "2 hours")]
    [InlineData(1, "1 hour")]
    [InlineData(0.5, "30 minutes")]
    public void The_footer_and_the_spoken_notice_say_the_same_thing_with_the_servers_idle_limit(double hours, string span)
    {
        // The footer once said "kept for this visit only" while speech said "until you close
        // the browser". One clause now feeds both, and the hours come from Accounts:GuestIdleHours.
        var visitor = Guest(announce: true, idleHours: hours);
        string kept = $"your setup is kept until you close the browser, or after {span} with no tab open";

        Assert.Equal($"Guest session. Y{kept[1..]}. Press F12 for Settings to sign in.", visitor.StartupNotice);
        Assert.Equal($"Guest session: {kept}. Trading carries risk.", visitor.FooterNotice);
    }

    [Fact]
    public void A_server_that_clears_at_once_does_not_promise_hours()
    {
        Assert.Equal("Guest session: your setup is kept until you close the browser, or until no tab is open. Trading carries risk.",
            Guest(announce: true, idleHours: 0).FooterNotice);
    }
}
