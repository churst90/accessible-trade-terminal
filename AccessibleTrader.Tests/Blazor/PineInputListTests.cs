using System.Globalization;
using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.Blazor;

public class PineInputListTests
{
    // Find and act in one dispatcher turn: a change's later re-render (an awaited focus move) could
    // replace the element in between, and the event then had no handler (UnknownEventHandlerIdException,
    // Reset_all_inputs once in a wide run on 2026-12-26).
    private static void On(IRenderedComponent<PineInputList> cut, Action act) => cut.InvokeAsync(act).GetAwaiter().GetResult();

    private sealed class Fixture : IDisposable
    {
        public TestContext Ctx { get; } = new();
        public SpyEventBus Bus { get; } = new();

        public Fixture()
        {
            Ctx.Services.AddSingleton<IEventBus>(Bus);
            Ctx.JSInterop.SetupVoid("accessibleTrader.focusElement", _ => true).SetVoidResult();
        }

        public IRenderedComponent<PineInputList> Render(IReadOnlyList<IndicatorParameterMetadata> inputs,
            IDictionary<string, double>? numbers = null, IDictionary<string, string>? texts = null)
        {
            numbers ??= new Dictionary<string, double>();
            texts ??= new Dictionary<string, string>();
            return Ctx.RenderComponent<PineInputList>(p => p
                .Add(x => x.Inputs, inputs)
                .Add(x => x.Numbers, numbers)
                .Add(x => x.Texts, texts)
                .Add(x => x.OnChanged, EventCallback.Factory.Create(this, () => { })));
        }

        public List<FeedbackRequestEvent> Spoken() => Bus.Log.OfType<FeedbackRequestEvent>().ToList();

        public void WaitForFocus(string id) =>
            Assert.True(SpinWait.SpinUntil(() => Ctx.JSInterop.Invocations.Any(i =>
                    i.Identifier == "accessibleTrader.focusElement" && i.Arguments.Count > 0
                    && i.Arguments[0]?.ToString() == id), TimeSpan.FromSeconds(5)),
                $"focusElement was never called for '{id}'.");

        public void Dispose() => Ctx.Dispose();
    }

    private static IndicatorParameterMetadata Meta(string kind, string label = "Length", string name = "in_0",
        object? def = null, Type? type = null, string[]? options = null, string? group = null,
        string? inline = null, bool active = true, string? desc = null, double? min = null,
        double? max = null, double? step = null)
    {
        type ??= kind switch
        {
            "int" => typeof(int),
            "float" or "price" or "time" => typeof(double),
            "bool" => typeof(bool),
            _ => typeof(string),
        };
        def ??= type == typeof(string) ? "" : type == typeof(bool) ? false : 0.0;
        return new IndicatorParameterMetadata
        {
            Name = name,
            DisplayName = label,
            InputKind = kind,
            DataType = type,
            DefaultValue = def,
            Options = options,
            Group = group,
            Inline = inline,
            IsActive = active,
            Description = desc ?? "",
            MinValue = min,
            MaxValue = max,
            Step = step,
        };
    }

    private static void AssertDescribedByTargetsExist(IRenderedFragment cut)
    {
        var ids = cut.FindAll("[id]").Select(e => e.GetAttribute("id")!).ToHashSet(StringComparer.Ordinal);
        foreach (var el in cut.FindAll("[aria-describedby]"))
        {
            foreach (var id in (el.GetAttribute("aria-describedby") ?? "")
                         .Split(' ', StringSplitOptions.RemoveEmptyEntries))
                Assert.True(ids.Contains(id), $"aria-describedby points at missing #{id}.");
        }
    }

    // ── assertion 1: every kind renders its element, named by its label ──────

