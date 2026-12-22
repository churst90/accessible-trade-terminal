using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Models;

namespace AccessibleTrader.Tests.PineScript.Host;

// Phase 6 part A: a script's inputs reach the terminal as parameters named by input id, and the
// values a chart holds reach the script.
public class PineProviderInputTests
{
    private const string Script = """
        //@version=6
        indicator("Inputs", overlay=false)
        len = input.int(3, "Length", minval=1, maxval=50, tooltip="Bars to average", group="Average")
        len2 = input.int(2, "Length")
        show = input.bool(true, "Show")
        kind = input.string("SMA", "Kind", options=["SMA", "EMA"], inline="row")
        col = input.color(color.blue, "Colour")
        src = input.source(close)
        idle = input.float(1.5, "Idle", active=false)
        plot(len, "len")
        plot(len2, "len2")
        plot(show ? 1 : 0, "show")
        plot(kind == "EMA" ? 1 : 0, "kind")
        plot(color.b(col), "blue")
        plot(src, "src")
        """;

    private static List<Ohlcv> Bars(int n)
    {
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        return Enumerable.Range(0, n)
            .Select(i => new Ohlcv(start.AddHours(i), 100 + i, 103 + i, 98 + i, 101 + i, 10 + i)).ToList();
    }

    private static Dictionary<string, double[]> Run(PineIndicatorProvider p, Dictionary<string, object> parameters,
        int bars = 4)
    {
        var dict = new Dictionary<string, double[]>();
        p.Calculate(p.Code, Bars(bars).ToArray().AsSpan(), parameters, new IndicatorResultBuffer(dict, bars));
        return dict;
    }

    private static double Last(PineIndicatorProvider p, Dictionary<string, double[]> dict, string title)
    {
        var component = p.GetIndicators().Single().Components.First(c => c.DisplayName == title);
        return dict[component.Name][^1];
    }

    [Fact]
    public void An_input_with_nothing_to_be_called_is_named_by_its_place()
    {
        const string script = """
            //@version=6
            indicator("Untitled")
            plot(input.int(5), "a")
            plot(input.int(6), "b")
            x = input.int(7)
            plot(x, "c")
            plot(input.int(8, "untitled"), "d")
            """;
        var parameters = new PineIndicatorProvider(script).GetIndicators().Single().Parameters;
        Assert.Equal(new[] { "Input 1", "Input 2", "x", "untitled" }, parameters.Select(x => x.DisplayName));
    }

    [Fact]
    public void Inputs_are_parameters_named_by_id_with_kind_group_options_and_tooltip()
    {
        var parameters = new PineIndicatorProvider(Script).GetIndicators().Single().Parameters;
        Assert.Equal(new[] { "in_0", "in_1", "in_2", "in_3", "in_4", "in_5", "in_6" }, parameters.Select(x => x.Name));
        Assert.Equal(new[] { "Length", "Length (2)", "Show", "Kind", "Colour", "src", "Idle" },
            parameters.Select(x => x.DisplayName));
        Assert.Equal(new[] { "int", "int", "bool", "string", "color", "source", "float" },
            parameters.Select(x => x.InputKind));
        Assert.Equal(new[] { typeof(int), typeof(int), typeof(bool), typeof(string), typeof(string), typeof(string), typeof(double) },
            parameters.Select(x => x.DataType));
        var length = parameters[0];
        Assert.Equal((1.0, 50.0), (length.MinValue, length.MaxValue));
        Assert.Equal(("Bars to average", "Average"), (length.Description, length.Group));
        Assert.Equal(3.0, length.DefaultValue);
        Assert.Equal(new[] { "SMA", "EMA" }, parameters[3].Options);
        Assert.Equal("row", parameters[3].Inline);
        Assert.Equal("#2962FFFF", parameters[4].DefaultValue);
        Assert.Equal("close", parameters[5].DefaultValue);
        Assert.False(parameters[6].IsActive);
        Assert.True(parameters[0].IsActive);
    }

