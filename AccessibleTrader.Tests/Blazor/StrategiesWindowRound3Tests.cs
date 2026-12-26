using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Strategies;
using Bunit;
using AccessibleTrader.Sdk.Strategies;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Round 3 of the accessibility review of the Strategies window (2026-12-25). Each test showed its
/// defect on the code as it was. Nothing here was heard; focus is the id given to focusElement.
/// </summary>
public class StrategiesWindowRound3Tests
{
    // Find and click in one dispatcher turn (StrategiesOutlineEditorTests.On): the export-box test failed
    // twice in wide runs, likely on a re-render between the two (unproven; the message was not kept).
    private static void On(StrategiesOutlineEditorTests.Rig r, Action trigger) => StrategiesOutlineEditorTests.On(r, trigger);

    private static string[] Texts(StrategiesOutlineEditorTests.Rig r, string id) => StrategiesOutlineEditorTests.Texts(r, id);

    /// <summary>Add a condition, add one member to it and apply the member, so the condition form is open again.</summary>
    private static void NewConditionWithAppliedMember(StrategiesOutlineEditorTests.Rig r)
    {
        On(r, () => r.Cut.Find("#outline-conditions-add").Click());
        On(r, () => r.Cut.Find("#outline-member-add-condition").Click());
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
        On(r, () => r.Cut.Find("#outline-form-cancel").Click());
        Assert.Equal(before, Texts(r, "outline-list-Conditions").Length);
        Assert.Contains("Cancelled. Nothing was added.", r.Spoken);
        Assert.DoesNotContain("Cancelled. No change.", r.Spoken);
    }