    [Fact]
    public void Each_kind_renders_its_control_named_by_its_label()
    {
        using var f = new Fixture();
        var inputs = new[]
        {
            Meta("int", "Length", "in_0", 3, min: 1, max: 50, step: 1),
            Meta("bool", "Show", "in_1", true),
            Meta("string", "Title", "in_2", "Hi"),
            Meta("text_area", "Notes", "in_3", "line"),
            Meta("source", "Source", "in_4", "close"),
            Meta("symbol", "Symbol", "in_5", "BINANCE:BTCUSDT"),
            Meta("session", "Session", "in_6", "0930-1600"),
            Meta("price", "Level", "in_7", 100.5),
            Meta("time", "When", "in_8", 0.0),
            Meta("timeframe", "TF", "in_9", "60"),
            Meta("color", "Colour", "in_10", "#2962FFFF"),
        };
        var cut = f.Render(inputs);

        var length = cut.Find("#pine-in-0");
        Assert.Equal("text", length.GetAttribute("type"));
        Assert.Equal("decimal", length.GetAttribute("inputmode"));
        Assert.Equal("Length", cut.Find("label[for='pine-in-0']").TextContent.Trim());

        var show = cut.Find("#pine-in-1");
        Assert.Equal("checkbox", show.GetAttribute("type"));
        Assert.Equal("Show", cut.Find("label[for='pine-in-1']").TextContent.Trim());

        Assert.Equal("text", cut.Find("#pine-in-2").GetAttribute("type"));
        var notes = cut.Find("#pine-in-3");
        Assert.Equal("TEXTAREA", notes.TagName);
        Assert.Equal("4", notes.GetAttribute("rows"));
        Assert.Equal("Notes", cut.Find("label[for='pine-in-3']").TextContent.Trim());

        var source = cut.Find("#pine-in-4");
        Assert.Equal("SELECT", source.TagName);
        Assert.Contains(source.QuerySelectorAll("option"), o => o.TextContent.Trim() == "Close");
        Assert.Contains(source.QuerySelectorAll("option"), o => o.TextContent.Trim() == "High+Low average (hl2)");

        Assert.Equal("SELECT", cut.Find("#pine-in-9").TagName);
        Assert.Equal("SELECT", cut.Find("#pine-in-10").TagName);
        Assert.NotNull(cut.Find("#pine-in-10-hex"));
        Assert.Equal("text", cut.Find("#pine-in-5").GetAttribute("type"));
        Assert.Equal("text", cut.Find("#pine-in-6").GetAttribute("type"));
        Assert.Equal("text", cut.Find("#pine-in-7").GetAttribute("type"));
        Assert.Equal("text", cut.Find("#pine-in-8").GetAttribute("type"));
        Assert.Equal("Date and time, like 2026-12-22 14:30, in UTC.",
            cut.Find("#pine-in-8-hint").TextContent.Trim());
        Assert.Contains("A price. No chart picking in this version.", cut.Find("#pine-in-7-desc").TextContent);
        Assert.Contains("Symbol, for example BINANCE:BTCUSDT.", cut.Find("#pine-in-5-desc").TextContent);
        Assert.Contains("Session in 24 hour time, for example 0930-1600.", cut.Find("#pine-in-6-desc").TextContent);
        AssertDescribedByTargetsExist(cut);
    }

    // ── assertion 2: labels are the metadata's, never empty and unique ────────

    [Fact]
    public void Labels_come_from_the_metadata_and_are_never_empty()
    {
        using var f = new Fixture();
        var inputs = new[]
        {
            Meta("int", "Input 1", "in_0", 1),
            Meta("int", "Length", "in_1", 2),
            Meta("int", "Length (2)", "in_2", 3),
        };
        var cut = f.Render(inputs);
        Assert.Equal(new[] { "Input 1", "Length", "Length (2)" },
            cut.FindAll("label[for^='pine-in-']").Select(l => l.TextContent.Trim()).ToArray());
    }

    // ── assertion 3: description is a visible paragraph, not a title ──────────

    [Fact]
    public void Tooltip_and_range_hint_are_visible_paragraphs_named_in_aria_describedby()
    {
        using var f = new Fixture();
        var cut = f.Render(new[] { Meta("int", "Length", "in_0", 3, min: 1, max: 50, step: 1,
            desc: "Bars to average") });
        var input = cut.Find("#pine-in-0");
        Assert.Equal("pine-in-0-desc pine-in-0-hint", input.GetAttribute("aria-describedby"));
        Assert.False(input.HasAttribute("title"));
        var desc = cut.Find("#pine-in-0-desc");
        Assert.Equal("P", desc.TagName);
        Assert.Equal("Bars to average", desc.TextContent.Trim());
        Assert.Equal("From 1 to 50, step 1", cut.Find("#pine-in-0-hint").TextContent.Trim());
        AssertDescribedByTargetsExist(cut);
    }

    [Fact]
    public void A_number_without_bounds_has_no_hint_and_step_alone_shows_nothing()
    {
        using var f = new Fixture();
        var cut = f.Render(new[]
        {
            Meta("float", "Free", "in_0", 1.0),
            Meta("float", "Stepped", "in_1", 1.0, step: 0.5),
        });
        Assert.Empty(cut.FindAll("#pine-in-0-hint"));
        Assert.Empty(cut.FindAll("#pine-in-1-hint"));
        Assert.False(cut.Find("#pine-in-0").HasAttribute("aria-describedby"));
    }

    [Fact]
    public void Number_hints_use_min_only_and_max_only_wording()
    {
        using var f = new Fixture();
        var cut = f.Render(new[]
        {
            Meta("int", "Floor", "in_0", 5, min: 1),
            Meta("int", "Ceil", "in_1", 5, max: 10),
        });
        Assert.Equal("From 1", cut.Find("#pine-in-0-hint").TextContent.Trim());
        Assert.Equal("Up to 10", cut.Find("#pine-in-1-hint").TextContent.Trim());
    }

    // ── assertion 4: choice threshold and unknown stored value ────────────────

