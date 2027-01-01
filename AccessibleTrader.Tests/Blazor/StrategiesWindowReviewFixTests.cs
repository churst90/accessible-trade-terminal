using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using AccessibleTrader.Sdk.Models;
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

    // Find and click in one dispatcher turn (StrategiesOutlineEditorTests.On): the render after the
    // saved-list click in Open() awaits a focus move and can land between a Find and its Click
    // ("no event handler with ID '52'", M5 on CI, 2027-01-01).
    private static void FindAndClick(StrategiesOutlineEditorTests.Rig r, string selector) =>
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find(selector).Click());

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

        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-f-equity").KeyDown(new KeyboardEventArgs { Key = "z", CtrlKey = true }));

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
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-f-name").Change("Renamed trend"));
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-member-add-signal").Click());
        Assert.NotEmpty(r.Cut.FindAll("#outline-f-signal"));                   // the member form is open
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-form-cancel").Click());
        Assert.Equal("Renamed trend", r.Cut.Find("#outline-f-name").GetAttribute("value"));
    }

    [Fact]
    public void M2_Unapplied_condition_fields_are_still_there_after_applying_a_member_form()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        Key(r, "#outline-list-Conditions", "Enter");
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-f-note").Change("my note"));
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-member-add-signal").Click());
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-f-signal").Change("EMA.Fast"));
        r.Cut.Find("#outline-form").Submit();
        Assert.Equal("my note", r.Cut.Find("#outline-f-note").GetAttribute("value"));
    }

    // ----- M3: a deleted strategy's editor is not asked about again ----------------------------------

    [Fact]
    public void M3_Closing_after_deleting_a_dirty_strategy_asks_nothing_and_does_not_bring_it_back()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);           // dirty
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#strategies-delete").Click());
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#strategies-delete-confirm").Click());
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#strategies-close").Click());
        Assert.Empty(r.Cut.FindAll("#strategies-unsaved-question"));
        Assert.Empty(r.Cut.FindAll("[role=dialog]"));
        Assert.Empty(r.Outlines.Saved);                                         // nothing was written back
    }

    // ----- M4: the strategy delete question is spoken -------------------------------------------------

    [Fact]
    public void M4_Asking_to_delete_a_strategy_says_so_and_ties_the_sentence_to_Cancel()
    {
        var r = Open();
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#strategies-delete").Click());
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
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#strategies-delete").Click());
        r.Cut.WaitForAssertion(() => Assert.Contains("Delete Outline one for good? This cannot be undone. It is running and will be stopped.", r.Spoken));
    }

    // ----- M5: focus after deleting, and after removing a running strategy ----------------------------

    [Fact]
    public void M5_Deleting_the_last_strategy_puts_focus_on_a_real_control_and_says_none_are_left()
    {
        var r = Open();
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#strategies-delete").Click());
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#strategies-delete-confirm").Click());
        r.Cut.WaitForAssertion(() => Assert.Equal("strategies-new", StrategiesOutlineEditorTests.Focused(r).Last()));
        r.Cut.WaitForAssertion(() => Assert.Contains("Deleted Outline one. There are no saved strategies.", r.Spoken));
    }

    [Fact]
    public void M5_Removing_a_running_strategy_moves_focus_to_the_next_row_and_says_it()
    {
        var r = Open();
        var c = Coord(r);
        c.Active.Add(Running("i1", "a", "Alpha")); c.Active.Add(Running("i2", "b", "Beta"));
        FindAndClick(r, "#strategies-tab-running");
        FindAndClick(r, "button[aria-label='Remove Alpha strategy']");
        r.Cut.WaitForAssertion(() => Assert.Contains("Removed Alpha.", r.Spoken));
        r.Cut.WaitForAssertion(() => Assert.Equal("strategies-pause-i2", StrategiesOutlineEditorTests.Focused(r).Last()));
    }

    [Fact]
    public void M5_Removing_the_last_running_strategy_puts_focus_on_the_Running_heading()
    {
        var r = Open();
        Coord(r).Active.Add(Running("i1", "a", "Alpha"));
        FindAndClick(r, "#strategies-tab-running");
        FindAndClick(r, "button[aria-label='Remove Alpha strategy']");
        r.Cut.WaitForAssertion(() => Assert.Equal("strategies-running-heading", StrategiesOutlineEditorTests.Focused(r).Last()));
        Assert.Equal("-1", r.Cut.Find("#strategies-running-heading").GetAttribute("tabindex"));
    }

    // ----- S3, S4, S6, S11: markup of the editor ----------------------------------------------------

    [Fact]
    public void S3_The_action_row_is_a_group_not_a_toolbar_that_promises_arrow_keys()
    {
        var r = Open();
        Assert.Equal("group", r.Cut.Find("#outline-toolbar").GetAttribute("role"));
    }

    [Fact]
    public void S4_The_members_list_has_one_tab_stop_and_the_empty_case_says_so()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        Key(r, "#outline-list-Conditions", "Enter");
        Assert.Empty(r.Cut.FindAll("#outline-members-list"));
        Assert.Equal("No members yet.", r.Cut.Find("#outline-members-empty").TextContent.Trim());
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-member-add-signal").Click());
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-f-signal").Change("EMA.Fast"));
        r.Cut.Find("#outline-form").Submit();
        Assert.Null(r.Cut.Find("#outline-members-list").GetAttribute("tabindex"));
        Assert.Equal("0", r.Cut.Find("#outline-member-0").GetAttribute("tabindex"));
    }

    [Fact]
    public void S4_Coming_back_from_a_member_form_focuses_the_member_and_Home_End_move_over_members()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        Key(r, "#outline-list-Conditions", "Enter");
        for (int i = 0; i < 2; i++)
        {
            StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-member-add-signal").Click());
            StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-f-signal").Change("EMA.Fast"));
            r.Cut.Find("#outline-form").Submit();
        }
        r.Cut.WaitForAssertion(() => Assert.Equal("outline-member-1", StrategiesOutlineEditorTests.Focused(r).Last()));
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-member-1").KeyDown(new KeyboardEventArgs { Key = "Home" }));
        r.Cut.WaitForAssertion(() => Assert.Equal("outline-member-0", StrategiesOutlineEditorTests.Focused(r).Last()));
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-member-0").KeyDown(new KeyboardEventArgs { Key = "End" }));
        r.Cut.WaitForAssertion(() => Assert.Equal("outline-member-1", StrategiesOutlineEditorTests.Focused(r).Last()));
    }

    [Fact]
    public void S6_The_selected_row_has_a_visible_style_in_the_editor_lists()
    {
        var r = Open();
        var sel = r.Cut.Find("#outline-list-Conditions [role=option][aria-selected=true]");
        Assert.Contains("border-left:4px solid currentColor", sel.GetAttribute("style"));
        var other = r.Cut.Find("#outline-list-Conditions [role=option][aria-selected=false]");
        Assert.DoesNotContain("currentColor", other.GetAttribute("style"));
    }

    [Fact]
    public void S11_The_form_labels_use_plain_words()
    {
        var r = Open();
        Key(r, "#outline-list-Properties", "Enter");
        string html = r.Cut.Find("#outline-form").InnerHtml;
        Assert.DoesNotContain("Entries open at once on a side", html);
        Assert.DoesNotContain("Fill rules", html);
    }

    // ----- S7, S8, S9: what the editor says ------------------------------------------------------------

    [Fact]
    public void S7_A_choice_that_adds_a_field_names_the_new_field()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "Enter");
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-f-kind").Change("AtLeastPoints"));
        Assert.Contains("Now 1 more field: Points needed.", r.Spoken);
    }

    [Fact]
    public void S8_The_check_summary_follows_the_design_wording()
    {
        var r = Open();
        Key(r, "#outline-list-Exits", "Delete");                              // an entry with no stop is a problem
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-delete-confirm").Click());
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-check").Click());
        var said = r.Spoken.First(x => x.Contains("problem") && !x.StartsWith("Checked. No"));
        Assert.Matches(@"^(Checked\. No problems\.|1 problem\. It is .+\. Press F8 to go to it\.|\d+ problems\. The first is .+\. Press F8 to go to it\.)$", said);
    }

    [Fact]
    public void S9_Undo_says_what_changed_and_the_delete_button_names_the_line()
    {
        var r = Open();
        Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#outline-undo").Click());
        Assert.Contains("Undone. Move reverted.", r.Spoken);
        Key(r, "#outline-list-Conditions", "Delete");
        Assert.Equal("Delete this line", r.Cut.Find("#outline-delete-confirm").TextContent.Trim());
    }

    // ----- S1: the same result twice is said twice -------------------------------------------------

    [Fact]
    public void S1_The_same_import_error_is_spoken_every_time_it_happens()
    {
        var r = Open();
        r.Cut.WaitForAssertion(() => r.Cut.Find("#strategy-import-paste").Change("this is not a strategy file"));
        r.Cut.WaitForAssertion(() => r.Cut.FindAll("button").First(b => b.TextContent.Trim() == "Import").Click());
        string first = r.Cut.Find("#strategies-import-status").TextContent.Trim();
        r.Cut.WaitForAssertion(() => Assert.Contains(first, r.Spoken));
        int once = r.Spoken.Count(x => x == first);
        r.Cut.FindAll("button").First(b => b.TextContent.Trim() == "Import").Click();
        r.Cut.WaitForAssertion(() => Assert.Equal(once + 1, r.Spoken.Count(x => x == first)));
    }

    // ----- S2: lab progress is shown, not read out ----------------------------------------------------

    [Fact]
    public void S2_Lab_progress_lines_are_not_spoken_only_the_first_and_the_last()
    {
        var bars = Enumerable.Range(0, 50).Select(i => new Ohlcv(new DateTime(2024, 1, 1).AddDays(i), 100, 101, 99, 100, 1000)).ToList();
        var (ctx, coord, lib, store, bus) = StrategiesModalTests.BuildContext(new[] { StrategiesModalTests.PickSeed() },
            WorkspaceState.Initial with { Data = new TimeSeriesBuffer<Ohlcv>(bars) });
        var runner = ctx.Services.GetRequiredService<AccessibleTrader.Core.Services.Strategies.ILabRunner>();
        runner.CompareAsync(default!, default!, default!, default!, default, default).ReturnsForAnyArgs(ci =>
        {
            var progress = ci.ArgAt<IProgress<string>>(4);
            foreach (var line in new[] { "Testing 1 of 3", "Testing 2 of 3", "Testing 3 of 3" }) { Task.Delay(40).Wait(); progress.Report(line); }
            return Task.Delay(150).ContinueWith<IReadOnlyList<AccessibleTrader.Core.Services.Strategies.LabComparisonRow>>(
                _ => Array.Empty<AccessibleTrader.Core.Services.Strategies.LabComparisonRow>());
        });
        var cut = StrategiesModalTests.OpenModal(ctx, bus);
        StrategiesModalTests.Spoken(bus, out var said);
        cut.Find("#strategies-tab-lab").Click();
        cut.FindAll("button").First(b => b.TextContent.Contains("Compare all")).Click();
        cut.WaitForAssertion(() => Assert.Contains("Nothing could be evaluated.", said));
        Assert.Contains("Starting...", said);
        Assert.DoesNotContain(said, x => x.StartsWith("Testing "));
    }

    // ----- S5, S6, S11: order and look of the Builder tab ---------------------------------------------

    [Fact]
    public void S5_The_actions_questions_and_New_strategy_come_before_the_editor_in_tab_order()
    {
        var r = Open();
        string html = r.Cut.Find("#strategies-panel-builder").InnerHtml;
        int list = html.IndexOf("id=\"strategies-saved-list\"", StringComparison.Ordinal);
        int actions = html.IndexOf("id=\"strategies-saved-actions\"", StringComparison.Ordinal);
        int nu = html.IndexOf("id=\"strategies-new\"", StringComparison.Ordinal);
        int editor = html.IndexOf("id=\"outline-root\"", StringComparison.Ordinal);
        Assert.True(list > 0 && list < actions && actions < nu && nu < editor,
            $"order was list {list}, actions {actions}, new {nu}, editor {editor}");
    }

    [Fact]
    public void S5_An_open_question_sits_with_the_actions_above_the_editor()
    {
        var r = Open();
        StrategiesOutlineEditorTests.On(r, () => r.Cut.Find("#strategies-delete").Click());
        string html = r.Cut.Find("#strategies-panel-builder").InnerHtml;
        Assert.True(html.IndexOf("id=\"strategies-delete-question\"", StringComparison.Ordinal) < html.IndexOf("id=\"outline-root\"", StringComparison.Ordinal));
    }

    [Fact]
    public void S6_The_selected_saved_strategy_has_a_visible_style()
    {
        var r = Open();
        Assert.Contains("border-left:4px solid currentColor", r.Cut.Find("#strategies-saved-list [aria-selected=true]").GetAttribute("style"));
    }

    [Fact]
    public void S11_The_Results_heading_is_always_there_and_says_when_there_is_nothing_yet()
    {
        var r = Open();
        Assert.Equal("Results", r.Cut.Find("#strategies-results-heading").TextContent.Trim());
        Assert.Contains("No results yet", r.Cut.Find("#strategies-results-empty").TextContent);
    }
}
