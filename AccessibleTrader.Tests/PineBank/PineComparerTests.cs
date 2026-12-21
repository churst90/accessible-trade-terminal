using AccessibleTrader.StrategyLab.PineBank;

namespace AccessibleTrader.Tests;

public class PineComparerTests
{
    private const long StartTime = 1704067200;
    private const long Step = 86400;

    private static PineCase MakeCase(double[] tv, double tolerance = 1e-9, string title = "p")
    {
        var bars = new PineBar[tv.Length];
        for (int i = 0; i < tv.Length; i++)
            bars[i] = new PineBar(StartTime + i * Step, 1, 1, 1, 1, 1);
        return new PineCase
        {
            Id = "test",
            Title = "Test",
            ScriptFile = "script.pine",
            CaptureFile = "capture.csv",
            Symbol = "SYNTH",
            IntervalSeconds = 86400,
            Captured = "2026-12-21",
            Source = "Test",
            Licence = "GPL-3.0-or-later",
            Tolerance = tolerance,
            Plots = [title],
            Notes = "",
            Script = "",
            Bars = bars,
            PlotValues = new Dictionary<string, double[]> { [title] = tv },
        };
    }

    private static Dictionary<string, double[]> Output(params (string Title, double[] Values)[] plots)
    {
        var result = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var (title, values) in plots)
            result[title] = values;
        return result;
    }

    [Fact]
    public void Exact_match_passes()
    {
        PineCase c = MakeCase([1.0, 2.0, 3.0]);
        PineCaseComparison r = PineComparer.Compare(c, Output(("p", [1.0, 2.0, 3.0])));

        Assert.True(r.Passed);
        Assert.Equal(1, r.PlotsPassed);
        Assert.Equal(1, r.PlotsTotal);
        Assert.Equal(0, r.ExtraPlots);
        PinePlotComparison plot = Assert.Single(r.Plots);
        Assert.Equal("p", plot.Title);
        Assert.Equal(3, plot.Bars);
        Assert.Equal(0, plot.NaMismatches);
        Assert.Equal(0, plot.OverTolerance);
        Assert.Equal(0, plot.WorstDifference);
        Assert.Null(plot.FirstBad);
        Assert.False(plot.Missing);
        Assert.False(plot.LengthMismatch);
        Assert.True(plot.Passed);
    }

    [Fact]
    public void Relative_rule_passes_a_large_value_within_relative_tolerance()
    {
        PineCase c = MakeCase([1_000_000.0]);
        PineCaseComparison r = PineComparer.Compare(c, Output(("p", [1_000_000.0001])));

        Assert.True(r.Passed);
        Assert.True(r.Plots[0].Passed);
    }

    [Fact]
    public void Relative_rule_fails_a_small_value_whose_difference_exceeds_the_absolute_floor()
    {
        PineCase c = MakeCase([0.5]);
        PineCaseComparison r = PineComparer.Compare(c, Output(("p", [0.50000001])));

        Assert.False(r.Passed);
        Assert.False(r.Plots[0].Passed);
        Assert.Equal(1, r.Plots[0].OverTolerance);
        Assert.Equal(0, r.Plots[0].NaMismatches);
    }

    [Fact]
    public void Relative_rule_passes_a_small_value_within_the_absolute_floor()
    {
        PineCase c = MakeCase([0.5]);
        PineCaseComparison r = PineComparer.Compare(c, Output(("p", [0.5000000001])));

        Assert.True(r.Passed);
        Assert.True(r.Plots[0].Passed);
    }

    [Fact]
    public void Na_against_a_number_fails_both_ways_and_counts_as_na_mismatch_not_over_tolerance()
    {
        PineCase c = MakeCase([double.NaN, 1.0, double.NaN]);
        PineCaseComparison r = PineComparer.Compare(c, Output(("p", [1.0, double.NaN, double.NaN])));

        Assert.False(r.Passed);
        PinePlotComparison plot = r.Plots[0];
        Assert.Equal(2, plot.NaMismatches);
        Assert.Equal(0, plot.OverTolerance);
        Assert.NotNull(plot.FirstBad);
        Assert.Equal(0, plot.FirstBad!.BarIndex);
        Assert.Equal(1.0, plot.FirstBad.Ours);
        Assert.True(double.IsNaN(plot.FirstBad.TradingView));
    }

    [Fact]
    public void First_bad_is_the_first_failing_bar_with_its_time_and_both_values()
    {
        PineCase c = MakeCase([1.0, 2.0, 3.0, 4.0]);
        PineCaseComparison r = PineComparer.Compare(c, Output(("p", [1.0, 2.5, 0.0, 4.0])));

        Assert.False(r.Passed);
        PinePlotComparison plot = r.Plots[0];
        Assert.Equal(2, plot.OverTolerance);
        Assert.Equal(3.0, plot.WorstDifference);
        PineBadBar first = Assert.IsType<PineBadBar>(plot.FirstBad);
        Assert.Equal(1, first.BarIndex);
        Assert.Equal(StartTime + Step, first.Time);
        Assert.Equal(2.5, first.Ours);
        Assert.Equal(2.0, first.TradingView);
    }

    [Fact]
    public void Worst_difference_uses_bars_where_both_sides_are_numbers()
    {
        PineCase c = MakeCase([double.NaN, 10.0, 20.0]);
        PineCaseComparison r = PineComparer.Compare(c, Output(("p", [5.0, 10.1, double.NaN])));

        PinePlotComparison plot = r.Plots[0];
        Assert.Equal(2, plot.NaMismatches);
        Assert.Equal(0.1, plot.WorstDifference, 12);
    }

    [Fact]
    public void Missing_plot_fails_and_says_it_is_missing()
    {
        PineCase c = MakeCase([1.0, 2.0]);
        PineCaseComparison r = PineComparer.Compare(c, Output());

        Assert.False(r.Passed);
        Assert.Equal(0, r.PlotsPassed);
        PinePlotComparison plot = Assert.Single(r.Plots);
        Assert.True(plot.Missing);
        Assert.False(plot.Passed);
        Assert.Equal(0, plot.Bars);
        Assert.Equal(2, plot.CaseBars);
    }

    [Fact]
    public void Shorter_engine_array_is_a_length_mismatch_and_compares_the_prefix()
    {
        PineCase c = MakeCase([1.0, 2.0, 3.0, 4.0]);
        PineCaseComparison r = PineComparer.Compare(c, Output(("p", [1.0, 2.0])));

        Assert.False(r.Passed);
        PinePlotComparison plot = r.Plots[0];
        Assert.True(plot.LengthMismatch);
        Assert.False(plot.Passed);
        Assert.Equal(2, plot.Bars);
        Assert.Equal(2, plot.EngineBars);
        Assert.Equal(4, plot.CaseBars);
        Assert.Equal(0, plot.OverTolerance);
        Assert.Equal(0, plot.NaMismatches);
    }

    [Fact]
    public void Extra_plots_are_ignored_and_counted()
    {
        PineCase c = MakeCase([1.0, 2.0]);
        var output = Output(
            ("p", [1.0, 2.0]),
            ("extra one", [99.0, 99.0]),
            ("extra two", [double.NaN, 0.0]));

        PineCaseComparison r = PineComparer.Compare(c, output);

        Assert.True(r.Passed);
        Assert.Equal(2, r.ExtraPlots);
        Assert.Single(r.Plots);
    }

    [Fact]
    public void Tolerance_zero_treats_negative_zero_and_zero_as_equal()
    {
        PineCase c = MakeCase([0.0], tolerance: 0);
        PineCaseComparison r = PineComparer.Compare(c, Output(("p", [-0.0])));

        Assert.True(r.Passed);
        Assert.True(r.Plots[0].Passed);
    }
}
