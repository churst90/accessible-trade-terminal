using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AccessibleTrader.StrategyLab.PineBank;

public sealed class PineTsEngine : IPineBankEngine
{
    private readonly string _nodePath;
    private readonly string? _pinetsFolder;
    private readonly string _runnerScript;
    private readonly IPineProcessRunner _runner;
    private readonly TimeSpan _timeout;

    public PineTsEngine(
        string? nodePath,
        string? pinetsFolder,
        string runnerScript,
        IPineProcessRunner runner,
        TimeSpan timeout)
    {
        _nodePath = string.IsNullOrWhiteSpace(nodePath) ? "node" : nodePath;
        _pinetsFolder = pinetsFolder;
        _runnerScript = runnerScript;
        _runner = runner;
        _timeout = timeout;
    }

    public string Name => "PineTS";

    public PineEngineResult Run(PineCase c, CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();

        if (string.IsNullOrWhiteSpace(_pinetsFolder))
        {
            return new PineEngineResult(
                PineEngineStatus.Unavailable,
                null,
                "pinets folder is missing (pass --pinets <folder>)",
                stopwatch.Elapsed);
        }

        string pinetsModule = Path.Combine(_pinetsFolder, "node_modules", "pinets");
        if (!Directory.Exists(pinetsModule))
        {
            return new PineEngineResult(
                PineEngineStatus.Unavailable,
                null,
                $"pinets folder '{_pinetsFolder}' has no node_modules/pinets",
                stopwatch.Elapsed);
        }

        if (!File.Exists(_runnerScript))
        {
            return new PineEngineResult(
                PineEngineStatus.Unavailable,
                null,
                $"runner script not found: '{_runnerScript}'",
                stopwatch.Elapsed);
        }

        string tempDir = Path.Combine(Path.GetTempPath(), "att-pinebank-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(tempDir);
            string barsPath = Path.Combine(tempDir, "bars.json");
            string scriptPath = Path.Combine(tempDir, "script.pine");
            string outPath = Path.Combine(tempDir, "out.json");

            // PineTS needs a number for volume; a NaN volume is written as 0.
            File.WriteAllText(barsPath, BuildBarsJson(c), new UTF8Encoding(false));
            File.WriteAllText(scriptPath, c.Script, new UTF8Encoding(false));

            var arguments = new List<string>
            {
                _runnerScript,
                _pinetsFolder!,
                barsPath,
                scriptPath,
                outPath,
            };

            PineProcessOutcome outcome;
            try
            {
                outcome = _runner.Run(_nodePath, arguments, _timeout, ct);
            }
            catch (Exception ex)
            {
                return ErrorResult("process could not start: " + ex.Message, "", stopwatch);
            }

            if (outcome.Cancelled)
                return ErrorResult("cancelled", outcome.StandardError, stopwatch);

            if (outcome.TimedOut)
                return ErrorResult("timed out", outcome.StandardError, stopwatch);

            if (outcome.ExitCode != 0)
                return ErrorResult($"exited with code {outcome.ExitCode}", outcome.StandardError, stopwatch);

            if (!File.Exists(outPath))
                return ErrorResult("out.json was not written", outcome.StandardError, stopwatch);

            string outText;
            try
            {
                outText = File.ReadAllText(outPath, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                return ErrorResult("out.json could not be read: " + ex.Message, outcome.StandardError, stopwatch);
            }

            try
            {
                IReadOnlyDictionary<string, double[]> plots = ParsePlots(outText);
                return new PineEngineResult(PineEngineStatus.Ok, plots, null, stopwatch.Elapsed);
            }
            catch (Exception ex)
            {
                return ErrorResult("out.json is not readable JSON: " + ex.Message, outcome.StandardError, stopwatch);
            }
        }
        catch (Exception ex)
        {
            return ErrorResult("engine error: " + ex.Message, "", stopwatch);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); }
            catch { }
        }
    }

    private static string BuildBarsJson(PineCase c)
    {
        var sb = new StringBuilder();
        sb.Append("{\"interval_seconds\":");
        sb.Append(c.IntervalSeconds.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"bars\":[");
        for (int i = 0; i < c.Bars.Count; i++)
        {
            PineBar bar = c.Bars[i];
            if (i > 0) sb.Append(',');
            sb.Append('[');
            sb.Append(bar.Time.ToString(CultureInfo.InvariantCulture));
            sb.Append(',');
            sb.Append(FormatNumber(bar.Open));
            sb.Append(',');
            sb.Append(FormatNumber(bar.High));
            sb.Append(',');
            sb.Append(FormatNumber(bar.Low));
            sb.Append(',');
            sb.Append(FormatNumber(bar.Close));
            sb.Append(',');
            sb.Append(FormatNumber(double.IsNaN(bar.Volume) ? 0.0 : bar.Volume));
            sb.Append(']');
        }
        sb.Append("]}");
        return sb.ToString();
    }

    private static string FormatNumber(double value)
    {
        if (!double.IsFinite(value)) return "0";
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private static IReadOnlyDictionary<string, double[]> ParsePlots(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new FormatException("top-level value must be an object");
        if (!root.TryGetProperty("plots", out JsonElement plotsElement)
            || plotsElement.ValueKind != JsonValueKind.Object)
            throw new FormatException("missing 'plots' object");

        var plots = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (JsonProperty plot in plotsElement.EnumerateObject())
        {
            if (plot.Value.ValueKind != JsonValueKind.Array)
                throw new FormatException($"plot '{plot.Name}' is not an array");
            var values = new List<double>();
            foreach (JsonElement item in plot.Value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Null)
                    values.Add(double.NaN);
                else if (item.ValueKind == JsonValueKind.Number && item.TryGetDouble(out double number))
                    values.Add(number);
                else
                    throw new FormatException($"plot '{plot.Name}' contains a value that is neither a number nor null");
            }
            plots[plot.Name] = values.ToArray();
        }
        return plots;
    }

    private static PineEngineResult ErrorResult(string prefix, string stderr, Stopwatch stopwatch)
    {
        string detail = stderr.Length > 500 ? stderr[..500] : stderr;
        string message = detail.Length == 0 ? prefix : $"{prefix}: {detail}";
        return new PineEngineResult(PineEngineStatus.Error, null, message, stopwatch.Elapsed);
    }
}
