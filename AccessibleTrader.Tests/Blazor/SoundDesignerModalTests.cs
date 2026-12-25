using AccessibleTrader.Core.Models;
using AccessibleTrader.Sdk.Models;
using Bunit;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>bUnit coverage for the multi-oscillator Sound Designer modal.</summary>
public class SoundDesignerModalTests
{
    private static IRenderedComponent<AccessibleTrader.BlazorClient.Components.SoundDesignerModal>
        Open(BlazorTestHarness h) =>
        h.OpenModal<AccessibleTrader.BlazorClient.Components.SoundDesignerModal>(
            bus => bus.Publish(new OpenSoundDesignerEvent()));

    [Fact]
    public void SoundDesigner_Opens_RendersDialog()
    {
        using var h = new BlazorTestHarness();

        var cut = Open(h);

        Assert.NotEmpty(cut.FindAll("[role='dialog']"));
        Assert.Contains("Sound Designer", cut.Find("h2#sound-designer-title").TextContent);
    }

    [Fact]
    public void The_update_chime_can_be_given_a_patch()
    {
        using var h = new BlazorTestHarness();

        var cut = Open(h);

        Assert.Single(cut.FindAll("select[aria-label='Patch for Update earcon']"));
    }

    [Fact]
    public void SoundDesigner_AddOscillator_AddsALayerRow()
    {
        using var h = new BlazorTestHarness();
        // Seed one patch so it opens selected and the Oscillators editor renders.
        var patch = new SoundPatch { Name = "Bell" };
        h.SoundPatchLibrary.GetPatches().Returns(_ => new List<SoundPatch> { patch });
        h.SoundPatchLibrary.GetPatch(patch.Id).Returns(patch);

        var cut = Open(h);

        int before = cut.FindAll("select[id^='sd-wave-']").Count;
        Assert.True(before >= 1, "the selected patch should render an initial oscillator layer");

        cut.FindAll("button").First(b => b.TextContent.Contains("Add Oscillator")).Click();

        // WaitForAssertion: the added layer renders after Click() returns on a slow runner.
        cut.WaitForAssertion(() =>
            Assert.Equal(before + 1, cut.FindAll("select[id^='sd-wave-']").Count));
    }

    [Fact]
    public void Escape_removes_the_dialog_from_the_dom()
    {
        // Regression: Close() set _isVisible = false but never triggered a render, so
        // the user heard "dialog closed" while the dialog stayed in the DOM and the Tab
        // order — and single-letter chart commands fired into the patch editor because
        // the keyboard-scope gate believed no modal was open. Converted to ModalBase,
        // whose CloseModal() renders; this pins the visible half of that contract.
        using var h = new BlazorTestHarness();
        var cut = Open(h);
        Assert.NotEmpty(cut.FindAll("[role='dialog']"));

        // CommandDispatcher publishes this on Escape, naming the topmost modal.
        cut.InvokeAsync(() => h.EventBus.Publish(new CloseTopModalEvent("Sound designer")));

        // WaitForAssertion: InvokeAsync returns a Task that this test does not await, so
        // the close render settles after the call returns. Asserting synchronously passed
        // locally and failed on a starved CI runner (2026-08-24).
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog']")));
    }
}
