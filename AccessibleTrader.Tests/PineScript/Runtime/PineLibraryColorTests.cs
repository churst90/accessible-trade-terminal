using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

public class PineLibraryColorTests
{
    [Fact]
    public void ColorNewRgbAndChannelsUseEightBitAlphaAndRoundTrips()
    {
        string source = """
//@version=6
indicator("colors")
rgb = color.rgb(10, 20, 30, 50)
made = color.new(color.red, 33)
seriesT = color.new(color.red, bar_index + 0.5)
fraction = color.new(color.red, bar_index >= 0 ? 99.9 : 0)
plot(color.r(rgb), "r")
plot(color.g(rgb), "g")
plot(color.b(rgb), "b")
plot(color.t(rgb), "t")
plot(color.r(made), "mr")
plot(color.g(made), "mg")
plot(color.b(made), "mb")
plot(color.t(made), "mt")
plot(color.t(fraction), "ft")
plot(color.t(color.new(color.red, 0)), "opaque")
plot(color.t(color.new(color.red, 100)), "clear")
""";
        var bars = PineLibraryTestSupport.Bars(1, 2, 3);
        PineLibraryTestSupport.AssertSeries(new[] { 10.0, 10.0, 10.0 },
            PineLibraryTestSupport.Plot(source, "r", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 20.0, 20.0, 20.0 },
            PineLibraryTestSupport.Plot(source, "g", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 30.0, 30.0, 30.0 },
            PineLibraryTestSupport.Plot(source, "b", bars));
        // color.rgb transparency 50 -> alpha round(127.5)=128 -> t round(127/255*100)=50
        PineLibraryTestSupport.AssertSeries(new[] { 50.0, 50.0, 50.0 },
            PineLibraryTestSupport.Plot(source, "t", bars));
        // color.new(color.red, 33): const t 33 -> alpha round(255*0.67)=171 -> t round(84/255*100)=33
        PineLibraryTestSupport.AssertSeries(new[] { 242.0, 242.0, 242.0 },
            PineLibraryTestSupport.Plot(source, "mr", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 54.0, 54.0, 54.0 },
            PineLibraryTestSupport.Plot(source, "mg", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 69.0, 69.0, 69.0 },
            PineLibraryTestSupport.Plot(source, "mb", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 33.0, 33.0, 33.0 },
            PineLibraryTestSupport.Plot(source, "mt", bars));
        // series 99.9 so color.new does not truncate it: alpha round(0.255)=0 -> t 100
        PineLibraryTestSupport.AssertSeries(new[] { 100.0, 100.0, 100.0 },
            PineLibraryTestSupport.Plot(source, "ft", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 0.0 },
            PineLibraryTestSupport.Plot(source, "opaque", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 100.0, 100.0, 100.0 },
            PineLibraryTestSupport.Plot(source, "clear", bars));

        string roundtrip = """
//@version=6
indicator("t roundtrip")
plot(color.t(color.new(color.red, bar_index / 10.0)), "t")
""";
        // given t=0.0,0.1,0.2 -> alpha 255,255,255? 0.1: round(254.745)=255, 0.2: round(254.49)=254
        // t back: 0, 0, round(1/255*100)=0 -> all 0 on these three bars
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 0.0 },
            PineLibraryTestSupport.Plot(roundtrip, "t", PineLibraryTestSupport.Bars(1, 2, 3)));
    }

    [Fact]
    public void ColorNaStaysNa()
    {
        string source = """
//@version=6
indicator("na colors")
plot(color.r(color.new(na, 50)), "r")
plot(color.t(na), "t")
plot(color.t(color.from_gradient(na, 0, 10, color.red, color.blue)), "g")
plot(color.r(color.from_gradient(5, 0, 10, na, color.blue)), "cg")
""";
        var bars = PineLibraryTestSupport.Bars(1);
        foreach (string title in new[] { "r", "t" })
            PineLibraryTestSupport.AssertSeries(new[] { double.NaN },
                PineLibraryTestSupport.Plot(source, title, bars));
        // from_gradient with a na value returns fully transparent black, not na
        PineLibraryTestSupport.AssertSeries(new[] { 100.0 },
            PineLibraryTestSupport.Plot(source, "g", bars));
        // an na bottom colour counts as the top colour fully transparent (tunsure capture)
        PineLibraryTestSupport.AssertSeries(new[] { 41.0 },
            PineLibraryTestSupport.Plot(source, "cg", bars));
    }

    [Fact]
    public void TypedNaCastsGiveNa()
    {
        string source = """
//@version=6
indicator("typed na")
c = color(na)
s = string(na)
plot(na(c) ? 1 : 0, "color")
plot(na(s) ? 1 : 0, "string")
""";
        var bars = PineLibraryTestSupport.Bars(1);
        foreach (string title in new[] { "color", "string" })
            PineLibraryTestSupport.AssertSeries(new[] { 1.0 }, PineLibraryTestSupport.Plot(source, title, bars));
    }

    [Fact]
    public void ColorFromGradientUsesPremultipliedAlphaAndTruncates()
    {
        string source = """
//@version=6
indicator("gradient")
bottom = color.rgb(0, 0, 0, 0)
top = color.rgb(100, 200, 40, 100)
mid = color.from_gradient(close, 0, 10, bottom, top)
plot(color.r(mid), "r")
plot(color.g(mid), "g")
plot(color.b(mid), "b")
plot(color.t(mid), "t")
""";
        // closes 5, -5, 15: midpoint p=.5, clamped 0, clamped 1
        var bars = PineLibraryTestSupport.Bars(5, -5, 15);
        // bottom alpha 255, top alpha 0 (t=100); at p=.5 alpha=trunc(127.5)=127,
        // premultiplied channels all /127 -> 0, transparency round(128/255*100)=50
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 0.0 },
            PineLibraryTestSupport.Plot(source, "r", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 0.0 },
            PineLibraryTestSupport.Plot(source, "g", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 0.0 },
            PineLibraryTestSupport.Plot(source, "b", bars));
        PineLibraryTestSupport.AssertSeries(new[] { 50.0, 0.0, 100.0 },
            PineLibraryTestSupport.Plot(source, "t", bars));

        string opaque = """
//@version=6
indicator("gradient opaque")
bottom = color.rgb(0, 0, 100, 0)
top = color.rgb(200, 100, 0, 50)
mid = color.from_gradient(close, 0, 10, bottom, top)
plot(color.b(mid), "b")
plot(color.t(mid), "t")
""";
        // at p=0.5: top alpha round(127.5)=128, blended alpha trunc(255*.5+128*.5)=191,
        // blue = trunc((100*255*.5 + 0)/191.5)=66, t = round((255-191)*100/255)=25
        PineLibraryTestSupport.AssertSeries(new[] { 100.0, 100.0, 66.0 },
            PineLibraryTestSupport.Plot(opaque, "b", PineLibraryTestSupport.Bars(0, -5, 5)));
        PineLibraryTestSupport.AssertSeries(new[] { 0.0, 0.0, 25.0 },
            PineLibraryTestSupport.Plot(opaque, "t", PineLibraryTestSupport.Bars(0, -5, 5)));
    }

    [Fact]
    public void ColorNewTruncatesKnownTransparencyButNotSeriesOrInput()
    {
        string source = """
//@version=6
indicator("qualifiers")
simple float st = 99.9
float vt = bar_index >= 0 ? 99.9 : 0
plot(color.t(color.new(color.red, 0.9)), "const09")
plot(color.t(color.new(color.red, 10.5)), "const105")
plot(color.t(color.new(color.red, 31.5)), "const315")
plot(color.t(color.new(color.red, 50.5)), "const505")
plot(color.t(color.new(color.red, 99.9)), "const999")
plot(color.t(color.new(color.red, st)), "simple999")
plot(color.t(color.new(color.red, vt)), "series999")
plot(color.t(color.new(color.red, input.float(99.9))), "input999")
plot(color.t(color.rgb(1, 2, 3, 0.9)), "rgb09")
plot(color.t(color.rgb(1, 2, 3, 10.5)), "rgb105")
""";
        var bars = PineLibraryTestSupport.Bars(1);
        var expected = new Dictionary<string, double>
        {
            ["const09"] = 0,
            ["const105"] = 10,
            ["const315"] = 31,
            ["const505"] = 50,
            ["const999"] = 99,
            ["simple999"] = 99,
            ["series999"] = 100,
            ["input999"] = 100,
            ["rgb09"] = 1,
            ["rgb105"] = 11,
        };
        foreach (var pair in expected)
        {
            PineLibraryTestSupport.AssertSeries(new[] { pair.Value },
                PineLibraryTestSupport.Plot(source, pair.Key, bars));
        }
    }

    [Fact]
    public void EveryNamedColorConstantHasTheReferenceArgb()
    {
        var expected = new Dictionary<string, uint>
        {
            ["color.aqua"] = 0xFF00BCD4,
            ["color.black"] = 0xFF363A45,
            ["color.blue"] = 0xFF2962FF,
            ["color.fuchsia"] = 0xFFE040FB,
            ["color.gray"] = 0xFF787B86,
            ["color.green"] = 0xFF4CAF50,
            ["color.lime"] = 0xFF00E676,
            ["color.maroon"] = 0xFF880E4F,
            ["color.navy"] = 0xFF311B92,
            ["color.olive"] = 0xFF808000,
            ["color.orange"] = 0xFFFF9800,
            ["color.purple"] = 0xFF9C27B0,
            ["color.red"] = 0xFFF23645,
            ["color.silver"] = 0xFFB2B5BE,
            ["color.teal"] = 0xFF089981,
            ["color.white"] = 0xFFFFFFFF,
            ["color.yellow"] = 0xFFFDD835,
        };
        foreach (var pair in expected)
        {
            var value = PineBuiltinRegistry.ConstantValue(pair.Key);
            Assert.Equal((double)pair.Value, value.Number);
            Assert.True(PineBuiltinRegistry.IsSupportedConstant(pair.Key));
        }
    }
}
