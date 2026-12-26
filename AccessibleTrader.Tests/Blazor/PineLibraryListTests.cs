using System.Collections.Immutable;
using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using Bunit;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

// Phase 8 part 2: the Pine libraries section under the Pine Script editor.
public class PineLibraryListTests
{
    private const string MathLib = "//@version=6\nlibrary(\"MathLib\")\nexport triple(float x) => x * 3\nexport type Pair\n    float a\n";
    private const string User = "//@version=6\nindicator(\"Uses MathLib\")\nimport cody/MathLib/1 as M\nplot(M.triple(close), \"t\")\n";

    private static IRenderedComponent<CustomScriptsModal> Open(BlazorTestHarness h)
    {
        var cut = h.OpenModal<CustomScriptsModal>(b => b.Publish(new OpenCustomScriptsEvent()));
        // Opening renders again before it moves focus (the saved list picks its selection); wait
        // for that focus so a button found next carries the handler the renderer still knows.
        Assert.True(SpinWait.SpinUntil(() => h.FocusedElementIds.Count > 0, TimeSpan.FromSeconds(10)), "The window never moved focus.");
        return cut;
    }

    // Find and act in one dispatcher turn: a change's later re-render could replace the element in between,
    // and the event then had no handler (UnknownEventHandlerIdException, Delete_asks_first once in a wide
    // run on 2026-12-26).
    private static void On(IRenderedComponent<CustomScriptsModal> cut, Action act) => cut.InvokeAsync(act).GetAwaiter().GetResult();

    private static List<FeedbackRequestEvent> Listen(BlazorTestHarness h)
    {
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        return feedback;
    }

