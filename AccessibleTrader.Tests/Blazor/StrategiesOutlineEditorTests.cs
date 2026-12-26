using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Sdk.Strategies;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// The Builder outline editor inside the Strategies window: what each key and button does, what is
/// spoken, where focus goes. Speech here is what is published on the bus; what a screen reader
/// then says is not tested (no screen reader runs in this suite).
/// </summary>
public class StrategiesOutlineEditorTests
{
    internal static StrategyOutline Fixture(string id = "o.one", string name = "Outline one")
    {
        var o = new StrategyOutline(id, name, "", new OutlineProperties(StrategyExecutionMode.Suggestion, false, false),
            Array.Empty<OutlineCondition>(), Array.Empty<OutlineEntry>(), Array.Empty<OutlineLimit>(),
            Array.Empty<string>(), null, null, DateTime.UtcNow, DateTime.UtcNow);
        o = OutlineEdits.AddCondition(o, out _);
        o = OutlineEdits.AddCondition(o, out _);
        o = OutlineEdits.RenameCondition(o, 0, "Trend up").Outline;
        o = OutlineEdits.RenameCondition(o, 1, "Pullback").Outline;
        o = OutlineEdits.AddEntry(o, out _);
        o = OutlineEdits.AddExit(o, 0, new OutlineExit(OutlineExitKind.Stop, new StopSource(StopSourceKind.PercentOfPrice, 1.0)));
        return OutlineEdits.AddLimit(o, new OutlineLimit(OutlineLimitKind.MinRewardRisk, 2));
    }

    internal sealed record Rig(TestContext Ctx, IRenderedComponent<AccessibleTrader.BlazorClient.Components.StrategiesModal> Cut,
        StrategiesModalTests.StubOutlines Outlines, IEventBus Bus, List<string> Spoken);

    internal static Rig Open(params StrategyOutline[] outlines)
    {
        var (ctx, _, _, _, bus) = StrategiesModalTests.BuildContext();
        var lib = (StrategiesModalTests.StubOutlines)ctx.Services.GetRequiredService<IOutlineLibrary>();
        foreach (var o in outlines.Length == 0 ? new[] { Fixture() } : outlines) lib.Extra.Add(o);
        StrategiesModalTests.Spoken(bus, out var spoken);
        var cut = StrategiesModalTests.OpenModal(ctx, bus);
        cut.InvokeAsync(() => cut.Find("#strategies-saved-list [role=option]").Click()).GetAwaiter().GetResult();
        return new Rig(ctx, cut, lib, bus, spoken);
    }

    // Find and click in one dispatcher turn: a click's later re-render (its awaited focus move) could
    // replace the element in between, and the click then had no handler (UnknownEventHandlerIdException,
    // Discard_drops_the_edits_and_carries_on once on 2026-12-26), as in StrategiesPineTabTests.
    internal static void On(Rig r, Action trigger) => r.Cut.InvokeAsync(trigger).GetAwaiter().GetResult();

    internal static IReadOnlyList<string> Focused(Rig r) =>
        r.Ctx.JSInterop.Invocations.Where(i => i.Identifier == "accessibleTrader.focusElement").Select(i => (string)i.Arguments[0]!).ToList();

    internal static string[] Texts(Rig r, string listId) => r.Cut.FindAll($"#{listId} [role=option]").Select(e => e.TextContent.Trim()).ToArray();