    [Fact]
    public void Five_options_are_a_radiogroup_and_six_are_a_select()
    {
        using var f = new Fixture();
        var five = new[] { "A", "B", "C", "D", "E" };
        var cut = f.Render(new[]
        {
            Meta("string", "Kind", "in_0", "A", options: five),
            Meta("string", "Many", "in_1", "A", options: new[] { "A", "B", "C", "D", "E", "F" }),
        });
        var group = cut.Find("#pine-in-0");
        Assert.Equal("FIELDSET", group.TagName);
        Assert.Equal("radiogroup", group.GetAttribute("role"));
        Assert.Equal("Kind", group.QuerySelector("legend")!.TextContent.Trim());
        Assert.Equal(5, group.QuerySelectorAll("input[type='radio']").Length);
        Assert.Equal("pine-in-0-0", group.QuerySelectorAll("input[type='radio']")[0].GetAttribute("id"));
        Assert.Equal("pine-in-0-4", group.QuerySelectorAll("input[type='radio']")[4].GetAttribute("id"));
        Assert.True(group.QuerySelectorAll("input[type='radio']")[0].HasAttribute("checked"));

        var select = cut.Find("#pine-in-1");
        Assert.Equal("SELECT", select.TagName);
        Assert.Equal(6, select.QuerySelectorAll("option").Length);
    }

    [Fact]
    public void A_stored_value_not_in_the_options_stays_as_a_first_Custom_option()
    {
        using var f = new Fixture();
        var texts = new Dictionary<string, string> { ["in_0"] = "legacy" };
        var cut = f.Render(new[]
        {
            Meta("string", "Kind", "in_0", "A", options: new[] { "A", "B" }),
            Meta("string", "Many", "in_1", "A", options: new[] { "A", "B", "C", "D", "E", "F" }),
        }, texts: texts);
        var group = cut.Find("#pine-in-0");
        var custom = group.QuerySelectorAll("input[type='radio']")[0];
        Assert.Equal("legacy", custom.GetAttribute("value"));
        Assert.True(custom.HasAttribute("checked"));
        Assert.Contains("Custom: legacy", group.QuerySelectorAll("label")[0].TextContent);

        // Selecting another option replaces it; the old value is not kept anywhere.
        group.QuerySelectorAll("input[type='radio']")[1].Change(true);
        Assert.Equal("A", texts["in_0"]);
    }

    [Fact]
    public void Enum_uses_the_choice_rule_too()
    {
        using var f = new Fixture();
        var cut = f.Render(new[]
        {
            Meta("enum", "Mode", "in_0", "Fast", options: new[] { "Fast", "Slow" }),
        });
        var group = cut.Find("#pine-in-0");
        Assert.Equal("radiogroup", group.GetAttribute("role"));
        Assert.Equal(2, group.QuerySelectorAll("input[type='radio']").Length);
    }

    // ── assertion 5: timeframe names and Custom ──────────────────────────────

    [Fact]
    public void Timeframe_offers_same_as_chart_standard_names_and_custom()
    {
        using var f = new Fixture();
        var cut = f.Render(new[] { Meta("timeframe", "TF", "in_0", "60") });
        var select = cut.Find("#pine-in-0");
        var options = select.QuerySelectorAll("option").ToList();
        Assert.Equal("", options[0].GetAttribute("value"));
        Assert.Equal("Same as chart", options[0].TextContent.Trim());
        Assert.Contains(options, o => o.GetAttribute("value") == "60" && o.TextContent.Trim() == "1 hour");
        Assert.Contains(options, o => o.GetAttribute("value") == "1D" && o.TextContent.Trim() == "1 day");
        Assert.Contains(options, o => o.GetAttribute("value") == "240" && o.TextContent.Trim() == "4 hours");
        Assert.Contains(options, o => o.GetAttribute("value") == "__custom__" && o.TextContent.Trim() == "Custom, typed in the next field");
        Assert.Equal("60", select.GetAttribute("value"));
    }

    [Fact]
    public void Timeframe_seconds_and_week_and_month_are_spoken_in_words()
    {
        using var f = new Fixture();
        var cut = f.Render(new[]
        {
            Meta("timeframe", "A", "in_0", "1D"),
            Meta("timeframe", "B", "in_1", "1W"),
            Meta("timeframe", "C", "in_2", "1M"),
            Meta("timeframe", "D", "in_3", "30S"),
        });
        Assert.Contains(cut.FindAll("#pine-in-0 option"), o => o.TextContent.Trim() == "1 day");
        Assert.Contains(cut.FindAll("#pine-in-1 option"), o => o.TextContent.Trim() == "1 week");
        Assert.Contains(cut.FindAll("#pine-in-2 option"), o => o.TextContent.Trim() == "1 month");
        // 30S is not in the standard list, so the stored value shows as Custom: 30S and opens the text field.
        Assert.Contains(cut.FindAll("#pine-in-3 option"), o => o.TextContent.Trim() == "Custom: 30S");
        Assert.Equal("30S", cut.Find("#pine-in-3-custom").GetAttribute("value"));
    }

