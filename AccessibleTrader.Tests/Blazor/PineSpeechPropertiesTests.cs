using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;
using Bunit;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public sealed class PineSpeechPropertiesTests
{
    private static ChartSeries PineSeries(string id, string kind, string title, string note, bool say)
    {
        var config = new SeriesConfig
        {
            Id = id,
            Name = title,
            FriendlyName = title,
            IndicatorCode = "PINE_test",
            Pane = "Main",
        };
        config.Components.Add(new ComponentConfig
        {
            Name = "p0",
            DisplayName = title,
            DisplayType = ComponentDisplayType.Line,
            IsVisible = true,
            IsEnabled = true,
            PineKind = kind,
            ScriptOutputName = kind == "bgcolor" ? "Background colours" : "Plots",
            ScriptLine = "Line 4: plot(close)",
            SpeechNote = note,
            SayColourChanges = say,
        });
        return new ChartSeries(config, new SeriesDataBuffer { SeriesId = id });
    }

    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.PropertiesModal> Open(
        BlazorTestHarness h, ChartSeries series)
    {
        var state = WorkspaceState.Initial with
        {
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = series.Id,
        };
        h.WorkspaceStore.State.Returns(_ => state);
        return h.OpenModal<AccessibleTrader.BlazorClient.Components.PropertiesModal>(
            bus => bus.Publish(new OpenPropertiesEvent(series.Id)));
    }

    [Fact]
    public void Pine_plot_has_one_colour_checkbox_with_the_gate_note_and_script_description()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h, PineSeries("pine-1", "plot", "Momentum",
            "Colour takes 2 names and changes on 10% of bars; spoken.", say: true));
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Speech").Click();

        var label = cut.FindAll("label").First(l => l.TextContent.Contains("Say colour changes"));
        var input = label.QuerySelector("input[type='checkbox']")!;
        Assert.True(input.HasAttribute("checked"));
        string? describedBy = input.GetAttribute("aria-describedby");
        Assert.False(string.IsNullOrEmpty(describedBy));
        var hint = cut.Find("#" + describedBy);
        Assert.Contains("Colour takes 2 names and changes on 10% of bars; spoken.", hint.TextContent);
        Assert.Contains("Line 4: plot(close)", cut.Markup);
        Assert.Contains("Plots", cut.Markup);
    }

    [Fact]
    public void Pine_bgcolor_calls_its_checkbox_say_tint_changes_and_defaults_from_gate()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h, PineSeries("pine-2", "bgcolor", "Tint",
            "Colour takes 4 names and changes on 50% of bars; not spoken.", say: false));
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Speech").Click();

        var label = cut.FindAll("label").First(l => l.TextContent.Contains("Say tint changes"));
        var input = label.QuerySelector("input[type='checkbox']")!;
        Assert.False(input.HasAttribute("checked"));
        Assert.DoesNotContain("Say colour changes", cut.Markup);
    }

    [Fact]
    public void Colour_checkbox_follows_this_charts_bars_and_a_click_is_the_users_choice()
    {
        // The probe default says no, but this chart's 10 bars change colour once: the gate on the
        // loaded bars says yes, and the box shows that. Unticking it stores the user's choice.
        using var h = new BlazorTestHarness();
        var series = PineSeries("pine-3", "plot", "Momentum", "", say: false);
        series.Data.ComponentData["p0"] = Enumerable.Range(1, 10).Select(i => (double)i).ToArray();
        series.Data.ComponentData["p0_argb"] = Enumerable.Range(0, 10)
            .Select(i => i < 5 ? (double)0xFF00BCD4 : (double)0xFFF23645).ToArray();
        var cut = Open(h, series);
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Speech").Click();

        var input = cut.FindAll("label").First(l => l.TextContent.Contains("Say colour changes"))
            .QuerySelector("input[type='checkbox']")!;
        Assert.True(input.HasAttribute("checked"));
        var hint = cut.Find("#" + input.GetAttribute("aria-describedby"));
        Assert.Contains("so changes are spoken by default", hint.TextContent);

        input.Change(false);
        Assert.False(cut.FindAll("label").First(l => l.TextContent.Contains("Say colour changes"))
            .QuerySelector("input[type='checkbox']")!.HasAttribute("checked"));
        cut.Find("#props-save").Click();
        h.WorkspaceStore.Received().Dispatch(Arg.Is<UpdateSeriesAction>(a =>
            a.Series.Single(x => x.Id == "pine-3").Components[0].UserSayColourChanges == false));
    }

    [Fact]
    public void Colour_checkbox_without_a_note_points_at_nothing()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h, PineSeries("pine-4", "plot", "Momentum", "", say: true));
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Speech").Click();
        var input = cut.FindAll("label").First(l => l.TextContent.Contains("Say colour changes"))
            .QuerySelector("input[type='checkbox']")!;
        Assert.False(input.HasAttribute("aria-describedby"));
    }

    [Fact]
    public async Task Settings_has_the_global_say_emoji_names_switch_on_by_default()
    {
        using var h = new BlazorTestHarness();
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.SettingsModal>(
            bus => bus.Publish(new OpenSettingsEvent()));
        await cut.InvokeAsync(() => cut.FindAll("button").First(b => b.TextContent.Trim() == "Speech").Click());
        Assert.Contains("Say emoji names in scripts", cut.Markup);
        var input = cut.Find("#s-say-emoji-names");
        Assert.True(input.HasAttribute("checked"));
        Assert.Contains("rocket", cut.Markup);
    }

}
