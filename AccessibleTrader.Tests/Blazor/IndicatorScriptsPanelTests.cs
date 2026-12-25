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
    public void Dialog_Frame_Tabs_Roving_Tabindex_And_Only_Active_Panel_Shown()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("Custom indicators", dialog.GetAttribute("data-modal-name"));
        Assert.Equal("Custom indicators", cut.Find("h2").TextContent.Trim());
        // No skipped heading level under the h2, and no region landmark per list.
        Assert.Equal("H3", cut.Find("#pine-list-h").TagName);
        Assert.Empty(cut.FindAll("#pine-tabpanel section"));
        var close = cut.Find("#pine-close");
        Assert.Equal("Close", close.TextContent.Trim());
        Assert.Null(close.GetAttribute("aria-label"));
        Assert.Equal("Indicator languages", cut.Find("[role='tablist']").GetAttribute("aria-label"));
        Assert.Equal("Pine Script", cut.Find("#pine-tab").TextContent.Trim());
        Assert.Equal("C#", cut.Find("#cs-tab").TextContent.Trim());
        Assert.Equal("0", cut.Find("#pine-tab").GetAttribute("tabindex"));
        Assert.Equal("-1", cut.Find("#cs-tab").GetAttribute("tabindex"));
        Assert.False(cut.Find("#pine-tabpanel").HasAttribute("hidden"));
        Assert.True(cut.Find("#cs-tabpanel").HasAttribute("hidden"));

        cut.Find("#pine-tab").KeyDown(new KeyboardEventArgs { Key = "ArrowRight" });
        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#cs-tab").GetAttribute("aria-selected")));
        Assert.Equal("-1", cut.Find("#pine-tab").GetAttribute("tabindex"));
        Assert.Equal("0", cut.Find("#cs-tab").GetAttribute("tabindex"));
        h.WaitForFocus("cs-tab");
        Assert.True(cut.Find("#pine-tabpanel").HasAttribute("hidden"));
        Assert.False(cut.Find("#cs-tabpanel").HasAttribute("hidden"));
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
        Assert.Equal("This new Pine Script indicator has unsaved changes. Save them before opening Second Test?",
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
        Assert.Equal("This new Pine Script indicator has unsaved changes. Save them before closing?",
            cut.Find("#pine-unsaved-box").GetAttribute("aria-label"));
        cut.Find("#pine-unsaved-cancel").Click();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-unsaved-box")));
        h.WaitForFocus("pine-close");
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));

        dispatcher.Dispatch(SystemCommand.CloseModal);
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
        Assert.Contains("Open an indicator from the list first.", cut.Find("#" + reasonId).TextContent);
        cut.Find("#pine-source").Input(Good);
        Assert.Contains("Save this indicator first.",
            cut.Find("#" + cut.Find("#pine-delete").GetAttribute("aria-describedby")).TextContent);
        cut.Find("#pine-source").Input("");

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
        Assert.Contains("Nothing is saved yet.", cut.Find("#" + expId).TextContent);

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
        await cut.InvokeAsync(() => cut.Find("#cs-import-trust-confirm").Click());

        cut.WaitForAssertion(() => Assert.Equal(
            "Imported Fake One. Now 1 saved. It is selected in the list.", feedback.Last().Message));
        Assert.Single(h.CSharpLibrary.Scripts);

        SetUpCSharpCompile(h, success: false);
        await cut.InvokeAsync(() => cut.Find("#cs-new").Click());
        await cut.InvokeAsync(() => cut.Find("#cs-import").Click());
        await cut.InvokeAsync(() => cut.Find("#cs-import-trust-confirm").Click());
        cut.WaitForAssertion(() => Assert.StartsWith("Not imported. 1 problem.", feedback.Last().Message));
        Assert.Single(h.CSharpLibrary.Scripts);
        Assert.Contains("public sealed class X", cut.Find("#cs-source").GetAttribute("value"));
    }

    [Fact]
    public async Task CSharp_Import_AsksBeforeAnythingRuns_CancelImportsNothing()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        SetUpCSharpCompile(h);
        ProvideAtpkgImport(h, "Fake One", "public sealed class X : ICustomIndicator { }");
        var scripting = (IRoslynScriptingService)h.Ctx.Services.GetRequiredService(typeof(IRoslynScriptingService));
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());
        scripting.ClearReceivedCalls();
        await cut.InvokeAsync(() => cut.Find("#cs-import").Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#cs-import-trust-box")));
        Assert.StartsWith("Fake One is C# code from outside the terminal. Importing it runs it now",
            feedback.Last().Message);
        Assert.EndsWith("Only import code you trust. Import and run it?", feedback.Last().Message);
        Assert.Equal("cs-import-trust-cancel",
            h.Ctx.JSInterop.Invocations["accessibleTrader.focusElement"].Last().Arguments[0]);
        await scripting.DidNotReceive().CompileIndicatorAsync(Arg.Any<string>());

        Assert.Equal("cs-import-trust-question", cut.Find("#cs-import-trust-cancel").GetAttribute("aria-describedby"));
        await cut.InvokeAsync(() => cut.Find("#cs-import-trust-cancel").Click());
        cut.WaitForAssertion(() => Assert.Equal("Cancelled. Fake One was not imported.", feedback.Last().Message));
        Assert.Empty(cut.FindAll("#cs-import-trust-box"));
        Assert.Empty(h.CSharpLibrary.Scripts);
        await scripting.DidNotReceive().CompileIndicatorAsync(Arg.Any<string>());
        Assert.Equal("cs-import",
            h.Ctx.JSInterop.Invocations["accessibleTrader.focusElement"].Last().Arguments[0]);
    }

    [Fact]
    public async Task CSharp_ImportQuestion_EscapeCancelsIt_AndTheDialogStays()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        SetUpCSharpCompile(h);
        ProvideAtpkgImport(h, "Fake One", "public sealed class X : ICustomIndicator { }");
        using var stack = new ModalStack(h.EventBus);
        using var dispatcher = new CommandDispatcher(h.EventBus, Substitute.For<INavigationEngine>(),
            h.WorkspaceStore, Substitute.For<IBarDetailService>(),
            new IndicatorCrossingEngine(h.WorkspaceStore, h.EventBus), modalStack: stack);
        var cut = h.OpenModal<CustomScriptsModal>(b => b.Publish(new OpenCustomScriptsEvent()));
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());
        await cut.InvokeAsync(() => cut.Find("#cs-import").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#cs-import-trust-box")));

        dispatcher.Dispatch(SystemCommand.CloseModal);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#cs-import-trust-box")));
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));
        Assert.Empty(h.CSharpLibrary.Scripts);
    }

    [Fact]
    public async Task TabSwitch_KeepsUnsavedEdits_AndHidesTheOtherPanel()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        await cut.InvokeAsync(() => cut.Find("#pine-source").Input("//@version=5\nindicator(\"Mine\")"));
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());

        Assert.True(cut.Find("#pine-tabpanel").HasAttribute("hidden"));
        Assert.False(cut.Find("#cs-tabpanel").HasAttribute("hidden"));

        await cut.InvokeAsync(() => cut.Find("#pine-tab").Click());
        Assert.False(cut.Find("#pine-tabpanel").HasAttribute("hidden"));
        Assert.True(cut.Find("#cs-tabpanel").HasAttribute("hidden"));
        Assert.Equal("//@version=5\nindicator(\"Mine\")", cut.Find("#pine-source").GetAttribute("value"));
    }

    [Fact]
    public async Task Close_WithEditsOnlyInTheHiddenTab_ShowsThatTabAndAsks()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        await cut.InvokeAsync(() => cut.Find("#pine-source").Input("//@version=5\nindicator(\"Mine\")"));
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());

        await cut.InvokeAsync(() => cut.Find("#cs-close").Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-unsaved-box")));
        Assert.Equal("true", cut.Find("#pine-tab").GetAttribute("aria-selected"));
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));
        h.WaitForFocus("pine-unsaved-save");
        Assert.Equal("pine-unsaved-question", cut.Find("#pine-unsaved-save").GetAttribute("aria-describedby"));
        Assert.Equal("The Pine Script tab has a new indicator with unsaved changes. Save them before closing?",
            cut.Find("#pine-unsaved-box").GetAttribute("aria-label"));
        Assert.Contains(feedback,
            f => f.Message == "Closing: the Pine Script tab has unsaved changes.");

        await cut.InvokeAsync(() => cut.Find("#pine-unsaved-discard").Click());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog']")));
    }

    [Fact]
    public async Task Close_DiscardOnOneTab_ThenCancelOnTheOther_LosesTheDiscardedEditsAndSaysWhereItStays()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        await cut.InvokeAsync(() => cut.Find("#pine-source").Input("//@version=5\nindicator(\"Mine\")"));
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());
        await cut.InvokeAsync(() => cut.Find("#cs-source").Input("public sealed class Y { }"));

        await cut.InvokeAsync(() => cut.Find("#cs-close").Click());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#cs-unsaved-box")));
        Assert.Equal("This new C# indicator has unsaved changes. Save them before closing?",
            cut.Find("#cs-unsaved-box").GetAttribute("aria-label"));
        await cut.InvokeAsync(() => cut.Find("#cs-unsaved-discard").Click());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-unsaved-box")));
        await cut.InvokeAsync(() => cut.Find("#pine-unsaved-cancel").Click());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-unsaved-box")));
        Assert.Equal("Staying on the Pine Script tab.",
            feedback.Last().Message);
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));

        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());
        Assert.Equal("", cut.Find("#cs-source").GetAttribute("value") ?? "");
    }

    [Fact]
    public void EmptyList_OpenAndExport_SayNothingIsSaved()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        var export = cut.Find("#pine-export");
        Assert.Equal("Nothing is saved yet.", cut.Find("#" + export.GetAttribute("aria-describedby")).TextContent.Trim());
        cut.Find("#pine-open").Click();
        Assert.Equal("Nothing is saved yet.", feedback.Last().Message);
    }

    [Fact]
    public async Task GoBarPine_OnAnOpenWindowWithEdits_KeepsThem()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        var cut = Open(h);
        await cut.InvokeAsync(() => cut.Find("#pine-source").Input("//@version=5\nindicator(\"Mine\")"));
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());

        await cut.InvokeAsync(() => h.EventBus.Publish(new OpenCustomScriptsEvent("pine")));

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#pine-tab").GetAttribute("aria-selected")));
        Assert.Equal("//@version=5\nindicator(\"Mine\")", cut.Find("#pine-source").GetAttribute("value"));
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
    [Fact]
    public void TypingALetterOnTheSavedList_MovesToTheNextNameStartingWithIt()
    {
        // Accessibility review, 2026-12-25: the saved list had no first-letter type-ahead, which a
        // screen reader user expects of any list. Same letter again walks on and wraps.
        using var h = new BlazorTestHarness();
        var tiny = h.PineLibrary.Add(Good).Entry!;
        var second = h.PineLibrary.Add(Second).Entry!;
        var third = h.PineLibrary.Add(Good.Replace("Tiny Test", "Trend Test")).Entry!;
        SeedChart(h);
        var cut = Open(h);
        string Selected() => cut.Find("[role=option][aria-selected=true]").Id!;
        void Type(string k, bool ctrl = false) =>
            cut.Find("[role=listbox]").KeyDown(new KeyboardEventArgs { Key = k, CtrlKey = ctrl });

        Type("s");
        cut.WaitForAssertion(() => Assert.Equal($"pine-opt-{second.Id}", Selected()));
        Type("T");
        cut.WaitForAssertion(() => Assert.Contains(Selected(), new[] { $"pine-opt-{tiny.Id}", $"pine-opt-{third.Id}" }));
        string firstT = Selected();
        Type("t");
        cut.WaitForAssertion(() => Assert.NotEqual(firstT, Selected()));
        Assert.Contains(Selected(), new[] { $"pine-opt-{tiny.Id}", $"pine-opt-{third.Id}" });
        Type("t");
        cut.WaitForAssertion(() => Assert.Equal(firstT, Selected()));   // wrapped past the S

        // No name starts with Q, and Ctrl+S is not a letter typed: both leave the selection alone.
        string before = Selected();
        Type("q");
        Type("s", ctrl: true);
        Assert.Equal(before, Selected());
    }

    [Fact]
    public void LettersTypedTogether_BuildAPrefix_AndAPauseStartsOver()
    {
        // Accessibility review, second round, 2026-12-25: one letter at a time can never reach
        // "Trend Test" past "Tiny Test" by typing "tr", which a native list allows. Shift+letter is
        // left alone, because keyboard.js also sends it to the chart's commands.
        using var h = new BlazorTestHarness();
        h.PineLibrary.Add(Good);
        h.PineLibrary.Add(Second);
        h.PineLibrary.Add(Good.Replace("Tiny Test", "Trend Test"));
        SeedChart(h);
        var cut = Open(h);
        long now = 1_000_000;
        cut.FindComponent<AccessibleTrader.BlazorClient.Components.IndicatorScriptsPanel>().Instance.TypeAheadNow = () => now;
        string Selected() => cut.Find("[role=option][aria-selected=true]").TextContent;
        void Key(string k, bool shift = false) =>
            cut.Find("[role=listbox]").KeyDown(new KeyboardEventArgs { Key = k, ShiftKey = shift });

        // Stand on the name just before "Tiny Test", so a lone T lands on Tiny, not Trend.
        var names = cut.FindAll("[role=option]").Select(o => o.TextContent).ToList();
        int tiny = names.FindIndex(n => n.Contains("Tiny Test"));
        void StandBeforeTiny()
        {
            Key("Home");
            for (int i = 0; i < (tiny + names.Count - 1) % names.Count; i++) Key("ArrowDown");
        }

        // T, a pause, then R: the pause started over, and no name starts with R alone.
        StandBeforeTiny();
        Key("t");
        cut.WaitForAssertion(() => Assert.Contains("Tiny Test", Selected()));
        now += 2_000;
        Key("r");
        Assert.Contains("Tiny Test", Selected());

        // T then R together: the prefix "tr" reaches Trend past Tiny.
        now += 2_000;
        StandBeforeTiny();
        Key("t");
        cut.WaitForAssertion(() => Assert.Contains("Tiny Test", Selected()));
        now += 100;
        Key("r");
        cut.WaitForAssertion(() => Assert.Contains("Trend Test", Selected()));

        // An arrow key starts over too: T, an arrow onto Second, then R at once stays on Second.
        now += 2_000;
        StandBeforeTiny();
        Key("t");
        cut.WaitForAssertion(() => Assert.Contains("Tiny Test", Selected()));
        int second = names.FindIndex(n => n.Contains("Second Test"));
        Key(second == (tiny + 1) % names.Count ? "ArrowDown" : "ArrowUp");
        cut.WaitForAssertion(() => Assert.Contains("Second Test", Selected()));
        now += 100;
        Key("r");
        Assert.Contains("Second Test", Selected());

        // Shift+T is not typed into the list.
        now += 2_000;
        Key("T", shift: true);
        Assert.Contains("Second Test", Selected());
    }
}