    [Fact]
    public void Choosing_custom_timeframe_reveals_a_text_field_validated_by_the_parser()
    {
        using var f = new Fixture();
        var texts = new Dictionary<string, string>();
        var inputs = new[] { Meta("timeframe", "TF", "in_0", "60") };
        var cut = f.Render(inputs, texts: texts);
        On(cut, () => cut.Find("#pine-in-0").Change("__custom__"));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#pine-in-0-custom")));
        Assert.Equal("TF, custom timeframe", cut.Find("label[for='pine-in-0-custom']").TextContent.Trim());

        On(cut, () => cut.Find("#pine-in-0-custom").Change("nonsense"));
        Assert.Equal("use a timeframe like 60 or 1D", cut.Find("#pine-in-0-err").TextContent.Trim());
        Assert.Equal("true", cut.Find("#pine-in-0-custom").GetAttribute("aria-invalid"));
        Assert.DoesNotContain("in_0", texts.Keys);
        var said = Assert.Single(f.Spoken());
        Assert.Equal("TF, custom timeframe: use a timeframe like 60 or 1D", said.Message);
        Assert.Equal(FeedbackType.Error, said.Type);
        Assert.Equal(SpeechChannel.Interface, said.Channel);

        On(cut, () => cut.Find("#pine-in-0-custom").Change("2D"));
        Assert.Equal("2D", texts["in_0"]);
        Assert.Empty(cut.FindAll("#pine-in-0-err"));
        Assert.Single(f.Spoken());
    }

    // ── assertion 6: groups and inline rows ──────────────────────────────────

    [Fact]
    public void Groups_are_fieldsets_with_a_heading_and_a_count_and_keep_script_order()
    {
        using var f = new Fixture();
        var cut = f.Render(new[]
        {
            Meta("int", "Len", "in_0", 3, group: "Average"),
            Meta("int", "Other", "in_1", 4, group: "Extra"),
            Meta("int", "Fast", "in_2", 5, group: "Average"),
            Meta("int", "Loose", "in_3", 6),
        });
        // Ungrouped inputs come first in their leading block.
        Assert.Contains("Loose", cut.Find(".pine-row label").TextContent);
        var groups = cut.FindAll("fieldset.pine-group");
        Assert.Equal(2, groups.Count);
        var firstLegend = groups[0].QuerySelector("legend");
        Assert.NotNull(firstLegend!.QuerySelector("h3"));
        Assert.Equal("Average, 2 inputs", firstLegend.QuerySelector("h3")!.TextContent.Trim());
        Assert.Equal("Extra", groups[1].QuerySelector("legend h3")!.TextContent.Trim());
        Assert.Equal(new[] { "pine-in-0", "pine-in-2" },
            groups[0].QuerySelectorAll(".pine-field input").Select(i => i.GetAttribute("id")).ToArray());
    }

    [Fact]
    public void Inline_inputs_share_a_row_visually_without_changing_DOM_order_or_role()
    {
        using var f = new Fixture();
        var cut = f.Render(new[]
        {
            Meta("int", "A", "in_0", 1, inline: "row"),
            Meta("int", "B", "in_1", 2, inline: "row"),
            Meta("int", "C", "in_2", 3),
            Meta("int", "D", "in_3", 4, inline: "other"),
            Meta("int", "E", "in_4", 5, inline: "other"),
        });
        var rows = cut.FindAll(".pine-inline-row");
        Assert.Equal(2, rows.Count);
        Assert.Equal(new[] { "pine-in-0", "pine-in-1" },
            rows[0].QuerySelectorAll("input").Select(i => i.GetAttribute("id")).ToArray());
        Assert.Equal(new[] { "pine-in-3", "pine-in-4" },
            rows[1].QuerySelectorAll("input").Select(i => i.GetAttribute("id")).ToArray());
        Assert.False(rows[0].HasAttribute("role"));
        var markup = cut.Markup;
        int p0 = markup.IndexOf("id=\"pine-in-0\"", StringComparison.Ordinal);
        int p1 = markup.IndexOf("id=\"pine-in-1\"", StringComparison.Ordinal);
        int p2 = markup.IndexOf("id=\"pine-in-2\"", StringComparison.Ordinal);
        int p3 = markup.IndexOf("id=\"pine-in-3\"", StringComparison.Ordinal);
        int p4 = markup.IndexOf("id=\"pine-in-4\"", StringComparison.Ordinal);
        Assert.True(p0 < p1 && p1 < p2 && p2 < p3 && p3 < p4);
    }

    // ── assertion 7 + validation: messages, timing, one sentence ─────────────

