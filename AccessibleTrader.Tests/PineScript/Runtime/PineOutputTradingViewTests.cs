using System.Globalization;
using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// TradingView's own record of every chart output in probes o1 to o5 (captured 2026-12-22 on one
// symbol; the scripts use bar_index and literals only, so any bars reproduce them): each output's
// name, values and colours per bar, its look, the fills' sides and colours, and the levels.
// Keys are "<title>#<n>", the n-th output with that title, because TradingView keeps duplicate
// titles. Colours are ARGB hex; TradingView's own defaults stand in where the script gave none.
public class PineOutputTradingViewTests
{
    private const int BarCount = 150;

    internal static string OutputsDir()
    {
        string inOutput = Path.Combine(AppContext.BaseDirectory, "Fixtures", "PineScript", "Runtime", "Outputs");
        if (Directory.Exists(inOutput)) return inOutput;
        return Path.Combine(RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineScript", "Runtime", "Outputs");
    }

    public static IEnumerable<object[]> ProbeFiles() =>
        Directory.GetFiles(OutputsDir(), "*.pine")
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => new object[] { Path.GetFileNameWithoutExtension(f) });

    private sealed record Fact(string Group, string Key, string Field, string Value);

    private static List<Fact> Facts(string name) =>
        File.ReadAllLines(Path.Combine(OutputsDir(), name + ".expected.tsv"))
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Split('\t'))
            .Select(p => new Fact(p[0], p[1], p[2], p[3]))
            .ToList();

    private static PineRunner Run(string name)
    {
        string source = File.ReadAllText(Path.Combine(OutputsDir(), name + ".pine"));
        var runner = PineRuntimeTestSupport.Run(source, BarCount);
        Assert.Null(runner.Error);
        Assert.Empty(runner.Unsupported);
        return runner;
    }

    private static Dictionary<string, T> Keyed<T>(IEnumerable<T> items, Func<T, string> title)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var keyed = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            string t = title(item);
            seen[t] = seen.GetValueOrDefault(t) + 1;
            keyed[$"{t}#{seen[t]}"] = item;
        }
        return keyed;
    }

    private static string Hex(uint? colour) => colour is { } c ? c.ToString("X8", CultureInfo.InvariantCulture) : "na";

    private static string Number(double value) =>
        double.IsNaN(value) ? "na" : value.ToString("R", CultureInfo.InvariantCulture);

    private static void AssertNumbers(string what, string expected, IReadOnlyList<double> actual)
    {
        var want = expected.Split(',');
        Assert.True(actual.Count >= want.Length, $"{what}: {actual.Count} bars recorded");
        for (int i = 0; i < want.Length; i++)
        {
            if (want[i] == "na")
            {
                Assert.True(double.IsNaN(actual[i]), $"{what} bar {i}: expected na, got {Number(actual[i])}");
                continue;
            }
            double w = double.Parse(want[i], CultureInfo.InvariantCulture);
            Assert.True(Math.Abs(w - actual[i]) <= 1e-9 * Math.Max(1, Math.Abs(w)),
                $"{what} bar {i}: expected {want[i]}, got {Number(actual[i])}");
        }
    }

    // TradingView's sin(49 / 5) is one unit in the last place above .NET's (its Wave value at bar 49 is
    // -3.6647912925192845, .NET gives ...836), which tips the gradient's alpha from 254 to 255 there.
    // The listed bars must still differ, so the list is emptied the day the two agree.
    private static readonly Dictionary<string, int[]> KnownDifferences = new(StringComparer.Ordinal)
    {
        ["o1 Circles#1 colour"] = [49],
    };

    private static void AssertColours(string what, string expected, Func<int, uint?> actual)
    {
        var want = expected.Split(',');
        int[] known = KnownDifferences.GetValueOrDefault(what, []);
        Assert.All(known, i => Assert.False(Matches(want[i], actual(i)), $"{what} bar {i} now agrees; empty the list"));
        var wrong = Enumerable.Range(0, want.Length).Where(i => !known.Contains(i) && !Matches(want[i], actual(i)))
            .Select(i => $"bar {i}: expected {want[i]}, got {Hex(actual(i))}").ToList();
        Assert.True(wrong.Count == 0, $"{what}, {wrong.Count} bars: " + string.Join("; ", wrong));
    }

    // "~" marks a colour TradingView gave as rgba() text, whose alpha it prints as a rounded fraction
    // (0.3 for both 76 and 77): the channels must match and the alpha be within 1.
    private static bool Matches(string want, uint? actual)
    {
        if (!want.EndsWith('~')) return want == Hex(actual);
        if (actual is not { } colour) return false;
        uint wanted = uint.Parse(want[..^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (wanted & 0xFFFFFF) == (colour & 0xFFFFFF) && Math.Abs((int)(wanted >> 24) - (int)(colour >> 24)) <= 1;
    }

    private static string StyleOf(PinePlotSeries series, string field) => field switch
    {
        "display" => ((uint)series.Style.Display).ToString(CultureInfo.InvariantCulture),
        "plottype" => series.Kind == PinePlotKind.Shape ? series.Style.Shape! : series.Style.PlotStyle!,
        "linewidth" => series.Style.LineWidth.ToString(CultureInfo.InvariantCulture),
        "trackprice" => series.Style.TrackPrice ? "true" : "false",
        "location" => series.Style.Location!,
        "char" => series.Style.Char!,
        "textcolour" => series.Style.TextColour is { } c ? Hex(c) : "none",
        "wickcolour" => Hex(series.Style.WickColour ?? PineOutputDefaults.CandleWickColour),
        "bordercolour" => Hex(series.Style.BorderColour ?? PineOutputDefaults.CandleBorderColour),
        "colourup" => Hex(series.Style.ColourUp ?? PineOutputDefaults.ArrowUpColour),
        "colourdown" => Hex(series.Style.ColourDown ?? PineOutputDefaults.ArrowDownColour),
        "message" => series.AlertMessage ?? "none",
        _ => throw new InvalidOperationException("unknown style field " + field),
    };

    [Fact]
    public void VacuityFiveProbesAndEveryKindOfOutput()
    {
        var names = ProbeFiles().Select(o => (string)o[0]).ToList();
        Assert.Equal(["o1", "o2", "o3", "o4", "o5"], names);
        var facts = names.SelectMany(Facts).ToList();
        Assert.Equal(44, facts.Count(f => f.Group == "series" && f.Field == "value"));
        Assert.Equal(49, names.Sum(n => Facts(n).Where(f => f.Group == "series").Select(f => f.Key).Distinct().Count()));
        Assert.Equal(5, facts.Count(f => f.Group == "fill" && f.Field == "sides"));
        Assert.Equal(7, facts.Count(f => f.Group == "level" && f.Field == "price"));
        Assert.All(facts.Where(f => f.Group is "series" or "fill" && f.Field != "sides"),
            f => Assert.Equal(BarCount, f.Value.Split(',').Length));
    }

    [Theory]
    [MemberData(nameof(ProbeFiles))]
    public void OutputsMatchTradingView(string name)
    {
        var runner = Run(name);
        var facts = Facts(name);
        var series = Keyed(runner.Plots, s => s.Title);
        var fills = Keyed(runner.Fills, f => f.Title);
        var levels = Keyed(runner.Levels, l => l.Title);

        // Nothing more and nothing less than TradingView shows.
        Assert.Equal(facts.Where(f => f.Group == "series").Select(f => f.Key).Distinct().Order(),
            series.Keys.Order());
        Assert.Equal(facts.Where(f => f.Group == "fill").Select(f => f.Key).Distinct().Order(), fills.Keys.Order());
        Assert.Equal(facts.Where(f => f.Group == "level").Select(f => f.Key).Distinct().Order(), levels.Keys.Order());

        string KeyOf(PineOutputHandle? handle) => handle switch
        {
            { Kind: PineOutputHandleKind.Plot } h => series.First(p => ReferenceEquals(p.Value, runner.Plots[h.Id])).Key,
            { Kind: PineOutputHandleKind.Level } h => levels.First(l => l.Value.Id == h.Id).Key,
            _ => "none",
        };

        foreach (var fact in facts)
        {
            string what = $"{name} {fact.Key} {fact.Field}";
            switch (fact.Group)
            {
                case "series":
                {
                    var s = series[fact.Key];
                    switch (fact.Field)
                    {
                        case "value":
                            if (s.Kind is PinePlotKind.Background or PinePlotKind.BarColour) break;
                            AssertNumbers(what, fact.Value, s.Values);
                            break;
                        case "open": AssertNumbers(what, fact.Value, s.Open); break;
                        case "high": AssertNumbers(what, fact.Value, s.High); break;
                        case "low": AssertNumbers(what, fact.Value, s.Low); break;
                        case "colour":
                            Assert.True(s.HasColour, what + ": no colours recorded");
                            AssertColours(what, fact.Value, i => s.Colours[i]);
                            break;
                    }
                    break;
                }
                case "style":
                    Assert.True(fact.Value == StyleOf(series[fact.Key], fact.Field),
                        $"{what}: expected {fact.Value}, got {StyleOf(series[fact.Key], fact.Field)}");
                    break;
                case "fill":
                {
                    var f = fills[fact.Key];
                    switch (fact.Field)
                    {
                        case "sides": Assert.Equal(fact.Value, $"{KeyOf(f.First)},{KeyOf(f.Second)}"); break;
                        case "colour":
                            AssertColours(what, fact.Value,
                                i => f.HasColour ? f.Colours[i] : PineOutputDefaults.FillColour);
                            break;
                        case "topvalue": AssertNumbers(what, fact.Value, f.TopValues); break;
                        case "bottomvalue": AssertNumbers(what, fact.Value, f.BottomValues); break;
                        case "topcolour": AssertColours(what, fact.Value, i => f.TopColours[i]); break;
                        case "bottomcolour": AssertColours(what, fact.Value, i => f.BottomColours[i]); break;
                        default: throw new InvalidOperationException(what);
                    }
                    break;
                }
                case "level":
                {
                    var l = levels[fact.Key];
                    string actual = fact.Field switch
                    {
                        "price" => Number(l.Price),
                        "colour" => l.Colour is { } c ? Hex(c) : "none",
                        "linestyle" => l.LineStyle,
                        "linewidth" => l.LineWidth.ToString(CultureInfo.InvariantCulture),
                        _ => throw new InvalidOperationException(what),
                    };
                    Assert.True(fact.Value == actual || (fact.Field == "price" && double.Parse(fact.Value, CultureInfo.InvariantCulture) == l.Price),
                        $"{what}: expected {fact.Value}, got {actual}");
                    break;
                }
                default:
                    throw new InvalidOperationException(what);
            }
        }
    }

    // Outputs with no colour from the script: TradingView paints them in its own colour, which the
    // chart supplies, so the runtime records none.
    [Fact]
    public void OutputsWithoutAColourRecordNone()
    {
        var o3 = Run("o3");
        var plain = o3.Plots.Where(p => p.Kind is PinePlotKind.Line or PinePlotKind.Character or PinePlotKind.Arrow
            or PinePlotKind.Candle or PinePlotKind.OhlcBar).ToList();
        Assert.Equal(8, plain.Count);
        Assert.All(plain, p => Assert.False(p.HasColour, p.Title));
        Assert.All(plain, p => Assert.Empty(p.Colours));
    }

    [Fact]
    public void IndicatorDeclarationIsRecorded()
    {
        var info = Run("o1").Indicator;
        Assert.Equal("ATT o1", info.Title);
        Assert.Equal("O1", info.ShortTitle);
        Assert.False(info.Overlay);
        Assert.Equal("price", info.Format);
        Assert.Equal(3, info.Precision);
        Assert.True(Run("o2").Indicator.Overlay);
    }

    [Fact]
    public void AlertConditionsKeepTheirMessage()
    {
        var o2 = Run("o2").Plots.Single(p => p.Kind == PinePlotKind.AlertCondition);
        Assert.Equal("Crossed up", o2.AlertMessage);
        var o3 = Run("o3").Plots.Single(p => p.Kind == PinePlotKind.AlertCondition);
        Assert.Equal(PineOutputDefaults.AlertMessage, o3.AlertMessage);
        Assert.False(o3.HasTitle);
    }
}
