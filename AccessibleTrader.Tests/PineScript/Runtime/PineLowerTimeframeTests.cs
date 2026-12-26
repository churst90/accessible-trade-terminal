using AccessibleTrader.Core.PineScript.Runtime;
using Xunit;

namespace AccessibleTrader.Tests;

// request.security_lower_tf, and request.security at a timeframe below the chart's: the host hands
// over the lower timeframe's bars (PineRuntimeOptions.LowerBars) and each chart bar reads the values
// of the lower bars inside it, oldest first. TradingView's reference: request.security_lower_tf gives
// an array with one element per lower bar inside the chart bar; a timeframe above the chart's is an
// error unless ignore_invalid_timeframe is true, which gives na.
public class PineLowerTimeframeTests
{
    // Monday 2024-01-01 00:00 UTC.
    private const long Start = 1_704_067_200_000;
    private const long Minute = 60_000;
    private const double N = double.NaN;

    private static PineBar Bar(long time, double close, double volume = 1) =>
        new(time, close, close + 2, close - 1, close, volume);

    // Five-minute bars with close i (from i = first), volume 10 + i.
    private static List<PineBar> Fives(int count, int first = 0) =>
        Enumerable.Range(first, count).Select(i => Bar(Start + i * 5 * Minute, i, 10 + i)).ToList();

    private static List<PineBar> Quarters(int count) =>
        Enumerable.Range(0, count).Select(i => Bar(Start + i * 15 * Minute, i)).ToList();

    private static PineRuntimeOptions Options(Func<string, IReadOnlyList<PineBar>?>? lower) => new()
    {
        TimeframePeriod = "15",
        TimeframeMultiplier = 15,
        SymbolInfo = new PineSymbolInfo { TickerId = "BITSTAMP:BTCUSD", Type = "crypto" },
        LowerBars = lower,
    };

    private static PineRunner Create(string body, Func<string, IReadOnlyList<PineBar>?>? lower) =>
        PineRuntimeTestSupport.CreateRunner("//@version=6\nindicator(\"t\")\n" + body, Options(lower));

    private static PineRunner Run(string body, List<PineBar> chart, Func<string, IReadOnlyList<PineBar>?>? lower)
    {
        var runner = Create(body, lower);
        runner.RunHistory(chart);
        Assert.True(runner.Error is null, runner.Error?.Message);
        return runner;
    }

    private static double[] Values(PineRunner runner, string title) =>
        PineRuntimeTestSupport.Plot(runner, title).ToArray();

    private static void Same(double[] expected, double[] actual) =>
        Assert.Equal(expected.Select(v => double.IsNaN(v) ? "na" : v.ToString("R")),
            actual.Select(v => double.IsNaN(v) ? "na" : v.ToString("R")));

    private const string SizeFirstLast =
        "plot(array.size(a), \"n\")\n" +
        "plot(array.size(a) > 0 ? array.get(a, 0) : na, \"first\")\n" +
        "plot(array.size(a) > 0 ? array.get(a, array.size(a) - 1) : na, \"last\")";

    [Fact]
    public void EachChartBarGetsTheValuesOfTheLowerBarsInsideItOldestFirst()
    {
        var fives = Fives(12);
        var runner = Run("a = request.security_lower_tf(syminfo.tickerid, \"5\", close)\n" + SizeFirstLast,
            Quarters(4), tf => tf == "5" ? fives : null);
        Same([3, 3, 3, 3], Values(runner, "n"));
        Same([0, 3, 6, 9], Values(runner, "first"));
        Same([2, 5, 8, 11], Values(runner, "last"));
    }

    // TradingView works a request's expression out on every bar of the requested data, even where the
    // script's own branches skip the call there: here the condition is false at five minutes, and the
    // running total still counts every five-minute bar (bank case lower-tf-btcusd-4h).
    [Fact]
    public void ACallInABranchTheLowerBarsSkipStillWorksItsExpressionOutOnEveryOne()
    {
        var fives = Fives(12);
        var runner = Run(
            "ok = timeframe.period == \"15\"\n" +
            "plot(ok ? request.security(syminfo.tickerid, \"5\", ta.cum(close)) : na, \"x\")\n" +
            "var float s = na\n" +
            "if ok\n" +
            "    a = request.security_lower_tf(syminfo.tickerid, \"5\", ta.cum(close))\n" +
            "    s := array.sum(a)\n" +
            "plot(s, \"y\")",
            Quarters(4), tf => tf == "5" ? fives : null);
        Same([3, 15, 36, 66], Values(runner, "x"));
        Same([4, 31, 85, 166], Values(runner, "y"));
    }

