namespace AccessibleTrader.StrategyLab.PineBank;

public sealed record PineBadBar(int BarIndex, long Time, double Ours, double TradingView);

public sealed class PinePlotComparison
{
    public required string Title { get; init; }
    public int Bars { get; init; }
    public int NaMismatches { get; init; }
    public int OverTolerance { get; init; }
    public double WorstDifference { get; init; }
    public PineBadBar? FirstBad { get; init; }
    public bool Missing { get; init; }
    public bool LengthMismatch { get; init; }
    public int EngineBars { get; init; }
    public int CaseBars { get; init; }
    public bool Passed { get; init; }
}

public sealed class PineCaseComparison
{
    public required IReadOnlyList<PinePlotComparison> Plots { get; init; }
    public int ExtraPlots { get; init; }
    public bool Passed { get; init; }
    public int PlotsPassed { get; init; }
    public int PlotsTotal { get; init; }
}

public static class PineComparer
{
    public static PineCaseComparison Compare(PineCase c, IReadOnlyDictionary<string, double[]> engineOutput)
    {
        engineOutput ??= new Dictionary<string, double[]>();
        var plots = new List<PinePlotComparison>(c.Plots.Count);

        foreach (string title in c.Plots)
        {
            int caseBars = c.Bars.Count;
            if (!engineOutput.TryGetValue(title, out double[]? ours) || ours == null)
            {
                plots.Add(new PinePlotComparison
                {
                    Title = title,
                    Bars = 0,
                    Missing = true,
                    CaseBars = caseBars,
                    Passed = false,
                });
                continue;
            }

            int engineBars = ours.Length;
            int compared = Math.Min(engineBars, caseBars);
            bool lengthMismatch = engineBars != caseBars;
            double[] tv = c.PlotValues[title];
            double tolerance = c.Tolerance;
            int naMismatches = 0;
            int overTolerance = 0;
            double worst = 0;
            PineBadBar? firstBad = null;

            for (int i = 0; i < compared; i++)
            {
                double a = ours[i];
                double b = tv[i];
                bool aNa = double.IsNaN(a);
                bool bNa = double.IsNaN(b);
                bool bad = false;

                if (aNa || bNa)
                {
                    if (aNa != bNa)
                    {
                        naMismatches++;
                        bad = true;
                    }
                }
                else
                {
                    double diff = Math.Abs(a - b);
                    if (diff > worst) worst = diff;
                    double limit = tolerance * Math.Max(1.0, Math.Abs(b));
                    if (!(diff <= limit))
                    {
                        overTolerance++;
                        bad = true;
                    }
                }

                if (bad && firstBad == null)
                    firstBad = new PineBadBar(i, c.Bars[i].Time, a, b);
            }

            bool passed = !lengthMismatch && naMismatches == 0 && overTolerance == 0;
            plots.Add(new PinePlotComparison
            {
                Title = title,
                Bars = compared,
                NaMismatches = naMismatches,
                OverTolerance = overTolerance,
                WorstDifference = worst,
                FirstBad = firstBad,
                Missing = false,
                LengthMismatch = lengthMismatch,
                EngineBars = engineBars,
                CaseBars = caseBars,
                Passed = passed,
            });
        }

        int extra = 0;
        var known = new HashSet<string>(c.Plots, StringComparer.Ordinal);
        foreach (string title in engineOutput.Keys)
            if (!known.Contains(title)) extra++;

        int passedCount = plots.Count(p => p.Passed);
        return new PineCaseComparison
        {
            Plots = plots,
            ExtraPlots = extra,
            Passed = passedCount == plots.Count,
            PlotsPassed = passedCount,
            PlotsTotal = plots.Count,
        };
    }
}
