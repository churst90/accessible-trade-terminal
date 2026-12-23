using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using Bunit;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

// In the browser Escape never reaches a component's own @onkeydown first: keyboard.js listens on the
// window and sends it to the dispatcher, which closes the top modal ("Custom indicators"). So the panel's
// inner layers (the log, an armed delete) must be backed out of through CloseTopModalEvent, the
// SettingsModal way, or one Escape throws the whole panel away. These tests press Escape the way the
// browser does: through the dispatcher.
public class PinePanelEscapeTests
{
    private const string Good = "//@version=6\nindicator(\"Tiny Test\")\nplot(close, \"Close\")\n";

    private static void SeedChart(BlazorTestHarness h)
    {
        var state = WorkspaceState.Initial with { Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h") };
        h.WorkspaceStore.State.Returns(_ => state);
    }

    private static CommandDispatcher Dispatcher(BlazorTestHarness h, ModalStack stack) =>
        new(h.EventBus, Substitute.For<INavigationEngine>(), h.WorkspaceStore,
            Substitute.For<IBarDetailService>(), new IndicatorCrossingEngine(h.WorkspaceStore, h.EventBus),
            modalStack: stack);

    [Fact]
    public void Escape_in_the_log_closes_the_log_and_not_the_panel()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        using var stack = new ModalStack(h.EventBus);
        using var dispatcher = Dispatcher(h, stack);
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(
            bus => bus.Publish(new OpenCustomScriptsEvent()));
        cut.Find("#pine-view-log").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-log")));

        cut.InvokeAsync(() => dispatcher.Dispatch(SystemCommand.CloseModal));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-log")));
        Assert.NotEmpty(cut.FindAll("[data-modal-name='Custom indicators']"));
        Assert.Equal("Custom indicators", stack.Top);
        h.WaitForFocus("pine-view-log");

        cut.InvokeAsync(() => dispatcher.Dispatch(SystemCommand.CloseModal));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog']")));
    }

    [Fact]
    public void Escape_with_delete_armed_cancels_the_delete_and_not_the_panel()
    {
        using var h = new BlazorTestHarness();
        SeedChart(h);
        h.PineLibrary.Add(Good);
        using var stack = new ModalStack(h.EventBus);
        using var dispatcher = Dispatcher(h, stack);
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(
            bus => bus.Publish(new OpenCustomScriptsEvent()));
        var feedback = new List<FeedbackRequestEvent>();
        h.EventBus.Subscribe<FeedbackRequestEvent>(feedback.Add);
        cut.Find("#pine-open").Click();
        cut.WaitForAssertion(() => Assert.Contains(feedback, f => (f.Message ?? "").Contains("Opened Tiny Test")));
        cut.Find("#pine-delete").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-delete-confirm")));

        cut.InvokeAsync(() => dispatcher.Dispatch(SystemCommand.CloseModal));

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("#pine-delete-confirm")));
        Assert.NotEmpty(cut.FindAll("[data-modal-name='Custom indicators']"));
        Assert.Single(h.PineLibrary.Scripts);
        Assert.Equal("Cancelled. Tiny Test was not deleted.", feedback.Last().Message);
        h.WaitForFocus("pine-delete");
    }
}
