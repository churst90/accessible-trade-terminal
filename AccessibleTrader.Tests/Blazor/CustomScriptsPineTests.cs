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
        Assert.Equal("Added Tiny Test: 1 plot, 1 level. Press N on it to narrate it.", said.Message);
        Assert.Equal(AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface, said.Channel);
        Assert.Contains("Added Tiny Test: 1 plot, 1 level.", cut.Markup);
        // Spoken once through the app; the text on screen is not a second, live announcement.
        Assert.Single(feedback);
        Assert.Empty(cut.FindAll("[aria-live], [role=status], [role=alert]"));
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
        var list = cut.Find("ul[aria-label='Pine Script errors']");
        Assert.Contains("Line 3, column ", list.QuerySelector("li")!.TextContent);
        Assert.Empty(cut.FindAll("[aria-live], [role=status], [role=alert]"));
        h.JournalService.Received(1).Add(Arg.Is<JournalEntry>(j => j.Text == said.Message));
        h.SeriesManager.DidNotReceive().RegisterSeriesFromMetadata(Arg.Any<IndicatorMetadata>(), Arg.Any<Dictionary<string, object>?>());
    }

    [Fact]
    public void EveryOutcomeIsSpokenOnceEvenTheQuietOnes()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("button[aria-label='Add to chart as Pine Script']").Click();
        var empty = Assert.Single(feedback);
        Assert.Equal("Pine code is empty.", empty.Message);
        Assert.Equal(FeedbackType.Error, empty.Type);
        Assert.Equal(AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface, empty.Channel);

        feedback.Clear();
        cut.Find("#cs-pine-code").Change("//@version=6\nindicator(\"Nothing\")\nx = close\n");
        cut.Find("button[aria-label='Add to chart as Pine Script']").Click();
        Assert.Equal("The script draws nothing.", Assert.Single(feedback).Message);
        Assert.Empty(cut.FindAll("[aria-live], [role=status], [role=alert]"));
    }

    [Fact]
    public void UnsupportedFeaturesAreSpokenJournaledAndListed()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#cs-pine-code").Change("//@version=6\nindicator(\"Lines\", overlay=true)\nplot(close)\nline.new(bar_index, close, bar_index + 1, close)\n");
        cut.Find("button[aria-label='Add to chart as Pine Script']").Click();

        var said = Assert.Single(feedback);
        Assert.Equal("This script uses 1 feature the terminal does not support yet. The list is below the Add button.", said.Message);
        Assert.Equal(FeedbackType.Error, said.Type);
        h.JournalService.Received(1).Add(Arg.Is<JournalEntry>(j => j.Text == said.Message));
        Assert.Single(cut.FindAll("ul[aria-label='Features not supported yet'] li"));
        h.SeriesManager.DidNotReceive().RegisterSeriesFromMetadata(Arg.Any<IndicatorMetadata>(), Arg.Any<Dictionary<string, object>?>());
    }

    [Theory]
    [InlineData(0, 0, "Added X: no plots, no levels. Press N on it to narrate it.")]
    [InlineData(1, 1, "Added X: 1 plot, 1 level. Press N on it to narrate it.")]
    [InlineData(3, 2, "Added X: 3 plots, 2 levels. Press N on it to narrate it.")]
    public void AddedSentenceCountsInPlainEnglish(int plots, int levels, string expected)
        => Assert.Equal(expected, AccessibleTrader.Core.PineScript.Host.PineIndicatorProvider.AddedSentence("X", plots, levels));
}
