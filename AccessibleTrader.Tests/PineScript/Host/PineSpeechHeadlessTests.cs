using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using AccessibleTrader.Tests.WebHost;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AccessibleTrader.Tests.PineScript.Host;

// Polls the monitor through HeadlessMonitorHarness, which reads the process-global circuit registries.
[Collection("CircuitCoverage")]
public sealed class PineSpeechHeadlessTests
{
    private static readonly ChartIdentity Btc = new("Spot", "Bitstamp", "BTC/USD", "1h");

    private static HeadlessChartFactory Stack()
    {
        var providers = new List<IIndicatorProvider> { new CoreIndicatorProvider(), new SkenderTrendProvider() };
        var indicators = new IndicatorService(providers, NullLogger<IndicatorService>.Instance);
        var engine = new IndicatorEngine(indicators, new CustomIndicatorRegistry(), providers);
        var styling = new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService());
        var prefs = new MockIndicatorPreferencesService();
        var factory = new IndicatorModelFactory(styling, prefs);
        return new HeadlessChartFactory(indicators, engine, new IndicatorStateMapper(), factory, prefs,
            new IndicatorContextAnalyzer());
    }

    private static SeriesConfig SavedPine(string id = "pine-1", string name = "Imported Momentum") => new()
    {
        Id = id,
        Name = "Pine Script",
        FriendlyName = name,
        IndicatorCode = "PINE_abc123",
        Pane = "Main",
        IsAutoNarrated = true,
        IsVisible = true,
    };

    [Fact]
    public void Saved_Pine_series_does_not_reach_headless_computation_and_is_named_for_the_watch_summary()
    {
        var saved = new[] { SavedPine() };
        Assert.True(HeadlessChartFactory.HasNarratedSeries(saved));
        var chart = Stack().Create(Btc, saved);
        Assert.False(chart.HasNarratedSeries);
        Assert.Equal(new[] { "Imported Momentum" }, chart.PineScriptsNotWatched);
        Assert.Empty(chart.RemovedIndicators);
        Assert.Empty(chart.MissingIndicators);
    }

    [Fact]
    public async Task Watch_summary_says_imported_scripts_are_not_watched_once()
    {
        using var h = new HeadlessMonitorHarness(new[] { SavedPine() });
        h.Notifications(true);

        await h.PollAsync();
        await h.PollAsync();

        string delivered = h.Single();
        Assert.Equal("Imported scripts are not watched while the browser is closed: Imported Momentum.", delivered);
    }
}
