using AccessibleTrader.Core.Services.Strategies;
using Bunit;
using Microsoft.AspNetCore.Components.Web;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Round 3 of the accessibility review of the Strategies window (2026-12-25). Each test showed its
/// defect on the code as it was. Nothing here was heard; focus is the id given to focusElement.
/// </summary>
public class StrategiesWindowRound3Tests
{
    private static string[] Texts(StrategiesOutlineEditorTests.Rig r, string id) => StrategiesOutlineEditorTests.Texts(r, id);

    /// <summary>Add a condition, add one member to it and apply the member, so the condition form is open again.</summary>
    private static void NewConditionWithAppliedMember(StrategiesOutlineEditorTests.Rig r)
    {
        r.Cut.Find("#outline-conditions-add").Click();
        r.Cut.Find("#outline-member-add-condition").Click();
        r.Cut.Find("#outline-f-type").Change("signal");
        r.Cut.Find("#outline-f-signal").Change("EMA.Fast");
        r.Cut.Find("#outline-f-op").Change("GreaterThan");
        r.Cut.Find("#outline-form").Submit();
        Assert.NotEmpty(r.Cut.FindAll("#outline-members-list"));
    }

    // ----- 1: a NEW condition stays new through a member round trip ------------------------------

    [Fact]
    public void Cancelling_a_new_condition_after_a_member_round_trip_takes_the_whole_condition_out()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        int before = Texts(r, "outline-list-Conditions").Length;
        NewConditionWithAppliedMember(r);
        r.Cut.Find("#outline-form-cancel").Click();
        Assert.Equal(before, Texts(r, "outline-list-Conditions").Length);
        Assert.Contains("Cancelled. Nothing was added.", r.Spoken);
        Assert.DoesNotContain("Cancelled. No change.", r.Spoken);
    }

    [Fact]
    public void Cancelling_a_new_condition_after_a_member_round_trip_leaves_nothing_to_undo_that_belongs_to_it()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        NewConditionWithAppliedMember(r);
        r.Cut.Find("#outline-form-cancel").Click();
        r.Spoken.Clear();
        StrategiesOutlineEditorTests.Key(r, "#outline-root", "z", ctrl: true);
        Assert.Contains("Nothing to undo.", r.Spoken);
    }

    [Fact]
    public void One_Ctrl_Z_after_applying_a_new_condition_with_a_member_takes_the_whole_condition_back_out()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        int before = Texts(r, "outline-list-Conditions").Length;
        NewConditionWithAppliedMember(r);
        r.Cut.Find("#outline-form-apply").Click();
        Assert.Equal(before + 1, Texts(r, "outline-list-Conditions").Length);
        StrategiesOutlineEditorTests.Key(r, "#outline-root", "z", ctrl: true);
        Assert.Equal(before, Texts(r, "outline-list-Conditions").Length);
    }

    [Fact]
    public void One_Ctrl_Z_after_applying_a_plain_new_line_takes_it_back_out()
    {
        var r = StrategiesOutlineEditorTests.Open();
        int before = Texts(r, "outline-list-Limits").Length;
        r.Cut.Find("#outline-limits-add").Click();
        r.Cut.Find("#outline-form-apply").Click();
        Assert.Equal(before + 1, Texts(r, "outline-list-Limits").Length);
        StrategiesOutlineEditorTests.Key(r, "#outline-root", "z", ctrl: true);
        Assert.Equal(before, Texts(r, "outline-list-Limits").Length);
    }

    [Fact]
    public void Cancelling_a_new_member_says_the_member_was_not_added()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        StrategiesOutlineEditorTests.Key(r, "#outline-list-Conditions", "Enter");
        r.Cut.Find("#outline-member-add-signal").Click();
        r.Cut.Find("#outline-form-cancel").Click();
        Assert.Contains("Cancelled. Member not added.", r.Spoken);
    }

    [Fact]
    public void Cancelling_the_edit_of_a_member_says_no_change()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        StrategiesOutlineEditorTests.Key(r, "#outline-list-Conditions", "Enter");
        r.Cut.Find("#outline-member-add-signal").Click();
        r.Cut.Find("#outline-form").Submit();                 // member applied, back on the condition form
        r.Spoken.Clear();
        r.Cut.Find("#outline-member-edit").Click();
        r.Cut.Find("#outline-form-cancel").Click();
        Assert.Contains("Cancelled. No change.", r.Spoken);
        Assert.DoesNotContain("Cancelled. Member not added.", r.Spoken);
    }

    // ----- 2: undo puts focus somewhere that exists ---------------------------------------------

    [Fact]
    public void Undoing_the_add_of_the_last_line_puts_focus_on_a_line_that_still_exists()
    {
        var r = StrategiesOutlineEditorTests.Open();
        int n = Texts(r, "outline-list-Limits").Length;               // one limit
        r.Cut.Find("#outline-limits-add").Click();
        r.Cut.Find("#outline-form-apply").Click();
        StrategiesOutlineEditorTests.Key(r, "#outline-root", "z", ctrl: true);
        r.Cut.WaitForAssertion(() => Assert.Equal($"outline-opt-limits-{n - 1}", StrategiesOutlineEditorTests.Focused(r).Last()));
    }
}
