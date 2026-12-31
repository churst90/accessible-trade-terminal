using System.Collections.Immutable;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Cmp = AccessibleTrader.BlazorClient.Components;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// What the chrome offers on a linked tab (docs/SHARED_CHARTS_DESIGN.md). A read-only shared tab
/// has no toolbar and no way to add to the chart; a helper's remote tab keeps only the buttons
/// whose command reaches the other person's chart or just shows them something. Every button is
/// tied to a command, so a new one cannot slip past the rule.
/// </summary>
public sealed class LinkedTabToolbarTests
{
    private static readonly TabLink Viewer = new(TabLinkRole.SharedViewer, "abc123", "Cody");
    private static readonly TabLink Remote = new(TabLinkRole.RemoteHelper, "sess1", "Sam");

    private static WorkspaceState State(TabLink? link)
    {
        var config = new SeriesConfig { Id = "candles", Name = "Candles" };
        return WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
            ActiveSeries = ImmutableList.Create(new ChartSeries(config, new SeriesDataBuffer { SeriesId = "candles" })),
            FocusedSeriesId = "candles",
            CurrentDataShape = ProviderDataShape.Ohlcv,
            ActiveTabLink = link,
        };
    }

    private static BlazorTestHarness Harness(TabLink? link)
    {
        var h = new BlazorTestHarness();
        h.Ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        h.WorkspaceStore.State.Returns(_ => State(link));
        return h;
    }

    private static string[] ButtonNames(IRenderedComponent<Cmp.Toolbar> cut) =>
        cut.FindAll("nav.toolbar button").Select(b => b.GetAttribute("aria-label") ?? b.TextContent.Trim()).ToArray();

    [Fact]
    public void A_read_only_shared_tab_renders_no_toolbar_at_all()
    {
        using var h = Harness(Viewer);
        var cut = h.Ctx.RenderComponent<Cmp.Toolbar>();
        Assert.Empty(cut.FindAll("nav.toolbar"));
        Assert.Empty(cut.FindAll("select"));
    }

    [Fact]
    public void Focus_goes_to_the_chart_when_the_toolbar_leaves_and_only_when_nothing_holds_it()
    {
        using var h = Harness(Viewer);
        h.Ctx.RenderComponent<Cmp.Toolbar>();
        Assert.Contains(h.Ctx.JSInterop.Invocations,
            i => i.Identifier == "accessibleTrader.focusElementIfIdle" && (string?)i.Arguments[0] == "chart-interact-zone");
    }

    [Fact]
    public void Focus_returns_to_the_chart_when_a_tab_turns_remote_and_its_buttons_go()
    {
        TabLink? link = null;
        using var h = new BlazorTestHarness();
        h.Ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        h.WorkspaceStore.State.Returns(_ => State(link));
        var toolbar = h.Ctx.RenderComponent<Cmp.Toolbar>();
        var bar = h.Ctx.RenderComponent<Cmp.IndicatorBar>();
        Assert.DoesNotContain(h.Ctx.JSInterop.Invocations, i => i.Identifier == "accessibleTrader.focusElementIfIdle");
        link = Remote;
        toolbar.Render();
        bar.Render();
        // One call from each bar: both lost buttons the user may have been on.
        Assert.Equal(2, h.Ctx.JSInterop.Invocations.Count(
            i => i.Identifier == "accessibleTrader.focusElementIfIdle" && (string?)i.Arguments[0] == "chart-interact-zone"));
        toolbar.Render();
        bar.Render();
        Assert.Equal(2, h.Ctx.JSInterop.Invocations.Count(i => i.Identifier == "accessibleTrader.focusElementIfIdle"));
    }

    [Fact]
    public void The_own_tab_keeps_its_toolbar_and_moves_no_focus()
    {
        using var h = Harness(null);
        var cut = h.Ctx.RenderComponent<Cmp.Toolbar>();
        Assert.NotEmpty(cut.FindAll("nav.toolbar"));
        Assert.DoesNotContain(h.Ctx.JSInterop.Invocations, i => i.Identifier == "accessibleTrader.focusElementIfIdle");
        var names = ButtonNames(cut);
        Assert.Contains(names, n => n.Contains("Settings"));
        Assert.Contains(names, n => n.Contains("Order book"));
    }

    [Fact]
    public void A_remote_tab_drops_every_button_the_helper_may_not_use_and_keeps_the_rest()
    {
        using var h = Harness(Remote);
        var cut = h.Ctx.RenderComponent<Cmp.Toolbar>();
        var names = ButtonNames(cut);
        foreach (var gone in new[] { "Settings", "API keys", "Sound designer", "Order book", "Watch lists", "Trade journal",
                                     "Save workspace", "Load workspace", "Save indicator template" })
            Assert.DoesNotContain(names, n => n.Contains(gone, StringComparison.OrdinalIgnoreCase));
        foreach (var kept in new[] { "Object tree", "Market events", "Levels", "Help", "Pan left", "Zoom in", "Replay",
                                     "Load chart" })
            Assert.Contains(names, n => n.Contains(kept, StringComparison.OrdinalIgnoreCase));
        // The templates live on the indicator bar: Apply reaches the other person's chart, Save is theirs.
        var bar = h.Ctx.RenderComponent<Cmp.IndicatorBar>().FindAll("button").Select(b => b.TextContent.Trim()).ToArray();
        Assert.Contains(bar, n => n.Contains("Apply indicator template"));
        Assert.DoesNotContain(bar, n => n.Contains("Save indicator template"));
        // The chart type and scale lists and the symbol cascade stay: they change the other person's chart.
        Assert.NotEmpty(cut.FindAll("#chart-type-select"));
        Assert.NotEmpty(cut.FindAll("#price-scale-select"));
        Assert.NotEmpty(cut.FindAll("#symbol-select"));
    }

    [Fact]
    public void No_toolbar_group_is_ever_empty_on_any_tab()
    {
        foreach (var link in new TabLink?[] { null, Remote })
        {
            using var h = Harness(link);
            var cut = h.Ctx.RenderComponent<Cmp.Toolbar>();
            foreach (var g in cut.FindAll("div.toolbar-group"))
                Assert.True(g.QuerySelectorAll("button, select, input").Length > 0,
                    $"an empty toolbar-group on {link?.Role.ToString() ?? "an own tab"}: {g.OuterHtml}");
        }
    }

    [Fact]
    public void The_indicator_bar_drops_Add_Indicators_and_Drawings_on_a_read_only_tab_and_Indicators_on_a_remote_one()
    {
        using (var h = Harness(null))
        {
            var cut = h.Ctx.RenderComponent<Cmp.IndicatorBar>();
            Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Add"));
            Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Indicators"));
            Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Drawings"));
        }
        using (var h = Harness(Viewer))
        {
            var cut = h.Ctx.RenderComponent<Cmp.IndicatorBar>();
            Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Add"));
            Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Indicators"));
            Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Drawings"));
            Assert.NotEmpty(cut.FindAll("select"));   // reading the list of what is on the chart stays
        }
        using (var h = Harness(Remote))
        {
            var cut = h.Ctx.RenderComponent<Cmp.IndicatorBar>();
            Assert.Contains(cut.FindAll("button"), b => b.TextContent.Contains("Add"));
            Assert.DoesNotContain(cut.FindAll("button"), b => b.TextContent.Contains("Indicators"));
        }
    }

    [Fact]
    public void The_touch_bar_has_no_place_drawing_point_button_on_a_read_only_tab()
    {
        using var h = Harness(Viewer);
        h.Ctx.Services.AddSingleton(Substitute.For<INavigationEngine>());
        h.Ctx.JSInterop.Setup<bool>("accessibleTrader.isTouchCapable").SetResult(true);
        var cut = h.Ctx.RenderComponent<Cmp.TouchNavBar>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("nav[aria-label='Touch navigation']")));
        Assert.Empty(cut.FindAll("button[aria-label='Place drawing point']"));
        Assert.NotEmpty(cut.FindAll("button[aria-label='Next bar']"));
    }

    // ── the guard: every toolbar button is tied to a command ────────────────────────────

    private static string ComponentSource(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "AccessibleTrader.slnx"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir!.FullName, "AccessibleTrader.BlazorClient.Components", file));
    }

    [Theory]
    [InlineData("Toolbar.razor")]
    [InlineData("IndicatorBar.razor")]
    public void Every_toolbar_button_sits_inside_an_Allows_check_for_a_filed_command(string file)
    {
        string src = ComponentSource(file);
        // Only the Toolbar's own buttons; the indicator bar's per-series Hide/Mute and Focus mode are the
        // person's own and listed as the exceptions.
        var exceptions = file == "IndicatorBar.razor"
            ? new[] { "_focusedSeries", "focus-mode" } : Array.Empty<string>();
        var buttons = Regex.Matches(src, @"<ToolbarIconButton\b[^>]*?Icon=""([^""]*)""", RegexOptions.Singleline)
            .Select(m => m.Index).ToList();
        Assert.True(file != "Toolbar.razor" || buttons.Count >= 25, "the scan found too few buttons to mean anything");
        var unguarded = new List<string>();
        foreach (var at in buttons)
        {
            string tag = src.Substring(at, Math.Min(400, src.Length - at));
            string icon = Regex.Match(tag, @"Icon=""([^""]*)""").Groups[1].Value;
            if (exceptions.Any(e => tag.Contains(e))) continue;
            string before = src.Substring(Math.Max(0, at - 2000), Math.Min(2000, at));
            // The nearest Allows(...) before the button must come after the previous button's end.
            int prev = before.LastIndexOf("/>", StringComparison.Ordinal);
            string window = prev >= 0 ? before.Substring(prev) : before;
            var m = Regex.Match(window, @"Allows\(SystemCommand\.(\w+)\)");
            if (!m.Success) { unguarded.Add(tag.Substring(0, Math.Min(90, tag.Length)).ReplaceLineEndings(" ")); continue; }
            Assert.True(Enum.TryParse<SystemCommand>(m.Groups[1].Value, out var cmd), m.Groups[1].Value);
            Assert.NotNull(LinkedTabCommands.Access(cmd));
        }
        Assert.True(unguarded.Count == 0,
            "These buttons are not inside an Allows(SystemCommand.X) check, so a linked tab would show them: "
            + string.Join(" | ", unguarded));
    }

    [Fact]
    public void Deposit_and_Withdraw_are_filed_as_not_on_a_remote_tab()
    {
        Assert.Equal(LinkedTabAccess.NotOnRemote, LinkedTabCommands.Access(SystemCommand.OpenWallet));
        Assert.Equal(LinkedTabAccess.NotOnRemote, LinkedTabCommands.Access(SystemCommand.OpenWithdraw));
        Assert.NotNull(LinkedTabCommands.Refusal(SystemCommand.OpenWallet, Remote));
        Assert.Null(LinkedTabCommands.Refusal(SystemCommand.OpenWallet, Viewer));
    }

    // ── dialogs and callers that used to speak success after a refusal ────────────────

    private static BlazorTestHarness ViewerWithIndicator(List<string> said)
    {
        var h = Harness(null);
        var sma = new ChartSeries(new SeriesConfig { Id = "sma", Name = "SMA", FriendlyName = "SMA 20", IndicatorCode = "SMA" },
            new SeriesDataBuffer { SeriesId = "sma" });
        var state = State(Viewer) with { ActiveSeries = State(Viewer).ActiveSeries.Add(sma), FocusedSeriesId = "sma" };
        h.WorkspaceStore.State.Returns(_ => state);
        h.EventBus.Subscribe<FeedbackRequestEvent>(f => said.Add(f.Message ?? ""));
        h.EventBus.Subscribe<AnnouncementEvent>(a => said.Add(a.Message));
        return h;
    }

    [Fact]
    public void The_object_tree_still_opens_to_read_but_its_Delete_removes_nothing_and_says_so_without_saying_removed()
    {
        var said = new List<string>();
        using var h = ViewerWithIndicator(said);
        var cut = h.OpenModal<Cmp.ObjectTreeModal>(bus => bus.Publish(new OpenObjectTreeEvent()));
        var del = cut.FindAll("button").First(b => b.GetAttribute("aria-label") == "Delete SMA 20");
        del.Click();
        h.WorkspaceStore.DidNotReceive().Dispatch(Arg.Any<RemoveSeriesAction>());
        Assert.DoesNotContain(said, m => m.Contains("removed"));
        Assert.Contains(said, m => m.StartsWith("Read only. This is Cody's chart."));
    }

    [Fact]
    public void The_dialogs_that_only_edit_refuse_at_open_on_a_read_only_tab()
    {
        var said = new List<string>();
        using var h = ViewerWithIndicator(said);
        var props = h.Ctx.RenderComponent<Cmp.PropertiesModal>();
        var add = h.Ctx.RenderComponent<Cmp.AddIndicatorModal>();
        var draw = h.Ctx.RenderComponent<Cmp.DrawingToolsModal>();
        h.IndicatorTemplates.GetAvailable().Returns(new List<string>());
        var tmpl = h.Ctx.RenderComponent<Cmp.ApplyIndicatorTemplateModal>();
        var brick = h.Ctx.RenderComponent<Cmp.ChartTypeSettingsModal>();
        h.EventBus.Publish(new OpenPropertiesEvent("sma"));
        h.EventBus.Publish(new OpenAddIndicatorEvent());
        h.EventBus.Publish(new OpenDrawingToolsEvent());
        h.EventBus.Publish(new OpenApplyIndicatorTemplateEvent());
        h.EventBus.Publish(new OpenChartTypeSettingsEvent());
        foreach (var c in new IRenderedFragment[] { props, add, draw, tmpl, brick })
            Assert.Empty(c.FindAll("[role=dialog]"));
        Assert.Contains(said, m => m.StartsWith("Read only. This is Cody's chart."));
    }

    [Fact]
    public void The_chart_context_menu_removes_nothing_on_a_read_only_tab_and_never_says_removed()
    {
        var said = new List<string>();
        using var h = ViewerWithIndicator(said);
        h.Ctx.Services.AddSingleton(new AccessibleTrader.BlazorClient.Services.ChartHoverTracker(
            new AccessibleTrader.BlazorClient.Services.BlazorInputService(), h.WorkspaceStore));
        int deletes = 0, hides = 0, props = 0;
        using var s1 = h.EventBus.Subscribe<DeleteSeriesEvent>(_ => deletes++);
        using var s2 = h.EventBus.Subscribe<ToggleHideEvent>(_ => hides++);
        using var s3 = h.EventBus.Subscribe<OpenPropertiesEvent>(_ => props++);
        var cut = h.OpenModal<Cmp.ChartContextMenu>(bus => bus.Publish(new OpenChartContextMenuEvent(100, 100, 42)));
        foreach (var label in new[] { "Remove", "Hide", "Properties" })
        {
            cut.FindAll("button").First(b => b.TextContent.Contains("SMA 20")).Click();
            cut.FindAll("button").First(b => b.TextContent.Trim() == label).Click();
            if (cut.FindAll("[role=menu]").Count == 0)
                cut = h.OpenModal<Cmp.ChartContextMenu>(bus => bus.Publish(new OpenChartContextMenuEvent(100, 100, 42)));
        }
        Assert.Equal(0, deletes + hides + props);
        h.SpeechRouter.DidNotReceive().Speak(Arg.Is<string>(m => m.Contains("removed")),
            Arg.Any<bool>(), Arg.Any<AccessibleTrader.Core.Services.Accessibility.SpeechChannel>());
        Assert.Contains(said, m => m.StartsWith("Read only. This is Cody's chart."));
    }
}
