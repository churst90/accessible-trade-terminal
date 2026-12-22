using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Audio;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 6 part A: a Pine script's inputs go on the chart as its settings, survive a save and a
// restore in the form they were given, and reach the script.
public class PineInputChartTests
{
    private const string Script = """
        //@version=6
        indicator("Chart inputs")
        flag = input.string("true", "Flag")
        big = input.string("1e3", "Big")
        len = input.int(3, "Length")
        on = input.bool(true, "On")
        col = input.color(color.red, "Colour")
        plot(flag == "true" ? 1 : 0, "flag")
        plot(big == "1e3" ? 1 : 0, "big")
        plot(len, "len")
        plot(on ? 1 : 0, "on")
        plot(color.r(col), "red")
        """;

    private static readonly IndicatorModelFactory Factory = new(
        new StylingService(new ComponentRoleMapper(), new SonificationProfileProvider(), new PaneAssignmentService()),
        new MockIndicatorPreferencesService());

    private static Dictionary<string, double> Last(PineIndicatorProvider p, ChartSeries series)
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var bars = Enumerable.Range(0, 3)
            .Select(i => new Ohlcv(start.AddHours(i), 100 + i, 103 + i, 98 + i, 101 + i, 10)).ToArray();
        var dict = new Dictionary<string, double[]>();
        p.Calculate(p.Code, bars.AsSpan(), series.BuildParameterMap(), new IndicatorResultBuffer(dict, bars.Length));
        var meta = p.GetIndicators().Single();
        return meta.Components.ToDictionary(c => c.DisplayName!, c => dict[c.Name][^1]);
    }

    [Fact]
    public void A_new_chart_runs_the_script_on_its_defaults_and_text_stays_as_written()
    {
        var p = new PineIndicatorProvider(Script);
        var meta = p.GetIndicators().Single();
        var series = Factory.CreateSeriesFromMetadata(meta, meta.Name, "Pane_X",
            SeriesManagementService.DefaultParameterList(meta), componentOverrides: null);
        Assert.Equal("true", series.Config.StringParameters["in_0"]);
        Assert.Equal("1e3", series.Config.StringParameters["in_1"]);
        Assert.Equal("#F23645FF", series.Config.StringParameters["in_4"]);
        var last = Last(p, series);
        Assert.Equal(new[] { 1.0, 1.0, 3.0, 1.0, 0xF2 }, new[] { last["flag"], last["big"], last["len"], last["on"], last["red"] });
    }

    [Fact]
    public void Chosen_values_survive_a_save_and_restore_and_reach_the_script()
    {
        var p = new PineIndicatorProvider(Script);
        var meta = p.GetIndicators().Single();
        var list = SeriesManagementService.DefaultParameterList(meta)
            .Select(x => x.Name switch
            {
                "in_2" => (x.Name, "9"),
                "in_3" => (x.Name, "false"),
                "in_4" => (x.Name, "#10203040"),
                _ => x,
            }).ToList();
        var series = Factory.CreateSeriesFromMetadata(meta, meta.Name, "Pane_X", list, componentOverrides: null);
        var providers = new List<IIndicatorProvider> { p };
        var engine = new IndicatorEngine(new IndicatorService(providers, NullLogger<IndicatorService>.Instance),
            new CustomIndicatorRegistry(), providers);
        var restored = SeriesManagementService.MaterializeSaved(JsonConvert.DeserializeObject<SeriesConfig>(JsonConvert.SerializeObject(series.Config))!, meta, Factory,
            Array.Empty<IReadOnlyDictionary<string, object>>(), engine, new MockIndicatorPreferencesService());
        Assert.Equal("true", restored.Config.StringParameters["in_0"]);
        Assert.Equal("1e3", restored.Config.StringParameters["in_1"]);
        var last = Last(p, restored);
        Assert.Equal(new[] { 1.0, 1.0, 9.0, 0.0, 0x10 }, new[] { last["flag"], last["big"], last["len"], last["on"], last["red"] });
    }
}
