using System.Collections.Immutable;
using System.Globalization;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Sdk.Models;
using Bunit;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public class PineInputsPropertiesTests
{
    private const string Script = """
        //@version=6
        indicator("Inputs test")
        len = input.int(3, "Length", minval=1, maxval=50)
        sym = input.symbol("NASDAQ:AAPL", "Symbol")
        show = input.bool(true, "Show")
        kind = input.string("SMA", "Kind", options=["SMA", "EMA"])
        col = input.color(color.blue, "Colour")
        idle = input.float(1.5, "Idle", active=false)
        plot(len + (show ? 1 : 0), "out")
        """;

    private static IndicatorMetadata PineMeta() =>
        new PineIndicatorProvider(Script).GetIndicators().Single();

    private static IndicatorMetadata PlainMeta() => new()
    {
        Code = "PLAIN",
        Name = "Plain",
        DefaultPane = "Main",
        Parameters =
        {
            new IndicatorParameterMetadata
            {
                Name = "Period", DisplayName = "Period", DataType = typeof(int), DefaultValue = 14,
            },
        },
        Components = { new IndicatorComponentMetadata { Name = "Line", DisplayName = "Line" } },
    };

    private static ChartSeries SeriesFrom(IndicatorMetadata meta, string id = "pine-1")
    {
        var config = new SeriesConfig
        {
            Id = id,
            Name = meta.Name,
            FriendlyName = meta.Name,
            IndicatorCode = meta.Code,
            Pane = "Main",
        };
        foreach (var p in meta.Parameters)
        {
            if (p.DataType == typeof(string))
                config.StringParameters[p.Name] = p.DefaultValue?.ToString() ?? "";
            else if (p.DataType == typeof(bool))
                config.Parameters[p.Name] = p.DefaultValue is bool b && b ? 1 : 0;
            else
                config.Parameters[p.Name] = Convert.ToDouble(p.DefaultValue ?? 0.0, CultureInfo.InvariantCulture);
        }
        config.Components.Add(new ComponentConfig
        {
            Name = "p0", DisplayName = "out", DisplayType = ComponentDisplayType.Line,
            IsVisible = true, IsEnabled = true,
        });
        return new ChartSeries(config, new SeriesDataBuffer { SeriesId = id });
    }

    private sealed class Opened : IDisposable
    {
        public void Dispose() => Harness.Dispose();
        public required BlazorTestHarness Harness { get; init; }
        public required IRenderedComponent<AccessibleTrader.BlazorClient.Components.PropertiesModal> Cut { get; init; }
        public required List<FeedbackRequestEvent> Feedback { get; init; }
        public required List<IndicatorUpdatedEvent> Updates { get; init; }
        public required ChartSeries Series { get; init; }
        public required IndicatorMetadata Meta { get; init; }
    }

    private static Opened Open(IndicatorMetadata meta, Action<ChartSeries>? setup = null)
    {
        var h = new BlazorTestHarness();
        var series = SeriesFrom(meta);
        setup?.Invoke(series);
        var state = WorkspaceState.Initial with
        {
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = series.Id,
        };
        h.WorkspaceStore.State.Returns(_ => state);
        h.IndicatorService.GetAvailableIndicators().Returns(new List<IndicatorMetadata> { meta });
        var feedback = new List<FeedbackRequestEvent>();
        var updates = new List<IndicatorUpdatedEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(e => { if (e.Message != null) feedback.Add(e); });
        h.EventBus.Subscribe<IndicatorUpdatedEvent>(e => updates.Add(e));
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.PropertiesModal>(
            bus => bus.Publish(new OpenPropertiesEvent(series.Id)));
        return new Opened
        {
            Harness = h, Cut = cut, Feedback = feedback, Updates = updates, Series = series, Meta = meta,
        };
    }

    // ── tab placement and keyboard ───────────────────────────────────────────

    [Fact]
    public void Reset_with_only_inactive_inputs_puts_focus_on_the_Inputs_tab()
    {
        var meta = new PineIndicatorProvider("""
            //@version=6
            indicator("Idle only")
            idle = input.float(1.5, "Idle", active=false)
            plot(idle, "out")
            """).GetIndicators().Single();
        using var o = Open(meta, s => s.Config.Parameters["in_0"] = 4);
        o.Cut.Find("button.pine-reset").Click();
        o.Harness.WaitForFocus("props-tab-inputs");
    }

    [Fact]
    public void A_pine_series_opens_on_an_Inputs_tab_first_with_its_count()
    {
        using var o = Open(PineMeta());
        var tabs = o.Cut.FindAll("[role='tab']");
        Assert.Equal("props-tab-inputs", tabs[0].GetAttribute("id"));
        Assert.Equal("Inputs (6)", tabs[0].TextContent.Trim());
        Assert.Equal("true", tabs[0].GetAttribute("aria-selected"));
        Assert.Equal("props-panel-inputs", tabs[0].GetAttribute("aria-controls"));
        Assert.NotNull(o.Cut.Find("#props-panel-inputs"));
        Assert.Equal("false", o.Cut.Find("#props-tab-general").GetAttribute("aria-selected"));
        Assert.Empty(o.Cut.FindAll("#props-tabpanel"));
        o.Harness.WaitForFocus("props-title");
    }

    [Fact]
    public void ArrowRight_from_Inputs_lands_on_General_and_focuses_its_tab()
    {
        using var o = Open(PineMeta());
        var tablist = o.Cut.WaitForElement("[role='tablist']");
        tablist.KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowRight" });
        o.Cut.WaitForAssertion(() =>
            Assert.Equal("true", o.Cut.Find("#props-tab-general").GetAttribute("aria-selected")));
        o.Harness.WaitForFocus("props-tab-general");
        Assert.NotNull(o.Cut.Find("#props-tabpanel"));
        // The Inputs list stays mounted (hidden) so Apply can still validate it from another tab.
        Assert.NotNull(o.Cut.Find("#props-panel-inputs"));
        Assert.True(o.Cut.Find("#props-panel-inputs").HasAttribute("hidden"));
    }

    // The dialog's .tab-content rule is display:flex, which beats the hidden attribute: without its
    // own display:none the Inputs panel stayed on screen and in the accessibility tree on every tab.
    [Fact]
    public void The_Inputs_panel_on_another_tab_is_hidden_by_its_own_style_and_no_tab_points_at_nothing()
    {
        using var o = Open(PineMeta());
        Assert.DoesNotContain("display:none", o.Cut.Find("#props-panel-inputs").GetAttribute("style") ?? "");
        Assert.Null(o.Cut.Find("#props-tab-general").GetAttribute("aria-controls"));
        o.Cut.Find("#props-tab-general").Click();
        Assert.Contains("display:none", o.Cut.Find("#props-panel-inputs").GetAttribute("style") ?? "");
        Assert.Equal("props-tabpanel", o.Cut.Find("#props-tab-general").GetAttribute("aria-controls"));
    }

    [Fact]
    public void Home_from_the_tablist_lands_on_Inputs_because_its_tab_is_first()
    {
        using var o = Open(PineMeta());
        o.Cut.Find("#props-tab-general").Click();
        o.Cut.WaitForAssertion(() =>
            Assert.Equal("true", o.Cut.Find("#props-tab-general").GetAttribute("aria-selected")));
        o.Cut.Find("[role='tablist']").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Home" });
        o.Cut.WaitForAssertion(() =>
            Assert.Equal("true", o.Cut.Find("#props-tab-inputs").GetAttribute("aria-selected")));
        o.Harness.WaitForFocus("props-tab-inputs");
    }

    [Fact]
    public void A_built_in_has_no_Inputs_tab_and_keeps_its_old_apply_sentence()
    {
        using var o = Open(PlainMeta());
        Assert.Empty(o.Cut.FindAll("#props-tab-inputs"));
        Assert.Empty(o.Cut.FindAll("#props-panel-inputs"));
        Assert.Equal("true", o.Cut.Find("#props-tab-general").GetAttribute("aria-selected"));
        Assert.Contains("Period", o.Cut.Find("#props-tabpanel").TextContent);

        o.Cut.Find("#props-save").Click();
        o.Cut.WaitForAssertion(() => Assert.Single(o.Updates));
        Assert.Contains("Plain properties applied", Assert.Single(o.Feedback).Message);
        var update = Assert.Single(o.Updates);
        Assert.Equal(o.Series.Id, update.SeriesId);
        Assert.Null(update.AnnounceAs);
    }

    [Fact]
    public void Pine_inputs_never_appear_on_General()
    {
        using var o = Open(PineMeta());
        o.Cut.Find("#props-tab-general").Click();
        o.Cut.WaitForAssertion(() =>
            Assert.Equal("true", o.Cut.Find("#props-tab-general").GetAttribute("aria-selected")));
        var panel = o.Cut.Find("#props-tabpanel");
        Assert.DoesNotContain("Length", panel.TextContent);
        Assert.DoesNotContain("Symbol", panel.TextContent);
        Assert.Empty(panel.QuerySelectorAll("input, select, textarea"));
    }

    // ── Apply, valid and invalid ──────────────────────────────────────────────

    [Fact]
    public void Valid_apply_on_a_pine_series_announces_recalculated_not_properties_applied()
    {
        using var o = Open(PineMeta());
        o.Cut.Find("#pine-in-0").Change("5");
        o.Cut.Find("#props-save").Click();
        o.Cut.WaitForAssertion(() => Assert.Single(o.Updates));
        var update = Assert.Single(o.Updates);
        Assert.Equal(o.Series.Id, update.SeriesId);
        Assert.Equal(o.Series.FriendlyName, update.AnnounceAs);
        Assert.DoesNotContain(o.Feedback, e => (e.Message ?? "").Contains("properties applied"));
        Assert.Empty(o.Cut.FindAll("[role='dialog']"));
        o.Harness.WorkspaceStore.Received().Dispatch(Arg.Is<UpdateSeriesAction>(a =>
            a.Series.Single(x => x.Id == o.Series.Id).Parameters["in_0"] == 5));
    }

    [Fact]
    public void Invalid_apply_speaks_one_sentence_focuses_the_first_field_and_keeps_the_dialog_open()
    {
        using var o = Open(PineMeta());
        o.Cut.Find("#pine-in-0").Change("999");
        o.Cut.Find("#pine-in-1").Change("");
        o.Feedback.Clear();
        o.Updates.Clear();

        o.Cut.Find("#props-save").Click();
        o.Cut.WaitForAssertion(() => Assert.Contains(o.Feedback,
            e => (e.Message ?? "").StartsWith("Not applied.")));

        var said = Assert.Single(o.Feedback);
        Assert.Equal("Not applied. Length: must be between 1 and 50 and 1 more", said.Message);
        Assert.Equal(FeedbackType.Error, said.Type);
        Assert.Equal(AccessibleTrader.Core.Services.Accessibility.SpeechChannel.Interface, said.Channel);
        Assert.Empty(o.Updates);
        Assert.NotEmpty(o.Cut.FindAll("[role='dialog']"));
        Assert.Equal("true", o.Cut.Find("#props-tab-inputs").GetAttribute("aria-selected"));
        o.Harness.WaitForFocus("pine-in-0");
        o.Harness.WorkspaceStore.DidNotReceive().Dispatch(Arg.Any<UpdateSeriesAction>());
    }

    [Fact]
    public void Invalid_apply_from_General_switches_to_Inputs_and_focuses_the_field()
    {
        using var o = Open(PineMeta());
        o.Cut.Find("#pine-in-0").Change("0");
        o.Cut.Find("#props-tab-general").Click();
        o.Cut.WaitForAssertion(() =>
            Assert.Equal("true", o.Cut.Find("#props-tab-general").GetAttribute("aria-selected")));
        o.Feedback.Clear();
        o.Cut.Find("#props-save").Click();
        o.Cut.WaitForAssertion(() =>
            Assert.Equal("true", o.Cut.Find("#props-tab-inputs").GetAttribute("aria-selected")));
        Assert.Contains(o.Feedback, e => e.Message == "Not applied. Length: must be between 1 and 50");
        o.Harness.WaitForFocus("pine-in-0");
        Assert.NotEmpty(o.Cut.FindAll("[role='dialog']"));
    }

    [Fact]
    public void Inactive_input_shows_not_used_and_its_value_is_still_saved()
    {
        using var o = Open(PineMeta());
        var idle = o.Cut.Find("#pine-in-5");
        Assert.True(idle.HasAttribute("readonly"));
        Assert.Equal("true", idle.GetAttribute("aria-disabled"));
        Assert.StartsWith("Not used right now.", o.Cut.Find("#pine-in-5-desc").TextContent);
        o.Cut.Find("#props-save").Click();
        o.Cut.WaitForAssertion(() => Assert.Single(o.Updates));
        o.Harness.WorkspaceStore.Received().Dispatch(Arg.Is<UpdateSeriesAction>(a =>
            a.Series.Single(x => x.Id == o.Series.Id).Parameters["in_5"] == 1.5));
    }

    [Fact]
    public void Reset_changes_the_dialog_copy_only_until_save()
    {
        using var o = Open(PineMeta());
        o.Cut.Find("#pine-in-0").Change("7");
        Assert.NotNull(o.Cut.Find("button.pine-reset"));
        o.Cut.Find("button.pine-reset").Click();
        o.Harness.WorkspaceStore.DidNotReceive().Dispatch(Arg.Any<UpdateSeriesAction>());
        Assert.Equal("3", o.Cut.Find("#pine-in-0").GetAttribute("value"));
        o.Cut.Find("#props-save").Click();
        o.Cut.WaitForAssertion(() => Assert.Single(o.Updates));
        o.Harness.WorkspaceStore.Received().Dispatch(Arg.Is<UpdateSeriesAction>(a =>
            a.Series.Single(x => x.Id == o.Series.Id).Parameters["in_0"] == 3));
    }

    [Fact]
    public void Reset_all_inputs_is_offered_only_when_something_differs()
    {
        using var o = Open(PineMeta());
        Assert.Empty(o.Cut.FindAll(".pine-reset-all"));
        o.Cut.Find("#pine-in-0").Change("7");
        o.Cut.Find("#pine-in-2").Change(false);
        o.Cut.Find(".pine-reset-all").Click();
        o.Harness.WaitForFocus("pine-in-0");
        o.Harness.WorkspaceStore.DidNotReceive().Dispatch(Arg.Any<UpdateSeriesAction>());
        Assert.Empty(o.Cut.FindAll(".pine-reset-all"));
        Assert.Equal("3", o.Cut.Find("#pine-in-0").GetAttribute("value"));
    }
}
