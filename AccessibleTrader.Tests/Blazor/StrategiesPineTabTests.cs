using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Strategies;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// The Strategies window's Pine Script tab (2026-12-26): a list of saved Pine strategies, New, Save,
/// Delete, and a backtest of the source in the box over the chart's bars. Nothing here was heard;
/// focus is the id given to focusElement.
/// </summary>
public class StrategiesPineTabTests
{
    private const string Breakout = "//@version=6\nstrategy(\"Breakout\", default_qty_type = strategy.fixed, default_qty_value = 1)\nif bar_index % 4 == 0\n    strategy.entry(\"L\", strategy.long)\nif bar_index % 4 == 2\n    strategy.close(\"L\")\n";

    private sealed record Rig(TestContext Ctx, IRenderedComponent<AccessibleTrader.BlazorClient.Components.StrategiesModal> Cut,
        List<string> Said, PineStrategyLibrary Library);

    private static Rig Open(bool withBars = true, params string[] saved)
    {
        var bars = Enumerable.Range(0, 50).Select(i => new Ohlcv(new DateTime(2024, 1, 1).AddDays(i), 100 + i, 101.5 + i, 99 + i, 100.25 + i, 1000)).ToList();
        var state = withBars ? WorkspaceState.Initial with { Data = new TimeSeriesBuffer<Ohlcv>(bars) } : WorkspaceState.Initial;
        var (ctx, _, _, _, bus) = StrategiesModalTests.BuildContext(new[] { StrategiesModalTests.PickSeed() }, state);
        var library = ctx.Services.GetRequiredService<PineStrategyLibrary>();
        foreach (var s in saved) Assert.True(library.Save(null, s).Ok);
        StrategiesModalTests.Spoken(bus, out var said);
        var cut = StrategiesModalTests.OpenModal(ctx, bus);
        cut.Find("#strategies-tab-pine").Click();
        return new Rig(ctx, cut, said, library);
    }

    private static IReadOnlyList<string> Focused(Rig r) =>
        r.Ctx.JSInterop.Invocations.Where(i => i.Identifier == "accessibleTrader.focusElement").Select(i => (string)i.Arguments[0]!).ToList();

    private static string[] Options(Rig r) => r.Cut.FindAll("#strategies-pine-list [role=option]").Select(o => o.TextContent.Trim()).ToArray();

    [Fact]
    public void With_nothing_saved_the_tab_says_so_and_Delete_says_why_it_cannot()
    {
        var r = Open();
        Assert.Equal("No saved Pine strategies yet. Paste one below and press Save.", r.Cut.Find("#strategies-pine-empty").TextContent.Trim());
        r.Cut.Find("#strategies-pine-delete").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Select a saved strategy first.", r.Said));
        Assert.Empty(r.Cut.FindAll("#strategies-pine-delete-question"));
    }

    [Fact]
    public void Save_adds_it_to_the_list_by_its_title_and_says_so_where_focus_is()
    {
        var r = Open();
        r.Cut.Find("#strategies-pine-source").Input(Breakout);
        r.Cut.Find("#strategies-pine-save").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Saved Breakout.", r.Said));
        Assert.Equal(new[] { "Breakout" }, Options(r));
        Assert.Equal("true", r.Cut.Find("#strategies-pine-list [role=option]").GetAttribute("aria-selected"));
        Assert.DoesNotContain(Focused(r), id => id.StartsWith("strategies-pine-option-"));
    }

    [Fact]
    public void Saving_again_after_editing_the_title_updates_the_same_row()
    {
        var r = Open(true, Breakout);
        r.Cut.Find("#strategies-pine-list [role=option]").Click();
        r.Cut.Find("#strategies-pine-source").Input(Breakout.Replace("\"Breakout\"", "\"Breakout fast\""));
        r.Cut.Find("#strategies-pine-save").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Updated Breakout fast.", r.Said));
        Assert.Equal(new[] { "Breakout fast" }, Options(r));
        Assert.Single(r.Library.Strategies);
    }

    [Fact]
    public void Saving_the_same_thing_twice_says_it_twice()
    {
        var r = Open(true, Breakout);
        r.Cut.Find("#strategies-pine-list [role=option]").Click();
        r.Cut.Find("#strategies-pine-save").Click();
        r.Cut.WaitForAssertion(() => Assert.Equal(1, r.Said.Count(x => x == "Updated Breakout.")));
        r.Cut.Find("#strategies-pine-save").Click();
        r.Cut.WaitForAssertion(() => Assert.Equal(2, r.Said.Count(x => x == "Updated Breakout.")));
    }

