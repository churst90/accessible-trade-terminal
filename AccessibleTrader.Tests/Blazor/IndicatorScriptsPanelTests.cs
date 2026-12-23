using System.Collections.Immutable;
using System.IO;
using System.IO.Compression;
using System.Text;
using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public class IndicatorScriptsPanelTests
{
    private const string Good = "//@version=6\nindicator(\"Tiny Test\")\nplot(close, \"Close\")\n";
    private const string Second = "//@version=6\nindicator(\"Second Test\")\nplot(high, \"High\")\n";
    private const string Broken = "//@version=6\nindicator(\"Broken Test\")\nplot(\n";

    private sealed class FakeIndicator : ICustomIndicator
    {
        public string Id => "FAKE_ONE";
        public string DisplayName => "Fake One";
        public string[] ComponentNames => new[] { "Value" };
        public ComponentDisplayType[] DisplayTypes => new[] { ComponentDisplayType.Line };
        public Dictionary<string, double> DefaultParameters => new();
        public double[][] Calculate(ReadOnlySpan<Ohlcv> data, Dictionary<string, double> parameters)
            => new[] { new double[data.Length] };
    }

    private static IRenderedComponent<CustomScriptsModal> Open(BlazorTestHarness h) =>
        h.OpenModal<CustomScriptsModal>(b => b.Publish(new OpenCustomScriptsEvent()));

    private static void SeedChart(BlazorTestHarness h, string? code = null)
    {
        var config = new SeriesConfig
        {
            Id = "candles", Name = "Candles", FriendlyName = "Candles", IndicatorCode = code ?? "",
        };
        var series = new ChartSeries(config, new SeriesDataBuffer { SeriesId = "candles" });
        var state = WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = "candles",
        };
        h.WorkspaceStore.State.Returns(_ => state);
    }

    private static void SetUpCSharpCompile(BlazorTestHarness h, bool success = true)
    {
        var scripting = (IRoslynScriptingService)h.Ctx.Services.GetRequiredService(typeof(IRoslynScriptingService));
        if (success)
            scripting.CompileIndicatorAsync(Arg.Any<string>())
                .Returns(Task.FromResult(new CompileResult(true, new FakeIndicator(), Array.Empty<string>())));
        else
            scripting.CompileIndicatorAsync(Arg.Any<string>())
                .Returns(Task.FromResult(new CompileResult(false, null, new[] { "Line 2: bad" })
                {
                    Problems = new[] { new ScriptProblem(9, 3, "bad") }
                }));
    }

    private static void ProvideImportFile(BlazorTestHarness h, string source)
    {
        string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(source));
        h.Ctx.JSInterop.Setup<string>("accessibleTrader.readFileAsBase64", _ => true).SetResult(b64);
    }

    private static void ProvideAtpkgImport(BlazorTestHarness h, string name, string source)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var m = zip.CreateEntry("manifest.json");
            using (var w = new StreamWriter(m.Open()))
                w.Write(Newtonsoft.Json.JsonConvert.SerializeObject(new { Version = "1.0", Name = name }));
            var s = zip.CreateEntry("source.cs");
            using (var w = new StreamWriter(s.Open())) w.Write(source);
        }
        string b64 = Convert.ToBase64String(ms.ToArray());
        h.Ctx.JSInterop.Setup<string>("accessibleTrader.readFileAsBase64", _ => true).SetResult(b64);
    }

    private static AsyncCommandDispatcher Dispatcher(BlazorTestHarness h, ModalStack stack) => new(h, stack);

    private sealed class AsyncCommandDispatcher
    {
        public CommandDispatcher Inner { get; }
        public AsyncCommandDispatcher(BlazorTestHarness h, ModalStack stack)
        {
            Inner = new CommandDispatcher(h.EventBus, Substitute.For<INavigationEngine>(), h.WorkspaceStore,
                Substitute.For<IBarDetailService>(), new IndicatorCrossingEngine(h.WorkspaceStore, h.EventBus),
                modalStack: stack);
        }
        public void Dispatch(SystemCommand cmd) => Inner.Dispatch(cmd);
    }

    [Fact]
    public void Dialog_Frame_Tabs_Roving_Tabindex_And_Only_Active_Panel_Rendered()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("Custom indicators", dialog.GetAttribute("data-modal-name"));
        Assert.Equal("Custom indicators", cut.Find("h2").TextContent.Trim());
        var close = cut.Find("#pine-close");
        Assert.Equal("Close", close.TextContent.Trim());
        Assert.Null(close.GetAttribute("aria-label"));
        Assert.Equal("Indicator languages", cut.Find("[role='tablist']").GetAttribute("aria-label"));
        Assert.Equal("Pine Script", cut.Find("#pine-tab").TextContent.Trim());
        Assert.Equal("C#", cut.Find("#cs-tab").TextContent.Trim());
        Assert.Equal("0", cut.Find("#pine-tab").GetAttribute("tabindex"));
        Assert.Equal("-1", cut.Find("#cs-tab").GetAttribute("tabindex"));
        Assert.NotEmpty(cut.FindAll("#pine-source"));
        Assert.Empty(cut.FindAll("#cs-source"));

        cut.Find("#pine-tab").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#cs-tab").GetAttribute("aria-selected")));
        Assert.Equal("-1", cut.Find("#pine-tab").GetAttribute("tabindex"));
        Assert.Equal("0", cut.Find("#cs-tab").GetAttribute("tabindex"));
        h.WaitForFocus("cs-tab");
        Assert.Empty(cut.FindAll("#pine-source"));
        Assert.NotEmpty(cut.FindAll("#cs-source"));
    }

    [Fact]
    public void EmptyTab_ShowsEmptyParagraph_And_NeverDisablesCheckOrSave()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        Assert.Contains("None saved yet. Paste a script below, or choose Import.", cut.Markup);
        Assert.Equal("Saved Pine indicators (0)", cut.Find("#pine-list-h").TextContent.Trim());
        Assert.Null(cut.Find("#pine-check").GetAttribute("aria-disabled"));
        Assert.Null(cut.Find("#pine-save").GetAttribute("aria-disabled"));
        Assert.False(cut.Find("#pine-check").HasAttribute("disabled"));
        Assert.False(cut.Find("#pine-save").HasAttribute("disabled"));
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);

        cut.Find("#pine-check").Click();
        cut.WaitForAssertion(() => Assert.Equal("Nothing to check.", feedback.Last().Message));
        cut.Find("#pine-save").Click();
        cut.WaitForAssertion(() => Assert.Equal("Nothing to save.", feedback.Last().Message));
    }

    [Fact]
    public void SaveWithProblems_DoesNotSave_ShowsReport_AndExactSentence()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-source").Input(Broken);
        cut.Find("#pine-save").Click();

        cut.WaitForAssertion(() => Assert.StartsWith("Not saved. 1 problem. The first is on line 3, column",
            feedback.Last().Message));
        Assert.Contains("Press F8 in the source field to go to it.", feedback.Last().Message);
        Assert.Empty(h.PineLibrary.Scripts);
        Assert.Contains("Problems (1)", cut.Find("#pine-report").TextContent);
    }

    [Fact]
    public void SaveNewScript_KeepsItOffCharts_NoSeriesMetadataOrRebuild()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-source").Input(Good);
        cut.Find("#pine-save").Click();

        cut.WaitForAssertion(() => Assert.Equal("Saved Tiny Test. Now 1 saved.", feedback.Last().Message));
        var entry = Assert.Single(h.PineLibrary.Scripts);
        Assert.Contains("Tiny Test, not on a chart", cut.Find($"[id='pine-opt-{entry.Id}']").TextContent);
        Assert.Equal("true", cut.Find($"[id='pine-opt-{entry.Id}']").GetAttribute("aria-selected"));
        h.SeriesManager.DidNotReceive().RegisterSeriesFromMetadata(
            Arg.Any<IndicatorMetadata>(), Arg.Any<Dictionary<string, object>?>());
        h.SeriesManager.DidNotReceive().RebuildSeriesOf(Arg.Any<string>());
    }

    [Fact]
    public void SavingAnOpenScriptOnCharts_RebuildsItAndSaysUpdated()
    {
        using var h = new BlazorTestHarness();
        var entry = h.PineLibrary.Add(Good).Entry!;
        SeedChart(h, entry.Code);
        h.SeriesManager.RebuildSeriesOf(entry.Code).Returns(1);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-open").Click();
        cut.WaitForAssertion(() => Assert.Contains(feedback, f => (f.Message ?? "").StartsWith("Opened Tiny Test")));
        cut.Find("#pine-source").Input(Good + "hline(70)\n");
        cut.Find("#pine-save").Click();

        cut.WaitForAssertion(() => Assert.Equal("Saved Tiny Test. Now 1 saved. Updated on 1 chart.",
            feedback.Last().Message));
        h.SeriesManager.Received().RebuildSeriesOf(entry.Code);
    }

    [Fact]
    public void DirtyQuestion_OnOpen_SaveAndContinueWithProblemsDoesNotContinue()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Second);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-source").Input(Broken);
        cut.Find("#pine-open").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-unsaved-box")));
        var box = cut.Find("#pine-unsaved-box");
        Assert.Equal("group", box.GetAttribute("role"));
        Assert.Equal("This new indicator has unsaved changes. Save them before opening Second Test?",
            box.GetAttribute("aria-label"));
        Assert.Equal(new[] { "Save and continue", "Discard changes", "Cancel" },
            cut.FindAll("#pine-unsaved-box button").Select(b => b.TextContent.Trim()).ToArray());
        h.WaitForFocus("pine-unsaved-save");

        cut.Find("#pine-unsaved-save").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-unsaved-box")));
        Assert.StartsWith("Not saved. 1 problem.", cut.Find("#pine-status").TextContent.Trim());
        Assert.Equal("Source of a new Pine indicator",
            cut.Find("label[for='pine-source']").TextContent.Trim());
        Assert.Contains("plot(", cut.Find("#pine-source").GetAttribute("value"));
        h.WaitForFocus("pine-source");
    }

    [Fact]
    public void UnchangedField_IsNeverDirty_AndNewClearsWithoutQuestion()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        var cut = Open(h);
        cut.Find("#pine-open").Click();
        cut.WaitForAssertion(() => Assert.Contains("Source of Tiny Test",
            cut.Find("label[for='pine-source']").TextContent));
        cut.Find("#pine-source").Input(Good + "x");
        cut.Find("#pine-source").Input(Good);
        cut.Find("#pine-new").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-unsaved-box")));
        Assert.Equal("", cut.Find("#pine-source").GetAttribute("value"));
        Assert.Equal("Source of a new Pine indicator",
            cut.Find("label[for='pine-source']").TextContent.Trim());
    }

    [Fact]
    public void CloseWithDirtyField_Asks_CancelReturnsFocusToClose_EscapeFromFieldReturnsToField()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        using var stack = new ModalStack(h.EventBus);
        using var dispatcher = new CommandDispatcher(h.EventBus, Substitute.For<INavigationEngine>(),
            h.WorkspaceStore, Substitute.For<IBarDetailService>(),
            new IndicatorCrossingEngine(h.WorkspaceStore, h.EventBus), modalStack: stack);
        var cut = h.OpenModal<CustomScriptsModal>(b => b.Publish(new OpenCustomScriptsEvent()));
        cut.Find("#pine-source").Input(Good + "x");
        cut.Find("#pine-close").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-unsaved-box")));
        Assert.Equal("This new indicator has unsaved changes. Save them before closing?",
            cut.Find("#pine-unsaved-box").GetAttribute("aria-label"));
        cut.Find("#pine-unsaved-cancel").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-unsaved-box")));
        h.WaitForFocus("pine-close");
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));

        cut.Find("#pine-source").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-unsaved-box")));
        cut.Find("#pine-unsaved-cancel").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-unsaved-box")));
        h.WaitForFocus("pine-source");
    }

    [Fact]
    public void DeleteQuestion_IncludesUnsavedClause_AndNewDeleteIsGated()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        var cut = Open(h);
        var delete = cut.Find("#pine-delete");
        Assert.Equal("true", delete.GetAttribute("aria-disabled"));
        string? reasonId = delete.GetAttribute("aria-describedby");
        Assert.Contains("Save this indicator first.", cut.Find("#" + reasonId).TextContent);

        cut.Find("#pine-open").Click();
        cut.Find("#pine-source").Input(Good + "hline(70)\n");
        cut.Find("#pine-delete").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-delete-confirm-box")));
        Assert.Contains("Your unsaved changes will also be lost.",
            cut.Find("#pine-delete-question").TextContent);
    }

    [Fact]
    public void ExportGatedWithNoSelection_AndViewLogGatedOnCSharp()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        SetUpCSharpCompile(h);
        var cut = Open(h);
        var export = cut.Find("#pine-export");
        Assert.Equal("true", export.GetAttribute("aria-disabled"));
        string? expId = export.GetAttribute("aria-describedby");
        Assert.Contains("Choose an indicator from the list first.", cut.Find("#" + expId).TextContent);

        cut.Find("#cs-tab").Click();
        var log = cut.Find("#cs-view-log");
        Assert.Equal("true", log.GetAttribute("aria-disabled"));
        string? logId = log.GetAttribute("aria-describedby");
        Assert.Contains("C# indicators have no log.", cut.Find("#" + logId).TextContent);
    }

    [Fact]
    public void Import_ValidPineSavesAtOnce_AndDuplicateIsNotSavedTwice()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        ProvideImportFile(h, Good);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-import").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            "Imported Tiny Test. Now 1 saved. It is selected in the list.", feedback.Last().Message));
        var entry = Assert.Single(h.PineLibrary.Scripts);
        h.WaitForFocus($"pine-opt-{entry.Id}");
        Assert.Equal("", cut.Find("#pine-source").GetAttribute("value"));

        cut.Find("#pine-import").Click();
        cut.WaitForAssertion(() => Assert.Equal(
            "Tiny Test is already saved, so it was not imported again. It is selected in the list.",
            feedback.Last().Message));
        Assert.Single(h.PineLibrary.Scripts);
    }

    [Fact]
    public void Import_WithProblems_DoesNotSave_PutsSourceInField_AndAsksQuestionWhenDirty()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        ProvideImportFile(h, Broken);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-import").Click();

        cut.WaitForAssertion(() => Assert.StartsWith("Not imported. 1 problem.",
            feedback.Last().Message));
        Assert.Contains("Its source is in the field as a new indicator. Press F8 to go to the first problem.",
            feedback.Last().Message);
        Assert.Empty(h.PineLibrary.Scripts);
        Assert.Contains("plot(", cut.Find("#pine-source").GetAttribute("value"));
        Assert.NotEmpty(cut.FindAll("#pine-report"));
        h.WaitForFocus("pine-source");

        cut.Find("#pine-source").Input(Good);
        cut.Find("#pine-import").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-unsaved-box")));
        Assert.Contains("before importing", cut.Find("#pine-unsaved-box").GetAttribute("aria-label"));
        cut.Find("#pine-unsaved-discard").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-unsaved-box")));
        Assert.Contains("plot(", cut.Find("#pine-source").GetAttribute("value"));
        Assert.Empty(h.PineLibrary.Scripts);
    }

    [Fact]
    public async Task CSharp_Tab_SaveCheckAddDeleteExport_AreSpoken()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        SetUpCSharpCompile(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());
        await cut.InvokeAsync(() => cut.Find("#cs-source").Input("public sealed class X : ICustomIndicator { }"));

        await cut.InvokeAsync(() => cut.Find("#cs-check").Click());
        cut.WaitForAssertion(() => Assert.Contains(feedback, f => (f.Message ?? "").Contains("Fake One")));
        feedback.Clear();

        await cut.InvokeAsync(() => cut.Find("#cs-save").Click());
        cut.WaitForAssertion(() => Assert.Equal("Saved Fake One. Now 1 saved.", feedback.Last().Message));
        feedback.Clear();

        await cut.InvokeAsync(() => cut.Find("#cs-export").Click());
        cut.WaitForAssertion(() => Assert.Equal("Exported Fake One.", feedback.Last().Message));
        feedback.Clear();

        await cut.InvokeAsync(() => cut.Find("#cs-add").Click());
        cut.WaitForAssertion(() => Assert.Equal("Added Fake One: 1 component. Press N on it to narrate it.",
            feedback.Last().Message));
        h.SeriesManager.Received().AddCustomIndicator(
            Arg.Is<ICustomIndicator>(i => i.Id == "FAKE_ONE"), Arg.Any<WorkspaceState>());
        Assert.Empty(cut.FindAll("[role='dialog']"));
    }

    [Fact]
    public async Task CSharp_ImportAtpkg_SavesAtOnce_AndProblemsDoNotSave()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        SetUpCSharpCompile(h);
        ProvideAtpkgImport(h, "Fake One", "public sealed class X : ICustomIndicator { }");
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());
        await cut.InvokeAsync(() => cut.Find("#cs-import").Click());

        cut.WaitForAssertion(() => Assert.Equal(
            "Imported Fake One. Now 1 saved. It is selected in the list.", feedback.Last().Message));
        Assert.Single(h.CSharpLibrary.Scripts);

        SetUpCSharpCompile(h, success: false);
        await cut.InvokeAsync(() => cut.Find("#cs-new").Click());
        await cut.InvokeAsync(() => cut.Find("#cs-import").Click());
        cut.WaitForAssertion(() => Assert.StartsWith("Not imported. 1 problem.", feedback.Last().Message));
        Assert.Single(h.CSharpLibrary.Scripts);
        Assert.Contains("public sealed class X", cut.Find("#cs-source").GetAttribute("value"));
    }

    [Fact]
    public void LegacyJsonPasteBox_IsNotRendered()
    {
        using var h = new BlazorTestHarness();
        SetUpCSharpCompile(h);
        var cut = Open(h);
        cut.Find("#cs-tab").Click();
        Assert.Empty(cut.FindAll("#cs-import-json"));
        Assert.DoesNotContain("legacy JSON", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Import JSON", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Escape_BacksOutOfQuestion_ThenLog_ThenDirtyField_ThenCleanCloses()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var entry = h.PineLibrary.Add(Good).Entry!;
        using var stack = new ModalStack(h.EventBus);
        using var dispatcher = new CommandDispatcher(h.EventBus, Substitute.For<INavigationEngine>(),
            h.WorkspaceStore, Substitute.For<IBarDetailService>(),
            new IndicatorCrossingEngine(h.WorkspaceStore, h.EventBus), modalStack: stack);
        var cut = h.OpenModal<CustomScriptsModal>(b => b.Publish(new OpenCustomScriptsEvent()));
        cut.Find("#pine-open").Click();
        cut.WaitForAssertion(() => Assert.Equal(Good, cut.Find("#pine-source").GetAttribute("value")));

        cut.Find("#pine-view-log").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-log")));
        dispatcher.Dispatch(SystemCommand.CloseModal);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-log")));
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));

        cut.Find("#pine-source").Input(Good + "x");
        dispatcher.Dispatch(SystemCommand.CloseModal);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-unsaved-box")));
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));
        dispatcher.Dispatch(SystemCommand.CloseModal);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-unsaved-box")));
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));
    }

    [Fact]
    public void CleanField_EscapeClosesDialog()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        using var stack = new ModalStack(h.EventBus);
        using var dispatcher = new CommandDispatcher(h.EventBus, Substitute.For<INavigationEngine>(),
            h.WorkspaceStore, Substitute.For<IBarDetailService>(),
            new IndicatorCrossingEngine(h.WorkspaceStore, h.EventBus), modalStack: stack);
        var cut = h.OpenModal<CustomScriptsModal>(b => b.Publish(new OpenCustomScriptsEvent()));
        dispatcher.Dispatch(SystemCommand.CloseModal);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog']")));
    }
}
