using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Settings > Appearance > Draw headline markers: present right after day separators, labelled
/// and hinted, on by default, saves and speaks its confirmation sentence immediately, and Cancel
/// puts it back.
/// </summary>
public class HeadlineMarkerSettingsTests
{
    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.SettingsModal>
        OpenSettings(BlazorTestHarness h) =>
        h.OpenModal<AccessibleTrader.BlazorClient.Components.SettingsModal>(
            bus => bus.Publish(new OpenSettingsEvent()));

    private static string Normalize(string text) =>
        string.Join(" ", text.Split(default(char[]), StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public void The_checkbox_is_next_to_day_separators_labelled_hinted_and_on_by_default()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenSettings(h);

        var box = cut.Find("input#s-headline-markers");
        Assert.Equal("checkbox", box.GetAttribute("type"));
        Assert.True(box.HasAttribute("checked"), "headline markers are off by default");
        Assert.Equal("s-headline-markers-hint", box.GetAttribute("aria-describedby"));
        Assert.Equal("Draw headline markers", cut.Find("label[for=s-headline-markers]").TextContent.Trim());
        Assert.Equal(
            "Draws a small triangle under each bar that has a news headline. The triangle is solid when one of the headlines is marked important, and hollow otherwise. Headlines are spoken either way.",
            Normalize(cut.Find("#s-headline-markers-hint").TextContent));

        // Its markup comes after the day separators row.
        string markup = cut.Markup;
        Assert.True(markup.IndexOf("s-day-separators", StringComparison.Ordinal)
                    < markup.IndexOf("s-headline-markers", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Turning_it_off_saves_speaks_the_off_sentence_and_redraws()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenSettings(h);
        var spoken = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(spoken.Add);
        var redraws = 0;
        h.EventBus.Subscribe<RedrawEvent>(_ => redraws++);

        await cut.Find("input#s-headline-markers").ChangeAsync(new ChangeEventArgs { Value = false });

        h.SettingsManager.Received().SetSetting(SettingsKeys.ShowHeadlineMarkers,
            Arg.Is<JToken>(t => t.ToObject<bool>() == false));
        h.SettingsManager.Received().SaveSettings();
        var last = Assert.Single(spoken);
        Assert.Equal("Headline markers off. Headlines are still spoken.", last.Message);
        Assert.Equal(SpeechChannel.Interface, last.Channel);
        Assert.True(redraws >= 1, "no RedrawEvent was published");
    }

    [Fact]
    public async Task Turning_it_on_speaks_the_on_sentence()
    {
        using var h = new BlazorTestHarness();
        h.SettingsManager.GetSetting(SettingsKeys.ShowHeadlineMarkers, Arg.Any<JToken?>())
            .Returns(new JValue(false));
        var cut = OpenSettings(h);
        var spoken = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(spoken.Add);
        Assert.False(cut.Find("input#s-headline-markers").HasAttribute("checked"));

        await cut.Find("input#s-headline-markers").ChangeAsync(new ChangeEventArgs { Value = true });

        h.SettingsManager.Received().SetSetting(SettingsKeys.ShowHeadlineMarkers,
            Arg.Is<JToken>(t => t.ToObject<bool>() == true));
        var last = Assert.Single(spoken);
        Assert.Equal("Headline markers on. Headlines are still spoken.", last.Message);
        Assert.Equal(SpeechChannel.Interface, last.Channel);
    }

    [Fact]
    public async Task Cancel_reverts_a_previewed_headline_marker_change()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenSettings(h);
        await cut.Find("input#s-headline-markers").ChangeAsync(new ChangeEventArgs { Value = false });

        var cancel = cut.FindAll("div.modal-footer button").First(b => b.TextContent.Trim() == "Cancel");
        await cancel.ClickAsync(new MouseEventArgs());

        // Back to the value the dialog opened with (on, the default).
        h.SettingsManager.Received().SetSetting(SettingsKeys.ShowHeadlineMarkers,
            Arg.Is<JToken>(t => t.ToObject<bool>() == true));
    }

    [Fact]
    public void The_facade_reports_the_setting_on_by_default()
    {
        var store = Substitute.For<ISettingsManager>();
        store.GetSetting(Arg.Any<string>(), Arg.Any<JToken?>()).Returns((JToken?)null);
        Assert.True(new AppSettings(store).ShowHeadlineMarkers);
    }
}
