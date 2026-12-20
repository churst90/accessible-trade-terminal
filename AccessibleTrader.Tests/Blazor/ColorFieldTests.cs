// ColorField: the Properties dialog's colours, chosen by name or typed as hex, in place of
// <input type="color">. Cody, 2026-12-03: "click color, it's like I don't see the color modal
// appear ... only if I use tab but the colors didn't set right". Chrome's colour chooser opens
// outside the page, where Orca's browse mode cannot follow.

using System.Collections.Immutable;
using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using Bunit;
using NSubstitute;
using SkiaSharp;

namespace AccessibleTrader.Tests.Blazor;

public class ColorFieldTests
{
    [Fact]
    public void Every_named_colour_is_called_what_the_chart_speech_calls_it()
    {
        // A line set to "Orange" here must be "orange" when a signal on it is described.
        foreach (var (name, hex) in ColorChoices.Named)
            Assert.Equal(name.ToLowerInvariant(), MarkerLook.ColorName(SKColor.Parse(hex)));
        Assert.Equal(ColorChoices.Named.Select(n => n.Name).Order(StringComparer.Ordinal), ColorChoices.Named.Select(n => n.Name));
    }

    [Theory]
    [InlineData("#ff9800", "#FF9800")]
    [InlineData("FF9800", "#FF9800")]
    [InlineData(" #f90 ", "#FF9900")]
    [InlineData("#80F23645", "#80F23645")]
    [InlineData("orange", null)]
    [InlineData("#FF98", null)]
    [InlineData("", null)]
    public void Typed_hex_is_read_as_a_colour_or_not_at_all(string raw, string? expected)
        => Assert.Equal(expected, ColorChoices.Normalise(raw));

    private static IRenderedComponent<ColorField> Field(BlazorTestHarness h, string? value, Action<string>? changed = null)
        => h.Ctx.RenderComponent<ColorField>(p => p
            .Add(f => f.Id, "c")
            .Add(f => f.Label, "Color for EMA")
            .Add(f => f.Value, value)
            .Add(f => f.ValueChanged, (string hex) => changed?.Invoke(hex)));

    [Fact]
    public void The_default_color_field_keeps_its_old_markup_without_extra_description_or_invalid_state()
    {
        using var h = new BlazorTestHarness();
        var cut = Field(h, "#FF9800");

        var select = cut.Find("select#c");
        Assert.Null(select.GetAttribute("aria-describedby"));
        Assert.Null(select.GetAttribute("aria-invalid"));
    }

    [Fact]
    public void A_listed_colour_is_selected_by_name_with_no_current_entry()
    {
        using var h = new BlazorTestHarness();
        var cut = Field(h, "#ff9800");

        Assert.Equal("#FF9800", cut.Find("select#c").GetAttribute("value"));
        Assert.DoesNotContain(cut.FindAll("option"), o => o.TextContent.StartsWith("Current"));
        Assert.Equal("Color for EMA", cut.Find("select#c").GetAttribute("aria-label"));
    }

    [Fact]
    public void An_unlisted_colour_stays_as_the_current_entry_in_the_speech_word()
    {
        using var h = new BlazorTestHarness();
        var cut = Field(h, "#80F23645");

        var first = cut.FindAll("option")[0];
        Assert.Equal("current", cut.Find("select#c").GetAttribute("value"));
        Assert.Equal("current", first.GetAttribute("value"));
        Assert.Equal("Current: Faint red (#80F23645)", first.TextContent.Trim());
    }

    [Fact]
    public void Picking_from_the_list_sets_the_colour()
    {
        using var h = new BlazorTestHarness();
        string? got = null;
        var cut = Field(h, "#123456", hex => got = hex);

        cut.Find("select#c").Change("#2962FF");

        Assert.Equal("#2962FF", got);
        Assert.Equal("#2962FF", cut.Find("#c-hex").GetAttribute("value"));
    }