    [Theory]
    [InlineData("", "cannot be empty")]
    [InlineData("abc", "must be a number")]
    [InlineData("3.5", "must be a whole number")]
    [InlineData("0", "must be between 1 and 50")]
    [InlineData("51", "must be between 1 and 50")]
    public void Invalid_number_change_shows_its_error_and_speaks_once(string raw, string message)
    {
        using var f = new Fixture();
        var numbers = new Dictionary<string, double> { ["in_0"] = 3 };
        var inputs = new[] { Meta("int", "Length", "in_0", 3, min: 1, max: 50) };
        var cut = f.Render(inputs, numbers);
        On(cut, () => cut.Find("#pine-in-0").Change(raw));

        Assert.Equal("true", cut.Find("#pine-in-0").GetAttribute("aria-invalid"));
        var describedBy = cut.Find("#pine-in-0").GetAttribute("aria-describedby") ?? "";
        Assert.StartsWith("pine-in-0-err", describedBy);
        Assert.Equal(message, cut.Find("#pine-in-0-err").TextContent.Trim());
        Assert.Equal(3, numbers["in_0"]);
        var said = Assert.Single(f.Spoken());
        Assert.Equal($"Length: {message}", said.Message);
        Assert.Equal(FeedbackType.Error, said.Type);
        Assert.Equal(SpeechChannel.Interface, said.Channel);

        On(cut, () => cut.Find("#pine-in-0").Change("7"));
        Assert.Empty(cut.FindAll("#pine-in-0-err"));
        Assert.False(cut.Find("#pine-in-0").HasAttribute("aria-invalid"));
        Assert.Single(f.Spoken());
        Assert.Equal(7, numbers["in_0"]);
    }

    [Fact]
    public void Min_only_and_max_only_numbers_say_at_least_and_at_most()
    {
        using var f = new Fixture();
        var cut = f.Render(new[]
        {
            Meta("int", "Floor", "in_0", 5, min: 1),
            Meta("int", "Ceil", "in_1", 5, max: 10),
        });
        On(cut, () => cut.Find("#pine-in-0").Change("0"));
        Assert.Equal("Floor: must be at least 1", f.Spoken()[^1].Message);
        On(cut, () => cut.Find("#pine-in-1").Change("11"));
        Assert.Equal("Ceil: must be at most 10", f.Spoken()[^1].Message);
    }

    [Fact]
    public void Step_is_hinted_and_never_enforced()
    {
        using var f = new Fixture();
        var numbers = new Dictionary<string, double>();
        var cut = f.Render(new[] { Meta("int", "Length", "in_0", 3, min: 1, max: 50, step: 2) }, numbers);
        Assert.Equal("From 1 to 50, step 2", cut.Find("#pine-in-0-hint").TextContent.Trim());
        On(cut, () => cut.Find("#pine-in-0").Change("4"));
        Assert.Equal(4, numbers["in_0"]);
        Assert.Empty(cut.FindAll("#pine-in-0-err"));
    }

    [Fact]
    public void Validation_runs_on_change_not_on_input()
    {
        using var f = new Fixture();
        var cut = f.Render(new[] { Meta("int", "Length", "in_0", 3, min: 1) });
        Assert.DoesNotContain("oninput", cut.Markup);
        On(cut, () => cut.Find("#pine-in-0").Change("0"));
        Assert.NotEmpty(cut.FindAll("#pine-in-0-err"));
        Assert.Single(f.Spoken());
    }

    [Fact]
    public void Session_time_symbol_and_text_messages_are_exact()
    {
        using var f = new Fixture();
        var inputs = new[]
        {
            Meta("session", "Session", "in_0", "0930-1600"),
            Meta("time", "When", "in_1", 0.0),
            Meta("symbol", "Symbol", "in_2", "NASDAQ:AAPL"),
            Meta("string", "Name", "in_3", "x"),
            Meta("symbol", "Optional", "in_4", ""),
        };
        var texts = new Dictionary<string, string>();
        var cut = f.Render(inputs, texts: texts);
        On(cut, () => cut.Find("#pine-in-0").Change("9-5"));
        Assert.Equal("Session: use hours and minutes like 0930-1600", f.Spoken()[^1].Message);
        On(cut, () => cut.Find("#pine-in-0").Change("0930-1600:1234567"));
        Assert.Equal("0930-1600:1234567", texts["in_0"]);
        Assert.Empty(cut.FindAll("#pine-in-0-err"));

        On(cut, () => cut.Find("#pine-in-1").Change("tomorrow"));
        Assert.Equal("When: use a date like 2026-12-22 14:30", f.Spoken()[^1].Message);

        On(cut, () => cut.Find("#pine-in-2").Change(""));
        Assert.Equal("Symbol: cannot be empty", f.Spoken()[^1].Message);
        On(cut, () => cut.Find("#pine-in-3").Change("   "));
        Assert.Equal("Name: cannot be empty", f.Spoken()[^1].Message);
        On(cut, () => cut.Find("#pine-in-4").Change(""));
        Assert.Empty(cut.FindAll("#pine-in-4-err"));
    }

    [Fact]
    public void Time_is_shown_and_typed_in_UTC_and_stored_as_epoch_milliseconds()
    {
        using var f = new Fixture();
        var epoch = new DateTimeOffset(2026, 12, 22, 14, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var numbers = new Dictionary<string, double> { ["in_0"] = epoch };
        var cut = f.Render(new[] { Meta("time", "When", "in_0", epoch) }, numbers);
        Assert.Equal("2026-12-22 14:30", cut.Find("#pine-in-0").GetAttribute("value"));
        On(cut, () => cut.Find("#pine-in-0").Change("2026-12-23 01:05"));
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 1, 5, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
            numbers["in_0"]);
        On(cut, () => cut.Find("#pine-in-0").Change("2026-12-23"));
        Assert.Equal(new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(),
            numbers["in_0"]);
    }

