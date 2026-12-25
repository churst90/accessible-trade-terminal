using AccessibleTrader.Core.Services.Strategies;
using AccessibleTrader.Core.Strategies.Outline;
using Bunit;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// The Export fieldset on the Builder tab. No clipboard or download runs here: the JS calls are
/// read off bUnit's JSInterop log, and nothing was heard through a screen reader.
/// </summary>
public class StrategiesExportTests
{
    private static StrategiesOutlineEditorTests.Rig Open(params StrategyOutline[] o) => StrategiesOutlineEditorTests.Open(o);

    private static string Exported(StrategiesOutlineEditorTests.Rig r) =>
        r.Cut.Find("#strategy-export-text").TextContent;

    [Fact]
    public void Export_selected_makes_a_file_that_imports_back_with_the_same_outline()
    {
        var o = StrategiesOutlineEditorTests.Fixture();
        var r = Open(o);
        r.Cut.Find("#strategies-export-selected").Click();
        string text = Exported(r);

        var bundle = StrategyBundleService.Read(text, out var err);
        Assert.Null(err);
        var back = Assert.Single(bundle!.Outlines!);
        Assert.Equal(o.Id, back.Id);
        Assert.Equal(OutlineSentences.Summary(o), OutlineSentences.Summary(back));
        Assert.Equal(o.Conditions.Select(c => c.Name), back.Conditions.Select(c => c.Name));

        // And through the real import path, into empty libraries.
        var lib = new StrategiesModalTests.StubLibrary();
        var outlines = new StrategiesModalTests.StubOutlines(lib);
        var result = StrategyBundleService.Import(text, lib, outlines);
        Assert.True(outlines.Saved.ContainsKey(o.Id), result.Describe());
    }

    [Fact]
    public void Export_selected_with_nothing_chosen_says_so_and_makes_no_file()
    {
        // Deleting the chosen one clears the choice and leaves the other saved.
        var r2 = Open(StrategiesOutlineEditorTests.Fixture("o.a", "A"), StrategiesOutlineEditorTests.Fixture("o.b", "B"));
        r2.Cut.Find("#strategies-delete").Click();
        r2.Cut.Find("#strategies-delete-confirm").Click();    // selection is cleared, one strategy remains
        r2.Cut.Find("#strategies-export-selected").Click();
        Assert.Contains("Choose a strategy first.", r2.Spoken);
        Assert.Empty(r2.Cut.FindAll("#strategy-export-text"));
    }

    [Fact]
    public void Both_export_buttons_say_there_is_nothing_to_export_when_nothing_is_saved()
    {
        var r = Open();
        r.Cut.Find("#strategies-delete").Click();
        r.Cut.Find("#strategies-delete-confirm").Click();
        r.Cut.Find("#strategies-export-selected").Click();
        r.Cut.Find("#strategies-export-all").Click();
        Assert.Equal(2, r.Spoken.Count(x => x == "There are no saved strategies to export."));
        Assert.Empty(r.Cut.FindAll("#strategy-export-text"));
    }

    [Fact]
    public void Export_all_holds_every_saved_strategy_and_says_how_many()
    {
        var r = Open(StrategiesOutlineEditorTests.Fixture("o.a", "A"), StrategiesOutlineEditorTests.Fixture("o.b", "B"));
        r.Cut.Find("#strategies-export-all").Click();
        var bundle = StrategyBundleService.Read(Exported(r), out _);
        Assert.Equal(new[] { "o.a", "o.b" }, bundle!.Outlines!.Select(x => x.Id).OrderBy(x => x));
        r.Cut.WaitForAssertion(() => Assert.Contains("Exported 2 strategies. The file text is in the box below. Choose Copy or Save as file.", r.Spoken));
        r.Cut.WaitForAssertion(() => Assert.Equal("strategy-export-text", StrategiesOutlineEditorTests.Focused(r).Last()));
    }

