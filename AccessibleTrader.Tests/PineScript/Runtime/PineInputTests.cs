using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// Input ids, names and attributes follow what TradingView listed for the same scripts
// (strategy-lab-data/pine-bank/phase6-inputs, captured 2026-12-22): ids in_0.. in source order, an
// untitled input named after its variable, else its function, else "untitled".
public sealed class PineInputTests
{
    private const string AllKinds = """
        //@version=6
        indicator("ATT i1 inputs", overlay=false)
        enum Mode
            fast = "Fast mode"
            slow
        a = input(14)
        b = input.int(10, "Length", minval=1, maxval=200, step=2, tooltip="Bars to average", group="Main", inline="r1")
        c = input.float(1.5, "Mult", options=[0.5, 1.5, 2.5], group="Main", inline="r1")
        d = input.bool(true, "Show")
        e = input.string("SMA", "Kind", options=["SMA", "EMA"], group="Other")
        f = input.color(color.new(color.red, 30), "Colour")
        g = input.source(hl2, "Source")
        h = input.timeframe("D", "TF")
        i = input.symbol("NASDAQ:AAPL", "Sym")
        j = input.session("0930-1600", "Sess")
        k = input.price(100.5, "Price")
        l = input.time(timestamp("2020-01-01"), "Time")
        m = input.text_area("hello\nworld", "Notes")
        n = input.enum(Mode.slow, "Mode")
        o = input.int(5, "Length")
        p = input.int(7)
        q = input.int(3, "Act", active=false)
        plot(a, "a")
        plot(b, "b")
        plot(c, "c")
        plot(d ? 1 : 0, "d")
        plot(e == "EMA" ? 2 : 1, "e")
        plot(color.r(f), "fr")
        plot(color.t(f), "ft")
        plot(g, "g")
        plot(timeframe.in_seconds(h), "h")
        plot(str.length(i), "i")
        plot(str.length(j), "j")
        plot(k, "k")
        plot(l, "l")
        plot(str.length(m), "m")
        plot(n == Mode.fast ? 1 : 2, "n")
        plot(o, "o")
        plot(p, "p")
        plot(q, "q")
        """;

    private static PineRunner Run(string script, Dictionary<string, object?>? overrides = null, int bars = 3) =>
        PineRuntimeTestSupport.Run(script, bars, new PineRuntimeOptions { InputOverrides = overrides });

    private static double Last(PineRunner runner, string plot) => PineRuntimeTestSupport.Plot(runner, plot)[^1];

    [Fact]
    public void Inputs_are_listed_with_TradingViews_ids_names_and_attributes()
    {
        var inputs = Run(AllKinds).Inputs;
        Assert.Equal(Enumerable.Range(0, 17).Select(i => $"in_{i}"), inputs.Select(x => x.Key));
        Assert.Equal(new[] { "a", "Length", "Mult", "Show", "Kind", "Colour", "Source", "TF", "Sym", "Sess",
            "Price", "Time", "Notes", "Mode", "Length", "p", "Act" }, inputs.Select(x => x.Name));
        Assert.Equal(new[] { "int", "int", "float", "bool", "string", "color", "source", "timeframe", "symbol",
            "session", "price", "time", "text_area", "enum", "int", "int", "int" }, inputs.Select(x => x.Kind));
        Assert.Null(inputs[0].Title);
        var length = inputs[1];
        Assert.Equal((1.0, 200.0, 2.0), (length.MinValue, length.MaxValue, length.Step));
        Assert.Equal(("Main", "r1", "Bars to average"), (length.Group, length.Inline, length.Tooltip));
        Assert.Equal(10.0, length.DefaultValue);
        Assert.Null(inputs[0].MinValue);
        Assert.Null(inputs[0].Step);
        Assert.Equal(new[] { "0.5", "1.5", "2.5" }, inputs[2].Options);
        Assert.Equal(true, inputs[3].DefaultValue);
        Assert.Equal(new[] { "SMA", "EMA" }, inputs[4].Options);
        Assert.Equal("Other", inputs[4].Group);
        Assert.Equal("#F23645B3", inputs[5].DefaultValue);
        Assert.Equal("hl2", inputs[6].DefaultValue);
        Assert.Equal("D", inputs[7].DefaultValue);
        Assert.Equal(1577836800000.0, inputs[11].DefaultValue);
        Assert.Equal("hello\nworld", inputs[12].DefaultValue);
        Assert.Equal(new[] { "Fast mode", "slow" }, inputs[13].Options);
        Assert.Equal("slow", inputs[13].DefaultValue);
        Assert.False(inputs[16].Active);
        Assert.All(inputs.Take(16), x => Assert.True(x.Active));
        Assert.Equal(6, inputs[0].Line);
    }

