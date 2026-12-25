using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Analysis;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Roving tabindex on the tab rows of the six windows that lacked it (2026-12-25): exactly one tab
/// is a Tab stop and it is the selected one, so Tab crosses the row once and the arrow keys move
/// between tabs. Also pins the two defects found in review: B1 (controls inside the tablist let
/// arrow keys switch tabs) and B2 (focus moved before the new tab was selected).
/// </summary>
public class RovingTabsTests
{
    private static void ExactlyOneStopAndItIsTheSelectedTab<T>(IRenderedComponent<T> cut, string? expectedStopId = null)
        where T : Microsoft.AspNetCore.Components.IComponent
    {
        var tabs = cut.FindAll("[role=tab]");
        Assert.NotEmpty(tabs);
        Assert.All(tabs, t => Assert.NotNull(t.GetAttribute("tabindex")));
        var stops = tabs.Where(t => t.GetAttribute("tabindex") == "0").ToList();
        Assert.Single(stops);
        Assert.All(tabs.Where(t => t.GetAttribute("tabindex") != "0"), t => Assert.Equal("-1", t.GetAttribute("tabindex")));
        if (expectedStopId != null) Assert.Equal(expectedStopId, stops[0].Id);
        else Assert.Equal("true", stops[0].GetAttribute("aria-selected"));
    }

    private static readonly KeyboardEventArgs Right = new() { Key = "ArrowRight" };

