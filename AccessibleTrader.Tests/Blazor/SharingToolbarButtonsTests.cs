using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services.Sharing;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using Bunit;
using NSubstitute;
using Cmp = AccessibleTrader.BlazorClient.Components;

namespace AccessibleTrader.Tests.Blazor;

/// <summary>
/// Share chart and Remote assistance have buttons on the top toolbar (Cody, 2026-12-31: "without
/// seeing a button no one will know how to share a chart"). They show only where sharing exists,
/// which is the website: the desktop app registers no <see cref="ILinkedCharts"/>, and two buttons
/// that only say "website only" would be noise on every Tab pass.
/// </summary>
public sealed class SharingToolbarButtonsTests
{
    private sealed class TempPaths : AccessibleTrader.Core.Services.IPlatformPathService
    {
        public string AppDataDirectory { get; } = TestTemp.NewDir("att-sharebuttons-");
        public string CacheDirectory => AppDataDirectory;
    }

    private const string Share = "button[aria-label='Share chart']";
    private const string Remote = "button[aria-label='Remote assistance']";

    private static BlazorTestHarness Harness(TabLink? link, ILinkedCharts? linked)
    {
        var h = new BlazorTestHarness();
        h.Ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        var config = new SeriesConfig { Id = "candles", Name = "Candles" };
        h.WorkspaceStore.State.Returns(_ => WorkspaceState.Initial with
        {
            Identity = new ChartIdentity("Crypto", "kraken", "BTC/USD", "1h"),
            ActiveSeries = ImmutableList.Create(new ChartSeries(config, new SeriesDataBuffer { SeriesId = "candles" })),
            FocusedSeriesId = "candles",
            CurrentDataShape = ProviderDataShape.Ohlcv,
            ActiveTabLink = link,
        });
        if (linked != null) h.With(linked);
        return h;
    }

    [Fact]
    public void On_the_website_both_buttons_are_on_the_toolbar_and_run_the_same_thing_as_the_keys()
    {
        var linked = Substitute.For<ILinkedCharts>();
        using var h = Harness(null, linked);
        var cut = h.Ctx.RenderComponent<Cmp.Toolbar>();

        cut.Find(Share).Click();
        linked.Received(1).Share();
        cut.Find(Remote).Click();
        linked.Received(1).RemoteAssist();
    }

    [Fact]
    public void The_desktop_app_has_neither_button()
    {
        using var h = Harness(null, null);
        var cut = h.Ctx.RenderComponent<Cmp.Toolbar>();

        Assert.NotEmpty(cut.FindAll("nav.toolbar button"));   // the toolbar rendered
        Assert.Empty(cut.FindAll(Share));
        Assert.Empty(cut.FindAll(Remote));
    }

    [Fact]
    public void A_helpers_remote_tab_keeps_Remote_assistance_and_drops_Share_chart()
    {
        using var h = Harness(new TabLink(TabLinkRole.RemoteHelper, "sess1", "Sam"), Substitute.For<ILinkedCharts>());
        var cut = h.Ctx.RenderComponent<Cmp.Toolbar>();

        Assert.Empty(cut.FindAll(Share));
        Assert.Single(cut.FindAll(Remote));
    }

    [Fact]
    public void They_sit_together_just_before_Settings_and_Help_Share_first()
    {
        using var h = Harness(null, Substitute.For<ILinkedCharts>());
        var cut = h.Ctx.RenderComponent<Cmp.Toolbar>();

        var names = cut.FindAll("nav.toolbar button")
            .Select(b => b.GetAttribute("aria-label") ?? b.TextContent.Trim()).ToList();
        int share = names.IndexOf("Share chart");
        Assert.True(share >= 0, string.Join(", ", names));
        Assert.Equal("Remote assistance", names[share + 1]);
        Assert.Equal("Settings", names[share + 2]);
        Assert.Equal("Help", names[share + 3]);
    }

    [Theory]
    [InlineData(Share, SystemCommand.ShareChart)]
    [InlineData(Remote, SystemCommand.RemoteAssist)]
    public void Each_tooltip_says_its_key_in_words(string selector, SystemCommand command)
    {
        using var h = Harness(null, Substitute.For<ILinkedCharts>());
        var cut = h.Ctx.RenderComponent<Cmp.Toolbar>();

        var s = new AccessibleTrader.Core.Services.ShortcutManager(new TempPaths()).CurrentProfile.Shortcuts
            .Single(x => x.Command == command);
        var words = new List<string>();
        if (s.Ctrl) words.Add("Control");
        if (s.Alt) words.Add("Alt");
        if (s.Shift) words.Add("Shift");
        words.Add(s.Key.ToUpperInvariant());
        Assert.EndsWith(", " + string.Join(" plus ", words), cut.Find(selector).GetAttribute("title"));
    }

    [Fact]
    public void The_template_buttons_read_after_Drawings_on_the_indicator_bar_Save_first()
    {
        using var h = Harness(null, null);
        var cut = h.Ctx.RenderComponent<Cmp.IndicatorBar>();

        var names = cut.FindAll("button").Select(b => b.GetAttribute("aria-label") ?? b.TextContent.Trim()).ToList();
        int drawings = names.IndexOf("Drawings");
        Assert.True(drawings >= 0, string.Join(", ", names));
        Assert.Equal("Save indicator template", names[drawings + 1]);
        Assert.Equal("Apply indicator template", names[drawings + 2]);
    }
}