    [Fact]
    public void Untitled_inputs_take_the_variable_then_the_function_then_untitled()
    {
        var first = Run("""
            //@version=6
            indicator("ATT i2 inputs", overlay=false)
            const string T = "From const"
            int typed = input(3)
            x = ta.sma(close, input.int(5)) - ta.sma(close, input.int(5))
            y = input.int(4, T)
            var v = input.float(2.5)
            t1 = input.bool(true)
            t2 = input.int(6)
            src = input.source(close)
            plot(typed + x + y + v + t2 + src + (t1 ? 1 : 0), "all")
            """).Inputs;
        Assert.Equal(new[] { "typed", "x", "x", "From const", "v", "t1", "t2", "src" }, first.Select(x => x.Name));
        Assert.Equal("source", first[7].Kind);
        Assert.Equal("close", first[7].DefaultValue);
        var second = Run("""
            //@version=6
            indicator("ATT i3 inputs", overlay=false)
            f() => input.int(5, "Inside")
            g() => input.int(8)
            plot(f(), "f")
            plot(g(), "g")
            plot(input.int(9), "bare")
            """).Inputs;
        Assert.Equal(new[] { "Inside", "g", "untitled" }, second.Select(x => x.Name));
    }

    [Fact]
    public void Defaults_run_unchanged()
    {
        var runner = Run(AllKinds);
        Assert.Equal(14, Last(runner, "a"));
        Assert.Equal(10, Last(runner, "b"));
        Assert.Equal(1, Last(runner, "e"));
        Assert.Equal(242, Last(runner, "fr"));
        Assert.Equal(30, Last(runner, "ft"));
        Assert.Equal(86400, Last(runner, "h"));
        Assert.Equal(2, Last(runner, "n"));
        Assert.Equal(5, Last(runner, "o"));
    }

    [Fact]
    public void Every_kind_takes_an_override_by_id()
    {
        var bars = PineRuntimeTestSupport.MakeBars(3);
        var runner = Run(AllKinds, new Dictionary<string, object?>
        {
            ["in_0"] = 21, ["in_1"] = "20", ["in_2"] = 2.5, ["in_3"] = false, ["in_4"] = "EMA",
            ["in_5"] = "#00FF0080", ["in_6"] = "close", ["in_7"] = "60", ["in_8"] = "AB",
            ["in_9"] = "0800-1700:23456", ["in_10"] = 99.25, ["in_11"] = "2021-01-01", ["in_12"] = "x",
            ["in_13"] = "Fast mode", ["in_16"] = 4,
        });
        Assert.Equal(21, Last(runner, "a"));
        Assert.Equal(20, Last(runner, "b"));
        Assert.Equal(2.5, Last(runner, "c"));
        Assert.Equal(0, Last(runner, "d"));
        Assert.Equal(2, Last(runner, "e"));
        Assert.Equal(0, Last(runner, "fr"));
        Assert.Equal(50, Last(runner, "ft"));
        Assert.Equal(bars[^1].Close, Last(runner, "g"));
        Assert.Equal(3600, Last(runner, "h"));
        Assert.Equal(2, Last(runner, "i"));
        Assert.Equal(15, Last(runner, "j"));
        Assert.Equal(99.25, Last(runner, "k"));
        Assert.Equal(1609459200000, Last(runner, "l"));
        Assert.Equal(1, Last(runner, "m"));
        Assert.Equal(1, Last(runner, "n"));
        Assert.Equal(5, Last(runner, "o"));
        Assert.Equal(4, Last(runner, "q"));
    }

    [Fact]
    public void An_id_reaches_one_of_two_inputs_with_the_same_title()
    {
        var runner = Run(AllKinds, new Dictionary<string, object?> { ["in_14"] = 9 });
        Assert.Equal(10, Last(runner, "b"));
        Assert.Equal(9, Last(runner, "o"));
    }

    [Fact]
    public void A_title_still_works_when_no_id_is_given()
    {
        var runner = Run(AllKinds, new Dictionary<string, object?> { ["Mult"] = 0.5 });
        Assert.Equal(0.5, Last(runner, "c"));
    }

    [Fact]
    public void A_value_that_does_not_fit_keeps_the_default()
    {
        var runner = Run(AllKinds, new Dictionary<string, object?>
        {
            ["in_1"] = "ten", ["in_5"] = "red-ish", ["in_6"] = "time", ["in_13"] = "medium",
        });
        Assert.Equal(10, Last(runner, "b"));
        Assert.Equal(242, Last(runner, "fr"));
        Assert.Equal(2, Last(runner, "n"));
        var bars = PineRuntimeTestSupport.MakeBars(3);
        Assert.Equal((bars[^1].High + bars[^1].Low) / 2, Last(runner, "g"));
    }

    [Fact]
    public void A_source_input_reads_its_series_on_every_bar()
    {
        var runner = Run("""
            //@version=6
            indicator("s")
            src = input.source(close, "Src")
            plot(src, "s")
            """, new Dictionary<string, object?> { ["in_0"] = "high" }, bars: 4);
        var bars = PineRuntimeTestSupport.MakeBars(4);
        Assert.Equal(bars.Select(b => b.High), PineRuntimeTestSupport.Plot(runner, "s"));
    }

    [Fact]
    public void An_int_input_drops_a_fraction()
    {
        var runner = Run(AllKinds, new Dictionary<string, object?> { ["in_1"] = 20.7 });
        Assert.Equal(20, Last(runner, "b"));
    }
}