    // ── assertion 9: active=false ─────────────────────────────────────────────

    [Fact]
    public async Task Inactive_inputs_are_not_editable_and_validation_skips_them()
    {
        using var f = new Fixture();
        var texts = new Dictionary<string, string>();
        var cut = f.Render(new[]
        {
            Meta("int", "Idle", "in_0", 1.5, active: false, desc: "Ignored"),
            Meta("bool", "Off", "in_1", true, active: false),
            Meta("string", "Many", "in_2", "A", options: new[] { "A", "B", "C", "D", "E", "F" }, active: false),
            Meta("string", "Pick", "in_3", "A", options: new[] { "A", "B" }, active: false),
        }, texts: texts);
        var idle = cut.Find("#pine-in-0");
        Assert.True(idle.HasAttribute("readonly"));
        Assert.Equal("true", idle.GetAttribute("aria-disabled"));
        Assert.StartsWith("Not used right now.", cut.Find("#pine-in-0-desc").TextContent);
        Assert.True(cut.Find("#pine-in-1").HasAttribute("disabled"));
        Assert.True(cut.Find("#pine-in-2").HasAttribute("disabled"));
        Assert.Equal("true", cut.Find("#pine-in-2").GetAttribute("aria-disabled"));
        Assert.True(cut.Find("#pine-in-3-0").HasAttribute("disabled"));
        Assert.True(cut.Find("#pine-in-3-1").HasAttribute("disabled"));

        idle.Change("not a number");
        Assert.Empty(cut.FindAll("#pine-in-0-err"));
        Assert.Empty(f.Spoken());
        Assert.Null(await cut.InvokeAsync(() => cut.Instance.Validate()));
        Assert.Equal(0, cut.Instance.InvalidCount);
    }

    [Fact]
    public void An_inactive_inputs_tooltip_follows_the_first_line()
    {
        using var f = new Fixture();
        var cut = f.Render(new[] { Meta("int", "Idle", "in_0", 1, active: false, desc: "Ignored") });
        Assert.Equal("Not used right now.\nIgnored", cut.Find("#pine-in-0-desc").TextContent);
    }

    // ── assertion 11: no live region in the list itself ──────────────────────

    [Fact]
    public void The_list_has_no_aria_live_or_alert_or_status_role()
    {
        using var f = new Fixture();
        var cut = f.Render(new[]
        {
            Meta("int", "Length", "in_0", 3),
            Meta("bool", "Show", "in_1", true),
            Meta("string", "Kind", "in_2", "A", options: new[] { "A", "B" }),
            Meta("timeframe", "TF", "in_3", "60"),
        });
        Assert.Empty(cut.FindAll("[aria-live]"));
        Assert.Empty(cut.FindAll("[role='alert']"));
        Assert.Empty(cut.FindAll("[role='status']"));
    }

    // ── colour and opacity ───────────────────────────────────────────────────

    [Fact]
    public void An_opaque_default_colour_has_no_opacity_field_and_says_so()
    {
        using var f = new Fixture();
        var texts = new Dictionary<string, string>();
        var cut = f.Render(new[] { Meta("color", "Colour", "in_0", "#2962FFFF") }, texts: texts);
        Assert.Empty(cut.FindAll("#pine-in-0-opacity"));
        Assert.Contains("Opacity is not used by this script.", cut.Find("#pine-in-0-desc").TextContent);
        On(cut, () => cut.Find("#pine-in-0-hex").Change("#00FF00"));
        Assert.Equal("#00FF00FF", texts["in_0"]);
    }

    [Fact]
    public void A_transparent_default_colour_shows_an_opacity_field_that_sets_alpha()
    {
        using var f = new Fixture();
        var texts = new Dictionary<string, string> { ["in_0"] = "#FF000080" };
        var cut = f.Render(new[] { Meta("color", "Colour", "in_0", "#FF000080") }, texts: texts);
        var opacity = cut.Find("#pine-in-0-opacity");
        Assert.Equal("Colour opacity", cut.Find("label[for='pine-in-0-opacity']").TextContent.Trim());
        Assert.Equal("50", opacity.GetAttribute("value"));
        Assert.Empty(cut.FindAll("#pine-in-0-desc"));

        opacity.Change("100");
        Assert.Equal("#FF0000FF", texts["in_0"]);
        On(cut, () => cut.Find("#pine-in-0-opacity").Change("0"));
        Assert.Equal("#FF000000", texts["in_0"]);
        On(cut, () => cut.Find("#pine-in-0-opacity").Change("101"));
        Assert.Equal("Colour opacity: must be between 0 and 100", f.Spoken()[^1].Message);

        On(cut, () => cut.Find("#pine-in-0-hex").Change("#00FF00"));
        Assert.Equal("#00FF0000", texts["in_0"]);
    }

    // ── source ───────────────────────────────────────────────────────────────