    // A script with a lower and a higher request runs whole at the higher timeframe too, to answer the
    // higher one; there the lower call is a request inside a request and gives an empty array, so the
    // code around it still runs. The chart's own count is the four five-minute bars inside each bar.
    [Fact]
    public void ALowerRequestInsideTheHigherTimeframesRunGivesAnEmptyArray()
    {
        var fives = Fives(24);
        var runner = Run(
            "a = request.security_lower_tf(syminfo.tickerid, \"5\", close)\n" +
            "n = array.size(a)\n" +
            "plot(n, \"n\")\n" +
            "plot(request.security(syminfo.tickerid, \"60\", n, lookahead = barmerge.lookahead_on), \"hour\")",
            Quarters(8), tf => tf == "5" ? fives : null);
        Same([3, 3, 3, 3, 3, 3, 3, 3], Values(runner, "n"));
        Same([0, 0, 0, 0, 0, 0, 0, 0], Values(runner, "hour"));
    }

    [Fact]
    public void RequestSecurityBelowTheChartGivesTheLastLowerBarOrTheFirstWithLookaheadOn()
    {
        var fives = Fives(12);
        var runner = Run(
            "plot(request.security(syminfo.tickerid, \"5\", close), \"off\")\n" +
            "plot(request.security(syminfo.tickerid, \"5\", close, lookahead = barmerge.lookahead_on), \"on\")",
            Quarters(4), tf => tf == "5" ? fives : null);
        Same([2, 5, 8, 11], Values(runner, "off"));
        Same([0, 3, 6, 9], Values(runner, "on"));
    }

    [Fact]
    public void TheExpressionKeepsItsHistoryAtTheLowerTimeframeIncludingBarsBeforeTheChart()
    {
        // The five-minute bars start an hour before the chart: they warm the expression up.
        var fives = Fives(24, first: -12);
        var runner = Run(
            "a = request.security_lower_tf(syminfo.tickerid, \"5\", close - close[1])\n" + SizeFirstLast + "\n" +
            "plot(request.security(syminfo.tickerid, \"5\", ta.sma(close, 3)), \"sma\")",
            Quarters(4), tf => tf == "5" ? fives : null);
        Same([1, 1, 1, 1], Values(runner, "first"));
        Same([1, 4, 7, 10], Values(runner, "sma"));
    }

    [Fact]
    public void ChartBarsBeforeTheLowerBarsGetEmptyArraysAndNa()
    {
        var fives = Fives(6, first: 6);
        var runner = Run(
            "a = request.security_lower_tf(syminfo.tickerid, \"5\", close)\n" + SizeFirstLast + "\n" +
            "plot(request.security(syminfo.tickerid, \"5\", close), \"x\")",
            Quarters(4), tf => tf == "5" ? fives : null);
        Same([0, 0, 3, 3], Values(runner, "n"));
        Same([N, N, 8, 11], Values(runner, "x"));
    }

    [Fact]
    public void AMissingLowerBarLeavesItsElementOut()
    {
        var fives = Fives(6);
        fives.RemoveAt(4);
        var runner = Run("a = request.security_lower_tf(syminfo.tickerid, \"5\", close)\n" + SizeFirstLast,
            Quarters(2), tf => tf == "5" ? fives : null);
        Same([3, 2], Values(runner, "n"));
        Same([3, 5], new[] { Values(runner, "first")[1], Values(runner, "last")[1] });
    }

    [Fact]
    public void ATupleGivesOneArrayPerItem()
    {
        var fives = Fives(6);
        var runner = Run(
            "[c, v] = request.security_lower_tf(syminfo.tickerid, \"5\", [close, volume])\n" +
            "plot(array.sum(c), \"c\")\nplot(array.sum(v), \"v\")",
            Quarters(2), tf => tf == "5" ? fives : null);
        Same([3, 12], Values(runner, "c"));
        Same([33, 42], Values(runner, "v"));
    }

    [Fact]
    public void TheChartsOwnTimeframeGivesOneElementWorkedOutOnTheChart()
    {
        int asked = 0;
        var runner = Run(
            "a = request.security_lower_tf(syminfo.tickerid, \"15\", close * 2)\n" + SizeFirstLast,
            Quarters(3), _ => { asked++; return null; });
        Same([1, 1, 1], Values(runner, "n"));
        Same([0, 2, 4], Values(runner, "last"));
        Assert.Equal(0, asked);
    }

    [Fact]
    public void AHigherTimeframeStopsTheScriptUnlessIgnoreInvalidTimeframeIsTrue()
    {
        var runner = Create("a = request.security_lower_tf(syminfo.tickerid, \"60\", close)\nplot(array.size(a), \"n\")",
            _ => null);
        runner.RunHistory(Quarters(2));
        Assert.NotNull(runner.Error);
        Assert.Contains("request.security_lower_tf asked for the 60 timeframe, above the chart's 15", runner.Error!.Message);

        var ignored = Run(
            "a = request.security_lower_tf(syminfo.tickerid, \"60\", close, ignore_invalid_timeframe = true)\n" +
            "plot(na(a) ? 1 : 0, \"na\")",
            Quarters(2), _ => null);
        Same([1, 1], Values(ignored, "na"));
    }