    /// <summary>Wraps the JS runtime so a focusElement call can look at the page at that moment.</summary>
    private sealed class FocusSpy : IJSRuntime
    {
        private readonly IJSRuntime _inner;
        private readonly Action<string> _onFocus;
        public FocusSpy(IJSRuntime inner, Action<string> onFocus) { _inner = inner; _onFocus = onFocus; }
        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args)
        {
            if (identifier == "accessibleTrader.focusElement" && args is { Length: > 0 }) _onFocus(args[0]?.ToString() ?? "");
            return _inner.InvokeAsync<T>(identifier, args);
        }
        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "accessibleTrader.focusElement" && args is { Length: > 0 }) _onFocus(args[0]?.ToString() ?? "");
            return _inner.InvokeAsync<T>(identifier, cancellationToken, args);
        }
    }

    // ── StrategiesModal ────────────────────────────────────────────────────

    private static IRenderedComponent<StrategiesModal> OpenStrategy(BlazorTestHarness h, bool custom)
    {
        h.Ctx.Services.AddSingleton(new DemoPolicy(custom ? HostMode.Full : HostMode.Hosted));
        return h.OpenModal<StrategiesModal>(b => b.Publish(new OpenStrategiesEvent()));
    }

    [Theory]
    [InlineData(true, 5)]
    [InlineData(false, 4)]
    public void StrategiesModal_HasOneTabStop_TheSelectedTab(bool custom, int tabCount)
    {
        using var h = new BlazorTestHarness();
        var cut = OpenStrategy(h, custom);
        Assert.Equal(tabCount, cut.FindAll("[role=tab]").Count);
        ExactlyOneStopAndItIsTheSelectedTab(cut, "strategies-tab-builder");

        cut.Find("button#strategies-tab-lab").Click();
        ExactlyOneStopAndItIsTheSelectedTab(cut, "strategies-tab-lab");
    }

    [Fact]
    public void StrategiesModal_WhenTheSelectedKeyIsNotRendered_TheFirstTabIsTheStop()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenStrategy(h, custom: false);
        // "custom" is not a rendered tab in Hosted mode; the row must still have one stop.
        typeof(StrategiesModal).GetField("_activeTab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(cut.Instance, "custom");
        cut.Render();

        var stops = cut.FindAll("[role=tab]").Where(t => t.GetAttribute("tabindex") == "0").ToList();
        Assert.Single(stops);
        Assert.Equal("strategies-tab-builder", stops[0].Id);
    }

    // ── PropertiesModal ──────────────────────────────────────────────────

    [Fact]
    public void PropertiesModal_HasOneTabStop_TheSelectedTab()
    {
        using var h = new BlazorTestHarness();
        ModalCatalog.SeedChartState(h);
        var cut = h.OpenModal<PropertiesModal>(b => b.Publish(new OpenPropertiesEvent(null)));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=tab]")));
        ExactlyOneStopAndItIsTheSelectedTab(cut, "props-tab-general");

        cut.Find("button#props-tab-speech").Click();
        ExactlyOneStopAndItIsTheSelectedTab(cut, "props-tab-speech");
    }

    [Fact]
    public void PropertiesModal_WhenTheSelectedTabIsNotRendered_TheFirstTabIsTheStop()
    {
        using var h = new BlazorTestHarness();
        ModalCatalog.SeedChartState(h);
        var cut = h.OpenModal<PropertiesModal>(b => b.Publish(new OpenPropertiesEvent(null)));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=tab]")));
        // No Advanced tab here; selecting it by key leaves the row with no selected tab.
        typeof(PropertiesModal).GetField("_activeTab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(cut.Instance, "Advanced");
        cut.Render();

        var stops = cut.FindAll("[role=tab]").Where(t => t.GetAttribute("tabindex") == "0").ToList();
        Assert.Single(stops);
        Assert.Equal("props-tab-general", stops[0].Id);
    }

    // ── Watchlist and Level report: one stop, and B2 ─────────────────────

    [Fact]
    public void WatchlistModal_HasOneTabStop_TheSelectedTab()
    {
        using var h = new BlazorTestHarness();
        ModalCatalog.SeedChartState(h);
        var cut = h.OpenModal<WatchlistModal>(b => b.Publish(new OpenWatchlistEvent()));
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[role=tab]").Count));
        ExactlyOneStopAndItIsTheSelectedTab(cut, "watchlist-tab-lists");
    }

    [Fact]
    public void LevelReportModal_HasOneTabStop_TheSelectedTab()
    {
        using var h = new BlazorTestHarness();
        ModalCatalog.SeedChartState(h);
        var cut = h.OpenModal<LevelReportModal>(b => b.Publish(new OpenLevelReportEvent()));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[role=tab]").Count));
        ExactlyOneStopAndItIsTheSelectedTab(cut, "lr-tab-levels");
    }

    /// <summary>B2: the tab focus is sent to is already aria-selected when focus is requested.</summary>
    [Fact]
    public void WatchlistModal_ArrowRight_TabIsSelectedWhenFocusIsRequested()
    {
        using var h = new BlazorTestHarness();
        ModalCatalog.SeedChartState(h);
        var seen = new List<(string Id, string? Selected)>();
        IRenderedComponent<WatchlistModal>? cut = null;
        h.Ctx.Services.AddSingleton<IJSRuntime>(new FocusSpy(h.Ctx.JSInterop.JSRuntime,
            id => { if (id.StartsWith("watchlist-tab-")) seen.Add((id, cut!.Find("#" + id).GetAttribute("aria-selected"))); }));
        cut = h.OpenModal<WatchlistModal>(b => b.Publish(new OpenWatchlistEvent()));
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[role=tab]").Count));

        cut.Find("[role=tablist]").KeyDown(Right);

        cut.WaitForAssertion(() => Assert.NotEmpty(seen));
        Assert.Equal(("watchlist-tab-build", "true"), seen[0]);
        ExactlyOneStopAndItIsTheSelectedTab(cut, "watchlist-tab-build");
    }

    [Fact]
    public void LevelReportModal_ArrowRight_TabIsSelectedWhenFocusIsRequested()
    {
        using var h = new BlazorTestHarness();
        ModalCatalog.SeedChartState(h);
        var seen = new List<(string Id, string? Selected)>();
        IRenderedComponent<LevelReportModal>? cut = null;
        h.Ctx.Services.AddSingleton<IJSRuntime>(new FocusSpy(h.Ctx.JSInterop.JSRuntime,
            id => { if (id.StartsWith("lr-tab-")) seen.Add((id, cut!.Find("#" + id).GetAttribute("aria-selected"))); }));
        cut = h.OpenModal<LevelReportModal>(b => b.Publish(new OpenLevelReportEvent()));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[role=tab]").Count));

        cut.Find("[role=tablist]").KeyDown(Right);

        cut.WaitForAssertion(() => Assert.NotEmpty(seen));
        Assert.Equal(("lr-tab-mas", "true"), seen[0]);
    }

    /// <summary>B1: arrow keys on the Re-measure button or the checkbox no longer reach the tablist.</summary>
    [Fact]
    public void LevelReportModal_ControlsAreOutsideTheTablist()
    {
        using var h = new BlazorTestHarness();
        ModalCatalog.SeedChartState(h);
        var cut = h.OpenModal<LevelReportModal>(b => b.Publish(new OpenLevelReportEvent()));
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[role=tab]").Count));

        // Arrow keys bubble to the tablist's @onkeydown, so nothing but tabs may sit inside it.
        Assert.Empty(cut.Find("[role=tablist]").QuerySelectorAll("button:not([role=tab]), input, label"));
        Assert.Null(cut.Find("input[type=checkbox]").Closest("[role=tablist]"));
        var remeasure = cut.FindAll("button").Single(b => b.TextContent.Trim() == "Re-measure");
        Assert.Null(remeasure.Closest("[role=tablist]"));
    }

    // ── AssetDossierModal ────────────────────────────────────────────────

    private static AssetDossier SampleDossier(bool flags) => new(
        "BTC/USD", "Crypto", "BTC/USD dossier.",
        new[]
        {
            new DossierSection("Market", DossierStatus.Ok, Array.Empty<DossierField>()),
            new DossierSection("Supply", DossierStatus.Ok, Array.Empty<DossierField>()),
        },
        flags ? new[] { new DossierFlag("Thin", true, "detail", "src") } : Array.Empty<DossierFlag>(),
        DateTime.UtcNow);

    private static IRenderedComponent<AssetDossierModal> OpenDossier(BlazorTestHarness h, bool flags)
    {
        ModalCatalog.SeedChartState(h);
        var svc = (IAssetDossierService)h.Ctx.Services.GetService(typeof(IAssetDossierService))!;
        svc.BuildAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<AccessibleTrader.Sdk.Models.Ohlcv>?>())
           .ReturnsForAnyArgs(Task.FromResult(SampleDossier(flags)));
        var cut = h.OpenModal<AssetDossierModal>(b => b.Publish(new OpenAssetDossierEvent()));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=tab]")));
        return cut;
    }

    [Fact]
    public void AssetDossierModal_HasOneTabStop_TheSelectedTab_WithAndWithoutChecks()
    {
        foreach (bool flags in new[] { false, true })
        {
            using var h = new BlazorTestHarness();
            var cut = OpenDossier(h, flags);
            Assert.Equal(flags ? 3 : 2, cut.FindAll("[role=tab]").Count);
            ExactlyOneStopAndItIsTheSelectedTab(cut, "dossier-tab-market");
        }
    }

    [Fact]
    public void AssetDossierModal_WhenTheSelectedTabIsNotRendered_TheFirstTabIsTheStop()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenDossier(h, flags: false);
        typeof(AssetDossierModal).GetField("_tab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(cut.Instance, "Checks");   // no flags, so no Checks tab
        cut.Render();

        var stops = cut.FindAll("[role=tab]").Where(t => t.GetAttribute("tabindex") == "0").ToList();
        Assert.Single(stops);
        Assert.Equal("dossier-tab-market", stops[0].Id);
    }

    [Fact]
    public void AssetDossierModal_ArrowRight_TabIsSelectedWhenFocusIsRequested()
    {
        using var h = new BlazorTestHarness();
        ModalCatalog.SeedChartState(h);
        var seen = new List<(string Id, string? Selected)>();
        IRenderedComponent<AssetDossierModal>? cut = null;
        h.Ctx.Services.AddSingleton<IJSRuntime>(new FocusSpy(h.Ctx.JSInterop.JSRuntime,
            id => { if (id.StartsWith("dossier-tab-")) seen.Add((id, cut!.Find("#" + id).GetAttribute("aria-selected"))); }));
        var svc = (IAssetDossierService)h.Ctx.Services.GetService(typeof(IAssetDossierService))!;
        svc.BuildAsync(default!, default!, default).ReturnsForAnyArgs(Task.FromResult(SampleDossier(false)));
        cut = h.OpenModal<AssetDossierModal>(b => b.Publish(new OpenAssetDossierEvent()));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=tab]")));

        cut.Find("[role=tablist]").KeyDown(Right);

        cut.WaitForAssertion(() => Assert.NotEmpty(seen));
        Assert.Equal(("dossier-tab-supply", "true"), seen[0]);
    }

    [Fact]
    public void AssetDossierModal_RebuildIsOutsideTheTablist()
    {
        using var h = new BlazorTestHarness();
        var cut = OpenDossier(h, flags: false);

        Assert.Empty(cut.Find("[role=tablist]").QuerySelectorAll("button:not([role=tab])"));
        var rebuild = cut.FindAll("button").Single(b => b.TextContent.Trim() == "Rebuild");
        Assert.Null(rebuild.Closest("[role=tablist]"));
    }

    // ── TradingDashboardModal: fixed set, plain condition ────────────────
    // Covered by the source scan (every role="tab" tag carries tabindex); its account tab row needs
    // a connected account to render, which the bUnit harness does not provide.
}