    [Fact]
    public void Source_has_the_named_options_and_stores_the_pine_name()
    {
        using var f = new Fixture();
        var texts = new Dictionary<string, string> { ["in_0"] = "close" };
        var cut = f.Render(new[] { Meta("source", "Source", "in_0", "close") }, texts: texts);
        var labels = cut.FindAll("#pine-in-0 option").Select(o => o.TextContent.Trim()).ToList();
        Assert.Equal(new[]
        {
            "Open", "High", "Low", "Close", "High+Low average (hl2)",
            "High, low, close average (hlc3)", "Open, high, low, close average (ohlc4)",
            "High, low, close, close average (hlcc4)", "Volume",
        }, labels);
        On(cut, () => cut.Find("#pine-in-0").Change("hl2"));
        Assert.Equal("hl2", texts["in_0"]);
    }

    // ── assertion 12: reset ──────────────────────────────────────────────────

    [Fact]
    public void Reset_is_absent_at_the_default_and_resets_one_input_with_one_sentence()
    {
        using var f = new Fixture();
        var numbers = new Dictionary<string, double> { ["in_0"] = 3, ["in_1"] = 1 };
        var inputs = new[]
        {
            Meta("int", "Length", "in_0", 3, min: 1, max: 50),
            Meta("bool", "Show", "in_1", true),
        };
        var cut = f.Render(inputs, numbers);
        Assert.Empty(cut.FindAll(".pine-reset"));
        Assert.Empty(cut.FindAll(".pine-reset-all"));

        On(cut, () => cut.Find("#pine-in-0").Change("7"));
        var reset = cut.Find("button.pine-reset");
        Assert.Equal("Reset", reset.TextContent.Trim());
        Assert.Equal("Reset Length to 3", reset.GetAttribute("aria-label"));
        reset.Click();
        Assert.Equal(3, numbers["in_0"]);
        Assert.Empty(cut.FindAll(".pine-reset"));
        var said = Assert.Single(f.Spoken());
        Assert.Equal("Length reset to 3", said.Message);
        Assert.Equal(FeedbackType.StateChange, said.Type);
        Assert.Equal(SpeechChannel.Interface, said.Channel);
        f.WaitForFocus("pine-in-0");

        On(cut, () => cut.Find("#pine-in-1").Change(false));
        var boolReset = cut.Find("button.pine-reset");
        Assert.Equal("Reset Show to on", boolReset.GetAttribute("aria-label"));
        boolReset.Click();
        Assert.Equal(1, numbers["in_1"]);
        Assert.Equal("Show reset to on", f.Spoken()[^1].Message);
    }

    [Fact]
    public void Reset_all_inputs_counts_the_changed_ones_and_focuses_the_first_field()
    {
        using var f = new Fixture();
        var numbers = new Dictionary<string, double> { ["in_0"] = 3, ["in_1"] = 1 };
        var cut = f.Render(new[]
        {
            Meta("int", "Length", "in_0", 3),
            Meta("bool", "Show", "in_1", true),
        }, numbers);
        On(cut, () => cut.Find("#pine-in-0").Change("7"));
        On(cut, () => cut.Find("#pine-in-1").Change(false));
        var all = cut.Find(".pine-reset-all");
        Assert.Equal("Reset all inputs", all.TextContent.Trim());
        On(cut, () => cut.Find(".pine-reset-all").Click());
        Assert.Equal(3, numbers["in_0"]);
        Assert.Equal(1, numbers["in_1"]);
        Assert.Equal("2 inputs reset", f.Spoken()[^1].Message);
        Assert.Empty(cut.FindAll(".pine-reset-all"));
        f.WaitForFocus("pine-in-0");

        On(cut, () => cut.Find("#pine-in-0").Change("9"));
        On(cut, () => cut.Find(".pine-reset-all").Click());
        Assert.Equal("1 input reset", f.Spoken()[^1].Message);
    }

    [Fact]
    public void Colour_reset_uses_the_colour_name_from_ColorChoices()
    {
        using var f = new Fixture();
        var texts = new Dictionary<string, string> { ["in_0"] = "#00FF00FF" };
        var cut = f.Render(new[] { Meta("color", "Colour", "in_0", "#2962FFFF") }, texts: texts);
        Assert.Equal("Reset Colour to Blue", cut.Find("button.pine-reset").GetAttribute("aria-label"));
        On(cut, () => cut.Find("button.pine-reset").Click());
        Assert.Equal("#2962FFFF", texts["in_0"]);
        Assert.Equal("Colour reset to Blue", f.Spoken()[^1].Message);
    }

    // ── Validate, InvalidCount, FirstErrorText ────────────────────────────────

    [Fact]
    public async Task Validate_shows_every_error_and_returns_the_first_in_script_order()
    {
        using var f = new Fixture();
        var texts = new Dictionary<string, string> { ["in_1"] = "bad" };
        var cut = f.Render(new[]
        {
            Meta("int", "Length", "in_0", 3, min: 1, max: 50),
            Meta("session", "Session", "in_1", "0930-1600"),
        }, texts: texts);
        On(cut, () => cut.Find("#pine-in-0").Change(""));
        f.Bus.Log.Clear();
        string? first = await cut.InvokeAsync(() => cut.Instance.Validate());
        Assert.Equal("pine-in-0", first);
        Assert.Equal(2, cut.Instance.InvalidCount);
        Assert.Equal("Length: cannot be empty", cut.Instance.FirstErrorText);
        Assert.Equal("cannot be empty", cut.Find("#pine-in-0-err").TextContent.Trim());
        Assert.Equal("use hours and minutes like 0930-1600", cut.Find("#pine-in-1-err").TextContent.Trim());
        Assert.Empty(f.Spoken()); // Apply owns the "Not applied" sentence
    }

