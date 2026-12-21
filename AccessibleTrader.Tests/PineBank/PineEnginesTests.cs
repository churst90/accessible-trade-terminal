using System.Text.Json;
using AccessibleTrader.StrategyLab.PineBank;

namespace AccessibleTrader.Tests;

public class PineEnginesTests
{
    private sealed class TempTree : IDisposable
    {
        public string Root { get; } = TestTemp.NewDir("pine-engines-");
        public void Dispose()
        {
            try { Directory.Delete(Root, recursive: true); } catch { }
        }
    }

    private sealed class FakeRunner : IPineProcessRunner
    {
        private readonly Func<string, IReadOnlyList<string>, PineProcessOutcome> _handler;

        public FakeRunner(Func<string, IReadOnlyList<string>, PineProcessOutcome> handler)
        {
            _handler = handler;
        }

        public int Calls { get; private set; }
        public string? LastExecutable { get; private set; }
        public IReadOnlyList<string>? LastArguments { get; private set; }
        public string? BarsJson { get; private set; }

        public PineProcessOutcome Run(
            string executable,
            IReadOnlyList<string> arguments,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            Calls++;
            LastExecutable = executable;
            LastArguments = arguments.ToArray();
            if (arguments.Count > 2 && File.Exists(arguments[2]))
                BarsJson = File.ReadAllText(arguments[2]);
            return _handler(executable, arguments);
        }
    }

    private static PineCase MakeCase()
    {
        return new PineCase
        {
            Id = "test",
            Title = "Test",
            ScriptFile = "script.pine",
            CaptureFile = "capture.csv",
            Symbol = "SYNTH",
            IntervalSeconds = 3600,
            Captured = "2026-12-21",
            Source = "Test",
            Licence = "GPL-3.0-or-later",
            Tolerance = 1e-9,
            Plots = ["p"],
            Script = "//@version=6\nindicator(\"test\")\nplot(close, \"p\")\n",
            Bars =
            [
                new PineBar(1000, 10, 11, 9, 10, 100),
                new PineBar(4600, 10, 12, 9, 11, double.NaN),
            ],
            PlotValues = new Dictionary<string, double[]> { ["p"] = [1, 2] },
        };
    }

    private static string MakePinetsFolder(TempTree tmp, string name = "pinets")
    {
        string folder = Path.Combine(tmp.Root, name);
        Directory.CreateDirectory(Path.Combine(folder, "node_modules", "pinets"));
        return folder;
    }

    private static string MakeRunnerScript(TempTree tmp, string name = "runner.mjs")
    {
        string path = Path.Combine(tmp.Root, name);
        File.WriteAllText(path, "// fake runner\n");
        return path;
    }

    [Fact]
    public void Att_engine_returns_not_implemented_and_does_not_throw()
    {
        var engine = new AttPineEngine();
        PineEngineResult result = engine.Run(MakeCase(), CancellationToken.None);

        Assert.Equal("ATT", engine.Name);
        Assert.Equal(PineEngineStatus.NotImplemented, result.Status);
        Assert.Null(result.Plots);
        Assert.Equal("The Pine runtime is not built yet (phase 3 onwards)", result.Message);
    }

    [Fact]
    public void PineTs_is_unavailable_when_pinets_folder_is_missing()
    {
        using var tmp = new TempTree();
        string runner = MakeRunnerScript(tmp);
        var fake = new FakeRunner((_, _) => throw new InvalidOperationException("must not run"));
        var engine = new PineTsEngine("node", null, runner, fake, TimeSpan.FromSeconds(5));

        PineEngineResult result = engine.Run(MakeCase(), CancellationToken.None);

        Assert.Equal(PineEngineStatus.Unavailable, result.Status);
        Assert.Contains("pinets", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, fake.Calls);
    }

    [Fact]
    public void PineTs_is_unavailable_when_node_modules_pinets_is_missing()
    {
        using var tmp = new TempTree();
        string folder = Path.Combine(tmp.Root, "pinets");
        Directory.CreateDirectory(folder);
        string runner = MakeRunnerScript(tmp);
        var fake = new FakeRunner((_, _) => throw new InvalidOperationException("must not run"));
        var engine = new PineTsEngine("node", folder, runner, fake, TimeSpan.FromSeconds(5));

        PineEngineResult result = engine.Run(MakeCase(), CancellationToken.None);

        Assert.Equal(PineEngineStatus.Unavailable, result.Status);
        Assert.Contains("node_modules/pinets", result.Message);
        Assert.Equal(0, fake.Calls);
    }

