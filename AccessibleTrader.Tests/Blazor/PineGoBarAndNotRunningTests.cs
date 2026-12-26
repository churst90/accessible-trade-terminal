using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.GoBar;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using Bunit;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

public class PineGoBarAndNotRunningTests
{
    private const string Good = "//@version=6\nindicator(\"Tiny Test\")\nplot(close, \"Close\")\n";
    private const string WithInputs = "//@version=6\nindicator(\"Inputs Test\")\nlen = input.int(14, \"Length\", confirm=true)\nplot(ta.sma(close, len), \"Avg\")\n";

    private static ChartSeries Series(BlazorTestHarness h, string name, string code, bool notRunning = false)
    {
        var config = new SeriesConfig
        {
            Id = "pine-series", Name = name, FriendlyName = name, IndicatorCode = code,
        };
        var data = new SeriesDataBuffer { SeriesId = "pine-series", ScriptNotRunning = notRunning };
        var series = new ChartSeries(config, data);
        var state = WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
            ActiveSeries = ImmutableList.Create(series),
            FocusedSeriesId = series.Id,
        };
        h.WorkspaceStore.State.Returns(_ => state);
        return series;
    }

    private static CommandDispatcher Dispatcher(BlazorTestHarness h, ModalStack stack) =>
        new(h.EventBus, Substitute.For<INavigationEngine>(), h.WorkspaceStore,
            Substitute.For<IBarDetailService>(), new IndicatorCrossingEngine(h.WorkspaceStore, h.EventBus),
            modalStack: stack);

    [Fact]
    public void Go_bar_PINE_entry_opens_the_Pine_Script_panel_and_SCR_no_longer_owns_pine()
    {
        var pine = GoBarRegistry.All.Single(e => e.Codes.Contains("PINE"));
        Assert.Equal(SystemCommand.OpenPineScript, pine.Command);
        Assert.Equal("Open the Pine Script panel", pine.Name);
        Assert.Contains("pine", pine.Aliases);
        Assert.Contains("pine script", pine.Aliases);
        Assert.Contains("paste pine", pine.Aliases);

        var scr = GoBarRegistry.All.Single(e => e.Codes.Contains("SCR"));
        Assert.DoesNotContain(scr.Aliases, w => string.Equals(w, "pine", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Dispatching_PINE_publishes_the_panel_event_with_the_pine_tab()
    {
        using var h = new BlazorTestHarness();
        using var stack = new ModalStack(h.EventBus);
        using var dispatcher = Dispatcher(h, stack);
        var events = new List<OpenCustomScriptsEvent>();
        h.EventBus.Subscribe<OpenCustomScriptsEvent>(events.Add);

        dispatcher.DispatchFromGoBar(SystemCommand.OpenPineScript);

        var ev = Assert.Single(events);
        Assert.Equal("pine", ev.Tab);
    }

    [Fact]
    public async Task PINE_event_on_an_open_panel_switches_to_Pine_tab_and_focuses_source_not_title()
    {
        using var h = new BlazorTestHarness();
        Series(h, "Candles", "");
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(
            bus => bus.Publish(new OpenCustomScriptsEvent()));
        // Opening moves focus a turn or two later, to the source of whichever tab is showing by then. Wait
        // for it: under load it landed after the tab change below, on the Pine source (2026-12-26). The
        // waits are on the wall clock: no render follows a focus call (BlazorTestHarness.WaitForFocus).
        h.WaitForFocus("pine-source");
        await cut.InvokeAsync(() => cut.Find("#cs-tab").Click());
        Assert.Equal("true", cut.Find("#cs-tab").GetAttribute("aria-selected"));
        int before = h.FocusedElementIds.Count;

        await cut.InvokeAsync(() => h.EventBus.Publish(new OpenCustomScriptsEvent("pine")));

        cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("#pine-tab").GetAttribute("aria-selected")));
        Assert.True(SpinWait.SpinUntil(() => h.FocusedElementIds.Skip(before).LastOrDefault() == "pine-source", TimeSpan.FromSeconds(10)),
            "Sent after the event: " + string.Join(", ", h.FocusedElementIds.Skip(before)));
    }

    [Fact]
    public void Escape_closes_only_the_confirm_dialog_first_and_then_the_panel()
    {
        using var h = new BlazorTestHarness();
        Series(h, "Candles", "");
        using var stack = new ModalStack(h.EventBus);
        using var dispatcher = Dispatcher(h, stack);
        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(
            bus => bus.Publish(new OpenCustomScriptsEvent()));
        cut.Find("#pine-source").Input(WithInputs);
        cut.Find("#pine-check").Click();
        cut.Find("#pine-add").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        Assert.Equal("Set Pine inputs", stack.Top);

        dispatcher.Dispatch(SystemCommand.CloseModal);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-modal-name='Set Pine inputs']")));
        Assert.NotEmpty(cut.FindAll("[data-modal-name='Custom indicators']"));
        Assert.Equal("Custom indicators", stack.Top);

        dispatcher.Dispatch(SystemCommand.CloseModal);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("#pine-unsaved-box")));
        cut.Find("#pine-unsaved-discard").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[role='dialog']")));
        Assert.False(stack.IsAnyOpen);
    }

    [Fact]
    public void IndicatorBar_series_option_shows_not_running()
    {
        using var h = new BlazorTestHarness();
        Series(h, "Broken Pine", "PINE_gone", notRunning: true);

        var cut = h.Ctx.RenderComponent<AccessibleTrader.BlazorClient.Components.IndicatorBar>();

        cut.WaitForAssertion(() => Assert.Contains("Broken Pine (not running)",
            cut.Find("select").TextContent));
    }

    [Fact]
    public void ObjectTree_shows_not_running_after_the_name_and_in_its_label()
    {
        using var h = new BlazorTestHarness();
        Series(h, "Broken Pine", "PINE_gone", notRunning: true);

        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.ObjectTreeModal>(
            bus => bus.Publish(new OpenObjectTreeEvent()));

        var name = cut.Find(".series-name");
        Assert.Contains("Broken Pine (not running)", name.TextContent);
        var row = name.Closest("[role='treeitem']")!;
        Assert.Contains("not running", row.GetAttribute("aria-label"));
    }

    [Fact]
    public void Properties_has_not_running_paragraph_first_in_describedby()
    {
        using var h = new BlazorTestHarness();
        var series = Series(h, "Broken Pine", "PINE_gone", notRunning: true);

        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.PropertiesModal>(
            bus => bus.Publish(new OpenPropertiesEvent(series.Id)));

        var note = cut.Find("#props-not-running");
        Assert.Equal("Not running: the script is not in your imported scripts.", note.TextContent);
        var dialog = cut.Find("[role='dialog']");
        Assert.Equal("props-not-running", dialog.GetAttribute("aria-describedby")?.Split(' ')[0]);
    }

    [Fact]
    public void Not_running_list_entry_says_not_running_and_gates_row_add_with_reason()
    {
        using var h = new BlazorTestHarness();
        Series(h, "Candles", "");
        h.SeedPineStore(new[]
        {
            new PineScriptRecord("BROKEN1", "Broken Pine",
                "//@version=6\nindicator(\"Broken Pine\")\nplot(\n",
                DateTime.UtcNow, DateTime.UtcNow),
        });
        h.PineLibrary.LoadAtStartup();
        Assert.Single(h.PineLibrary.Scripts);

        var cut = h.OpenModal<AccessibleTrader.BlazorClient.Components.CustomScriptsModal>(
            bus => bus.Publish(new OpenCustomScriptsEvent()));

        var option = cut.Find("[role='option']");
        Assert.Contains("Broken Pine", option.TextContent);
        Assert.Contains("not running", option.TextContent);
        Assert.Contains("Broken Pine, not running, not on a chart", option.TextContent);
        Assert.Equal("Saved Pine indicators", cut.Find("[role='listbox']").GetAttribute("aria-label"));
    }
}
