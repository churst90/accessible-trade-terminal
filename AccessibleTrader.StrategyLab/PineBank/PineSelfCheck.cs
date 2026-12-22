using System.Globalization;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.PineScript.Runtime;
using AccessibleTrader.Core.PineScript.Semantics;
using RuntimePineBar = AccessibleTrader.Core.PineScript.Runtime.PineBar;

namespace AccessibleTrader.StrategyLab.PineBank;

public static class PineSelfCheck
{
    private sealed record Entry(string Name, string Code);

    // The manual's own pine_ examples that do not match the real built-in. Each reason was checked:
    // the bank shows the built-in matches TradingView, and the example's own code explains the gap.
    private static readonly Dictionary<string, string> ExplainedDifferences = new(StringComparer.Ordinal)
    {
        ["ta.ema"] = "the example seeds with the first source value; the built-in is na until it has length bars",
        ["ta.mfi"] = "the example divides by zero when no money flows down; the built-in gives 100",
        ["ta.stdev"] = "the example's SUM helper returns 15 when a deviation is between 1e-10 and 1e-4",
    };

    private sealed record RunResult(bool Ok, string? Reason, int BarCount);

    public static int Run(string[] args, TextWriter? output = null, TextWriter? error = null)
    {
        output ??= Console.Out;
        error ??= Console.Error;
        string? reference = null;
        string? barsFolder = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--reference":
                    if (i + 1 >= args.Length)
                    {
                        error.WriteLine("pine-selfcheck: --reference needs a folder");
                        return 2;
                    }
                    reference = args[++i];
                    break;
                case "--bars":
                    if (i + 1 >= args.Length)
                    {
                        error.WriteLine("pine-selfcheck: --bars needs a case folder");
                        return 2;
                    }
                    barsFolder = args[++i];
                    break;
                default:
                    error.WriteLine($"pine-selfcheck: unknown argument '{args[i]}'");
                    return 2;
            }
        }
        if (reference is null)
        {
            error.WriteLine("pine-selfcheck: --reference <folder> is required");
            return 2;
        }
        if (!Directory.Exists(reference))
        {
            error.WriteLine($"pine-selfcheck: reference folder '{reference}' does not exist");
            return 2;
        }
        var barSets = new List<(string Label, List<RuntimePineBar> Bars)>
        {
            ("300", SyntheticBars(300)),
        };
        if (barsFolder is not null)
        {
            try
            {
                PineCase c = PineCaseLoader.Load(barsFolder);
                barSets.Add((c.Bars.Count.ToString(CultureInfo.InvariantCulture),
                    c.Bars.Select(b => new RuntimePineBar(b.Time, b.Open, b.High, b.Low, b.Close, b.Volume)).ToList()));
            }
            catch (Exception ex)
            {
                error.WriteLine("pine-selfcheck: could not read bars: " + ex.Message);
                return 2;
            }
        }

        var entries = LoadEntries(reference);
        int same = 0, different = 0, explained = 0, notCompared = 0;
        foreach (Entry entry in entries)
        {
            string? reason = null;
            string? difference = null;
            var bound = PineCompiler.Check(entry.Code);
            if (bound.Diagnostics.Count > 0)
            {
                reason = "binder error: " + string.Join("; ", bound.Diagnostics.Take(3).Select(d =>
                    $"line {d.Span.Line}:{d.Span.Column} {d.Code} {d.Message}"));
            }
            else
            {
                var runner = PineRunner.Create(bound, new PineRuntimeOptions());
                if (runner.Unsupported.Count > 0)
                {
                    reason = "not available yet: " + string.Join(", ", runner.Unsupported.Select(u => u.Name).Distinct());
                }
                else
                {
                    var probes = new List<(string Label, PineRunner Runner)>();
                    foreach (var set in barSets)
                    {
                        var testRunner = PineRunner.Create(bound, new PineRuntimeOptions());
                        testRunner.RunHistory(set.Bars);
                        if (testRunner.Error is { } err)
                        {
                            reason = $"runtime error on {set.Label} bars: {err.Message}";
                            break;
                        }
                        if (testRunner.Plots.Count < 2 || testRunner.Plots.Count % 2 != 0)
                        {
                            reason = $"{testRunner.Plots.Count} plots";
                            break;
                        }
                        probes.Add((set.Label, testRunner));
                    }
                    if (reason is null)
                    {
                        foreach (var (label, probe) in probes)
                        {
                            // The built-in's plots come first, the example's plots after them, in the same order.
                            int half = probe.Plots.Count / 2;
                            for (int plot = 0; plot < half && difference is null; plot++)
                            {
                                var first = probe.Plots[plot].Values;
                                var second = probe.Plots[plot + half].Values;
                                int count = Math.Min(first.Count, second.Count);
                                int? badBar = null;
                                double badFirst = 0, badSecond = 0;
                                if (first.Count != second.Count) badBar = count;
                                for (int bar = 0; bar < count && badBar is null; bar++)
                                {
                                    double a = first[bar], b = second[bar];
                                    if (double.IsNaN(a) || double.IsNaN(b))
                                    {
                                        if (!(double.IsNaN(a) && double.IsNaN(b)))
                                        {
                                            badBar = bar;
                                            badFirst = a;
                                            badSecond = b;
                                        }
                                        continue;
                                    }
                                    double tolerance = 1e-9 * Math.Max(1.0, Math.Max(Math.Abs(a), Math.Abs(b)));
                                    if (Math.Abs(a - b) > tolerance)
                                    {
                                        badBar = bar;
                                        badFirst = a;
                                        badSecond = b;
                                    }
                                }
                                if (badBar is { } barIndex)
                                {
                                    string a = double.IsNaN(badFirst) ? "na"
                                        : badFirst.ToString("R", CultureInfo.InvariantCulture);
                                    string b = double.IsNaN(badSecond) ? "na"
                                        : badSecond.ToString("R", CultureInfo.InvariantCulture);
                                    string which = half == 1 ? "" : $"plot {plot + 1} ";
                                    difference = $"{which}first differs on {label} bars at bar {barIndex}: first {a}, second {b}";
                                }
                            }
                            if (difference is not null) break;
                        }
                    }
                }
            }
            if (reason is not null)
            {
                notCompared++;
                output.WriteLine($"{entry.Name}: not compared, {reason}");
            }
            else if (difference is not null && ExplainedDifferences.TryGetValue(entry.Name, out string? why))
            {
                explained++;
                output.WriteLine($"{entry.Name}: differs as explained, {why}; {difference}");
            }
            else if (difference is not null)
            {
                different++;
                output.WriteLine($"{entry.Name}: {difference}");
            }
            else
            {
                same++;
                string counts = string.Join(" + ", barSets.Select(s => s.Label));
                output.WriteLine($"{entry.Name}: same on {counts} bars");
            }
        }
        output.WriteLine($"Self-check: {same} same, {different} different, {explained} explained, {notCompared} not compared");
        return 0;
    }

    private static List<RuntimePineBar> SyntheticBars(int count)
    {
        var bars = new List<RuntimePineBar>(count);
        long start = 1_700_000_000_000;
        for (int i = 0; i < count; i++)
        {
            double close = 100 + i * 0.1 + Math.Sin(i * 0.3) * 5;
            double open = close - 0.2;
            bars.Add(new RuntimePineBar(start + i * 240_000L, open, close + 1, close - 1, close, 1000 + i));
        }
        return bars;
    }

    private static readonly Regex PineDefinition = new(
        @"(?m)^\s*pine_[A-Za-z0-9_]*\s*\([^)]*\)\s*=>", RegexOptions.CultureInvariant);

    private static List<Entry> LoadEntries(string folder)
    {
        var entries = new List<Entry>();
        foreach (string file in Directory.GetFiles(folder, "*.txt").OrderBy(f => f, StringComparer.Ordinal))
        {
            string[] lines = File.ReadAllLines(file);
            int index = 0;
            while (index < lines.Length)
            {
                if (!lines[index].StartsWith("==== fun_", StringComparison.Ordinal))
                {
                    index++;
                    continue;
                }
                string name = lines[index].Substring("==== fun_".Length).Trim();
                int blockStart = index + 1;
                index++;
                while (index < lines.Length && !lines[index].StartsWith("==== ", StringComparison.Ordinal))
                    index++;
                int blockEnd = index;
                string? code = FirstPineExample(lines, blockStart, blockEnd);
                if (code is not null) entries.Add(new Entry(name, code));
            }
        }
        return entries;
    }

    private static string? FirstPineExample(string[] lines, int start, int end)
    {
        int i = start;
        while (i < end)
        {
            if (lines[i].TrimEnd() != "## Example")
            {
                i++;
                continue;
            }
            i++;
            var code = new List<string>();
            while (i < end && !lines[i].StartsWith("## ", StringComparison.Ordinal))
            {
                code.Add(lines[i]);
                i++;
            }
            string text = string.Join("\n", code);
            if (PineDefinition.IsMatch(text)) return text;
        }
        return null;
    }
}