    internal static void Key(Rig r, string selector, string key, bool ctrl = false, bool alt = false, bool shift = false)
    {
        var args = new KeyboardEventArgs { Key = key, CtrlKey = ctrl, AltKey = alt, ShiftKey = shift };
        if (selector.StartsWith("#outline-list-"))
        {
            // A key that changes what is on screen (Enter opens the form, Delete asks) makes bUnit try to
            // bubble it from a list that has been re-rendered, and it throws on the stale handler id. A
            // browser bubbles from the live element. So list keys are delivered straight to the handler
            // the component attaches to the listbox; Ctrl+Z and F8 go through the real root element.
            var section = Enum.Parse<OutlineSection>(selector["#outline-list-".Length..]);
            var editor = r.Cut.FindComponent<AccessibleTrader.BlazorClient.Components.StrategyOutlineEditor>();
            var m = typeof(AccessibleTrader.BlazorClient.Components.StrategyOutlineEditor).GetMethod("OnListKeyDown",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var render = typeof(Microsoft.AspNetCore.Components.ComponentBase).GetMethod("StateHasChanged",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            r.Cut.InvokeAsync(async () => { await (Task)m.Invoke(editor.Instance, new object[] { section, args })!; render.Invoke(editor.Instance, null); }).GetAwaiter().GetResult();
            return;
        }
        r.Cut.Find(selector).KeyDown(args);
    }

    [Fact]
    public void Lines_read_as_the_sentences_the_core_builds()
    {
        var r = Open();
        var expected = OutlineSentences.Lines(Fixture(), null, Substitute.For<ISignalCatalog>()).Where(l => l.Section == OutlineSection.Conditions).Select(l => l.Sentence).ToArray();
        Assert.Equal(expected, Texts(r, "outline-list-Conditions"));
        Assert.Contains("Entry 1", Texts(r, "outline-list-Entries")[0]);
    }

    [Fact]
    public void Enter_on_a_line_opens_its_form_with_its_blanks_and_speaks_the_title()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "Enter");
        r.Cut.WaitForAssertion(() => Assert.Equal("Trend up", r.Cut.Find("#outline-f-name").GetAttribute("value")));
        Assert.NotEmpty(r.Cut.FindAll("#outline-f-kind"));
        Assert.Contains(r.Spoken, s => s.StartsWith("Condition Trend up form"));
    }

    [Fact]
    public void Each_add_button_adds_one_line_and_opens_its_form()
    {
        var r = Open();
        On(r, () => r.Cut.Find("#outline-conditions-add").Click());
        Assert.Equal(3, Texts(r, "outline-list-Conditions").Length);
        Assert.NotEmpty(r.Cut.FindAll("#outline-form"));
        On(r, () => r.Cut.Find("#outline-form-apply").Click());
        On(r, () => r.Cut.Find("#outline-entries-add").Click());
        Assert.Equal(2, Texts(r, "outline-list-Entries").Length);
        On(r, () => r.Cut.Find("#outline-form-apply").Click());
        On(r, () => r.Cut.Find("#outline-exits-add").Click());
        Assert.Equal(2, Texts(r, "outline-list-Exits").Length);
        On(r, () => r.Cut.Find("#outline-form-apply").Click());
        On(r, () => r.Cut.Find("#outline-limits-add").Click());
        Assert.Equal(2, Texts(r, "outline-list-Limits").Length);
        On(r, () => r.Cut.Find("#outline-form-apply").Click());
        Assert.Contains("Unsaved changes", r.Cut.Find("#strategies-summary").TextContent);
    }

    [Fact]
    public async Task Escape_on_a_new_line_takes_it_back_out()
    {
        var r = Open();
        On(r, () => r.Cut.Find("#outline-conditions-add").Click());
        await r.Cut.InvokeAsync(() => r.Bus.Publish(new CloseTopModalEvent("Strategies")));
        Assert.Equal(2, Texts(r, "outline-list-Conditions").Length);
        Assert.Empty(r.Cut.FindAll("#outline-form"));
        Assert.NotEmpty(r.Cut.FindAll("[role=dialog]"));
        Assert.Contains("Cancelled. Nothing was added.", r.Spoken);
    }