    [Fact]
    public void Cancelling_a_new_condition_after_a_member_round_trip_leaves_nothing_to_undo_that_belongs_to_it()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        NewConditionWithAppliedMember(r);
        On(r, () => r.Cut.Find("#outline-form-cancel").Click());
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
        On(r, () => r.Cut.Find("#outline-form-apply").Click());
        Assert.Equal(before + 1, Texts(r, "outline-list-Conditions").Length);
        StrategiesOutlineEditorTests.Key(r, "#outline-root", "z", ctrl: true);
        Assert.Equal(before, Texts(r, "outline-list-Conditions").Length);
    }

    [Fact]
    public void One_Ctrl_Z_after_applying_a_plain_new_line_takes_it_back_out()
    {
        var r = StrategiesOutlineEditorTests.Open();
        int before = Texts(r, "outline-list-Limits").Length;
        On(r, () => r.Cut.Find("#outline-limits-add").Click());
        On(r, () => r.Cut.Find("#outline-form-apply").Click());
        Assert.Equal(before + 1, Texts(r, "outline-list-Limits").Length);
        StrategiesOutlineEditorTests.Key(r, "#outline-root", "z", ctrl: true);
        Assert.Equal(before, Texts(r, "outline-list-Limits").Length);
    }

    [Fact]
    public void Cancelling_a_new_member_says_the_member_was_not_added()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        StrategiesOutlineEditorTests.Key(r, "#outline-list-Conditions", "Enter");
        On(r, () => r.Cut.Find("#outline-member-add-signal").Click());
        On(r, () => r.Cut.Find("#outline-form-cancel").Click());
        Assert.Contains("Cancelled. Member not added.", r.Spoken);
    }

    [Fact]
    public void Cancelling_the_edit_of_a_member_says_no_change()
    {
        var r = StrategiesOutlineEditorTests.OpenWithSignals();
        StrategiesOutlineEditorTests.Key(r, "#outline-list-Conditions", "Enter");
        On(r, () => r.Cut.Find("#outline-member-add-signal").Click());
        r.Cut.Find("#outline-form").Submit();                 // member applied, back on the condition form
        r.Spoken.Clear();
        On(r, () => r.Cut.Find("#outline-member-edit").Click());
        On(r, () => r.Cut.Find("#outline-form-cancel").Click());
        Assert.Contains("Cancelled. No change.", r.Spoken);
        Assert.DoesNotContain("Cancelled. Member not added.", r.Spoken);
    }

    // ----- 2: undo puts focus somewhere that exists ---------------------------------------------

    [Fact]
    public void Undoing_the_add_of_the_last_line_puts_focus_on_a_line_that_still_exists()
    {
        var r = StrategiesOutlineEditorTests.Open();
        int n = Texts(r, "outline-list-Limits").Length;               // one limit
        On(r, () => r.Cut.Find("#outline-limits-add").Click());
        On(r, () => r.Cut.Find("#outline-form-apply").Click());
        StrategiesOutlineEditorTests.Key(r, "#outline-root", "z", ctrl: true);
        r.Cut.WaitForAssertion(() => Assert.Equal($"outline-opt-limits-{n - 1}", StrategiesOutlineEditorTests.Focused(r).Last()));
    }

    // ----- 3: the same result twice in a row is spoken twice ---------------------------------------

    private static (Bunit.TestContext Ctx, AngleSharp.Dom.IElement Dummy, IRenderedComponent<AccessibleTrader.BlazorClient.Components.StrategiesModal> Cut, List<string> Said,
        StrategiesModalTests.StubCoordinator Coord) Window(bool withBars = false)
    {
        var bars = Enumerable.Range(0, 50).Select(i => new Ohlcv(new DateTime(2024, 1, 1).AddDays(i), 100, 101, 99, 100, 1000)).ToList();
        var state = withBars ? WorkspaceState.Initial with { Data = new TimeSeriesBuffer<Ohlcv>(bars) }
                             : WorkspaceState.Initial;
        var (ctx, coord, _, _, bus) = StrategiesModalTests.BuildContext(new[] { StrategiesModalTests.PickSeed() }, state);
        StrategiesModalTests.Spoken(bus, out var said);
        var cut = StrategiesModalTests.OpenModal(ctx, bus);
        return (ctx, null!, cut, said, (StrategiesModalTests.StubCoordinator)coord);
    }

    private static void ClickTwiceAndExpectTwoSpeeches(IRenderedComponent<AccessibleTrader.BlazorClient.Components.StrategiesModal> cut, List<string> said, Func<AngleSharp.Dom.IElement> button, string text)
    {
        cut.WaitForAssertion(() => button().Click());
        cut.WaitForAssertion(() => Assert.Equal(1, said.Count(x => x == text)));
        cut.WaitForAssertion(() => button().Click());
        cut.WaitForAssertion(() => Assert.Equal(2, said.Count(x => x == text)));
    }

    [Theory]
    [InlineData("Walk-fwd: first half", "Walk-forward range: first half (2024-01-01 to 2024-01-26).")]
    [InlineData("Walk-fwd: last half", "Walk-forward range: last half (2024-01-26 to 2024-02-19).")]
    [InlineData("Clear range", "Date range cleared. Backtest will use all loaded bars.")]
    public void The_backtest_range_buttons_speak_again_when_pressed_again(string label, string text)
    {
        var (_, _, cut, said, _) = Window(withBars: true);
        ClickTwiceAndExpectTwoSpeeches(cut, said, () => cut.FindAll("button").First(b => b.TextContent.Trim() == label), text);
    }

    [Fact]
    public void Auto_warmup_speaks_again_when_pressed_again()
    {
        var (_, _, cut, said, coord) = Window();
        coord.WarmupMessage = "Warmup set to 60 bars.";
        ClickTwiceAndExpectTwoSpeeches(cut, said, () => cut.FindAll("button").First(b => b.TextContent.Trim() == "Auto"), "Warmup set to 60 bars.");
    }

    [Fact]
    public void Checking_Pine_speaks_again_when_pressed_again()
    {
        var (_, _, cut, said, _) = Window();
        cut.Find("#strategies-tab-pine").Click();
        cut.Find("#strategies-pine-source").Input("not a strategy");
        string expect = null!;
        cut.Find("#strategies-pine-check").Click();
        expect = cut.WaitForElement("#strategies-pine-status").TextContent.Trim();
        cut.WaitForAssertion(() => Assert.Equal(1, said.Count(x => x == expect)));
        cut.Find("#strategies-pine-check").Click();
        cut.WaitForAssertion(() => Assert.Equal(2, said.Count(x => x == expect)));
    }

    [Fact]
    public void A_pine_strategy_that_imports_a_saved_library_checks_without_problems()
    {
        var (ctx, _, cut, _, _) = Window();
        const string strategy = "//@version=6\nstrategy(\"S\")\nimport cody/MathLib/1 as M\nif close > M.triple(open)\n    strategy.entry(\"L\", strategy.long)\n";
        cut.Find("#strategies-tab-pine").Click();
        cut.Find("#strategies-pine-source").Input(strategy);
        cut.Find("#strategies-pine-check").Click();
        cut.WaitForAssertion(() => Assert.Contains("The library cody/MathLib version 1 is not in your library list.", cut.Markup));

        var libraries = ctx.Services.GetRequiredService<AccessibleTrader.Core.PineScript.Host.PineScriptLibrary>();
        Assert.True(libraries.AddLibrary("cody/MathLib/1", "//@version=6\nlibrary(\"MathLib\")\nexport triple(float x) => x * 3\n").Ok);
        cut.Find("#strategies-pine-check").Click();
        cut.WaitForAssertion(() => Assert.StartsWith("No problems.", cut.Find("#strategies-pine-status").TextContent.Trim()));
    }

    [Fact]
    public void Compiling_a_custom_strategy_speaks_again_when_the_result_repeats()
    {
        var (_, _, cut, said, coord) = Window();
        coord.CompileMessage = "Added Custom One.";
        cut.Find("#strategies-tab-cs").Click();
        cut.WaitForAssertion(() => cut.FindAll("button").First(b => b.TextContent.Contains("Compile")).Click());
        cut.WaitForAssertion(() => Assert.Equal(1, said.Count(x => x == "Added Custom One.")));
        cut.Find("#strategies-tab-cs").Click();
        cut.WaitForAssertion(() => cut.FindAll("button").First(b => b.TextContent.Contains("Compile")).Click());
        cut.WaitForAssertion(() => Assert.Equal(2, said.Count(x => x == "Added Custom One.")));
    }

    [Fact]
    public void Deleting_two_strategies_with_the_same_name_speaks_both_times()
    {
        var r = StrategiesOutlineEditorTests.Open(StrategiesOutlineEditorTests.Fixture("o.a", "Same"), StrategiesOutlineEditorTests.Fixture("o.b", "Same"), StrategiesOutlineEditorTests.Fixture("o.c", "Other"));
        On(r, () => r.Cut.Find("#strategies-delete").Click());
        On(r, () => r.Cut.Find("#strategies-delete-confirm").Click());
        r.Cut.WaitForAssertion(() => Assert.Equal(1, r.Spoken.Count(x => x == "Deleted Same.")));
        On(r, () => r.Cut.FindAll("#strategies-saved-list [role=option]").First(o => o.TextContent.Contains("Same")).Click());
        On(r, () => r.Cut.Find("#strategies-delete").Click());
        On(r, () => r.Cut.Find("#strategies-delete-confirm").Click());
        r.Cut.WaitForAssertion(() => Assert.Equal(2, r.Spoken.Count(x => x == "Deleted Same.")));
    }

    // ----- 4: small items --------------------------------------------------------------------------

    private static ActiveStrategy Running(string instance, string id, string name, bool paused = false)
    {
        var st = NSubstitute.Substitute.For<AccessibleTrader.Sdk.Strategies.ITradingStrategy>();
        st.Id.Returns(id); st.Name.Returns(name);
        st.GetMetrics().Returns(new StrategyMetrics(0, 0, 0, 0, 0, 0));
        return new ActiveStrategy(instance, st, new Dictionary<string, object>(), StrategyExecutionMode.Suggestion, paused, "BTCUSDT", id);
    }

    [Theory]
    [InlineData(false, "Paused Outline one.")]
    [InlineData(true, "Resumed Outline one.")]
    public void Pause_and_Resume_say_what_they_did(bool startsPaused, string text)
    {
        var r = StrategiesOutlineEditorTests.Open();
        ((StrategiesModalTests.StubCoordinator)r.Ctx.Services.GetRequiredService<IStrategyModalCoordinator>()).Active.Add(Running("i1", "o.one", "Outline one", startsPaused));
        r.Cut.Render();
        On(r, () => r.Cut.Find("#strategies-pause-i1").Click());
        r.Cut.WaitForAssertion(() => Assert.Contains(text, r.Spoken));
    }

    [Fact]
    public void The_export_box_label_names_the_file_it_holds()
    {
        var r = StrategiesOutlineEditorTests.Open();
        On(r, () => r.Cut.Find("#strategies-export-selected").Click());
        Assert.Equal("Exported strategy file: strategy-outline-one.json", r.Cut.Find("label[for=strategy-export-text]").TextContent.Trim());
    }

    [Fact]
    public void The_export_box_goes_away_when_another_strategy_is_chosen()
    {
        var r = StrategiesOutlineEditorTests.Open(StrategiesOutlineEditorTests.Fixture("o.a", "A"), StrategiesOutlineEditorTests.Fixture("o.b", "B"));
        On(r, () => r.Cut.Find("#strategies-export-selected").Click());
        Assert.NotEmpty(r.Cut.FindAll("#strategy-export-text"));
        On(r, () => r.Cut.FindAll("#strategies-saved-list [role=option]").First(o => !o.GetAttribute("aria-selected")!.Equals("true")).Click());
        r.Cut.WaitForAssertion(() => Assert.Empty(r.Cut.FindAll("#strategy-export-text")));
    }

    [Fact]
    public void The_export_box_goes_away_when_the_exported_strategy_is_deleted()
    {
        var r = StrategiesOutlineEditorTests.Open(StrategiesOutlineEditorTests.Fixture("o.a", "A"), StrategiesOutlineEditorTests.Fixture("o.b", "B"));
        On(r, () => r.Cut.Find("#strategies-export-selected").Click());
        On(r, () => r.Cut.Find("#strategies-delete").Click());
        On(r, () => r.Cut.Find("#strategies-delete-confirm").Click());
        r.Cut.WaitForAssertion(() => Assert.Empty(r.Cut.FindAll("#strategy-export-text")));
    }

    [Fact]
    public void The_export_box_goes_away_when_the_exported_strategy_is_saved_with_changes()
    {
        var r = StrategiesOutlineEditorTests.Open();
        On(r, () => r.Cut.Find("#strategies-export-selected").Click());
        StrategiesOutlineEditorTests.Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);
        On(r, () => r.Cut.Find("#outline-save").Click());
        r.Cut.WaitForAssertion(() => Assert.Empty(r.Cut.FindAll("#strategy-export-text")));
    }
}
