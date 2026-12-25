using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Strategies;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// The accessibility lead's review of the Strategies window (2026-12-25): each test first showed a
/// defect on the code as it was, then guards the fix. Speech is what is published on the bus; focus
/// is the id given to accessibleTrader.focusElement. No screen reader runs here.
/// </summary>
public class StrategiesWindowReviewFixTests
{
    private static StrategiesOutlineEditorTests.Rig Open(params StrategyOutline[] o) => StrategiesOutlineEditorTests.Open(o);
    private static void Key(StrategiesOutlineEditorTests.Rig r, string sel, string key, bool ctrl = false, bool alt = false) =>
        StrategiesOutlineEditorTests.Key(r, sel, key, ctrl, alt);
    private static string[] Texts(StrategiesOutlineEditorTests.Rig r, string id) => StrategiesOutlineEditorTests.Texts(r, id);

    private static StrategiesModalTests.StubCoordinator Coord(StrategiesOutlineEditorTests.Rig r) =>
        (StrategiesModalTests.StubCoordinator)r.Ctx.Services.GetRequiredService<IStrategyModalCoordinator>();

    private static ActiveStrategy Running(string instance, string id, string name)
    {
        var s = Substitute.For<ITradingStrategy>();
        s.Id.Returns(id); s.Name.Returns(name);
        s.GetMetrics().Returns(new StrategyMetrics(0, 0, 0, 0, 0, 0));
        return new ActiveStrategy(instance, s, new Dictionary<string, object>(), StrategyExecutionMode.Suggestion, false, "BTCUSDT", id);
    }

    // ----- M1: Ctrl+Z in a form field is the field's own undo ------------------------------------

    [Fact]
    public void M1_Ctrl_Z_inside_an_open_form_does_not_close_the_form_or_undo_an_edit()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);          // one committed edit: Pullback moves first
        Assert.Contains("Pullback", Texts(r, "outline-list-Conditions")[0]);
        Key(r, "#outline-list-Properties", "Enter");
        Assert.NotEmpty(r.Cut.FindAll("#outline-form"));

        r.Cut.Find("#outline-f-equity").KeyDown(new KeyboardEventArgs { Key = "z", CtrlKey = true });

        Assert.NotEmpty(r.Cut.FindAll("#outline-form"));                       // the form is still open
        Assert.Contains("Pullback", Texts(r, "outline-list-Conditions")[0]);   // the committed edit is still there
        Assert.DoesNotContain("Undone.", r.Spoken);
    }

    [Fact]
    public void M1_Ctrl_Z_while_the_delete_question_is_open_leaves_the_question_alone()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        Key(r, "#outline-list-Conditions", "Delete");
        Assert.NotEmpty(r.Cut.FindAll("#outline-delete-question"));
        Key(r, "#outline-root", "z", ctrl: true);
        Assert.NotEmpty(r.Cut.FindAll("#outline-delete-question"));
        Assert.Contains("Pullback", Texts(r, "outline-list-Conditions")[0]);
    }

    // ----- M2: unapplied condition fields survive a trip into a member form -----------------------

    [Fact]
    public void M2_Unapplied_condition_fields_are_still_there_after_cancelling_a_member_form()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        Key(r, "#outline-list-Conditions", "Enter");
        r.Cut.Find("#outline-f-name").Change("Renamed trend");
        r.Cut.Find("#outline-member-add-signal").Click();
        Assert.NotEmpty(r.Cut.FindAll("#outline-f-signal"));                   // the member form is open
        r.Cut.Find("#outline-form-cancel").Click();
        Assert.Equal("Renamed trend", r.Cut.Find("#outline-f-name").GetAttribute("value"));
    }

    [Fact]
    public void M2_Unapplied_condition_fields_are_still_there_after_applying_a_member_form()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        Key(r, "#outline-list-Conditions", "Enter");
        r.Cut.Find("#outline-f-note").Change("my note");
        r.Cut.Find("#outline-member-add-signal").Click();
        r.Cut.Find("#outline-f-signal").Change("EMA.Fast");
        r.Cut.Find("#outline-form").Submit();
        Assert.Equal("my note", r.Cut.Find("#outline-f-note").GetAttribute("value"));
    }

    // ----- M3: a deleted strategy's editor is not asked about again ----------------------------------

    [Fact]
    public void M3_Closing_after_deleting_a_dirty_strategy_asks_nothing_and_does_not_bring_it_back()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);           // dirty
        r.Cut.Find("#strategies-delete").Click();
        r.Cut.Find("#strategies-delete-confirm").Click();
        r.Cut.Find("#strategies-close").Click();
        Assert.Empty(r.Cut.FindAll("#strategies-unsaved-question"));
        Assert.Empty(r.Cut.FindAll("[role=dialog]"));
        Assert.Empty(r.Outlines.Saved);                                         // nothing was written back
    }

    // ----- M4: the strategy delete question is spoken -------------------------------------------------

    [Fact]
    public void M4_Asking_to_delete_a_strategy_says_so_and_ties_the_sentence_to_Cancel()
    {
        var r = Open();
        r.Cut.Find("#strategies-delete").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Delete Outline one for good? This cannot be undone.", r.Spoken));
        string describedBy = r.Cut.Find("#strategies-delete-cancel").GetAttribute("aria-describedby")!;
        Assert.Contains("Outline one", r.Cut.Find("#" + describedBy).TextContent);
    }

    [Fact]
    public void M4_The_delete_question_for_a_running_strategy_says_it_will_be_stopped()
    {
        var r = Open();
        Coord(r).Active.Add(Running("i1", "o.one", "Outline one"));
        r.Cut.Render();
        r.Cut.Find("#strategies-delete").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Delete Outline one for good? This cannot be undone. It is running and will be stopped.", r.Spoken));
    }

    // ----- M5: focus after deleting, and after removing a running strategy ----------------------------

    [Fact]
    public void M5_Deleting_the_last_strategy_puts_focus_on_a_real_control_and_says_none_are_left()
    {
        var r = Open();
        r.Cut.Find("#strategies-delete").Click();
        r.Cut.Find("#strategies-delete-confirm").Click();
        r.Cut.WaitForAssertion(() => Assert.Equal("strategies-new", StrategiesOutlineEditorTests.Focused(r).Last()));
        r.Cut.WaitForAssertion(() => Assert.Contains("Deleted Outline one. There are no saved strategies.", r.Spoken));
    }

    [Fact]
    public void M5_Removing_a_running_strategy_moves_focus_to_the_next_row_and_says_it()
    {
        var r = Open();
        var c = Coord(r);
        c.Active.Add(Running("i1", "a", "Alpha")); c.Active.Add(Running("i2", "b", "Beta"));
        r.Cut.Find("#strategies-tab-running").Click();
        r.Cut.Find("button[aria-label='Remove Alpha strategy']").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Removed Alpha.", r.Spoken));
        r.Cut.WaitForAssertion(() => Assert.Equal("strategies-pause-i2", StrategiesOutlineEditorTests.Focused(r).Last()));
    }

    [Fact]
    public void M5_Removing_the_last_running_strategy_puts_focus_on_the_Running_heading()
    {
        var r = Open();
        Coord(r).Active.Add(Running("i1", "a", "Alpha"));
        r.Cut.Find("#strategies-tab-running").Click();
        r.Cut.Find("button[aria-label='Remove Alpha strategy']").Click();
        r.Cut.WaitForAssertion(() => Assert.Equal("strategies-running-heading", StrategiesOutlineEditorTests.Focused(r).Last()));
        Assert.Equal("-1", r.Cut.Find("#strategies-running-heading").GetAttribute("tabindex"));
    }
}
