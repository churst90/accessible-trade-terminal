using System.Text;

namespace AccessibleTrader.StrategyLab.PineBank;

public static class PineBankCommand
{
    public static int Run(
        string[] args,
        TextWriter? output = null,
        TextWriter? error = null,
        CancellationToken cancellationToken = default)
    {
        output ??= Console.Out;
        error ??= Console.Error;

        var caseRoots = new List<string>();
        string? caseFilter = null;
        string engineChoice = "all";
        string? pinetsFolder = null;
        string? nodePath = null;
        string? jsonOut = null;
        bool verbose = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--cases":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    caseRoots.Add(args[i]);
                    break;
                case "--case":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    caseFilter = args[i];
                    break;
                case "--engine":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    string chosen = args[i].ToLowerInvariant();
                    if (chosen is not ("att" or "pinets" or "all"))
                    {
                        error.WriteLine("pine-bank: --engine must be att, pinets or all");
                        return 2;
                    }
                    engineChoice = chosen;
                    break;
                case "--pinets":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    pinetsFolder = args[i];
                    break;
                case "--node":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    nodePath = args[i];
                    break;
                case "--json":
                    if (!TryNext(args, ref i, arg, error)) return 2;
                    jsonOut = args[i];
                    break;
                case "--verbose":
                    verbose = true;
                    break;
                default:
                    error.WriteLine($"pine-bank: unknown argument '{arg}'");
                    return 2;
            }
        }

        string repoRoot = FindRepoRoot() ?? Directory.GetCurrentDirectory();
        if (caseRoots.Count == 0)
        {
            caseRoots.Add(Path.Combine(repoRoot, "AccessibleTrader.Tests", "Fixtures", "PineBank"));
            caseRoots.Add(Path.Combine(repoRoot, "strategy-lab-data", "pine-bank", "cases"));
        }

        var cases = new List<PineCase>();
        var errors = new List<string>();
        var seenIds = new Dictionary<string, string>(StringComparer.Ordinal);
        bool loadFailed = false;

        foreach (string root in caseRoots)
        {
            if (!Directory.Exists(root)) continue;
            int held = 0;
            foreach (string folder in Directory.EnumerateDirectories(root).OrderBy(d => d, StringComparer.Ordinal))
            {
                if (!File.Exists(Path.Combine(folder, "case.json"))) continue;
                held++;
                try
                {
                    PineCase loaded = PineCaseLoader.Load(folder);
                    if (seenIds.TryGetValue(loaded.Id, out string? previous))
                    {
                        string message = $"Duplicate case id '{loaded.Id}' in '{folder}' and '{previous}'.";
                        errors.Add(message);
                        loadFailed = true;
                        continue;
                    }
                    seenIds[loaded.Id] = folder;
                    cases.Add(loaded);
                }
                catch (PineCaseException ex)
                {
                    errors.Add(ex.Message);
                    loadFailed = true;
                }
            }

            if (held == 0)
                output.WriteLine($"No cases found in {root}.");
        }

        if (caseFilter != null)
            cases = cases.Where(c => c.Id == caseFilter).ToList();
        cases.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));

        string runnerScript = Path.Combine(repoRoot, "scripts", "pine-bank", "pinets_run.mjs");
        var engines = new List<IPineBankEngine>();
        if (engineChoice is "all" or "att")
            engines.Add(new AttPineEngine());
        if (engineChoice is "all" or "pinets")
            engines.Add(new PineTsEngine(
                nodePath,
                pinetsFolder,
                runnerScript,
                new SystemPineProcessRunner(),
                TimeSpan.FromSeconds(120)));

        var caseRuns = new List<PineCaseRun>();
        foreach (PineCase c in cases)
        {
            var engineRuns = new List<PineEngineRun>();
            foreach (IPineBankEngine engine in engines)
            {
                PineEngineResult result;
                try
                {
                    result = engine.Run(c, cancellationToken);
                }
                catch (Exception ex)
                {
                    result = new PineEngineResult(
                        PineEngineStatus.Error, null, "engine threw: " + ex.Message, TimeSpan.Zero);
                }

                PineCaseComparison? comparison = null;
                if (result.Status == PineEngineStatus.Ok)
                {
                    comparison = PineComparer.Compare(
                        c,
                        result.Plots ?? new Dictionary<string, double[]>());
                }
                engineRuns.Add(new PineEngineRun(engine.Name, result, comparison));
            }
            caseRuns.Add(new PineCaseRun(c, engineRuns));
        }

        var run = new PineBankRun(caseRuns, errors);
        foreach (string message in errors)
            output.WriteLine($"Load error: {message}");

        output.Write(PineBankReport.FormatText(run, verbose));

        if (jsonOut != null)
        {
            try
            {
                File.WriteAllText(jsonOut, PineBankReport.FormatJson(run), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                error.WriteLine("pine-bank: could not write json: " + ex.Message);
                return 2;
            }
        }

        return loadFailed ? 2 : 0;
    }

    private static bool TryNext(string[] args, ref int index, string flag, TextWriter error)
    {
        if (index + 1 >= args.Length)
        {
            error.WriteLine($"pine-bank: {flag} needs a value");
            return false;
        }
        index++;
        return true;
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AccessibleTrader.slnx")))
                return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }
}
