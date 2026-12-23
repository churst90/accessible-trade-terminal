using System.Collections.Immutable;
using System.Text;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public class PinePanelActionsTests
{
    private const string Good = "//@version=6\nindicator(\"Tiny Test\")\nplot(close, \"Close\")\n";
    private const string WithInputs = "//@version=6\nindicator(\"Inputs Test\")\nlen = input.int(14, \"Length\", confirm=true)\nother = input.int(5, \"Other\")\nplot(ta.sma(close, len + other), \"Avg\")\n";

    private static void SeedChart(BlazorTestHarness h, string? indicatorCode = null, bool notRunning = false)
    {
        var config = new SeriesConfig
        {
            Id = "candles", Name = "Candles", FriendlyName = "Candles",
            IndicatorCode = indicatorCode ?? "",
        };
        var data = new SeriesDataBuffer { SeriesId = "candles", ScriptNotRunning = notRunning };
        var series = new ChartSeries(config, data);
        var state = WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = "candles",
        };
        h.WorkspaceStore.State.Returns(_ => state);
    }

    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>
        Open(BlazorTestHarness h) =>
        h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(
            bus => bus.Publish(new OpenCustomScriptsEvent()));

    private static void InputSource(IRenderedFragment cut, string source) =>
        cut.Find("#pine-source").Input(source);

    private static void CheckAddable(IRenderedFragment cut, string source)
    {
        InputSource(cut, source);
        cut.Find("#pine-check").Click();
    }

    [Fact]
    public void Confirm_dialog_shows_only_confirm_inputs_and_cancel_removes_new_entry()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        CheckAddable(cut, WithInputs);
        cut.Find("#pine-add").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        Assert.Single(h.PineLibrary.Scripts);
        Assert.NotNull(cut.Find("#pine-confirm-0"));
        Assert.Throws<Bunit.ElementNotFoundException>(() => cut.Find("#pine-confirm-1"));
        Assert.Contains("The other 1 inputs use their defaults. Change them later in Properties.",
            cut.Find("#pine-confirm-note").TextContent);

        cut.Find("#pine-confirm-cancel").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        Assert.Empty(h.PineLibrary.Scripts);
        Assert.Equal("Cancelled. Inputs Test was not added.", feedback.Last().Message);
        h.WaitForFocus("pine-add");
    }

    [Fact]
    public void Confirming_add_registers_the_entered_value_and_closes_the_panel()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        CheckAddable(cut, WithInputs);
        cut.Find("#pine-add").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-modal-name='Set Pine inputs']")));

        cut.Find("#pine-confirm-0").Change("20");
        cut.Find("#pine-confirm-add").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        h.SeriesManager.Received().RegisterSeriesFromMetadata(
            Arg.Is<IndicatorMetadata>(m => m.Name == "Inputs Test"),
            Arg.Is<Dictionary<string, object>>(d => Convert.ToDouble(d["in_0"]) == 20d));
        Assert.Single(h.PineLibrary.Scripts);
        Assert.Empty(cut.FindAll("[role='dialog']"));
        Assert.StartsWith("Added Inputs Test", feedback.Last().Message);
    }

    [Fact]
    public void Cancelling_an_existing_entry_does_not_delete_it()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(WithInputs);
        var cut = Open(h);

        CheckAddable(cut, WithInputs);
        cut.Find("#pine-add").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        cut.Find("#pine-confirm-cancel").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        Assert.Single(h.PineLibrary.Scripts);
    }

    [Fact]
    public async Task Adding_the_same_source_twice_reuses_the_existing_entry()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);

        CheckAddable(cut, Good);
        cut.Find("#pine-add").Click();
        cut.WaitForAssertion(() => Assert.Single(h.PineLibrary.Scripts));

        await cut.InvokeAsync(() => h.EventBus.Publish(new OpenCustomScriptsEvent()));
        CheckAddable(cut, Good);
        cut.Find("#pine-add").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog']")));

        Assert.Single(h.PineLibrary.Scripts);
    }

    [Fact]
    public void List_has_one_tab_stop_and_arrow_keys_move_selection_and_focus()
    {
        using var h = new BlazorTestHarness();
        var first = h.PineLibrary.Add(Good).Entry!;
        var second = h.PineLibrary.Add("//@version=6\nindicator(\"Second\")\nplot(high, \"High\")\n").Entry!;
        SeedChart(h, first.Code);
        var cut = Open(h);

        var list = cut.Find("[role='listbox']");
        // Focus sits on the option itself (roving tabindex), so the list carries no active descendant.
        Assert.Null(list.GetAttribute("aria-activedescendant"));
        Assert.Equal("true", cut.Find($"#pine-opt-{first.Id}").GetAttribute("aria-selected"));
        var options = cut.FindAll("[role='option']");
        Assert.Equal(2, options.Count);
        Assert.Single(options, o => o.GetAttribute("tabindex") == "0");
        Assert.Single(options, o => o.GetAttribute("tabindex") == "-1");
        Assert.Contains("version 6", options[0].TextContent);
        Assert.Contains("on 1 chart", options[0].TextContent);
        Assert.Contains("not on a chart", options[1].TextContent);

        list.KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find($"#pine-opt-{second.Id}").GetAttribute("aria-selected")));
        h.WaitForFocus($"pine-opt-{second.Id}");
        Assert.Equal("0", cut.Find($"#pine-opt-{second.Id}").GetAttribute("tabindex"));
        Assert.Equal("-1", cut.Find($"#pine-opt-{first.Id}").GetAttribute("tabindex"));

        cut.Find("[role='listbox']").KeyDown(new KeyboardEventArgs { Key = "Home" });
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find($"#pine-opt-{first.Id}").GetAttribute("aria-selected")));
        cut.Find("[role='listbox']").KeyDown(new KeyboardEventArgs { Key = "End" });
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find($"#pine-opt-{second.Id}").GetAttribute("aria-selected")));
    }

    [Fact]
    public void Edit_loads_source_save_rebuilds_and_stop_clears()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var entry = h.PineLibrary.Add(Good).Entry!;
        h.SeriesManager.RebuildSeriesOf(entry.Code).Returns(2);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("#pine-edit").Click();
        cut.WaitForAssertion(() => Assert.Contains("Editing Tiny Test.", feedback.Select(f => f.Message)));
        Assert.Contains("Editing Tiny Test. Save changes keeps the script and recalculates its charts.",
            cut.Find("#pine-editing").TextContent);
        Assert.Contains("Source of Tiny Test", cut.Find("label[for='pine-source']").TextContent);
        Assert.Contains("tiny test", (cut.Find("#pine-source").GetAttribute("value") ?? "").ToLowerInvariant());
        Assert.Equal("", cut.Find("#pine-source").TextContent);
        h.WaitForFocus("pine-source");
        Assert.Contains(h.Ctx.JSInterop.Invocations, i =>
            i.Identifier == "accessibleTrader.setSelectionRange" && i.Arguments.SequenceEqual(new object?[] { "pine-source", 0, 0 }));

        string changed = Good + "hline(70, \"Overbought\")\n";
        InputSource(cut, changed);
        cut.Find("#pine-check").Click();
        feedback.Clear();
        cut.Find("#pine-save").Click();

        cut.WaitForAssertion(() => Assert.Contains("Saved Tiny Test. It runs with the new source on 2 charts.",
            feedback.Select(f => f.Message)));
        Assert.Contains(changed, h.PineLibrary.Find(entry.Id)!.Record.Source);
        h.SeriesManager.Received().RebuildSeriesOf(entry.Code);
        Assert.NotEmpty(cut.FindAll("#pine-editing"));

        feedback.Clear();
        cut.Find("#pine-stop-edit").Click();
        cut.WaitForAssertion(() => Assert.Contains("Stopped editing. Unsaved changes were not kept.",
            feedback.Select(f => f.Message)));
        Assert.Empty(cut.FindAll("#pine-editing"));
        Assert.Equal("Paste Pine Script source", cut.Find("label[for='pine-source']").TextContent.Trim());
        Assert.Equal("", cut.Find("#pine-source").GetAttribute("value"));
        h.WaitForFocus("pine-source");
    }

    [Fact]
    public void Edit_then_add_saves_and_adds_with_one_sentence()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var entry = h.PineLibrary.Add(Good).Entry!;
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("#pine-edit").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-editing")));
        string changed = Good + "hline(30, \"Oversold\")\n";
        InputSource(cut, changed);
        cut.Find("#pine-check").Click();
        feedback.Clear();
        cut.Find("#pine-add").Click();

        cut.WaitForAssertion(() => Assert.Contains("Saved and added Tiny Test.",
            feedback.Select(f => f.Message)));
        Assert.Single(feedback, f => f.Message == "Saved and added Tiny Test.");
        Assert.Contains(changed, h.PineLibrary.Find(entry.Id)!.Record.Source);
        h.SeriesManager.Received().RebuildSeriesOf(entry.Code);
        h.SeriesManager.Received().RegisterSeriesFromMetadata(
            Arg.Is<IndicatorMetadata>(m => m.Name == "Tiny Test"), Arg.Any<Dictionary<string, object>?>());
    }

    [Fact]
    public void Delete_is_inline_confirmed_with_chart_sentence_cancel_escape_and_focus_return()
    {
        using var h = new BlazorTestHarness();
        var entry = h.PineLibrary.Add(Good).Entry!;
        SeedChart(h, entry.Code, notRunning: true);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("#pine-delete").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#pine-delete-confirm")));
        const string armed = "Delete the script Tiny Test? It is on 1 chart: BTC/USD 1h on kraken. They keep it, marked not running. Export it first if you want a copy. Confirm delete, or cancel.";
        Assert.Equal(armed, feedback.Last().Message);
        h.WaitForFocus("pine-delete-confirm");
        Assert.Single(h.PineLibrary.Scripts);

        cut.Find("#pine-delete-cancel").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-delete-confirm")));
        Assert.Equal("Cancelled. Tiny Test was not deleted.", feedback.Last().Message);
        h.WaitForFocus("pine-delete");

        cut.Find("#pine-delete").Click();
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find("#pine-delete-confirm")));
        feedback.Clear();
        cut.Find("#pine-delete-confirm").Click();

        cut.WaitForAssertion(() => Assert.Contains("Deleted Tiny Test. It stays on 1 chart, marked not running.",
            feedback.Select(f => f.Message)));
        Assert.Empty(h.PineLibrary.Scripts);
        h.SeriesManager.Received().RebuildSeriesOf(entry.Code);
        h.WaitForFocus("pine-source");
    }

    [Fact]
    public void Delete_not_on_a_chart_says_so()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("#pine-delete").Click();
        cut.WaitForAssertion(() => Assert.Equal(
            "Delete the script Tiny Test? It is not on a chart. This cannot be undone. Confirm delete, or cancel.",
            feedback.Last().Message));
    }

    [Fact]
    public void Export_sanitises_the_filename_and_speaks()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add("//@version=6\nindicator(\"A/B: C\")\nplot(close)\n");
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("#pine-export").Click();

        cut.WaitForAssertion(() => Assert.Contains("Exported A/B: C to A_B_ C.pine.",
            feedback.Select(f => f.Message)));
        var call = h.Ctx.JSInterop.Invocations.Last(i => i.Identifier == "accessibleTrader.downloadBlob");
        Assert.Equal("A_B_ C.pine", call.Arguments[0]);
        Assert.Equal("text/plain", call.Arguments[2]);
        string decoded = Encoding.UTF8.GetString(Convert.FromBase64String((string)call.Arguments[1]!));
        Assert.StartsWith(PineScriptLibrary.ExportIdPrefix, decoded);
        Assert.Contains("indicator(\"A/B: C\")", decoded);
    }

    [Fact]
    public void Log_view_speaks_filters_newest_first_clears_and_close_returns_to_view_log()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var entry = h.PineLibrary.Add(Good).Entry!;
        var log = h.PineLibrary.LogFor(entry.Id);
        long t0 = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeMilliseconds();
        log.Replace("c1", "BTC/USD", DateTimeOffset.FromUnixTimeMilliseconds(t0).UtcDateTime, new List<PineLogMessage>
        {
            new(1, t0 + 1000, PineLogLevel.Info, "first info"),
            new(2, t0 + 2000, PineLogLevel.Warning, "middle warn"),
            new(3, t0 + 3000, PineLogLevel.Error, "last error"),
        });
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("#pine-view-log").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-log")));
        cut.WaitForAssertion(() => Assert.Contains("Log for Tiny Test: 3 entries, 1 error.",
            feedback.Select(f => f.Message)));
        h.WaitForFocus("pine-log-h");

        var rows = cut.FindAll("#pine-log tbody tr");
        Assert.Equal(3, rows.Count);
        Assert.Contains("last error", rows[0].TextContent);
        Assert.Contains("Error", rows[0].TextContent);
        Assert.Contains("middle warn", rows[1].TextContent);
        Assert.Contains("Warning", rows[1].TextContent);
        Assert.Contains("first info", rows[2].TextContent);
        Assert.Contains("Info", rows[2].TextContent);

        cut.Find("#pine-log-level").Change("error");
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("#pine-log tbody tr")));
        Assert.Contains("last error", cut.Find("#pine-log tbody tr").TextContent);

        cut.Find("#pine-log-level").Change("warn");
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("#pine-log tbody tr").Count));

        cut.Find("#pine-log-level").Change("all");
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("#pine-log tbody tr").Count));

        feedback.Clear();
        cut.Find("#pine-log-clear").Click();
        cut.WaitForAssertion(() => Assert.Contains("Log cleared. 3 entries removed.",
            feedback.Select(f => f.Message)));
        Assert.Empty(log.Entries);
        h.WaitForFocus("pine-log-clear");

        cut.Find("#pine-log-close").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-log")));
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));
        h.WaitForFocus("pine-view-log");
    }

    [Fact]
    public void Empty_log_says_no_entries()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("#pine-view-log").Click();

        cut.WaitForAssertion(() => Assert.Contains("Log for Tiny Test: no entries.",
            feedback.Select(f => f.Message)));
    }
    [Fact]
    public void Option_text_counts_the_active_chart_and_tab_snapshots()
    {
        using var h = new BlazorTestHarness();
        var entry = h.PineLibrary.Add(Good).Entry!;
        var active = new ChartSeries(new SeriesConfig
        {
            Id = "candles", Name = "Candles", FriendlyName = "Candles", IndicatorCode = entry.Code,
        }, new SeriesDataBuffer { SeriesId = "candles" });
        var s = WorkspaceState.Initial;
        var snapSeries = new ChartSeries(new SeriesConfig
        {
            Id = "snap", Name = "Snap", FriendlyName = "Snap", IndicatorCode = entry.Code,
        }, new SeriesDataBuffer { SeriesId = "snap" });
        var snap = new TabSnapshot(
            TabIndex: 1,
            Identity: new ChartIdentity("Crypto", "kraken", "ETH/USD", "4h"),
            Data: s.Data,
            ActiveSeries: ImmutableList.Create(snapSeries),
            FocusedSeriesIndex: 0,
            FocusedSeriesId: "snap",
            FocusedComponentIndex: s.FocusedComponentIndex,
            FocusedBinIndex: s.FocusedBinIndex,
            CurrentDataIndex: s.CurrentDataIndex,
            ViewportStartIndex: s.ViewportStartIndex,
            ViewportLength: s.ViewportLength,
            RightMarginBars: s.RightMarginBars,
            ViewportRange: s.ViewportRange,
            PaneRanges: s.PaneRanges,
            IsHeikinAshi: false,
            IsLogScale: false,
            LastInteractionContext: s.LastInteractionContext,
            PaneHeightRatios: s.PaneHeightRatios,
            InitStatus: InitializationStatus.Ready,
            DataStatus: DataStatus.Ready,
            IsCoordinateEntryMode: false,
            PendingDrawingTool: null,
            CoordinateEntryAnchorCount: 0,
            CoordinateEntryAnchor1Index: -1,
            SymbolDisplayName: "ETH/USD");
        var state = s with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
            ActiveSeries = ImmutableList.Create(active),
            FocusedSeriesId = "candles",
            TabSnapshots = ImmutableList.Create(snap),
        };
        h.WorkspaceStore.State.Returns(_ => state);
        var cut = Open(h);

        Assert.Contains("on 2 charts", cut.Find("[role='option']").TextContent);
    }

    // ── Enter commits the field it is pressed in (2026-12-22) ──────────────────
    //
    // A browser fires a field's change event AFTER the keydown of the Enter that commits it, and
    // a textarea fires none on Ctrl+Enter. The dialog's Enter read the value from before the
    // typing, so a test that Change()d first and then pressed Enter could never see it. These
    // tests hold the typed text where a browser does, in the field and not yet changed: the
    // planned getElementValue answer.

    private const string WithTextArea = "//@version=6\nindicator(\"Notes Test\")\nnote = input.text_area(\"old\", \"Notes\", confirm=true)\nplot(close, \"Close\")\n";

    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>
        OpenConfirm(BlazorTestHarness h, string source)
    {
        SeedChart(h);
        var cut = Open(h);
        CheckAddable(cut, source);
        cut.Find("#pine-add").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        return cut;
    }

    private static void Typed(BlazorTestHarness h, string elementId, string text) =>
        h.Ctx.JSInterop.Setup<string?>("accessibleTrader.getElementValue", elementId).SetResult(text);

    [Fact]
    public void Enter_in_a_field_adds_the_value_typed_there_not_the_one_before()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenConfirm(h, WithInputs);
        Typed(h, "pine-confirm-0", "20");

        cut.Find("#pine-confirm-0").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        h.SeriesManager.Received().RegisterSeriesFromMetadata(
            Arg.Is<IndicatorMetadata>(m => m.Name == "Inputs Test"),
            Arg.Is<Dictionary<string, object>>(d => Convert.ToDouble(d["in_0"]) == 20d));
    }

    [Fact]
    public void Ctrl_Enter_in_a_text_area_adds_the_typed_text_and_plain_Enter_does_not_add()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenConfirm(h, WithTextArea);
        Typed(h, "pine-confirm-0", "new\ntext");

        cut.Find("#pine-confirm-0").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.NotEmpty(cut.FindAll("[data-modal-name='Set Pine inputs']"));
        h.SeriesManager.DidNotReceive().RegisterSeriesFromMetadata(
            Arg.Any<IndicatorMetadata>(), Arg.Any<Dictionary<string, object>>());

        cut.Find("#pine-confirm-0").KeyDown(new KeyboardEventArgs { Key = "Enter", CtrlKey = true });

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        h.SeriesManager.Received().RegisterSeriesFromMetadata(
            Arg.Is<IndicatorMetadata>(m => m.Name == "Notes Test"),
            Arg.Is<Dictionary<string, object>>(d => (string)d["in_0"] == "new\ntext"));
    }

    [Fact]
    public void Enter_on_an_invalid_typed_value_refuses_once_and_its_change_is_not_judged_again()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenConfirm(h, WithInputs);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        Typed(h, "pine-confirm-0", "abc");

        cut.Find("#pine-confirm-0").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        cut.WaitForAssertion(() => Assert.Single(feedback));
        Assert.StartsWith("Not added. ", feedback[0].Message);
        Assert.Equal("true", cut.Find("#pine-confirm-0").GetAttribute("aria-invalid"));
        h.SeriesManager.DidNotReceive().RegisterSeriesFromMetadata(
            Arg.Any<IndicatorMetadata>(), Arg.Any<Dictionary<string, object>>());

        // The browser's change for the same Enter arrives after it, with the same text.
        cut.Find("#pine-confirm-0").Change("abc");
        Assert.Single(feedback);
    }

    // The Enter awaits its read of the field, and the browser's change for the same Enter can be
    // handled during that wait. These tests hold the read open so the change lands first.

    [Fact]
    public async Task A_change_handled_while_the_Enter_reads_the_field_is_not_judged_twice()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenConfirm(h, WithInputs);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        var read = h.Ctx.JSInterop.Setup<string?>("accessibleTrader.getElementValue", "pine-confirm-0");

        var enter = cut.Find("#pine-confirm-0").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        await cut.Find("#pine-confirm-0").ChangeAsync(new ChangeEventArgs { Value = "abc" });
        Assert.Empty(feedback);
        read.SetResult("abc");
        await enter;

        cut.WaitForAssertion(() => Assert.Single(feedback));
        Assert.StartsWith("Not added. ", feedback[0].Message);
        h.SeriesManager.DidNotReceive().RegisterSeriesFromMetadata(
            Arg.Any<IndicatorMetadata>(), Arg.Any<Dictionary<string, object>>());
    }

    [Fact]
    public async Task A_change_handled_while_the_Enter_reads_the_field_is_used_when_the_read_fails()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenConfirm(h, WithInputs);
        var read = h.Ctx.JSInterop.Setup<string?>("accessibleTrader.getElementValue", "pine-confirm-0");

        var enter = cut.Find("#pine-confirm-0").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        await cut.Find("#pine-confirm-0").ChangeAsync(new ChangeEventArgs { Value = "20" });
        read.SetException(new JSException("gone"));
        await enter;

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        h.SeriesManager.Received().RegisterSeriesFromMetadata(
            Arg.Is<IndicatorMetadata>(m => m.Name == "Inputs Test"),
            Arg.Is<Dictionary<string, object>>(d => Convert.ToDouble(d["in_0"]) == 20d));
    }

    [Fact]
    public void After_a_refused_Enter_typing_again_makes_the_same_text_count_as_a_new_edit()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenConfirm(h, WithInputs);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        Typed(h, "pine-confirm-0", "abc");
        cut.Find("#pine-confirm-0").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        cut.WaitForAssertion(() => Assert.Single(feedback));

        // No change followed that Enter (the text was unchanged). The user edits and leaves with
        // the same text: that change is theirs and is judged.
        cut.Find("#pine-confirm-0").KeyDown(new KeyboardEventArgs { Key = "c" });
        cut.Find("#pine-confirm-0").Change("abc");

        Assert.Equal(2, feedback.Count);
        Assert.DoesNotContain("Not added", feedback[1].Message);
    }
}
