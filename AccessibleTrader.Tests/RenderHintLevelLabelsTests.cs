using System.Collections.Immutable;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Tests.Mocks;
using NSubstitute;

namespace AccessibleTrader.Tests;

/// <summary>
/// A data plugin's reference levels keep their zone names. <see cref="SymbolRenderHints"/> levels
/// are <see cref="LevelDescriptor"/>s, the same record indicators declare, and AboveLabel and
/// BelowLabel are what the <c>{zone}</c> speech token and the crossing speech read. Found
/// 2026-12-19 while reviewing a third-party plugin (AssetFeed, issue #3): WorkspaceInitializer
/// copied its own list of level fields and left both labels out, so a plugin that named its bands
/// was read with no zone at all.
/// </summary>
public sealed class RenderHintLevelLabelsTests
{
    [Fact]
    public void Reference_levels_from_render_hints_keep_their_above_and_below_labels()
    {
        var config = new SeriesConfig { Id = CoreSeriesIds.Price, Name = "Price", FriendlyName = "Price", IndicatorCode = "PRICE" };
        config.Components.Add(new ComponentConfig { Name = "Price", DisplayName = "Price" });
        var price = new ChartSeries(config, new SeriesDataBuffer { SeriesId = CoreSeriesIds.Price });

        var store = new MockWorkspaceStore();
        store.EmitState(WorkspaceState.Initial with
        {
            CurrentDataShape = ProviderDataShape.SingleValueLine,
            ActiveSeries = ImmutableList.Create(price),
        });
        var indicators = Substitute.For<IIndicatorService>();
        indicators.GetAvailableIndicators().Returns(new List<IndicatorMetadata>());

        var hints = new SymbolRenderHints(ReferenceLevels: new[]
        {
            new LevelDescriptor("Fear", 25, "#cc0000", DashStyle.Dash, AboveLabel: "neutral", BelowLabel: "extreme fear"),
            new LevelDescriptor("Greed", 75, "#00cc00", DashStyle.Dash, AboveLabel: "extreme greed"),
        });

        new WorkspaceInitializer(Substitute.For<ISeriesManagementService>(), store, indicators)
            .InitializeDefaultSeries(ProviderDataShape.SingleValueLine, "Mood index", hints);

        var fear = Assert.Single(price.Config.Levels, l => l.Name == "Fear");
        Assert.Equal("neutral", fear.AboveLabel);
        Assert.Equal("extreme fear", fear.BelowLabel);
        var greed = Assert.Single(price.Config.Levels, l => l.Name == "Greed");
        Assert.Equal("extreme greed", greed.AboveLabel);
        Assert.Null(greed.BelowLabel);
    }
}