    [Fact]
    public void A_typed_colour_is_applied_and_said()
    {
        using var h = new BlazorTestHarness();
        string? got = null;
        var cut = Field(h, "#123456", hex => got = hex);

        cut.Find("#c-hex").Change("ff9800");

        Assert.Equal("#FF9800", got);
        Assert.Equal("#FF9800", cut.Find("select#c").GetAttribute("value"));
        Assert.Equal("Color set to orange, #FF9800.", cut.Find("[role=status]").TextContent);
        Assert.Equal("false", cut.Find("#c-hex").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void A_typed_value_that_is_not_a_colour_is_said_kept_on_the_field_and_not_applied()
    {
        using var h = new BlazorTestHarness();
        string? got = null;
        var cut = Field(h, "#123456", hex => got = hex);

        cut.Find("#c-hex").Change("orange");

        Assert.Null(got);
        var hex = cut.Find("#c-hex");
        Assert.Equal("true", hex.GetAttribute("aria-invalid"));
        Assert.Contains("c-hex-error", hex.GetAttribute("aria-describedby"));
        var error = cut.Find("#c-hex-error");
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.StartsWith("orange is not a colour.", error.TextContent);

        cut.Find("#c-hex").Change("#00C853");   // fixed: the error goes
        Assert.Empty(cut.FindAll("#c-hex-error"));
        Assert.Equal("#00C853", got);
    }

    [Fact]
    public void A_list_pick_after_a_bad_typed_value_clears_the_error()
    {
        using var h = new BlazorTestHarness();
        var cut = Field(h, "#123456");

        cut.Find("#c-hex").Change("zz");
        Assert.Single(cut.FindAll("#c-hex-error"));
        cut.Find("select#c").Change("#2962FF");

        Assert.Empty(cut.FindAll("#c-hex-error"));
        Assert.Equal("false", cut.Find("#c-hex").GetAttribute("aria-invalid"));
        Assert.DoesNotContain("c-hex-error", cut.Find("#c-hex").GetAttribute("aria-describedby"));
    }

    // ---- In the Properties dialog ----

    private static ChartSeries WithComponent(ComponentConfig comp)
    {
        var series = new ChartSeries(new SeriesConfig { Id = "s", Name = "EMA 200", FriendlyName = "EMA 200" },
            new SeriesDataBuffer { SeriesId = "s" });
        series.Components.Add(comp);
        return series;
    }

    private static IRenderedComponent<PropertiesModal> OpenAppearance(BlazorTestHarness h, ChartSeries series)
    {
        var state = WorkspaceState.Initial with { ActiveSeries = ImmutableList.Create(series), FocusedSeriesId = series.Id };
        h.WorkspaceStore.State.Returns(_ => state);
        var cut = h.OpenModal<PropertiesModal>(bus => bus.Publish(new OpenPropertiesEvent(null)));
        cut.WaitForElement("button#props-tab-appearance").Click();
        return cut;
    }

    [Fact]
    public void The_Properties_dialog_has_no_browser_colour_chooser_and_saves_a_named_colour()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenAppearance(h, WithComponent(new ComponentConfig { Name = "EMA", DisplayName = "EMA", ColorHex = "#FFFFFF" }));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("select#app-ema-color")));
        Assert.Empty(cut.FindAll("input[type=color]"));

        cut.Find("select#app-ema-color").Change("#FF9800");
        cut.Find("#props-save").Click();

        h.WorkspaceStore.Received().Dispatch(Arg.Is<UpdateSeriesAction>(a =>
            a.Series.Single().Components.Single().ColorHex == "#FF9800"
            && a.Series.Single().Components.Single().IsUserStyled));
    }

    [Fact]
    public void A_bearish_colour_alone_is_drawn_not_left_to_the_theme()
    {
        // The renderer draws a candle's own colours only once the component is user-styled; the
        // bearish picker set the colour without that, so changing only it changed nothing.
        using var h = new BlazorTestHarness();
        var cut = OpenAppearance(h, WithComponent(new ComponentConfig
        {
            Name = "Body", DisplayName = "Body", DisplayType = ComponentDisplayType.Candle,
            ColorHex = "#00C853", ColorHexSecondary = "#F23645",
        }));

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("select#app-body-bear-color")));
        cut.Find("select#app-body-bear-color").Change("#9C27B0");
        cut.Find("#props-save").Click();

        h.WorkspaceStore.Received().Dispatch(Arg.Is<UpdateSeriesAction>(a =>
            a.Series.Single().Components.Single().ColorHexSecondary == "#9C27B0"
            && a.Series.Single().Components.Single().IsUserStyled));
    }
}
