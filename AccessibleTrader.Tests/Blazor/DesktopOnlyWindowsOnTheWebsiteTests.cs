using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Interfaces;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// On the website the Strategies window, API Keys and the AI analyst are not there, so their keys and Go bar
/// commands used to open nothing and say nothing. They now say so; the desktop opens them as before, and Pine
/// (Alt+Comma, PINE, SCR) opens on both.
/// </summary>
public class DesktopOnlyWindowsOnTheWebsiteTests
{
    private static (BlazorTestHarness H, CommandDispatcher D, List<object> Opened) Head(HostMode mode)
    {
        var h = new BlazorTestHarness();
        var opened = new List<object>();
        h.EventBus.Subscribe<OpenStrategiesEvent>(opened.Add);
        h.EventBus.Subscribe<OpenApiKeysEvent>(opened.Add);
        h.EventBus.Subscribe<OpenAIAnalystEvent>(opened.Add);
        h.EventBus.Subscribe<OpenCustomScriptsEvent>(opened.Add);
        var d = new CommandDispatcher(h.EventBus, Substitute.For<INavigationEngine>(), h.WorkspaceStore,
            Substitute.For<IBarDetailService>(), new IndicatorCrossingEngine(h.WorkspaceStore, h.EventBus),
            demo: new DemoPolicy(mode));
        return (h, d, opened);
    }

    [Theory]
    [InlineData(SystemCommand.OpenStrategies, "The Strategies window is not on the website. Use the desktop app for it.")]
    [InlineData(SystemCommand.OpenApiKeys, "API Keys is not on the website. Use the desktop app for it.")]
    [InlineData(SystemCommand.OpenAIAnalyst, "The AI analyst is not on the website. Use the desktop app for it.")]
    public void On_the_website_a_desktop_only_window_says_so(SystemCommand command, string said)
    {
        var (h, d, opened) = Head(HostMode.Hosted);
        using var _ = h;
        var heard = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(heard.Add);

        d.Dispatch(command);           // its key
        d.DispatchFromGoBar(command);  // its Go bar command

        Assert.Empty(opened);
        Assert.Equal(new[] { said, said }, heard.Select(e => e.Message));
        Assert.All(heard, e => Assert.Equal(FeedbackType.Error, e.Type));
    }

    [Theory]
    [InlineData(SystemCommand.OpenStrategies)]
    [InlineData(SystemCommand.OpenApiKeys)]
    [InlineData(SystemCommand.OpenAIAnalyst)]
    public void On_the_desktop_they_open(SystemCommand command)
    {
        var (h, d, opened) = Head(HostMode.Full);
        using var _ = h;

        d.Dispatch(command);

        Assert.Single(opened);
    }

    [Theory]
    [InlineData(SystemCommand.OpenCustomScripts)]
    [InlineData(SystemCommand.OpenPineScript)]
    public void Pine_opens_on_the_website(SystemCommand command)
    {
        var (h, d, opened) = Head(HostMode.Hosted);
        using var _ = h;

        d.Dispatch(command);

        Assert.IsType<OpenCustomScriptsEvent>(Assert.Single(opened));
    }
}
