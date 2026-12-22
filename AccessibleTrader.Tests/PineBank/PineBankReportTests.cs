using AccessibleTrader.StrategyLab.PineBank;

namespace AccessibleTrader.Tests;

public class PineBankReportTests
{
    private static PineCase MakeCase(
        string id = "case-one",
        string title = "Test",
        string symbol = "SYNTH",
        long intervalSeconds = 86400,
        int bars = 3,
        string[]? plots = null,
        Dictionary<string, double[]>? values = null)
    {
        string[] plotTitles = plots ?? ["p"];
        var barList = new PineBar[bars];
        for (int i = 0; i < bars; i++)
            barList[i] = new PineBar(1704067200 + i * intervalSeconds, 1, 1, 1, 1, 1);
        var plotValues = values ?? plotTitles.ToDictionary(t => t, _ => new double[bars]);
        return new PineCase
        {
            Id = id,
            Title = title,
            ScriptFile = "script.pine",
            CaptureFile = "capture.csv",
            Symbol = symbol,
            IntervalSeconds = intervalSeconds,
            Captured = "2026-12-21",
            Source = "Test",
            Licence = "GPL-3.0-or-later",
            Tolerance = 1e-9,
            Plots = plotTitles,
            Script = "",
            Bars = barList,
            PlotValues = plotValues,
        };
    }

    private static PineEngineRun Engine(
        string name,
        PineEngineStatus status,
        PineCaseComparison? comparison = null,
        string? message = null,
        double seconds = 0)
    {
        return new PineEngineRun(
            name,
            new PineEngineResult(status, null, message, TimeSpan.FromSeconds(seconds)),
            comparison);
    }

    private static PinePlotComparison Plot(
        string title,
        bool passed,
        int bars = 3000,
        int naMismatches = 0,
        int overTolerance = 0,
        double worstDifference = 0,
        PineBadBar? firstBad = null,
        bool missing = false,
        bool lengthMismatch = false,
        int engineBars = 3000,
        int caseBars = 3000)
    {
        return new PinePlotComparison
        {
            Title = title,
            Passed = passed,
            Bars = bars,
            NaMismatches = naMismatches,
            OverTolerance = overTolerance,
            WorstDifference = worstDifference,
            FirstBad = firstBad,
            Missing = missing,
            LengthMismatch = lengthMismatch,
            EngineBars = engineBars,
            CaseBars = caseBars,
        };
    }

    private static PineCaseComparison Comparison(params PinePlotComparison[] plots)
    {
        int passed = plots.Count(p => p.Passed);
        return new PineCaseComparison
        {
            Plots = plots,
            Passed = passed == plots.Length,
            PlotsPassed = passed,
            PlotsTotal = plots.Length,
        };
    }

    [Fact]
    public void Case_line_names_symbol_interval_bars_and_plots()
    {
        PineCase c = MakeCase(
            id: "vortex-btcusd-1d",
            title: "Vortex Indicator",
            symbol: "BITSTAMP:BTCUSD",
            intervalSeconds: 86400,
            bars: 3000,
            plots: ["VI+", "VI-"]);
        var run = new PineBankRun(
        [
            new PineCaseRun(c, [Engine("ATT", PineEngineStatus.NotImplemented)]),
        ]);

        string text = PineBankReport.FormatText(run, verbose: false);

        Assert.Contains(
            "Case vortex-btcusd-1d: Vortex Indicator, BITSTAMP:BTCUSD, 1 day, 3,000 bars, 2 plots",
            text);
    }

    [Theory]
    [InlineData(60, "1 minute")]
    [InlineData(900, "15 minutes")]
    [InlineData(3600, "1 hour")]
    [InlineData(14400, "4 hours")]
    [InlineData(86400, "1 day")]
    [InlineData(604800, "1 week")]
    [InlineData(120, "120 seconds")]
    public void Interval_is_described_in_words(long seconds, string expected)
    {
        Assert.Equal(expected, PineBankReport.DescribeInterval(seconds));
    }

    [Fact]
    public void Passing_plot_is_shown_only_with_verbose()
    {
        PineCase c = MakeCase(plots: ["p"]);
        PineCaseComparison comp = Comparison(
            Plot("p", passed: true, bars: 3000, worstDifference: 0.0021));
        var run = new PineBankRun(
        [
            new PineCaseRun(c, [Engine("PineTS", PineEngineStatus.Ok, comp, seconds: 1.2)]),
        ]);

        string verbose = PineBankReport.FormatText(run, verbose: true);
        Assert.Contains(
            "    p: passes. 3,000 bars, 0 na mismatches, 0 over tolerance, worst difference 0.0021",
            verbose);

        string quiet = PineBankReport.FormatText(run, verbose: false);
        Assert.DoesNotContain("    p:", quiet);
    }