    [Fact]
    public void Alt_arrow_moves_a_line_and_says_where_it_is_now()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        Assert.Contains("Pullback", Texts(r, "outline-list-Conditions")[0]);
        Assert.Contains("Trend up", Texts(r, "outline-list-Conditions")[1]);
        Assert.Contains("Moved down. Now 2 of 2.", r.Spoken);
        Assert.Equal("outline-opt-conditions-1", Focused(r).Last());
    }

    [Fact]
    public void Moving_past_the_edge_is_refused_aloud()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowUp", alt: true);
        Assert.Contains("It is already first.", r.Spoken);
        Assert.Contains("Trend up", Texts(r, "outline-list-Conditions")[0]);
    }

    [Fact]
    public void Undo_works_from_the_key_and_from_the_button_and_clears_the_dirty_mark()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        Assert.Contains("Unsaved changes", r.Cut.Find("#strategies-summary").TextContent);
        Key(r, "#outline-root", "z", ctrl: true);
        Assert.Contains("Trend up", Texts(r, "outline-list-Conditions")[0]);
        Assert.DoesNotContain("Unsaved changes", r.Cut.Find("#strategies-summary").TextContent);
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        On(r, () => r.Cut.Find("#outline-undo").Click());
        Assert.Contains("Trend up", Texts(r, "outline-list-Conditions")[0]);
        Assert.Contains(r.Spoken, x => x.StartsWith("Undone."));
    }

    [Fact]
    public void Undo_with_nothing_to_undo_says_why()
    {
        var r = Open();
        On(r, () => r.Cut.Find("#outline-undo").Click());
        Assert.Contains("Nothing to undo.", r.Spoken);
    }

    [Fact]
    public void Undo_keeps_twenty_steps()
    {
        var r = Open();
        for (int i = 0; i < 25; i++) Key(r, "#outline-list-Conditions", i % 2 == 0 ? "ArrowDown" : "ArrowUp", alt: true);
        for (int i = 0; i < 25; i++) Key(r, "#outline-root", "z", ctrl: true);
        Assert.Equal(5, r.Spoken.Count(s => s == "Nothing to undo."));
    }

    [Fact]
    public void F8_walks_the_problems_in_order_and_Shift_F8_goes_back()
    {
        var o = Fixture();
        o = OutlineEdits.AddEntry(o, out _);   // entry 2 has no exits: a problem
        o = OutlineEdits.AddLimit(o, new OutlineLimit(OutlineLimitKind.MaxTradesPerDay, 0));
        var found = new OutlineChecker().Check(o).Problems;
        Assert.True(found.Count >= 2, "the fixture must have at least two problems");
        var r = Open(o);
        Key(r, "#outline-root", "F8");
        Assert.Contains(r.Spoken, s => s.StartsWith($"Problem 1 of {found.Count}. {found[0].Place}"));
        Key(r, "#outline-root", "F8");
        Assert.Contains(r.Spoken, s => s.StartsWith($"Problem 2 of {found.Count}.") || s.StartsWith($"Last problem. 2 of {found.Count}."));
        Key(r, "#outline-root", "F8", shift: true);
        Assert.Equal(2, r.Spoken.Count(s => s.StartsWith("Problem 1 of") || s.StartsWith("Last problem. 1 of")));
        Assert.Contains("Problem.", r.Cut.Markup);
    }

    [Fact]
    public void Deleting_lands_on_the_next_line_else_the_previous_else_the_add_button()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "Delete");
        On(r, () => r.Cut.Find("#outline-delete-confirm").Click());
        Assert.Equal("outline-opt-conditions-0", Focused(r).Last());
        Key(r, "#outline-list-Conditions", "Delete");
        On(r, () => r.Cut.Find("#outline-delete-confirm").Click());
        Assert.Equal("outline-conditions-add", Focused(r).Last());
        Assert.Contains(r.Spoken, s => s.StartsWith("Deleted Condition Pullback."));
    }

    [Fact]
    public void Deleting_the_last_line_lands_on_the_one_before()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "End");
        Key(r, "#outline-list-Conditions", "Delete");
        On(r, () => r.Cut.Find("#outline-delete-confirm").Click());
        Assert.Equal("outline-opt-conditions-0", Focused(r).Last());
    }

    [Fact]
    public async Task The_delete_question_names_who_uses_the_condition_and_Escape_cancels_it()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "Delete");
        Assert.Contains("It is used by Entry 1", r.Cut.Find("#outline-delete-question").TextContent);
        await r.Cut.InvokeAsync(() => r.Bus.Publish(new CloseTopModalEvent("Strategies")));
        Assert.Empty(r.Cut.FindAll("#outline-delete-question"));
        Assert.Equal(2, Texts(r, "outline-list-Conditions").Length);
        Assert.NotEmpty(r.Cut.FindAll("[role=dialog]"));
    }

    [Fact]
    public void Renaming_a_condition_says_what_else_changed()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "Enter");
        r.Cut.Find("#outline-f-name").Change("Uptrend");
        r.Cut.Find("#outline-form").Submit();
        Assert.Contains("Renamed Trend up to Uptrend. Updated 0 conditions and 1 entry.", r.Spoken);
        Assert.Contains("Uptrend", Texts(r, "outline-list-Entries")[0]);
    }

    [Fact]
    public void A_bad_number_is_refused_with_a_sentence_and_the_form_stays_open()
    {
        var r = Open();
        Key(r, "#outline-list-Limits", "Enter");
        r.Cut.Find("#outline-f-value").Change("lots");
        r.Cut.Find("#outline-form").Submit();
        Assert.Contains("Value must be a number.", r.Cut.Find("#outline-form-error").TextContent);
        Assert.Contains("Value must be a number.", r.Spoken);
    }

    // S7 (2026-12-26): the field a form error is about is marked invalid, described by the error,
    // and focused; the mark goes when the field is changed. Shown on the code before: focus went to
    // the error paragraph and no field carried aria-invalid.
    [Fact]
    public void A_bad_number_marks_its_field_invalid_and_focuses_it()
    {
        var r = Open();
        Key(r, "#outline-list-Limits", "Enter");
        r.Cut.Find("#outline-f-value").Change("lots");
        r.Cut.Find("#outline-form").Submit();
        var field = r.Cut.Find("#outline-f-value");
        Assert.Equal("true", field.GetAttribute("aria-invalid"));
        Assert.Equal("outline-form-error", field.GetAttribute("aria-describedby"));
        Assert.Equal("outline-f-value", Focused(r).Last());
        Assert.Null(r.Cut.Find("#outline-f-kind").GetAttribute("aria-invalid"));

        r.Cut.Find("#outline-f-value").Change("3");
        Assert.Null(r.Cut.Find("#outline-f-value").GetAttribute("aria-invalid"));
        Assert.Null(r.Cut.Find("#outline-f-value").GetAttribute("aria-describedby"));
        Assert.Empty(r.Cut.FindAll("#outline-form-error"));
    }

    [Fact]
    public void Only_the_first_bad_field_is_marked()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "Enter");
        r.Cut.Find("#outline-f-name").Change("");
        r.Cut.Find("#outline-form").Submit();
        Assert.Equal("true", r.Cut.Find("#outline-f-name").GetAttribute("aria-invalid"));
        Assert.Equal("outline-f-name", Focused(r).Last());
        Assert.Single(r.Cut.FindAll("[aria-invalid=true]"));
        Assert.Contains("A condition needs a name.", r.Spoken);
    }

    [Fact]
    public void Fields_the_form_needs_say_they_are_required()
    {
        var r = Open();
        Key(r, "#outline-list-Limits", "Enter");
        Assert.Equal("true", r.Cut.Find("#outline-f-value").GetAttribute("aria-required"));
        Assert.Null(r.Cut.Find("#outline-f-kind").GetAttribute("aria-required"));
        On(r, () => r.Cut.Find("#outline-form-cancel").Click());
        Key(r, "#outline-list-Conditions", "Enter");
        Assert.Equal("true", r.Cut.Find("#outline-f-name").GetAttribute("aria-required"));
        Assert.Null(r.Cut.Find("#outline-f-note").GetAttribute("aria-required"));
    }

    [Fact]
    public void Members_can_be_added_removed_and_moved_from_the_condition_form()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "Enter");
        On(r, () => r.Cut.Find("#outline-member-add-condition").Click());      // opens the member form
        Assert.NotEmpty(r.Cut.FindAll("#outline-f-type"));
        r.Cut.Find("#outline-form").Submit();                     // back to the condition form
        Assert.Single(r.Cut.FindAll("#outline-members-list [role=option]"));
        On(r, () => r.Cut.Find("#outline-member-add-condition").Click());
        r.Cut.Find("#outline-form").Submit();
        Assert.Equal(2, r.Cut.FindAll("#outline-members-list [role=option]").Count);
        On(r, () => r.Cut.Find("#outline-member-up").Click());
        Assert.Contains(r.Spoken, s => s.StartsWith("Moved up. Now 1 of 2."));
        On(r, () => r.Cut.Find("#outline-member-remove").Click());
        Assert.Single(r.Cut.FindAll("#outline-members-list [role=option]"));
    }

    /// <summary>Open the editor with two named lines in the signal catalog, so a member form has something to pick.</summary>
    internal static Rig OpenWithSignals()
    {
        var (ctx, _, _, _, bus) = StrategiesModalTests.BuildContext();
        var catalog = Substitute.For<ISignalCatalog>();
        catalog.All.Returns(new List<SignalDescriptor>
        {
            new("EMA.Fast", "EMA", "Fast", SignalKind.Line, "EMA fast"),
            new("EMA.Slow", "EMA", "Slow", SignalKind.Line, "EMA slow"),
        });
        ctx.Services.AddSingleton(catalog);
        var lib = (StrategiesModalTests.StubOutlines)ctx.Services.GetRequiredService<IOutlineLibrary>();
        lib.Extra.Add(Fixture());
        StrategiesModalTests.Spoken(bus, out var spoken);
        var cut = StrategiesModalTests.OpenModal(ctx, bus);
        cut.InvokeAsync(() => cut.Find("#strategies-saved-list [role=option]").Click()).GetAwaiter().GetResult();
        return new Rig(ctx, cut, lib, bus, spoken);
    }

    internal static void OpenNewMember(Rig r)
    {
        Key(r, "#outline-list-Conditions", "Enter");
        On(r, () => r.Cut.Find("#outline-member-add-condition").Click());
        r.Cut.Find("#outline-f-type").Change("signal");
        r.Cut.Find("#outline-f-signal").Change("EMA.Fast");
    }

    /// <summary>The line-cross operators ask which line it crosses against; the others never show that blank.</summary>
    [Theory]
    [InlineData("CrossesAboveLine")]
    [InlineData("CrossesBelowLine")]
    public void A_line_cross_member_asks_which_line_it_crosses_against_and_keeps_the_answer(string op)
    {
        var r = OpenWithSignals();
        OpenNewMember(r);
        Assert.Empty(r.Cut.FindAll("#outline-f-second"));

        r.Cut.Find("#outline-f-op").Change(op);
        Assert.NotEmpty(r.Cut.FindAll("#outline-f-second"));
        Assert.Empty(r.Cut.FindAll("#outline-f-value"));

        r.Cut.Find("#outline-form").Submit();
        Assert.Contains("Choose the line it crosses against.", r.Spoken);
        Assert.NotEmpty(r.Cut.FindAll("#outline-f-second"));

        r.Cut.Find("#outline-f-second").Change("EMA.Slow");
        r.Cut.Find("#outline-form").Submit();                     // back to the condition form
        On(r, () => r.Cut.Find("#outline-form-apply").Click());
        On(r, () => r.Cut.Find("#outline-save").Click());

        var leaf = Assert.Single(r.Outlines.Saved["o.one"].Conditions[0].Members).Signal!;
        Assert.Equal(Enum.Parse<LeafOperator>(op), leaf.Operator);
        Assert.Equal("EMA.Fast", leaf.SignalDescriptorId);
        Assert.Equal("EMA.Slow", leaf.SecondSignalDescriptorId);
    }

    [Fact]
    public void A_number_operator_asks_for_a_value_and_not_for_a_second_line()
    {
        var r = OpenWithSignals();
        OpenNewMember(r);
        r.Cut.Find("#outline-f-op").Change("GreaterThan");
        Assert.NotEmpty(r.Cut.FindAll("#outline-f-value"));
        Assert.Empty(r.Cut.FindAll("#outline-f-second"));
    }

    /// <summary>The entry form offers exactly Buy and Sell, and the side chosen is the side saved.</summary>
    [Fact]
    public void The_entry_form_offers_buy_and_sell_and_saves_the_side_and_name()
    {
        var r = Open();
        Key(r, "#outline-list-Entries", "Enter");
        var options = r.Cut.FindAll("#outline-f-side option");
        Assert.Equal(new[] { "Buy", "Sell" }, options.Select(o => o.GetAttribute("value")).ToArray());
        Assert.Equal("Buy", r.Cut.Find("#outline-f-side").GetAttribute("value"));

        r.Cut.Find("#outline-f-name").Change("Short the bounce");
        r.Cut.Find("#outline-f-side").Change("Sell");
        On(r, () => r.Cut.Find("#outline-form-apply").Click());
        On(r, () => r.Cut.Find("#outline-save").Click());

        var entry = Assert.Single(r.Outlines.Saved["o.one"].Entries);
        Assert.Equal(OrderSide.Sell, entry.Side);
        Assert.Equal("Short the bounce", entry.Name);
    }

    [Fact]
    public void Unsaved_edits_raise_the_question_before_another_strategy_opens()
    {
        var r = Open(Fixture(), Fixture("o.two", "Outline two"));
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        On(r, () => r.Cut.FindAll("#strategies-saved-list [role=option]")[1].Click());
        Assert.Contains("Outline one has unsaved changes. Save them before opening another strategy?", r.Cut.Find("#strategies-unsaved-question").TextContent);
        Assert.Contains(r.Spoken, s => s.StartsWith("Outline one has unsaved changes."));
        On(r, () => r.Cut.Find("#strategies-unsaved-cancel").Click());
        Assert.Empty(r.Cut.FindAll("#strategies-unsaved-question"));
        Assert.Contains("Outline one", r.Cut.Find("#strategies-name-heading").TextContent);
        Assert.Contains("Pullback", Texts(r, "outline-list-Conditions")[0]);
    }

    [Fact]
    public void Discard_drops_the_edits_and_carries_on()
    {
        var r = Open(Fixture(), Fixture("o.two", "Outline two"));
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        On(r, () => r.Cut.FindAll("#strategies-saved-list [role=option]")[1].Click());
        On(r, () => r.Cut.Find("#strategies-unsaved-discard").Click());
        Assert.Contains("Outline two", r.Cut.Find("#strategies-name-heading").TextContent);
        Assert.Empty(r.Outlines.Saved);
        On(r, () => r.Cut.FindAll("#strategies-saved-list [role=option]")[0].Click());
        Assert.Contains("Trend up", Texts(r, "outline-list-Conditions")[0]);
    }

    [Fact]
    public void Save_and_continue_stores_the_edit_then_opens_the_other_strategy()
    {
        var r = Open(Fixture(), Fixture("o.two", "Outline two"));
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        On(r, () => r.Cut.FindAll("#strategies-saved-list [role=option]")[1].Click());
        On(r, () => r.Cut.Find("#strategies-unsaved-save").Click());
        Assert.Equal("Pullback", r.Outlines.Saved["o.one"].Conditions[0].Name);
        Assert.True(r.Outlines.SaveCalls >= 1);
        Assert.Contains("Outline two", r.Cut.Find("#strategies-name-heading").TextContent);
    }

    [Fact]
    public void The_Save_button_saves_and_is_unavailable_with_a_reason_when_nothing_changed()
    {
        var r = Open();
        On(r, () => r.Cut.Find("#outline-save").Click());
        Assert.Contains("There are no changes to save.", r.Spoken);
        Assert.Empty(r.Outlines.Saved);
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        On(r, () => r.Cut.Find("#outline-save").Click());
        Assert.Equal("Pullback", r.Outlines.Saved["o.one"].Conditions[0].Name);
        Assert.DoesNotContain("Unsaved changes", r.Cut.Find("#strategies-summary").TextContent);
    }

    [Fact]
    public void Closing_with_unsaved_edits_asks_first()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        On(r, () => r.Cut.Find("#strategies-close").Click());
        Assert.NotEmpty(r.Cut.FindAll("#strategies-unsaved-question"));
        Assert.NotEmpty(r.Cut.FindAll("[role=dialog]"));
        On(r, () => r.Cut.Find("#strategies-unsaved-discard").Click());
        Assert.Empty(r.Cut.FindAll("[role=dialog]"));
    }

    [Fact]
    public async Task Escape_closes_one_layer_at_a_time()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);          // dirty
        Key(r, "#outline-list-Conditions", "Delete");                        // question
        Task Esc() => r.Cut.InvokeAsync(() => r.Bus.Publish(new CloseTopModalEvent("Strategies")));
        await Esc();                                                          // the delete question
        r.Cut.WaitForAssertion(() => Assert.Empty(r.Cut.FindAll("#outline-delete-question")));
        Key(r, "#outline-list-Conditions", "Enter");
        r.Cut.WaitForAssertion(() => Assert.NotEmpty(r.Cut.FindAll("#outline-form")));
        await Esc();                                                          // the form
        r.Cut.WaitForAssertion(() => Assert.Empty(r.Cut.FindAll("#outline-form")));
        r.Cut.WaitForAssertion(() => Assert.Empty(r.Cut.FindAll("#strategies-unsaved-question")));
        await Esc();                                                          // dirty: the unsaved question
        r.Cut.WaitForAssertion(() => Assert.NotEmpty(r.Cut.FindAll("#strategies-unsaved-question")));
        r.Cut.WaitForAssertion(() => Assert.NotEmpty(r.Cut.FindAll("[role=dialog]")));
        await Esc();                                                          // cancels the question only
        r.Cut.WaitForAssertion(() => Assert.Empty(r.Cut.FindAll("#strategies-unsaved-question")));
        r.Cut.WaitForAssertion(() => Assert.NotEmpty(r.Cut.FindAll("[role=dialog]")));
    }

    [Fact]
    public async Task Escape_while_reading_stops_the_reading_and_keeps_the_window()
    {
        var r = Open();
        On(r, () => r.Cut.Find("#outline-read").Click());
        await r.Cut.InvokeAsync(() => r.Bus.Publish(new CloseTopModalEvent("Strategies")));
        Assert.Contains("Stopped reading.", r.Spoken);
        Assert.NotEmpty(r.Cut.FindAll("[role=dialog]"));
    }

    [Fact]
    public void Each_section_has_a_listbox_then_one_toolbar_stop_and_no_native_disabled()
    {
        var r = Open();
        foreach (var s in new[] { "Conditions", "Entries", "Exits", "Limits" })
        {
            var stops = r.Cut.FindAll($"#outline-toolbar-{s} button").Where(b => b.GetAttribute("tabindex") == "0").ToList();
            Assert.Single(stops);
        }
        Assert.Empty(r.Cut.FindAll("#outline-root [disabled]"));
        Assert.Empty(r.Cut.FindAll("#outline-root [aria-live],#outline-root [role=alert],#outline-root [role=status]"));
        Assert.Empty(r.Cut.FindAll("#outline-root [role=option][aria-label]"));
    }

    [Fact]
    public void An_empty_section_leaves_its_buttons_reachable_with_a_reason()
    {
        var empty = Fixture() with { Limits = Array.Empty<OutlineLimit>() };
        var r = Open(empty);
        On(r, () => r.Cut.Find("#outline-limits-delete").Click());
        Assert.Contains("There is nothing in limits to delete.", r.Spoken);
    }

    [Fact]
    public void Add_exit_is_refused_with_a_reason_when_there_is_no_entry()
    {
        var r = Open(Fixture() with { Entries = Array.Empty<OutlineEntry>() });
        On(r, () => r.Cut.Find("#outline-exits-add").Click());
        Assert.Contains(r.Spoken, s => s.StartsWith("Add an entry first."));
    }

    [Fact]
    public void New_strategy_creates_an_empty_outline_and_opens_it()
    {
        var r = Open();
        On(r, () => r.Cut.Find("#strategies-new").Click());
        Assert.Contains("New strategy", r.Cut.Find("#strategies-name-heading").TextContent);
        Assert.Contains(r.Outlines.Saved.Values, o => o.Name.StartsWith("New strategy"));
    }

    [Fact]
    public async Task Escape_on_the_Auto_start_question_cancels_the_question_and_keeps_the_window()
    {
        var auto = StrategiesModalTests.PickSeed() with { Id = "auto.one", Name = "Auto one", ExecutionMode = StrategyExecutionMode.Auto };
        var (ctx, coord, _, _, bus) = StrategiesModalTests.BuildContext(seededLibrary: new[] { auto });
        var cut = StrategiesModalTests.OpenModal(ctx, bus);
        await cut.InvokeAsync(() => cut.Find("[role=option]").Click());
        await cut.InvokeAsync(() => cut.Find("#strategies-start").Click());
        Assert.NotEmpty(cut.FindAll("#strategies-auto-question"));

        await cut.InvokeAsync(() => bus.Publish(new CloseTopModalEvent("Strategies")));

        Assert.Empty(cut.FindAll("#strategies-auto-question"));
        Assert.NotEmpty(cut.FindAll("[role=dialog]"));
        Assert.Empty(coord.StartCalls);
    }
}