    [Fact]
    public void Two_saved_strategies_with_one_title_are_numbered_in_the_list()
    {
        var r = Open(true, Breakout, Breakout);
        Assert.Equal(new[] { "Breakout", "Breakout (2)" }, Options(r));
    }

    [Fact]
    public void Choosing_a_row_loads_its_source_and_arrows_move_through_the_list()
    {
        var other = Breakout.Replace("\"Breakout\"", "\"Other\"");
        var r = Open(true, Breakout, other);
        r.Cut.Find("#strategies-pine-list").KeyDown(new KeyboardEventArgs { Key = "End" });
        r.Cut.WaitForAssertion(() => Assert.Equal(other, r.Cut.Find("#strategies-pine-source").GetAttribute("value")));
        var options = r.Cut.FindAll("#strategies-pine-list [role=option]");
        Assert.Equal("0", options[1].GetAttribute("tabindex"));
        Assert.Equal("-1", options[0].GetAttribute("tabindex"));
        Assert.Equal(options[1].Id, Focused(r).Last());
    }

    [Fact]
    public void Leaving_unsaved_edits_asks_first_and_Discard_moves_on()
    {
        var other = Breakout.Replace("\"Breakout\"", "\"Other\"");
        var r = Open(true, Breakout, other);
        r.Cut.FindAll("#strategies-pine-list [role=option]")[0].Click();
        r.Cut.Find("#strategies-pine-source").Input(Breakout + "// edited\n");
        r.Cut.FindAll("#strategies-pine-list [role=option]")[1].Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Breakout has unsaved changes. Save it before opening another strategy?", r.Said));
        Assert.Equal("strategies-pine-unsaved-save", Focused(r).Last());
        // The backtest waits for the answer.
        Assert.Equal("true", r.Cut.Find("#strategies-pine-run-backtest").GetAttribute("aria-disabled"));

        r.Cut.Find("#strategies-pine-unsaved-discard").Click();
        r.Cut.WaitForAssertion(() => Assert.Equal(other, r.Cut.Find("#strategies-pine-source").GetAttribute("value")));
        Assert.Equal(Breakout, r.Library.Strategies[0].Source);
        Assert.Empty(r.Cut.FindAll("#strategies-pine-unsaved-question"));
    }

    // Closing threw unsaved Pine text away without asking (shown on the first build of this tab).
    [Fact]
    public void Closing_with_unsaved_Pine_text_asks_first_and_Discard_closes()
    {
        var r = Open(true, Breakout);
        r.Cut.Find("#strategies-pine-list [role=option]").Click();
        r.Cut.Find("#strategies-pine-source").Input(Breakout + "// edited\n");
        r.Cut.Find("#strategies-close").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Breakout has unsaved changes. Save it before closing?", r.Said));
        Assert.NotEmpty(r.Cut.FindAll("#strategies-pine-unsaved-question"));
        r.Cut.Find("#strategies-pine-unsaved-discard").Click();
        r.Cut.WaitForAssertion(() => Assert.Empty(r.Cut.FindAll("#strategies-close")));
    }

