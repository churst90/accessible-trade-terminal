using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.PineScript.Host;
using Bunit;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Script drawings (Alt+Y, Ctrl+Alt+T) in bUnit: one tab per kind the script drew, captioned tables, Enter on a name
/// going to its bar and closing, an off-bars drawing said and the dialog kept open, a Pine table read as a real
/// table with no buttons, and the empty state.
/// </summary>
public class ScriptDrawingsModalTests
{
    private const string Script = """
        indicator("Marks", overlay = true)
        var t = table.new(position.top_right, 2, 2)
        table.cell(t, 0, 0, "Trend")
        table.cell(t, 1, 0, "Up")
        table.cell(t, 0, 1, "Both")
        table.merge_cells(t, 0, 1, 1, 1)
        if bar_index == 1 or bar_index == 3
            label.new(bar_index, high, "L" + str.tostring(bar_index))
        if bar_index == 0
            line.new(30, 100, 31, 101)
            line.new(0, 100, 2, 102, extend = extend.right)
        plot(close, "Close line")
        """;

    private static (ChartSeries Series, List<Ohlcv> Bars) Seed(BlazorTestHarness h, string body = Script)
    {
        var (provider, meta) = PineSpeechTestKit.Load(body);
        var bars = PineSpeechTestKit.Bars(6);
        var series = PineSpeechTestKit.Series(provider, meta, bars, id: "marks");
        if (provider.TryGetDrawings(meta.Code, new Dictionary<string, object>(), out var closed, out var current))
            ScriptDrawingStamp.Set(series.Data, closed, current);
        var state = PineSpeechTestKit.State(bars, series) with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
        };
        h.WorkspaceStore.State.Returns(_ => state);
        return (series, bars);
    }

    private static IRenderedComponent<ScriptDrawingsModal> Open(BlazorTestHarness h, bool tables = false) =>
        h.OpenModal<ScriptDrawingsModal>(bus => bus.Publish(new OpenScriptDrawingsEvent(tables)));

    [Fact]
    public void There_is_one_tab_for_each_kind_the_script_drew_with_its_count_and_labels_open_first()
    {
        using var h = new BlazorTestHarness();
        Seed(h);
        var cut = Open(h);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role='dialog']")));
        Assert.Equal("Script drawings, Marks", cut.Find("#script-drawings-title").TextContent);
        var tabs = cut.FindAll("[role='tab']");
        Assert.Equal(new[] { "Labels, 2", "Lines, 2", "Tables, 1" }, tabs.Select(t => t.TextContent));
        Assert.Equal("true", tabs[0].GetAttribute("aria-selected"));
        Assert.Equal(new[] { "0", "-1", "-1" }, tabs.Select(t => t.GetAttribute("tabindex")));
        Assert.Equal("Labels, 2, newest first", cut.Find("caption").TextContent);
        Assert.Equal(new[] { "Label 2", "Label 1" }, cut.FindAll("tbody th[scope='row'] button").Select(b => b.TextContent));
    }

    [Fact]
    public void Enter_on_a_name_goes_to_its_bar_with_the_script_focused_and_closes()
    {
        using var h = new BlazorTestHarness();
        Seed(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        var cut = Open(h);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role='dialog']")));

        cut.FindAll("tbody th[scope='row'] button").Single(b => b.TextContent == "Label 1").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog']")));
        h.WorkspaceStore.Received().Dispatch(Arg.Is<SelectSeriesAction>(a => a.SeriesId == "marks"));
        h.WorkspaceStore.Received().Dispatch(Arg.Is<NavigateAction>(a => a.NewIndex == 1));
        h.WorkspaceStore.Received().Dispatch(Arg.Is<SetInteractionContextAction>(a => a.Context == InteractionContext.Component));
        Assert.Contains(feedback, f => f.IsJump && f.Type == FeedbackType.Navigation);
    }

    [Fact]
    public void A_drawing_off_the_loaded_bars_is_said_and_the_dialog_stays_open()
    {
        using var h = new BlazorTestHarness();
        Seed(h);
        var cut = Open(h);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role='dialog']")));
        cut.Find("#script-drawings-tab-lines").Click();
        Assert.Equal("Lines, 2, left to right", cut.Find("caption").TextContent);
        // Left to right: the line from bar 0 first, the one drawn at bars 30 to 31 (past the six loaded) second.
        var names = cut.FindAll("tbody th[scope='row'] button");
        Assert.Equal(new[] { "Line 2", "Line 1" }, names.Select(b => b.TextContent));

        names[1].Click();

        h.SpeechRouter.Received().Speak("Line 1 is not on the loaded bars.", true, SpeechChannel.Interface);
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));
        h.WorkspaceStore.DidNotReceive().Dispatch(Arg.Any<NavigateAction>());
    }

    [Fact]
    public void Ctrl_alt_t_opens_on_tables_and_a_pine_table_is_a_real_table_with_no_buttons()
    {
        using var h = new BlazorTestHarness();
        Seed(h);
        var cut = Open(h, tables: true);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role='dialog']")));
        Assert.Equal("true", cut.Find("#script-drawings-tab-tables").GetAttribute("aria-selected"));
        Assert.Equal("Table 1, top right, 2 columns, 2 rows", cut.Find("caption").TextContent);
        var rows = cut.FindAll("table.script-drawings-pine tr");
        Assert.Equal(new[] { "Trend", "Up" }, rows[0].QuerySelectorAll("td").Select(c => c.TextContent));
        var merged = rows[1].QuerySelectorAll("td").Single();
        Assert.Equal(("Both", "2"), (merged.TextContent, merged.GetAttribute("colspan")));
        Assert.Empty(cut.FindAll("#script-drawings-panel button"));
    }

    [Fact]
    public void When_a_bar_close_takes_the_focused_rows_away_focus_goes_to_the_tab_or_the_heading_not_the_page()
    {
        using var h = new BlazorTestHarness();
        var (series, bars) = Seed(h);
        var stream = new System.Reactive.Subjects.Subject<WorkspaceState>();
        h.WorkspaceStore.StateStream.Returns(stream);
        h.Ctx.JSInterop.SetupVoid("accessibleTrader.focusIfLost", _ => true).SetVoidResult();
        var cut = Open(h);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role='dialog']")));

        // A bar closes with the labels still there: focus, if lost, goes to the Labels tab.
        stream.OnNext(h.WorkspaceStore.State);
        cut.WaitForAssertion(() => Assert.Contains(h.Ctx.JSInterop.Invocations,
            i => i.Identifier == "accessibleTrader.focusIfLost" && (string)i.Arguments[0]! == "script-drawings-tab-labels"));

        // The script deleted everything: no tab is left, so the heading.
        ScriptDrawingStamp.Set(series.Data, ScriptDrawings.Empty, ScriptDrawings.Empty);
        stream.OnNext(h.WorkspaceStore.State);
        cut.WaitForAssertion(() => Assert.Contains(h.Ctx.JSInterop.Invocations,
            i => i.Identifier == "accessibleTrader.focusIfLost" && (string)i.Arguments[0]! == "script-drawings-title"));
        Assert.Contains("No Pine script on this chart has drawn anything yet.", cut.Find("[role='dialog'] p").TextContent);
    }

    [Fact]
    public void No_cell_in_the_lists_is_left_blank()
    {
        using var h = new BlazorTestHarness();
        Seed(h);
        var cut = Open(h);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role='dialog']")));
        foreach (var tab in new[] { "labels", "lines" })
        {
            cut.Find($"#script-drawings-tab-{tab}").Click();
            Assert.All(cut.FindAll("table.script-drawings-table tbody td"), td => Assert.False(string.IsNullOrWhiteSpace(td.TextContent)));
        }
        // Line 1 lies past the loaded bars, so it has no price at the last close: "not reached" twice, not blanks.
        var line1 = cut.FindAll("tbody tr").Single(r => r.QuerySelector("th")!.TextContent == "Line 1");
        Assert.Equal(new[] { "not reached", "not reached" }, line1.QuerySelectorAll("td").Take(2).Select(c => c.TextContent));
        Assert.Equal("Lines table", cut.Find("[role='region']").GetAttribute("aria-label"));
    }

    [Fact]
    public void A_chart_whose_scripts_drew_nothing_says_so()
    {
        using var h = new BlazorTestHarness();
        Seed(h, """
            indicator("Plain")
            plot(close)
            """);
        var cut = Open(h);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role='dialog']")));
        Assert.Equal("Script drawings", cut.Find("#script-drawings-title").TextContent);
        Assert.Contains("No Pine script on this chart has drawn anything yet.", cut.Find("[role='dialog'] p").TextContent);
        Assert.Empty(cut.FindAll("[role='tab']"));
    }
    [Fact]
    public void The_object_tree_row_says_what_the_script_drew()
    {
        using var h = new BlazorTestHarness();
        Seed(h);
        var cut = h.OpenModal<ObjectTreeModal>(bus => bus.Publish(new OpenObjectTreeEvent()));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".series-name")));
        Assert.Equal("Marks (drew 2 lines, 2 labels, 1 table)", cut.Find(".series-name").TextContent);
        // The note straight after the name, before the component count, so it is heard early.
        Assert.Contains(cut.FindAll("[aria-label]"),
            e => e.GetAttribute("aria-label")!.StartsWith("Marks, drew 2 lines, 2 labels, 1 table, ")
                 && e.GetAttribute("aria-label")!.Contains(" components, visible"));
    }
}
