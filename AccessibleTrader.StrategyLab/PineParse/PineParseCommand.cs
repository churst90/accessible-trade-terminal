using System.Diagnostics;
using System.Globalization;
using System.Text;
using AccessibleTrader.Core.PineScript.Syntax;

namespace AccessibleTrader.StrategyLab.PineParse;

public static class PineParseCommand
{
    private sealed record ParsedFile(string Path, bool Accepted, double Milliseconds, List<PineDiagnostic> Diagnostics);

    private sealed record PyneVerdict(string Verdict, string Message);

    public static int Run(string[] args, TextWriter? output = null, TextWriter? error = null)
    {
        output ??= Console.Out;
        error ??= Console.Error;

        var inputs = new List<string>();
        string? tsvOut = null;
        string? comparePath = null;
        bool verbose = false;

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--tsv":
                    if (i + 1 >= args.Length)
                    {
                        error.WriteLine("pine-parse: --tsv needs a file path");
                        return 2;
                    }
                    tsvOut = args[++i];
                    break;
                case "--compare":
                    if (i + 1 >= args.Length)
                    {
                        error.WriteLine("pine-parse: --compare needs a path to the pynescript TSV");
                        return 2;
                    }
                    comparePath = args[++i];
                    break;
                case "--verbose":
                    verbose = true;
                    break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        error.WriteLine($"pine-parse: unknown argument '{arg}'");
                        return 2;
                    }
                    inputs.Add(arg);
                    break;
            }
        }

        if (inputs.Count == 0)
        {
            error.WriteLine("pine-parse: give at least one .pine file or folder");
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
                    error.WriteLine($"pine-parse: '{input}' is not a .pine file");
                    return 2;
                }
                files.Add(input);
            }
            else
            {
                error.WriteLine($"pine-parse: '{input}' does not exist");
                return 2;
            }
        }
        files.Sort(StringComparer.Ordinal);

        var results = new List<ParsedFile>();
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
                error.WriteLine($"pine-parse: {file}: parser threw: {ex.Message}");
                return 2;
            }
            stopwatch.Stop();
            results.Add(new ParsedFile(file, tree.Diagnostics.Count == 0,
                stopwatch.Elapsed.TotalMilliseconds, tree.Diagnostics.ToList()));
        }

        foreach (var r in results)
        {
            if (r.Accepted) continue;
            int count = verbose ? r.Diagnostics.Count : 1;
            for (int i = 0; i < count; i++)
            {
                var d = r.Diagnostics[i];
                output.WriteLine($"{r.Path}: line {d.Span.Line}, column {d.Span.Column}: {d.Message}");
            }
        }

        int acceptedCount = results.Count(r => r.Accepted);
        int rejectedCount = results.Count - acceptedCount;
        output.WriteLine(
            $"Parsed {acceptedCount} of {results.Count} files with no problems; {rejectedCount} files have problems.");

        if (tsvOut is not null)
        {
            var lines = new List<string>();
            foreach (var r in results)
            {
                string firstMessage = r.Accepted || r.Diagnostics.Count == 0 ? string.Empty : r.Diagnostics[0].Message;
                lines.Add(string.Join('\t',
                    r.Path,
                    r.Accepted ? "ACCEPT" : "REJECT",
                    r.Milliseconds.ToString("0.###", CultureInfo.InvariantCulture),
                    firstMessage));
            }
            File.WriteAllLines(tsvOut, lines, new UTF8Encoding(false));
        }

        if (comparePath is not null)
        {
            if (!File.Exists(comparePath))
            {
                error.WriteLine($"pine-parse: '{comparePath}' does not exist");
                return 2;
            }
            var verdicts = LoadVerdicts(comparePath);
            Compare(output, results, verdicts);
        }

        return 0;
    }

    private static Dictionary<string, PyneVerdict> LoadVerdicts(string path)
    {
        var map = new Dictionary<string, PyneVerdict>(StringComparer.Ordinal);
        foreach (string raw in File.ReadAllLines(path))
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var parts = raw.Split('\t');
            if (parts.Length < 2) continue;
            string name = parts[0].Trim();
            if (name.Length == 0) continue;
            string verdict = parts[1].Trim().ToUpperInvariant();
            string message = parts.Length >= 4 ? string.Join("\t", parts.Skip(3)).Trim() : string.Empty;
            map[name] = new PyneVerdict(verdict, message);
        }
        return map;
    }

    private static void Compare(
        TextWriter output,
        List<ParsedFile> results,
        Dictionary<string, PyneVerdict> verdicts)
    {
        int bothAccept = 0;
        int bothReject = 0;
        int noVerdict = 0;
        var weRejectPyneAccepts = new List<string>();
        var weAcceptPyneRejects = new List<string>();

        foreach (var r in results)
        {
            string name = System.IO.Path.GetFileName(r.Path);
            if (!verdicts.TryGetValue(name, out var verdict) ||
                (verdict.Verdict != "ACCEPT" && verdict.Verdict != "REJECT"))
            {
                noVerdict++;
                continue;
            }
            bool pyneAccepts = verdict.Verdict == "ACCEPT";
            if (r.Accepted && pyneAccepts)
            {
                bothAccept++;
            }
            else if (!r.Accepted && !pyneAccepts)
            {
                bothReject++;
            }
            else if (!r.Accepted && pyneAccepts)
            {
                string ours = r.Diagnostics.Count > 0 ? r.Diagnostics[0].Message : "(rejected)";
                string theirs = string.IsNullOrEmpty(verdict.Message) ? "accepted" : verdict.Message;
                weRejectPyneAccepts.Add($"{name}: ours: {ours} pynescript: {theirs}");
            }
            else
            {
                string theirs = string.IsNullOrEmpty(verdict.Message) ? "(rejected)" : verdict.Message;
                weAcceptPyneRejects.Add($"{name}: ours: accepted pynescript: {theirs}");
            }
        }

        output.WriteLine($"Both accept: {bothAccept}.");
        output.WriteLine($"Both reject: {bothReject}.");
        output.WriteLine("We reject, pynescript accepts:");
        foreach (string line in weRejectPyneAccepts) output.WriteLine(line);
        output.WriteLine("We accept, pynescript rejects:");
        foreach (string line in weAcceptPyneRejects) output.WriteLine(line);
        output.WriteLine($"pynescript timed out or has no verdict: {noVerdict}");
    }
}
