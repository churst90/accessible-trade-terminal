using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public class CustomScriptsPineTests
{
    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>
        Open(BlazorTestHarness h) =>
        h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(
            bus => bus.Publish(new OpenCustomScriptsEvent()));

    [Fact]
    public void AddToChartRegistersProviderAndSeriesAndAnnounces()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        var updates = new List<IndicatorUpdatedEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        h.EventBus.Subscribe<IndicatorUpdatedEvent>(updates.Add);

        string script = "//@version=6\nindicator(\"Tiny Test\", overlay=true)\nplot(close, \"Close\")\nhline(70, \"Overbought\", color=color.red)\n";
        cut.Find("#cs-pine-code").Change(script);
        cut.Find("button[aria-label='Add to chart as Pine Script']").Click();

        h.SeriesManager.Received(1).RegisterSeriesFromMetadata(
            Arg.Is<IndicatorMetadata>(m => m.Name == "Tiny Test" && m.Code.StartsWith("PINE_")));
        Assert.Single(updates);
        var registry = h.Ctx.Services.GetRequiredService<IRuntimeIndicatorRegistry>();
        var provider = Assert.IsType<AccessibleTrader.Core.PineScript.Host.PineIndicatorProvider>(
            registry.All.Single(p => p.GetIndicators().Any(m => m.Name == "Tiny Test")));
        Assert.Single(provider.GetIndicators());
        var said = feedback.Single(e => e.Type == FeedbackType.StateChange);
        Assert.Equal("Added Tiny Test: 1 plots, 1 levels.", said.Message);
        Assert.Equal(AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface, said.Channel);
        Assert.Contains("Added Tiny Test: 1 plots, 1 levels.", cut.Markup);
    }

    [Fact]
    public void CompileErrorsListInPanelAndSpeakOneInterfaceLine()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        string script = "//@version=6\nindicator(\"Broken\")\nplot(\n";
        cut.Find("#cs-pine-code").Change(script);
        cut.Find("button[aria-label='Add to chart as Pine Script']").Click();

        var said = Assert.Single(feedback);
        Assert.Equal(FeedbackType.Error, said.Type);
        Assert.Equal(AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface, said.Channel);
        Assert.False(said.Interrupt);
        Assert.StartsWith("Broken has 1 error. First, line 3: ", said.Message);
        Assert.Contains("Line 3, column ", cut.Markup);
        h.JournalService.Received(1).Add(Arg.Is<JournalEntry>(j => j.Text == said.Message));
        h.SeriesManager.DidNotReceive().RegisterSeriesFromMetadata(Arg.Any<IndicatorMetadata>(), Arg.Any<Dictionary<string, object>?>());
    }
}