    [Fact]
    public void A_chart_parameter_reaches_the_script_in_the_form_the_chart_stores_it()
    {
        var p = new PineIndicatorProvider(Script);
        var dict = Run(p, new Dictionary<string, object>
        {
            ["in_0"] = 7.0, ["in_1"] = 9.0, ["in_2"] = 0.0, ["in_3"] = "EMA", ["in_4"] = "#00000080",
            ["in_5"] = "high",
        });
        Assert.Equal(7, Last(p, dict, "len"));
        Assert.Equal(9, Last(p, dict, "len2"));
        Assert.Equal(0, Last(p, dict, "show"));
        Assert.Equal(1, Last(p, dict, "kind"));
        Assert.Equal(0, Last(p, dict, "blue"));
        Assert.Equal(Bars(4)[^1].High, Last(p, dict, "src"));
    }

    [Fact]
    public void The_same_script_twice_on_one_chart_keeps_each_ones_inputs()
    {
        var p = new PineIndicatorProvider(Script);
        var chart = new Dictionary<string, object> { ["__symbol"] = "BTCUSDT", ["__timeframe"] = "1h" };
        var first = new Dictionary<string, object>(chart) { ["in_0"] = 5.0 };
        var second = new Dictionary<string, object>(chart) { ["in_0"] = 8.0 };
        Run(p, first);
        Run(p, second);
        var dict = new Dictionary<string, double[]>();
        var bars = Bars(5);
        p.UpdateLast(p.Code, bars.ToArray().AsSpan(), first, new IndicatorResultBuffer(dict, 5));
        Assert.Equal(5, Last(p, dict, "len"));
        Assert.NotEqual(PineIndicatorProvider.ChartKey(first), PineIndicatorProvider.ChartKey(second));
    }

    [Fact]
    public void Changing_an_input_runs_a_stopped_script_again()
    {
        const string stops = """
            //@version=6
            indicator("Stops")
            n = input.int(0, "Size")
            a = array.new_float(n)
            plot(array.get(a, 0), "first")
            """;
        var p = new PineIndicatorProvider(stops);
        var chart = new Dictionary<string, object> { ["__symbol"] = "BTCUSDT" };
        Run(p, chart);
        Assert.True(p.TryGetStopped(p.Code, chart, out _, out _));
        var changed = new Dictionary<string, object>(chart) { ["in_0"] = 1.0 };
        Run(p, changed);
        Assert.False(p.TryGetStopped(p.Code, changed, out _, out _));
    }

    [Fact]
    public void Old_input_settings_are_dropped_after_a_few()
    {
        var p = new PineIndicatorProvider(Script);
        for (int i = 1; i <= PineIndicatorProvider.MaxInputVariantsPerChart + 3; i++)
            Run(p, new Dictionary<string, object> { ["__symbol"] = "X", ["in_0"] = (double)i });
        Assert.Equal(PineIndicatorProvider.MaxInputVariantsPerChart, p.ChartStateCount);
    }

    [Fact]
    public void The_settings_a_chart_still_uses_are_the_ones_kept()
    {
        var p = new PineIndicatorProvider(Script);
        var kept = new Dictionary<string, object> { ["__symbol"] = "X", ["in_0"] = 1.0 };
        Run(p, kept);
        for (int i = 2; i <= PineIndicatorProvider.MaxInputVariantsPerChart + 3; i++)
        {
            Run(p, new Dictionary<string, object> { ["__symbol"] = "X", ["in_0"] = (double)i });
            // Checked before the run, which would make the state again if it had been dropped.
            Assert.True(p.HasChartState(kept), $"dropped after setting {i}");
            Run(p, kept);
        }
        Assert.False(p.HasChartState(new Dictionary<string, object> { ["__symbol"] = "X", ["in_0"] = 2.0 }));
    }

    [Fact]
    public void One_charts_settings_never_push_out_another_charts()
    {
        var p = new PineIndicatorProvider(Script);
        foreach (var symbol in new[] { "X", "Y" })
            for (int i = 1; i <= PineIndicatorProvider.MaxInputVariantsPerChart; i++)
                Run(p, new Dictionary<string, object> { ["__symbol"] = symbol, ["in_0"] = (double)i });
        Assert.Equal(2 * PineIndicatorProvider.MaxInputVariantsPerChart, p.ChartStateCount);
    }
}