    [Fact]
    public void PineTs_is_unavailable_when_the_runner_script_is_missing()
    {
        using var tmp = new TempTree();
        string pinets = MakePinetsFolder(tmp);
        string runner = Path.Combine(tmp.Root, "missing-runner.mjs");
        var fake = new FakeRunner((_, _) => throw new InvalidOperationException("must not run"));
        var engine = new PineTsEngine("node", pinets, runner, fake, TimeSpan.FromSeconds(5));

        PineEngineResult result = engine.Run(MakeCase(), CancellationToken.None);

        Assert.Equal(PineEngineStatus.Unavailable, result.Status);
        Assert.Contains("runner", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("missing-runner.mjs", result.Message);
        Assert.Equal(0, fake.Calls);
    }

    [Fact]
    public void PineTs_runs_the_fake_runner_and_reads_null_as_nan()
    {
        using var tmp = new TempTree();
        string pinets = MakePinetsFolder(tmp);
        string runner = MakeRunnerScript(tmp);
        var fake = new FakeRunner((executable, args) =>
        {
            File.WriteAllText(args[4],
                "{\"ms\": 3, \"plots\": {\"p\": [1.5, null, 2.25], \"extra\": [0]}}");
            return new PineProcessOutcome(0, "ok", "", false, false);
        });
        var engine = new PineTsEngine("custom-node", pinets, runner, fake, TimeSpan.FromSeconds(5));

        PineEngineResult result = engine.Run(MakeCase(), CancellationToken.None);

        Assert.Equal(PineEngineStatus.Ok, result.Status);
        Assert.Null(result.Message);
        Assert.NotNull(result.Plots);
        Assert.Equal(1.5, result.Plots!["p"][0]);
        Assert.True(double.IsNaN(result.Plots["p"][1]));
        Assert.Equal(2.25, result.Plots["p"][2]);
        Assert.Equal(0.0, result.Plots["extra"][0]);

        Assert.Equal("custom-node", fake.LastExecutable);
        Assert.NotNull(fake.LastArguments);
        Assert.Equal(5, fake.LastArguments!.Count);
        Assert.Equal(runner, fake.LastArguments[0]);
        Assert.Equal(pinets, fake.LastArguments[1]);
        Assert.EndsWith("bars.json", fake.LastArguments[2]);
        Assert.EndsWith("script.pine", fake.LastArguments[3]);
        Assert.EndsWith("out.json", fake.LastArguments[4]);

        string tempDir = Path.GetDirectoryName(fake.LastArguments[2])!;
        Assert.False(Directory.Exists(tempDir));
    }

    [Fact]
    public void Bars_json_has_the_right_interval_and_bar_count_and_zero_for_nan_volume()
    {
        using var tmp = new TempTree();
        string pinets = MakePinetsFolder(tmp);
        string runner = MakeRunnerScript(tmp);
        var fake = new FakeRunner((_, args) =>
        {
            File.WriteAllText(args[4], "{\"ms\": 1, \"plots\": {\"p\": [1, 2]}}");
            return new PineProcessOutcome(0, "", "", false, false);
        });
        var engine = new PineTsEngine("node", pinets, runner, fake, TimeSpan.FromSeconds(5));

        engine.Run(MakeCase(), CancellationToken.None);

        Assert.NotNull(fake.BarsJson);
        using JsonDocument doc = JsonDocument.Parse(fake.BarsJson!);
        Assert.Equal(3600, doc.RootElement.GetProperty("interval_seconds").GetInt64());
        JsonElement bars = doc.RootElement.GetProperty("bars");
        Assert.Equal(2, bars.GetArrayLength());
        Assert.Equal(1000, bars[0][0].GetInt64());
        Assert.Equal(100, bars[0][5].GetDouble());
        Assert.Equal(4600, bars[1][0].GetInt64());
        Assert.Equal(0, bars[1][5].GetDouble());
    }

    [Fact]
    public void Non_zero_exit_is_an_error_with_the_first_500_characters_of_stderr()
    {
        using var tmp = new TempTree();
        string pinets = MakePinetsFolder(tmp);
        string runner = MakeRunnerScript(tmp);
        string stderr = "E" + new string('r', 499) + "TAIL";
        var fake = new FakeRunner((_, _) =>
            new PineProcessOutcome(3, "", stderr, false, false));
        var engine = new PineTsEngine("node", pinets, runner, fake, TimeSpan.FromSeconds(5));

        PineEngineResult result = engine.Run(MakeCase(), CancellationToken.None);

        Assert.Equal(PineEngineStatus.Error, result.Status);
        Assert.Contains("exited with code 3", result.Message);
        Assert.Contains(stderr[..500], result.Message);
        Assert.DoesNotContain("TAIL", result.Message);
        string tempDir = Path.GetDirectoryName(fake.LastArguments![2])!;
        Assert.False(Directory.Exists(tempDir));
    }

    [Fact]
    public void Timeout_is_an_error_and_deletes_the_temp_folder()
    {
        using var tmp = new TempTree();
        string pinets = MakePinetsFolder(tmp);
        string runner = MakeRunnerScript(tmp);
        var fake = new FakeRunner((_, _) =>
            new PineProcessOutcome(-1, "", "slow stderr", true, false));
        var engine = new PineTsEngine("node", pinets, runner, fake, TimeSpan.FromSeconds(5));

        PineEngineResult result = engine.Run(MakeCase(), CancellationToken.None);

        Assert.Equal(PineEngineStatus.Error, result.Status);
        Assert.Contains("timed out", result.Message);
        Assert.Contains("slow stderr", result.Message);
        Assert.NotNull(fake.LastArguments);
        string tempDir = Path.GetDirectoryName(fake.LastArguments![2])!;
        Assert.False(Directory.Exists(tempDir));
    }

    [Fact]
    public void Bad_json_is_an_error_with_stderr_and_deletes_the_temp_folder()
    {
        using var tmp = new TempTree();
        string pinets = MakePinetsFolder(tmp);
        string runner = MakeRunnerScript(tmp);
        var fake = new FakeRunner((_, args) =>
        {
            File.WriteAllText(args[4], "{not valid json");
            return new PineProcessOutcome(0, "", "stderr detail", false, false);
        });
        var engine = new PineTsEngine("node", pinets, runner, fake, TimeSpan.FromSeconds(5));

        PineEngineResult result = engine.Run(MakeCase(), CancellationToken.None);

        Assert.Equal(PineEngineStatus.Error, result.Status);
        Assert.Contains("stderr detail", result.Message);
        Assert.NotNull(fake.LastArguments);
        string tempDir = Path.GetDirectoryName(fake.LastArguments![2])!;
        Assert.False(Directory.Exists(tempDir));
    }
}