    [Fact]
    public void Closing_from_another_tab_goes_to_the_Pine_tab_to_ask()
    {
        var r = Open();
        r.Cut.Find("#strategies-pine-source").Input(Breakout);
        r.Cut.Find("#strategies-tab-builder").Click();
        r.Cut.Find("#strategies-close").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains(
            "Closing: the Pine Script tab has unsaved changes. The Pine Script source has not been saved. Save it before closing?", r.Said));
        Assert.Equal("true", r.Cut.Find("#strategies-tab-pine").GetAttribute("aria-selected"));
        Assert.Equal("strategies-pine-unsaved-save", Focused(r).Last());
        r.Cut.Find("#strategies-pine-unsaved-cancel").Click();
        Assert.NotEmpty(r.Cut.FindAll("#strategies-close"));
        Assert.Equal(Breakout, r.Cut.Find("#strategies-pine-source").GetAttribute("value"));
    }

    // Review 2026-12-26: with nothing chosen yet, Down skipped the first strategy and Enter did nothing.
    [Fact]
    public void With_nothing_chosen_Down_and_Enter_choose_the_first_strategy()
    {
        var other = Breakout.Replace("\"Breakout\"", "\"Other\"");
        var r = Open(true, Breakout, other);
        r.Cut.Find("#strategies-pine-list").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        r.Cut.WaitForAssertion(() => Assert.Equal(Breakout, r.Cut.Find("#strategies-pine-source").GetAttribute("value")));
        var r2 = Open(true, Breakout, other);
        r2.Cut.Find("#strategies-pine-list").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        r2.Cut.WaitForAssertion(() => Assert.Equal(Breakout, r2.Cut.Find("#strategies-pine-source").GetAttribute("value")));
    }

    // Review 2026-12-26: Save and continue on a close question closed in silence.
    [Fact]
    public void Save_and_continue_says_it_saved_before_the_window_closes()
    {
        var r = Open();
        r.Cut.Find("#strategies-pine-source").Input(Breakout);
        r.Cut.Find("#strategies-close").Click();
        r.Cut.WaitForAssertion(() => Assert.NotEmpty(r.Cut.FindAll("#strategies-pine-unsaved-question")));
        Assert.Equal("strategies-pine-unsaved-text", r.Cut.Find("#strategies-pine-unsaved-save").GetAttribute("aria-describedby"));
        r.Cut.Find("#strategies-pine-unsaved-save").Click();
        r.Cut.WaitForAssertion(() => Assert.Empty(r.Cut.FindAll("#strategies-close")));
        Assert.Single(r.Said, x => x == "Saved Breakout.");
    }

    [Fact]
    public void The_close_question_keeps_its_lead_on_screen()
    {
        var r = Open();
        r.Cut.Find("#strategies-pine-source").Input(Breakout);
        r.Cut.Find("#strategies-tab-builder").Click();
        r.Cut.Find("#strategies-close").Click();
        r.Cut.WaitForAssertion(() => Assert.StartsWith("Closing: the Pine Script tab has unsaved changes.",
            r.Cut.Find("#strategies-pine-unsaved-text").TextContent.Trim()));
    }

    [Fact]
    public void Cancel_on_the_unsaved_question_keeps_the_edits_and_returns_to_the_box()
    {
        var r = Open(true, Breakout);
        r.Cut.Find("#strategies-pine-source").Input("//@version=6\nstrategy(\"Draft\")\n");
        r.Cut.Find("#strategies-pine-new").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("The Pine Script source has not been saved. Save it before starting a new one?", r.Said));
        r.Cut.Find("#strategies-pine-unsaved-cancel").Click();
        r.Cut.WaitForAssertion(() => Assert.Equal("strategies-pine-source", Focused(r).Last()));
        Assert.Contains("Draft", r.Cut.Find("#strategies-pine-source").GetAttribute("value"));
    }

    [Fact]
    public void Delete_asks_with_its_own_buttons_and_removes_the_row()
    {
        var r = Open(true, Breakout);
        r.Cut.Find("#strategies-pine-list [role=option]").Click();
        r.Cut.Find("#strategies-pine-delete").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Delete Breakout for good? This cannot be undone.", r.Said));
        Assert.Equal("strategies-pine-delete-cancel", Focused(r).Last());
        Assert.Equal("Delete Breakout", r.Cut.Find("#strategies-pine-delete-confirm").TextContent.Trim());
        r.Cut.Find("#strategies-pine-delete-confirm").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Deleted Breakout. There are no saved Pine strategies.", r.Said));
        Assert.Empty(r.Library.Strategies);
        Assert.Equal("strategies-pine-new", Focused(r).Last());
    }

    [Fact]
    public void A_very_long_title_is_cut_short_when_said()
    {
        string title = new string('x', 100);
        var r = Open(true, Breakout.Replace("\"Breakout\"", $"\"{title}\""));
        r.Cut.Find("#strategies-pine-list [role=option]").Click();
        r.Cut.Find("#strategies-pine-delete").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains($"Delete {new string('x', 60)}... for good? This cannot be undone.", r.Said));
    }

    [Fact]
    public void Run_backtest_shows_and_says_the_result_and_keeps_focus_on_the_button()
    {
        var r = Open();
        r.Cut.Find("#strategies-pine-source").Input(Breakout);
        int focusesBefore = Focused(r).Count;
        r.Cut.Find("#strategies-pine-run-backtest").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains(r.Said, s => s.StartsWith("Backtest complete. ")));
        string said = r.Said.Last(s => s.StartsWith("Backtest complete. "));
        Assert.EndsWith("including open trades.", said);
        Assert.Equal(said, r.Cut.Find("#strategies-pine-bt-status").TextContent.Trim());
        Assert.Contains("Max drawdown, including open trades:", r.Cut.Markup);
        Assert.Contains("0.01, estimated from the chart's prices", r.Cut.Markup);
        Assert.Contains("Fill rules used:</strong> TradingView's", r.Cut.Markup);
        Assert.Equal("Run backtest", r.Cut.Find("#strategies-pine-run-backtest").TextContent.Trim());
        Assert.Equal(focusesBefore, Focused(r).Count);

        // The same result again is said again.
        r.Cut.Find("#strategies-pine-run-backtest").Click();
        r.Cut.WaitForAssertion(() => Assert.Equal(2, r.Said.Count(s => s == said)));
    }

    [Fact]
    public void Run_backtest_with_this_terminals_rules_says_so_in_the_results()
    {
        var r = Open();
        r.Cut.Find("#strategies-pine-source").Input(Breakout);
        r.Cut.Find("#strategies-pine-rules-terminal").Change(true);
        r.Cut.Find("#strategies-pine-run-backtest").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Fill rules used:</strong> This terminal's", r.Cut.Markup));
    }

    [Fact]
    public void A_backtest_that_cannot_run_lists_the_problems_and_says_so()
    {
        var r = Open();
        r.Cut.Find("#strategies-pine-source").Input("//@version=6\nstrategy(\"S\")\nplot(nosuchthing)\n");
        r.Cut.Find("#strategies-pine-run-backtest").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains(r.Said, s => s.StartsWith("The strategy cannot run:")));
        Assert.NotEmpty(r.Cut.FindAll("#strategies-pine-problems li"));
    }

    [Fact]
    public void With_no_chart_Run_backtest_says_what_is_missing()
    {
        var r = Open(withBars: false);
        r.Cut.Find("#strategies-pine-source").Input(Breakout);
        Assert.Equal("true", r.Cut.Find("#strategies-pine-run-backtest").GetAttribute("aria-disabled"));
        r.Cut.Find("#strategies-pine-run-backtest").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Open a chart first.", r.Said));
    }

    [Fact]
    public void The_fill_rules_are_a_labelled_group_with_its_hint()
    {
        var r = Open();
        var set = r.Cut.Find("fieldset[aria-describedby=strategies-pine-rules-hint]");
        Assert.Equal("Fill rules", set.QuerySelector("legend")!.TextContent.Trim());
        Assert.True(r.Cut.Find("#strategies-pine-rules-tv").HasAttribute("checked"));
    }

    [Fact]
    public void Check_no_longer_says_running_is_not_built()
    {
        var r = Open();
        r.Cut.Find("#strategies-pine-source").Input(Breakout);
        r.Cut.Find("#strategies-pine-check").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("No problems. This Pine strategy can run.", r.Said));
    }

    [Fact]
    public void The_Builders_capital_field_says_what_it_is_for_and_the_drawdown_label_says_open_trades_count()
    {
        var bars = Enumerable.Range(0, 50).Select(i => new Ohlcv(new DateTime(2024, 1, 1).AddDays(i), 100, 101, 99, 100, 1000)).ToList();
        var state = WorkspaceState.Initial with { Data = new TimeSeriesBuffer<Ohlcv>(bars) };
        var (ctx, coord, _, _, bus) = StrategiesModalTests.BuildContext(new[] { StrategiesModalTests.PickSeed() }, state);
        ((StrategiesModalTests.StubCoordinator)coord).BacktestResult = new BacktestResult(
            new StrategyMetrics(2, 1, 0.5, 0.061, 10, 0), Array.Empty<BacktestTrade>(), Array.Empty<(DateTime, double)>(), "");
        var cut = StrategiesModalTests.OpenModal(ctx, bus);
        Assert.Equal("bt-size-note", cut.Find("#bt-capital").GetAttribute("aria-describedby"));
        Assert.StartsWith("Trade size comes from the strategy itself.", cut.Find("#bt-size-note").TextContent.Trim());

        cut.Find("[role=option]").Click();
        cut.Find("#strategies-run-backtest").Click();
        cut.WaitForAssertion(() => Assert.Contains("Max Drawdown, including open trades:</strong> 6.10%", cut.Markup.Replace(" %", "%")));
    }
}
