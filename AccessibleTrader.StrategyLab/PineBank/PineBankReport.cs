using System.Globalization;
using System.Text.Json;

namespace AccessibleTrader.StrategyLab.PineBank;

public sealed record PineEngineRun(
    string EngineName,
    PineEngineResult Result,
    PineCaseComparison? Comparison);

public sealed record PineCaseRun(
    PineCase Case,
    IReadOnlyList<PineEngineRun> Engines);

public sealed record PineScorecard(
    string EngineName,
    int CasesMatched,
    int CasesTotal,
    int PlotsMatched,
    int PlotsTotal,
    int NotRun);

public sealed record PineBankRun(
    IReadOnlyList<PineCaseRun> Cases,
    IReadOnlyList<string>? LoadErrors = null);

public static class PineBankReport
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static IReadOnlyList<PineScorecard> Scorecards(PineBankRun run)
    {
        var engineNames = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (PineCaseRun caseRun in run.Cases)
        {
            foreach (PineEngineRun engineRun in caseRun.Engines)
            {
                if (seen.Add(engineRun.EngineName))
                    engineNames.Add(engineRun.EngineName);
            }
        }

        var scorecards = new List<PineScorecard>();
        foreach (string name in engineNames)
        {
            int casesMatched = 0;
            int plotsMatched = 0;
            int plotsTotal = 0;
            int notRun = 0;

            foreach (PineCaseRun caseRun in run.Cases)
            {
                plotsTotal += caseRun.Case.Plots.Count;
                PineEngineRun? engineRun = caseRun.Engines.FirstOrDefault(e => e.EngineName == name);
                if (engineRun == null || engineRun.Result.Status != PineEngineStatus.Ok)
                {
                    notRun++;
                    continue;
                }

                PineCaseComparison? comparison = engineRun.Comparison;
                if (comparison == null) continue;
                if (comparison.Passed) casesMatched++;
                plotsMatched += comparison.PlotsPassed;
            }

            scorecards.Add(new PineScorecard(name, casesMatched, run.Cases.Count, plotsMatched, plotsTotal, notRun));
        }

        return scorecards;
    }

    public static string FormatText(PineBankRun run, bool verbose)
    {
        var lines = new List<string>();
        foreach (PineCaseRun caseRun in run.Cases)
        {
            PineCase c = caseRun.Case;
            lines.Add(
                $"Case {c.Id}: {c.Title}, {c.Symbol}, {DescribeInterval(c.IntervalSeconds)}, " +
                $"{FormatCount(c.Bars.Count)} bars, {FormatCount(c.Plots.Count)} plots");

            foreach (PineEngineRun engineRun in caseRun.Engines)
            {
                PineEngineResult result = engineRun.Result;
                switch (result.Status)
                {
                    case PineEngineStatus.Ok:
                        PineCaseComparison? comparison = engineRun.Comparison;
                        int passed = comparison?.PlotsPassed ?? 0;
                        int total = comparison?.PlotsTotal ?? 0;
                        string elapsed = result.Elapsed.TotalSeconds.ToString("0.0", Inv);
                        lines.Add($"  {engineRun.EngineName}: {FormatCount(passed)} of {FormatCount(total)} plots match ({elapsed} s)");
                        if (comparison != null)
                        {
                            foreach (PinePlotComparison plot in comparison.Plots)
                            {
                                if (plot.Missing)
                                {
                                    lines.Add($"    {plot.Title}: missing from this engine's output");
                                }
                                else if (plot.Passed)
                                {
                                    if (verbose)
                                        lines.Add(
                                            $"    {plot.Title}: passes. {FormatCount(plot.Bars)} bars, " +
                                            $"{FormatCount(plot.NaMismatches)} na mismatches, " +
                                            $"{FormatCount(plot.OverTolerance)} over tolerance, " +
                                            $"worst difference {FormatNumber(plot.WorstDifference)}");
                                }
                                else
                                {
                                    lines.Add(FormatFailingPlot(plot));
                                }
                            }
                        }
                        break;
                    case PineEngineStatus.NotImplemented:
                        lines.Add(string.IsNullOrEmpty(result.Message)
                            ? $"  {engineRun.EngineName}: not implemented"
                            : $"  {engineRun.EngineName}: not implemented, {result.Message}");
                        break;
                    case PineEngineStatus.Unavailable:
                        lines.Add($"  {engineRun.EngineName}: unavailable, {result.Message ?? ""}");
                        break;
                    case PineEngineStatus.Error:
                        lines.Add($"  {engineRun.EngineName}: error, {result.Message ?? ""}");
                        break;
                }
            }
        }

        foreach (PineScorecard card in Scorecards(run))
        {
            lines.Add(
                $"Scorecard, {card.EngineName}: {FormatCount(card.CasesMatched)} of {FormatCount(card.CasesTotal)} cases match, " +
                $"{FormatCount(card.PlotsMatched)} of {FormatCount(card.PlotsTotal)} plots, " +
                $"{FormatCount(card.NotRun)} not run");
        }

        return string.Join("\n", lines) + (lines.Count > 0 ? "\n" : "");
    }

    public static string FormatJson(PineBankRun run)
    {
        var caseList = new List<object?>();
        foreach (PineCaseRun caseRun in run.Cases)
        {
            PineCase c = caseRun.Case;
            var engineList = new List<object?>();
            foreach (PineEngineRun engineRun in caseRun.Engines)
            {
                var plots = new List<object?>();
                if (engineRun.Comparison != null)
                {
                    foreach (PinePlotComparison plot in engineRun.Comparison.Plots)
                    {
                        plots.Add(new Dictionary<string, object?>
                        {
                            ["title"] = plot.Title,
                            ["passed"] = plot.Passed,
                            ["missing"] = plot.Missing,
                            ["length_mismatch"] = plot.LengthMismatch,
                            ["bars"] = plot.Bars,
                            ["engine_bars"] = plot.EngineBars,
                            ["case_bars"] = plot.CaseBars,
                            ["na_mismatches"] = plot.NaMismatches,
                            ["over_tolerance"] = plot.OverTolerance,
                            ["worst_difference"] = FiniteOrNull(plot.WorstDifference),
                            ["first_bad"] = plot.FirstBad == null ? null : new Dictionary<string, object?>
                            {
                                ["bar_index"] = plot.FirstBad.BarIndex,
                                ["time"] = plot.FirstBad.Time,
                                ["ours"] = FiniteOrNull(plot.FirstBad.Ours),
                                ["trading_view"] = FiniteOrNull(plot.FirstBad.TradingView),
                            },
                        });
                    }
                }

                var comparison = engineRun.Comparison == null
                    ? null
                    : new Dictionary<string, object?>
                    {
                        ["passed"] = engineRun.Comparison.Passed,
                        ["plots_passed"] = engineRun.Comparison.PlotsPassed,
                        ["plots_total"] = engineRun.Comparison.PlotsTotal,
                        ["extra_plots"] = engineRun.Comparison.ExtraPlots,
                        ["plots"] = plots,
                    };

                engineList.Add(new Dictionary<string, object?>
                {
                    ["name"] = engineRun.EngineName,
                    ["status"] = engineRun.Result.Status.ToString(),
                    ["message"] = engineRun.Result.Message,
                    ["elapsed_seconds"] = engineRun.Result.Elapsed.TotalSeconds,
                    ["comparison"] = comparison,
                });
            }

            caseList.Add(new Dictionary<string, object?>
            {
                ["id"] = c.Id,
                ["title"] = c.Title,
                ["symbol"] = c.Symbol,
                ["interval_seconds"] = c.IntervalSeconds,
                ["captured"] = c.Captured,
                ["source"] = c.Source,
                ["licence"] = c.Licence,
                ["tolerance"] = c.Tolerance,
                ["plots"] = c.Plots,
                ["bars"] = c.Bars.Count,
                ["engines"] = engineList,
            });
        }

        var scorecards = Scorecards(run).Select(card => new Dictionary<string, object?>
        {
            ["engine"] = card.EngineName,
            ["cases_matched"] = card.CasesMatched,
            ["cases_total"] = card.CasesTotal,
            ["plots_matched"] = card.PlotsMatched,
            ["plots_total"] = card.PlotsTotal,
            ["not_run"] = card.NotRun,
        }).ToList();

        var root = new Dictionary<string, object?>
        {
            ["cases"] = caseList,
            ["scorecards"] = scorecards,
            ["load_errors"] = run.LoadErrors ?? (IReadOnlyList<string>)Array.Empty<string>(),
        };

        return JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
    }

    private static string FormatFailingPlot(PinePlotComparison plot)
    {
        string line =
            $"    {plot.Title}: fails. {FormatCount(plot.Bars)} bars, " +
            $"{FormatCount(plot.NaMismatches)} na mismatches, " +
            $"{FormatCount(plot.OverTolerance)} over tolerance, " +
            $"worst difference {FormatNumber(plot.WorstDifference)}";

        if (plot.FirstBad != null)
        {
            PineBadBar bad = plot.FirstBad;
            DateTime time = DateTimeOffset.FromUnixTimeSeconds(bad.Time).UtcDateTime;
            line +=
                $", first at bar {bad.BarIndex.ToString(Inv)} " +
                $"({time.ToString("yyyy-MM-dd HH:mm", Inv)} UTC), " +
                $"ours {FormatNumber(bad.Ours)}, TradingView {FormatNumber(bad.TradingView)}";
        }

        if (plot.LengthMismatch)
        {
            line +=
                $", length mismatch: engine returned {FormatCount(plot.EngineBars)} bars, " +
                $"expected {FormatCount(plot.CaseBars)}";
        }

        return line;
    }

    public static string DescribeInterval(long seconds) => seconds switch
    {
        60 => "1 minute",
        900 => "15 minutes",
        3600 => "1 hour",
        14400 => "4 hours",
        86400 => "1 day",
        604800 => "1 week",
        _ => $"{FormatCount(seconds)} seconds",
    };

    public static string FormatCount(long value) => value.ToString("N0", Inv);

    public static string FormatNumber(double value)
    {
        if (double.IsNaN(value)) return "na";
        if (value == 0) return "0";
        return value.ToString("G6", Inv);
    }

    private static double? FiniteOrNull(double value) =>
        double.IsFinite(value) ? value : null;
}