    [Fact]
    public void A_dirty_editor_asks_before_exporting_and_exports_the_saved_version_after_Discard()
    {
        var o = StrategiesOutlineEditorTests.Fixture();
        var r = Open(o);
        StrategiesOutlineEditorTests.Key(r, "#outline-list-Conditions", "ArrowDown", alt: true);   // unsaved edit
        r.Cut.Find("#strategies-export-selected").Click();
        Assert.NotEmpty(r.Cut.FindAll("#strategies-unsaved-question"));
        Assert.Empty(r.Cut.FindAll("#strategy-export-text"));
        Assert.Contains(r.Spoken, x => x.Contains("has unsaved changes") && x.Contains("exporting it"));
        r.Cut.Find("#strategies-unsaved-discard").Click();
        r.Cut.WaitForAssertion(() => Assert.NotEmpty(r.Cut.FindAll("#strategy-export-text")));
        var back = StrategyBundleService.Read(Exported(r), out _)!.Outlines!.Single();
        Assert.Equal(o.Conditions.Select(c => c.Name), back.Conditions.Select(c => c.Name));   // the saved order, not the moved one
    }

    [Fact]
    public void The_output_box_is_labelled_read_only_and_tied_to_the_hint_and_appears_only_after_an_export()
    {
        var r = Open(StrategiesOutlineEditorTests.Fixture());
        Assert.Empty(r.Cut.FindAll("#strategy-export-text"));
        Assert.Empty(r.Cut.FindAll("#strategy-export-copy"));
        Assert.Contains("Export makes a strategy file you can paste into another copy of this app. The file holds the saved version of the strategy.",
            r.Cut.Find("#strategy-export-hint").TextContent);
        r.Cut.Find("#strategies-export-selected").Click();
        var box = r.Cut.Find("#strategy-export-text");
        Assert.NotNull(box.GetAttribute("readonly"));
        Assert.Equal("strategy-export-hint", box.GetAttribute("aria-describedby"));
        Assert.StartsWith("Exported strategy file", r.Cut.Find("label[for=strategy-export-text]").TextContent.Trim());
    }

    [Fact]
    public void Copy_and_Save_call_the_browser_and_say_what_happened()
    {
        var r = Open(StrategiesOutlineEditorTests.Fixture("o.one", "Outline one"));
        r.Cut.Find("#strategies-export-selected").Click();
        string text = Exported(r);
        r.Ctx.JSInterop.SetupVoid("navigator.clipboard.writeText", _ => true).SetVoidResult();
        r.Ctx.JSInterop.SetupVoid("accessibleTrader.downloadBlob", _ => true).SetVoidResult();
        r.Cut.Find("#strategy-export-copy").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Copied to the clipboard.", r.Spoken));
        Assert.Contains(r.Ctx.JSInterop.Invocations, i => i.Identifier == "navigator.clipboard.writeText" && (string)i.Arguments[0]! == text);
        r.Cut.Find("#strategy-export-save").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Saved as strategy-outline-one.json.", r.Spoken));
        var save = r.Ctx.JSInterop.Invocations.Last(i => i.Identifier == "accessibleTrader.downloadBlob");
        Assert.Equal("strategy-outline-one.json", save.Arguments[0]);
        Assert.Equal(text, System.Text.Encoding.UTF8.GetString(Convert.FromBase64String((string)save.Arguments[1]!)));
        Assert.Equal("application/json", save.Arguments[2]);
    }

    [Fact]
    public void A_failed_copy_tells_the_user_to_copy_by_hand()
    {
        var r = Open(StrategiesOutlineEditorTests.Fixture());
        r.Cut.Find("#strategies-export-selected").Click();
        r.Ctx.JSInterop.SetupVoid("navigator.clipboard.writeText", _ => true).SetException(new InvalidOperationException("no clipboard"));
        r.Cut.Find("#strategy-export-copy").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains("Could not copy. Select the text in the box and copy it yourself.", r.Spoken));
    }

    [Fact]
    public void Export_all_names_the_file_by_date()
    {
        var r = Open(StrategiesOutlineEditorTests.Fixture());
        r.Cut.Find("#strategies-export-all").Click();
        r.Ctx.JSInterop.SetupVoid("accessibleTrader.downloadBlob", _ => true).SetVoidResult();
        r.Cut.Find("#strategy-export-save").Click();
        r.Cut.WaitForAssertion(() => Assert.Contains(r.Spoken, x => x.StartsWith("Saved as strategies-") && x.EndsWith(".json.")));
        string name = (string)r.Ctx.JSInterop.Invocations.Last(i => i.Identifier == "accessibleTrader.downloadBlob").Arguments[0]!;
        Assert.Matches(@"^strategies-\d{4}-\d{2}-\d{2}\.json$", name);
    }
}