    [Fact]
    public void Failing_plot_line_pins_the_exact_sentence()
    {
        long time = new DateTimeOffset(2016, 3, 4, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        PineCase c = MakeCase(plots: ["VI+"]);
        PinePlotComparison plot = Plot(
            "VI+",
            passed: false,
            bars: 3000,
            naMismatches: 12,
            overTolerance: 40,
            worstDifference: 0.0021,
            firstBad: new PineBadBar(17, time, 1.0123, 1.0144));
        var run = new PineBankRun(
        [
            new PineCaseRun(c, [Engine("PineTS", PineEngineStatus.Ok, Comparison(plot))]),
        ]);

        string text = PineBankReport.FormatText(run, verbose: false);

        Assert.Contains(
            "    VI+: fails. 3,000 bars, 12 na mismatches, 40 over tolerance, worst difference 0.0021, first at bar 17 (2016-03-04 00:00 UTC), ours 1.0123, TradingView 1.0144",
            text);
    }

    [Fact]
    public void Missing_plot_line_pins_the_exact_sentence()
    {
        PineCase c = MakeCase(plots: ["VI+"]);
        var run = new PineBankRun(
        [
            new PineCaseRun(c,
            [
                Engine("PineTS", PineEngineStatus.Ok,
                    Comparison(Plot("VI+", passed: false, missing: true, bars: 0))),
            ]),
        ]);

        string text = PineBankReport.FormatText(run, verbose: false);

        Assert.Contains("    VI+: missing from this engine's output", text);
    }

    [Fact]
    public void Engine_status_lines_match_the_pinned_sentences()
    {
        PineCase c = MakeCase(plots: ["a", "b"]);
        PineCaseComparison okComparison = Comparison(Plot("a", passed: true), Plot("b", passed: true));
        var run = new PineBankRun(
        [
            new PineCaseRun(c,
            [
                Engine("PineTS", PineEngineStatus.Ok, okComparison, seconds: 1.2),
                Engine("ATT", PineEngineStatus.NotImplemented),
                Engine("N", PineEngineStatus.NotImplemented, message: "Not available yet: ta.atr"),
                Engine("U", PineEngineStatus.Unavailable, message: "missing pinets"),
                Engine("E", PineEngineStatus.Error, message: "bad json"),
            ]),
        ]);

        string text = PineBankReport.FormatText(run, verbose: false);

        Assert.Contains("  PineTS: 2 of 2 plots match (1.2 s)", text);
        string[] lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        Assert.Contains("  ATT: not implemented", lines);
        Assert.Contains("  N: not implemented, Not available yet: ta.atr", lines);
        Assert.Contains("  U: unavailable, missing pinets", text);
        Assert.Contains("  E: error, bad json", text);
    }

    [Fact]
    public void Scorecard_line_pins_counts_and_not_run()
    {
        PineCase c1 = MakeCase(id: "case-one", plots: ["a", "b"]);
        PineCase c2 = MakeCase(id: "case-two", plots: ["c"]);
        var c1Plots = Comparison(Plot("a", true), Plot("b", true));
        var c2Plots = Comparison(Plot("c", false, overTolerance: 1));
        var run = new PineBankRun(
        [
            new PineCaseRun(c1,
            [
                Engine("PineTS", PineEngineStatus.Ok, c1Plots),
                Engine("ATT", PineEngineStatus.NotImplemented),
            ]),
            new PineCaseRun(c2,
            [
                Engine("PineTS", PineEngineStatus.Ok, c2Plots),
                Engine("ATT", PineEngineStatus.Error, message: "boom"),
            ]),
        ]);

        string text = PineBankReport.FormatText(run, verbose: false);

        Assert.Contains("Scorecard, PineTS: 1 of 2 cases match, 2 of 3 plots, 0 not run", text);
        Assert.Contains("Scorecard, ATT: 0 of 2 cases match, 0 of 3 plots, 2 not run", text);
    }

    [Fact]
    public void Running_over_the_self_test_case_has_output_and_no_em_dash()
    {
        string fixture = Path.Combine(
            RepoPaths.RepoRoot(), "AccessibleTrader.Tests", "Fixtures", "PineBank");
        var output = new StringWriter();
        var error = new StringWriter();

        int code = PineBankCommand.Run(
            ["--cases", fixture, "--engine", "att"], output, error);

        string text = output.ToString();
        Assert.Equal(0, code);
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.DoesNotContain("\u2014", text);
        Assert.Contains("Case harness-selftest: Harness selftest, SYNTHETIC, 1 day, 60 bars, 3 plots", text);
        Assert.Contains("  ATT: 3 of 3 plots match", text);
        Assert.Contains("Scorecard, ATT:", text);
    }
}