    [Fact]
    public void The_section_is_an_h3_with_a_count_labelled_fields_and_only_on_the_pine_tab()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        Assert.Equal("H3", cut.Find("#pine-libs-h").TagName);
        Assert.Equal("Pine libraries (0)", cut.Find("#pine-libs-h").TextContent.Trim());
        Assert.Equal("No libraries yet.", cut.Find("#pine-libs-empty").TextContent.Trim());
        Assert.Equal("Import path", cut.Find("label[for='pine-lib-path']").TextContent.Trim());
        Assert.Equal("pine-lib-path-hint", cut.Find("#pine-lib-path").GetAttribute("aria-describedby"));
        Assert.Equal("pine-lib-source-hint", cut.Find("#pine-lib-source").GetAttribute("aria-describedby"));
        Assert.Equal("true", cut.Find("#pine-lib-path").GetAttribute("aria-required"));
        Assert.Equal("true", cut.Find("#pine-lib-source").GetAttribute("aria-required"));
        Assert.Null(cut.Find("#pine-lib-add").GetAttribute("aria-describedby"));
        Assert.Equal("Library source", cut.Find("label[for='pine-lib-source']").TextContent.Trim());
        Assert.Equal("Add library", cut.Find("#pine-lib-add").TextContent.Trim());
        Assert.Empty(cut.FindAll("#cs-tabpanel #pine-libs-h"));
        Assert.Single(cut.FindAll("#pine-tabpanel #pine-libs-h"));
    }

    [Fact]
    public void Adding_a_library_lists_its_exports_says_so_and_empties_the_fields()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = Listen(h);
        On(cut, () => cut.Find("#pine-lib-path").Input("cody/MathLib/1"));
        On(cut, () => cut.Find("#pine-lib-source").Input(MathLib));
        On(cut, () => cut.Find("#pine-lib-add").Click());

        cut.WaitForAssertion(() => Assert.Equal("Added cody/MathLib/1.", feedback.Last().Message));
        Assert.Equal(SpeechChannel.Interface, feedback.Last().Channel);
        Assert.Equal("Pine libraries (1)", cut.Find("#pine-libs-h").TextContent.Trim());
        Assert.Equal("cody/MathLib/1: exports triple and type Pair; not imported by a saved script.",
            cut.Find("#pine-lib-cody-mathlib-1-text").TextContent.Trim());
        Assert.Equal("Open cody/MathLib/1", cut.Find("#pine-lib-cody-mathlib-1-open").GetAttribute("aria-label"));
        Assert.Equal("Delete cody/MathLib/1", cut.Find("#pine-lib-cody-mathlib-1-delete").GetAttribute("aria-label"));
        Assert.Equal("", cut.Find("#pine-lib-path").GetAttribute("value"));
        Assert.Equal("Added cody/MathLib/1.", cut.Find("#pine-lib-status").TextContent.Trim());
    }

    [Fact]
    public void A_refused_library_marks_the_field_at_fault_says_why_and_moves_focus_there()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = Listen(h);
        On(cut, () => cut.Find("#pine-lib-path").Input("cody MathLib"));
        On(cut, () => cut.Find("#pine-lib-source").Input(MathLib));
        On(cut, () => cut.Find("#pine-lib-add").Click());
        cut.WaitForAssertion(() => Assert.StartsWith("An import path is the author", feedback.Last().Message));
        Assert.Equal(FeedbackType.Error, feedback.Last().Type);
        Assert.Equal("true", cut.Find("#pine-lib-path").GetAttribute("aria-invalid"));
        Assert.Equal("false", cut.Find("#pine-lib-source").GetAttribute("aria-invalid"));
        // The reason stays tied to the field, for when focus comes back to it.
        Assert.Equal("pine-lib-path-hint pine-lib-error", cut.Find("#pine-lib-path").GetAttribute("aria-describedby"));
        Assert.StartsWith("An import path is the author", cut.Find("#pine-lib-error").TextContent.Trim());
        h.WaitForFocus("pine-lib-path");

        On(cut, () => cut.Find("#pine-lib-path").Input("cody/MathLib/1"));
        Assert.Equal("false", cut.Find("#pine-lib-path").GetAttribute("aria-invalid"));
        On(cut, () => cut.Find("#pine-lib-source").Input("//@version=6\nindicator(\"x\")\nplot(close)\n"));
        On(cut, () => cut.Find("#pine-lib-add").Click());
        cut.WaitForAssertion(() => Assert.StartsWith("This source is not a library", feedback.Last().Message));
        Assert.Equal("true", cut.Find("#pine-lib-source").GetAttribute("aria-invalid"));
        Assert.Equal("pine-lib-source-hint pine-lib-error", cut.Find("#pine-lib-source").GetAttribute("aria-describedby"));
        Assert.Equal("pine-lib-path-hint", cut.Find("#pine-lib-path").GetAttribute("aria-describedby"));
        h.WaitForFocus("pine-lib-source");

        // A library whose library() title differs from the path's name: the path is at fault.
        On(cut, () => cut.Find("#pine-lib-source").Input(MathLib.Replace("library(\"MathLib\")", "library(\"Other\")")));
        On(cut, () => cut.Find("#pine-lib-add").Click());
        cut.WaitForAssertion(() => Assert.StartsWith("This library is called Other", feedback.Last().Message));
        Assert.Equal("true", cut.Find("#pine-lib-path").GetAttribute("aria-invalid"));
        Assert.Equal("false", cut.Find("#pine-lib-source").GetAttribute("aria-invalid"));
        Assert.Empty(h.PineLibrary.Libraries);
    }

    [Fact]
    public void A_script_with_a_missing_import_names_it_and_the_fill_in_button_sets_the_path()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = Listen(h);
        On(cut, () => cut.Find("#pine-source").Input(User));
        cut.WaitForAssertion(() => Assert.Equal("The script above imports cody/MathLib/1, which is not in the list.",
            cut.Find("#pine-libs-missing").TextContent.Trim()));
        On(cut, () => cut.Find("#pine-lib-use-cody-mathlib-1").Click());
        Assert.Equal("cody/MathLib/1", cut.Find("#pine-lib-path").GetAttribute("value"));
        Assert.Equal("Import path set to cody/MathLib/1. Paste the library's source.", feedback.Last().Message);
        h.WaitForFocus("pine-lib-source");

        On(cut, () => cut.Find("#pine-lib-source").Input(MathLib));
        On(cut, () => cut.Find("#pine-lib-add").Click());
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-libs-missing")));
    }

    [Fact]
    public void Replacing_a_library_recalculates_the_charts_of_the_scripts_that_import_it()
    {
        using var h = new BlazorTestHarness();
        h.PineLibrary.AddLibrary("cody/MathLib/1", MathLib);
        var user = h.PineLibrary.Add(User).Entry!;
        h.SeriesManager.RebuildSeriesOf(user.Code).Returns(2);
        var cut = Open(h);
        var feedback = Listen(h);
        Assert.Contains("imported by Uses MathLib", cut.Find("#pine-lib-cody-mathlib-1-text").TextContent);

        On(cut, () => cut.Find("#pine-lib-cody-mathlib-1-open").Click());
        Assert.Equal("cody/MathLib/1", cut.Find("#pine-lib-path").GetAttribute("value"));
        h.WaitForFocus("pine-lib-source");
        On(cut, () => cut.Find("#pine-lib-source").Input(MathLib.Replace("x * 3", "x * 4")));
        On(cut, () => cut.Find("#pine-lib-add").Click());
        cut.WaitForAssertion(() => Assert.Equal(
            "Replaced cody/MathLib/1. 1 script that imports was loaded again; 2 charts recalculate.", feedback.Last().Message));
        h.SeriesManager.Received(1).RebuildSeriesOf(user.Code);
    }

    [Fact]
    public void Delete_asks_first_naming_the_scripts_that_stop_and_cancel_returns_to_the_button()
    {
        using var h = new BlazorTestHarness();
        h.PineLibrary.AddLibrary("cody/MathLib/1", MathLib);
        h.PineLibrary.Add(User);
        var cut = Open(h);
        var feedback = Listen(h);

        On(cut, () => cut.Find("#pine-lib-cody-mathlib-1-delete").Click());
        Assert.Equal("Delete cody/MathLib/1? 1 saved script imports it and stops running until it is added again: Uses MathLib.",
            cut.Find("#pine-lib-delete-question").TextContent.Trim());
        Assert.Equal("Confirm deleting cody/MathLib/1", cut.Find("#pine-lib-delete-box").GetAttribute("aria-label"));
        Assert.Equal("pine-lib-delete-question", cut.Find("#pine-lib-delete-cancel").GetAttribute("aria-describedby"));
        Assert.Equal(cut.Find("#pine-lib-delete-question").TextContent.Trim(), feedback.Last().Message);
        h.WaitForFocus("pine-lib-delete-cancel");
        cut.WaitForAssertion(() => cut.Find("#pine-lib-delete-cancel").Click());
        Assert.Empty(cut.FindAll("#pine-lib-delete-box"));
        Assert.Equal("Not deleted.", feedback.Last().Message);
        h.WaitForFocus("pine-lib-cody-mathlib-1-delete");
        Assert.Single(h.PineLibrary.Libraries);

        On(cut, () => cut.Find("#pine-lib-cody-mathlib-1-delete").Click());
        h.WaitForFocus("pine-lib-delete-cancel");
        cut.WaitForAssertion(() => cut.Find("#pine-lib-delete-confirm").Click());
        cut.WaitForAssertion(() => Assert.Equal("Deleted cody/MathLib/1. 1 script that imports was loaded again.", feedback.Last().Message));
        Assert.Empty(h.PineLibrary.Libraries);
        Assert.Equal("Pine libraries (0)", cut.Find("#pine-libs-h").TextContent.Trim());
        h.WaitForFocus("pine-lib-path");
        Assert.Contains("Uses MathLib, not running", cut.Find("#pine-tabpanel [role='listbox']").TextContent);
    }

    [Fact]
    public void Check_on_a_library_source_points_to_the_libraries_section()
    {
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        var feedback = Listen(h);
        On(cut, () => cut.Find("#pine-source").Input(MathLib));
        On(cut, () => cut.Find("#pine-check").Click());
        cut.WaitForAssertion(() => Assert.Contains("This is a library, which is not added to a chart. Add it under Pine libraries",
            feedback.Last().Message));
    }

    [Fact]
    public void Check_on_a_script_that_imports_a_saved_library_passes()
    {
        using var h = new BlazorTestHarness();
        h.PineLibrary.AddLibrary("cody/MathLib/1", MathLib);
        var cut = Open(h);
        var feedback = Listen(h);
        On(cut, () => cut.Find("#pine-source").Input(User));
        On(cut, () => cut.Find("#pine-check").Click());
        cut.WaitForAssertion(() => Assert.EndsWith("Ready to add.", feedback.Last().Message));
    }

    [Fact]
    public void Escape_cancels_an_armed_delete_before_it_closes_the_window()
    {
        using var h = new BlazorTestHarness();
        h.PineLibrary.AddLibrary("cody/MathLib/1", MathLib);
        var cut = Open(h);
        var feedback = Listen(h);
        On(cut, () => cut.Find("#pine-lib-cody-mathlib-1-delete").Click());
        h.WaitForFocus("pine-lib-delete-cancel");

        h.EventBus.Publish(new CloseTopModalEvent("Custom indicators"));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-lib-delete-box")));
        Assert.Equal("Not deleted.", feedback.Last().Message);
        Assert.NotEmpty(cut.FindAll("#pine-libs-h"));
        Assert.Single(h.PineLibrary.Libraries);
    }

    [Fact]
    public void A_delete_that_cannot_be_saved_says_why_and_returns_to_the_delete_button()
    {
        using var h = new BlazorTestHarness();
        h.PineLibrary.AddLibrary("cody/MathLib/1", MathLib);
        var cut = Open(h);
        var feedback = Listen(h);
        On(cut, () => cut.Find("#pine-lib-cody-mathlib-1-delete").Click());
        h.WaitForFocus("pine-lib-delete-cancel");

        string file = Assert.Single(Directory.GetFiles(h.PineRoot, "*.json", SearchOption.AllDirectories));
        using (new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            cut.WaitForAssertion(() => cut.Find("#pine-lib-delete-confirm").Click());
            cut.WaitForAssertion(() => Assert.Equal("The library list could not be saved, so the library was not deleted.", feedback.Last().Message));
        }
        Assert.Empty(cut.FindAll("#pine-lib-delete-box"));
        Assert.Single(h.PineLibrary.Libraries);
        h.WaitForFocus("pine-lib-cody-mathlib-1-delete");
    }

    [Fact]
    public void A_library_deleted_elsewhere_closes_its_confirm_box_and_moves_focus_to_the_path_field()
    {
        using var h = new BlazorTestHarness();
        h.PineLibrary.AddLibrary("cody/MathLib/1", MathLib);
        var cut = Open(h);
        var feedback = Listen(h);
        On(cut, () => cut.Find("#pine-lib-cody-mathlib-1-delete").Click());
        h.WaitForFocus("pine-lib-delete-cancel");

        h.PineLibrary.DeleteLibrary("cody/MathLib/1");
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-lib-delete-box")));
        Assert.Contains(feedback, f => f.Message == "cody/MathLib/1 is no longer in the list.");
        h.WaitForFocus("pine-lib-path");
    }

    [Fact]
    public void A_pasted_source_not_yet_added_is_not_lost_to_open_or_escape_without_a_warning()
    {
        using var h = new BlazorTestHarness();
        h.PineLibrary.AddLibrary("cody/MathLib/1", MathLib);
        var cut = Open(h);
        var feedback = Listen(h);
        const string pasted = "//@version=6\nlibrary(\"Pasted\")\nexport f() => 1\n";
        On(cut, () => cut.Find("#pine-lib-source").Input(pasted));

        On(cut, () => cut.Find("#pine-lib-cody-mathlib-1-open").Click());
        Assert.Equal("The fields hold a library source you have not added. Choose Open cody/MathLib/1 again to replace it.", feedback.Last().Message);
        Assert.Equal(pasted, cut.Find("#pine-lib-source").GetAttribute("value"));

        h.EventBus.Publish(new CloseTopModalEvent("Custom indicators"));
        cut.WaitForAssertion(() => Assert.StartsWith("The library fields hold a source you have not added. Press Escape again", feedback.Last().Message));
        Assert.NotEmpty(cut.FindAll("#pine-libs-h"));

        cut.WaitForAssertion(() => cut.Find("#pine-lib-cody-mathlib-1-open").Click());
        cut.WaitForAssertion(() => Assert.Equal(MathLib, cut.Find("#pine-lib-source").GetAttribute("value")));
        // The fields now hold the saved source, so Escape closes the window without a question.
        h.EventBus.Publish(new CloseTopModalEvent("Custom indicators"));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-libs-h")));
    }
}