    [Fact]
    public async Task FocusField_goes_to_the_checked_radio_in_a_radiogroup()
    {
        using var f = new Fixture();
        var cut = f.Render(new[]
        {
            Meta("string", "Kind", "in_0", "B", options: new[] { "A", "B", "C" }),
        });
        await cut.InvokeAsync(() => cut.Instance.FocusField("pine-in-0"));
        f.WaitForFocus("pine-in-0-1");
    }

    [Fact]
    public void Reset_all_focuses_the_first_input_that_can_take_focus_else_the_fallback()
    {
        using var f = new Fixture();
        var inputs = new[]
        {
            Meta("bool", "Idle", "in_0", def: false, active: false),
            Meta("int", "Length", "in_1", def: 3.0),
        };
        var numbers = new Dictionary<string, double> { ["in_0"] = 1, ["in_1"] = 9 };
        var cut = f.Render(inputs, numbers);
        On(cut, () => cut.Find("button.pine-reset-all").Click());
        f.WaitForFocus("pine-in-1");
        Assert.DoesNotContain(f.Ctx.JSInterop.Invocations, i =>
            i.Identifier == "accessibleTrader.focusElement" && i.Arguments[0]?.ToString() == "pine-in-0");

        using var g = new Fixture();
        var idle = new[] { Meta("bool", "Idle", "in_0", def: false, active: false) };
        var cut2 = g.Ctx.RenderComponent<PineInputList>(p => p
            .Add(x => x.Inputs, idle)
            .Add(x => x.Numbers, new Dictionary<string, double> { ["in_0"] = 1 })
            .Add(x => x.Texts, new Dictionary<string, string>())
            .Add(x => x.FallbackFocusId, "props-tab-inputs"));
        cut2.Find("button.pine-reset").Click();
        g.WaitForFocus("props-tab-inputs");
    }

    [Fact]
    public void Rejected_text_at_the_default_value_can_still_be_reset()
    {
        using var f = new Fixture();
        var inputs = new[] { Meta("int", "Length", "in_0", def: 3.0, min: 1, max: 50) };
        var numbers = new Dictionary<string, double> { ["in_0"] = 3 };
        var cut = f.Render(inputs, numbers);
        Assert.Empty(cut.FindAll("button.pine-reset"));
        On(cut, () => cut.Find("#pine-in-0").Change("abc"));
        Assert.Equal("true", cut.Find("#pine-in-0").GetAttribute("aria-invalid"));
        On(cut, () => cut.Find("button.pine-reset").Click());
        Assert.Null(cut.Find("#pine-in-0").GetAttribute("aria-invalid"));
        Assert.Equal("3", cut.Find("#pine-in-0").GetAttribute("value"));
        Assert.Empty(cut.FindAll("#pine-in-0-err"));
        Assert.Equal(3, numbers["in_0"]);
    }

    [Fact]
    public void A_radio_group_description_sits_after_the_group_not_inside_it()
    {
        using var f = new Fixture();
        var inputs = new[] { Meta("string", "Kind", "in_0", def: "SMA", options: new[] { "SMA", "EMA" }, desc: "Average type") };
        var cut = f.Render(inputs);
        var group = cut.Find("fieldset[role='radiogroup']");
        Assert.Null(group.QuerySelector("#pine-in-0-desc"));
        Assert.Equal("Average type", cut.Find("#pine-in-0-desc").TextContent.Trim());
        Assert.Contains("pine-in-0-desc", group.GetAttribute("aria-describedby"));
    }

    [Fact]
    public void Reset_after_refused_custom_timeframe_text_leaves_nothing_behind()
    {
        using var f = new Fixture();
        var inputs = new[] { Meta("timeframe", "TF", "in_0", "60") };
        var cut = f.Render(inputs);
        On(cut, () => cut.Find("#pine-in-0").Change("__custom__"));
        On(cut, () => cut.Find("#pine-in-0-custom").Change("nonsense"));
        On(cut, () => cut.Find("button.pine-reset").Click());
        Assert.Empty(cut.FindAll("button.pine-reset"));
        Assert.Empty(cut.FindAll("#pine-in-0-err"));
        Assert.Equal(0, cut.Instance.InvalidCount);
        On(cut, () => cut.Find("#pine-in-0").Change("__custom__"));
        cut.InvokeAsync(() => cut.Instance.Validate());
        cut.WaitForAssertion(() =>
            Assert.Equal("cannot be empty", cut.Find("#pine-in-0-err").TextContent.Trim()));
    }
}
