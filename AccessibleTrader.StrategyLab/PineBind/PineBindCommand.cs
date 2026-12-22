using System.Diagnostics;
using System.Globalization;
using System.Text;
using AccessibleTrader.Core.PineScript.Semantics;
using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.StrategyLab.PineBind;

public static class PineBindCommand
{
    private sealed record BoundFile(
        string Path,
        string Status,
        double Milliseconds,
        List<PineDiagnostic> Diagnostics);

    public static int Run(string[] args, TextWriter? output = null, TextWriter? error = null)
    {
        output ??= Console.Out;
        error ??= Console.Error;

        var inputs = new List<string>();
        string? tsvOut = null;
        bool verbose = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--tsv":
                    if (i + 1 >= args.Length)
                    {
                        error.WriteLine("pine-bind: --tsv needs a file path");
                        return 2;
                    }
                    tsvOut = args[++i];
                    break;
                case "--verbose":
                    verbose = true;
                    break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        error.WriteLine($"pine-bind: unknown argument '{arg}'");
                        return 2;
                    }
                    inputs.Add(arg);
                    break;
            }
        }

        if (inputs.Count == 0)
        {
            error.WriteLine("pine-bind: give at least one .pine file or folder");
            return 2;
        }

        var files = new List<string>();
        foreach (string input in inputs)
        {
            if (Directory.Exists(input))
            {
                files.AddRange(Directory.EnumerateFiles(input, "*.pine", SearchOption.AllDirectories));
            }
            else if (File.Exists(input))
            {
                if (!input.EndsWith(".pine", StringComparison.OrdinalIgnoreCase))
                {
                    error.WriteLine($"pine-bind: '{input}' is not a .pine file");
                    return 2;
                }
                files.Add(input);
            }
            else
            {
                error.WriteLine($"pine-bind: '{input}' does not exist");
                return 2;
            }
        }
        files.Sort(StringComparer.Ordinal);

        var results = new List<BoundFile>();
        foreach (string file in files)
        {
            string source = File.ReadAllText(file);
            var stopwatch = Stopwatch.StartNew();
            PineSyntaxTree tree;
            try
            {
                tree = PineParser.Parse(source);
            }
            catch (Exception ex)
            {
                error.WriteLine($"pine-bind: {file}: parser threw: {ex.Message}");
                return 2;
            }

            if (tree.Diagnostics.Count > 0)
            {
                stopwatch.Stop();
                results.Add(new BoundFile(file, "PARSE", stopwatch.Elapsed.TotalMilliseconds,
                    tree.Diagnostics.ToList()));
                continue;
            }

            PineBoundScript bound;
            try
            {
                bound = PineBinder.Bind(tree);
            }
            catch (Exception ex)
            {
                error.WriteLine($"pine-bind: {file}: binder threw: {ex.Message}");
                return 2;
            }
            stopwatch.Stop();
            results.Add(new BoundFile(
                file,
                bound.Diagnostics.Count == 0 ? "OK" : "BINDER",
                stopwatch.Elapsed.TotalMilliseconds,
                bound.Diagnostics.ToList()));
        }

        foreach (var r in results)
        {
            if (r.Status != "BINDER") continue;
            int count = verbose ? r.Diagnostics.Count : 1;
            for (int i = 0; i < count; i++)
            {
                var d = r.Diagnostics[i];
                output.WriteLine($"{r.Path}: line {d.Span.Line}, column {d.Span.Column}: {d.Code} {d.Message}");
            }
        }

        int okCount = results.Count(r => r.Status == "OK");
        int binderCount = results.Count(r => r.Status == "BINDER");
        int parseCount = results.Count(r => r.Status == "PARSE");
        output.WriteLine(
            $"Bound {okCount} of {results.Count} files with no problems; {binderCount} have binder problems; {parseCount} did not parse.");

        if (tsvOut is not null)
        {
            var lines = new List<string>();
            foreach (var r in results)
            {
                string firstCode = r.Diagnostics.Count > 0 ? r.Diagnostics[0].Code : string.Empty;
                string firstMessage = r.Diagnostics.Count > 0 ? r.Diagnostics[0].Message : string.Empty;
                lines.Add(string.Join('\t',
                    r.Path,
                    r.Status,
                    r.Milliseconds.ToString("0.###", CultureInfo.InvariantCulture),
                    firstCode,
                    firstMessage));
            }
            File.WriteAllLines(tsvOut, lines, new UTF8Encoding(false));
        }

        return 0;
    }
}