    [Fact]
    public void BarsTheHostIsStillFetchingGiveEmptyArraysAndAreListed()
    {
        var runner = Run(
            "a = request.security_lower_tf(syminfo.tickerid, \"5\", close)\nplot(array.size(a), \"n\")\n" +
            "plot(request.security(syminfo.tickerid, \"1\", close), \"x\")",
            Quarters(2), _ => null);
        Same([0, 0], Values(runner, "n"));
        Same([N, N], Values(runner, "x"));
        Assert.Equal(new[] { "1", "5" }, runner.MissingTimeframes.OrderBy(t => t, StringComparer.Ordinal));
    }

    [Fact]
    public void WithNoLookupALowerTimeframeStopsTheScript()
    {
        var runner = Create("a = request.security_lower_tf(syminfo.tickerid, \"5\", close)\nplot(array.size(a), \"n\")", null);
        runner.RunHistory(Quarters(2));
        Assert.NotNull(runner.Error);
        Assert.Contains("request.security_lower_tf asked for the 5 timeframe, below the chart's 15. " +
            "Lower timeframes are not available here", runner.Error!.Message);
        Assert.Empty(runner.MissingTimeframes);
    }

    [Fact]
    public void EveryBarGetsAFreshArrayEvenAnEmptyOne()
    {
        var fives = Fives(6);
        const string body =
            "a = request.security_lower_tf(syminfo.tickerid, \"5\", close)\narray.push(a, 100)\nplot(array.size(a), \"n\")";
        Same([4, 4], Values(Run(body, Quarters(2), tf => tf == "5" ? fives : null), "n"));
        Same([1, 1], Values(Run(body, Quarters(2), _ => null), "n"));
    }

    [Fact]
    public void LiveLowerBarsFormAndCloseWithTheChartBar()
    {
        var fives = Fives(6);
        var runner = Run(
            "a = request.security_lower_tf(syminfo.tickerid, \"5\", close)\n" + SizeFirstLast + "\n" +
            "v = request.security_lower_tf(syminfo.tickerid, \"5\", volume)\nplot(array.sum(v), \"v\")",
            Quarters(2), tf => tf == "5" ? fives : null);
        long t = Start + 30 * Minute;

        // The chart's third bar opens with its first five minutes forming.
        fives.Add(Bar(t, 40, volume: 5));
        runner.UpdateForming(Bar(t, 40));
        Assert.Equal(1, Values(runner, "n")[2]);
        fives[6] = Bar(t, 41, volume: 6);
        runner.UpdateForming(Bar(t, 41));
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal(1, Values(runner, "n")[2]);
        Assert.Equal(41, Values(runner, "last")[2]);
        Assert.Equal(6, Values(runner, "v")[2]);

        // A second five minutes starts: the first is finished.
        fives.Add(Bar(t + 5 * Minute, 42, volume: 7));
        runner.UpdateForming(Bar(t + 5 * Minute, 42));
        Assert.Equal(2, Values(runner, "n")[2]);
        Assert.Equal(41, Values(runner, "first")[2]);
        Assert.Equal(13, Values(runner, "v")[2]);

        // The chart bar closes before the host has the last five minutes.
        runner.CloseBar(Bar(t + 5 * Minute, 42));
        Assert.Equal(2, Values(runner, "n")[2]);

        // The next chart bar reads only its own.
        fives.Add(Bar(t + 15 * Minute, 50, volume: 1));
        runner.UpdateForming(Bar(t + 15 * Minute, 50));
        Assert.True(runner.Error is null, runner.Error?.Message);
        Assert.Equal(1, Values(runner, "n")[3]);
        Assert.Equal(50, Values(runner, "last")[3]);
    }

    [Fact]
    public void AFailureAtTheLowerTimeframeNamesIt()
    {
        var fives = Fives(6);
        var runner = Create(
            "e = array.new_float(0)\n" +
            "a = request.security_lower_tf(syminfo.tickerid, \"5\", timeframe.period == \"5\" ? array.get(e, 0) : 0.0)\n" +
            "plot(close, \"x\")",
            tf => tf == "5" ? fives : null);
        runner.RunHistory(Quarters(2));
        Assert.NotNull(runner.Error);
        Assert.Contains("while working out a request at the 5 timeframe", runner.Error!.Message);
    }

    [Fact]
    public void TradingViewsTaLibraryPatternRunsFromATupleOfThreeArrays()
    {
        var fives = Fives(6);
        var runner = Run(
            "upAndDown() =>\n" +
            "    float pos = 0.0\n" +
            "    float neg = 0.0\n" +
            "    if close > open\n" +
            "        pos += volume\n" +
            "    else\n" +
            "        neg -= volume\n" +
            "    [pos, neg, 0.0]\n" +
            "[p, n, _] = request.security_lower_tf(syminfo.tickerid, \"5\", upAndDown())\n" +
            "plot(array.sum(p), \"p\")\nplot(array.sum(n), \"neg\")",
            Quarters(2), tf => tf == "5" ? fives : null);
        // Open equals close on these bars, so every bar counts as down.
        Same([0, 0], Values(runner, "p"));
        Same([-33, -42], Values(runner, "neg"));
    }
}
