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

    [Theory]
    [InlineData(60, 1, "1")]
    [InlineData(14_400, 240, "240")]
    [InlineData(86_400, 1, "1D")]
    [InlineData(172_800, 2, "2D")]
    [InlineData(604_800, 1, "1W")]
    [InlineData(2_592_000, 1, "1M")]
    [InlineData(30, 30, "30S")]
    public void Att_engine_writes_the_timeframe_as_tradingview_does(long seconds, int multiplier, string period)
    {
        Assert.Equal((multiplier, period), AttPineEngine.Timeframe(seconds));
    }

    [Fact]
    public void Att_engine_gives_a_daily_case_a_multiplier_of_one()
    {
        var b = MakeCase();
        var c = new PineCase
        {
            Id = b.Id, Title = b.Title, ScriptFile = b.ScriptFile, CaptureFile = b.CaptureFile,
            Symbol = b.Symbol, Captured = b.Captured, Source = b.Source, Licence = b.Licence,
            Plots = b.Plots, Bars = b.Bars, PlotValues = b.PlotValues,
            IntervalSeconds = 86_400,
            Script = "//@version=6\nindicator(\"test\")\nplot(timeframe.multiplier, \"p\")\n",
        };
        PineEngineResult result = new AttPineEngine().Run(c, CancellationToken.None);
        Assert.Equal(PineEngineStatus.Ok, result.Status);
        Assert.Equal(new[] { 1.0, 1.0 }, result.Plots!["p"]);
    }

    [Fact]
    public void Att_engine_runs_a_forming_last_bar_as_live_updates()
    {
        var b = MakeCase();
        string script = "//@version=6\nindicator(\"test\")\nplot(barstate.isnew ? 1 : 0, \"new\")\n"
            + "plot(barstate.isrealtime ? 1 : 0, \"rt\")\n";
        PineCase With(bool forming) => new()
        {
            Id = b.Id, Title = b.Title, ScriptFile = b.ScriptFile, CaptureFile = b.CaptureFile,
            Symbol = b.Symbol, Captured = b.Captured, Source = b.Source, Licence = b.Licence,
            IntervalSeconds = b.IntervalSeconds, Plots = ["new", "rt"], Bars = b.Bars,
            PlotValues = b.PlotValues, Script = script, LastBarForming = forming,
        };
        PineEngineResult history = new AttPineEngine().Run(With(false), CancellationToken.None);
        PineEngineResult live = new AttPineEngine().Run(With(true), CancellationToken.None);

        Assert.Equal(PineEngineStatus.Ok, history.Status);
        Assert.Equal(PineEngineStatus.Ok, live.Status);
        Assert.Equal(new[] { 1.0, 1.0 }, history.Plots!["new"]);
        Assert.Equal(new[] { 0.0, 0.0 }, history.Plots!["rt"]);
        Assert.Equal(new[] { 1.0, 0.0 }, live.Plots!["new"]);
        Assert.Equal(new[] { 0.0, 1.0 }, live.Plots!["rt"]);
    }

    [Fact]
    public void Att_engine_runs_a_supported_script_and_returns_plots()
    {
        var engine = new AttPineEngine();
        PineEngineResult result = engine.Run(MakeCase(), CancellationToken.None);

        Assert.Equal("ATT", engine.Name);
        Assert.Equal(PineEngineStatus.Ok, result.Status);
        Assert.Null(result.Message);
        Assert.NotNull(result.Plots);
        Assert.Equal(new[] { 10.0, 11.0 }, result.Plots!["p"]);
    }

    [Fact]
    public void Att_engine_returns_error_with_binder_messages()
    {
        PineCase c = MakeCase();
        var bad = new PineCase
        {
            Id = c.Id, Title = c.Title, ScriptFile = c.ScriptFile, CaptureFile = c.CaptureFile,
            Symbol = c.Symbol, IntervalSeconds = c.IntervalSeconds, Captured = c.Captured,
            Source = c.Source, Licence = c.Licence, Plots = c.Plots,
            Script = "//@version=6\nindicator(\"test\")\nx = notDeclared\nplot(x, \"p\")",
            Bars = c.Bars, PlotValues = c.PlotValues,
        };
        PineEngineResult result = new AttPineEngine().Run(bad, CancellationToken.None);

        Assert.Equal(PineEngineStatus.Error, result.Status);
        Assert.Contains("PINE2001", result.Message);
        Assert.Null(result.Plots);
    }

    [Fact]
    public void Att_engine_returns_not_implemented_with_unsupported_names()
    {
        PineCase c = MakeCase();
        var unsupported = new PineCase
        {
            Id = c.Id, Title = c.Title, ScriptFile = c.ScriptFile, CaptureFile = c.CaptureFile,
            Symbol = c.Symbol, IntervalSeconds = c.IntervalSeconds, Captured = c.Captured,
            Source = c.Source, Licence = c.Licence, Plots = c.Plots,
            Script = "//@version=6\nindicator(\"test\")\nx = request.security_lower_tf(\"a\", \"D\", close)\nplot(close, \"p\")",
            Bars = c.Bars, PlotValues = c.PlotValues,
        };
        PineEngineResult result = new AttPineEngine().Run(unsupported, CancellationToken.None);

        Assert.Equal(PineEngineStatus.NotImplemented, result.Status);
        Assert.StartsWith("Not available yet: ", result.Message);
        Assert.Contains("request.security_lower_tf", result.Message);
        Assert.Null(result.Plots);
    }

    [Fact]
    public void Att_engine_returns_error_with_runtime_message()
    {
        PineCase c = MakeCase();
        var failing = new PineCase
        {
            Id = c.Id, Title = c.Title, ScriptFile = c.ScriptFile, CaptureFile = c.CaptureFile,
            Symbol = c.Symbol, IntervalSeconds = c.IntervalSeconds, Captured = c.Captured,
            Source = c.Source, Licence = c.Licence, Plots = c.Plots,
            Script = "//@version=6\nindicator(\"test\")\nruntime.error(\"stop here\")\nplot(close, \"p\")",
            Bars = c.Bars, PlotValues = c.PlotValues,
        };
        PineEngineResult result = new AttPineEngine().Run(failing, CancellationToken.None);

        Assert.Equal(PineEngineStatus.Error, result.Status);
        Assert.Contains("stop here", result.Message);
        Assert.Null(result.Plots);
    }

    [Fact]
    public void Att_engine_honours_cancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        PineEngineResult result = new AttPineEngine().Run(MakeCase(), cts.Token);

        Assert.Equal(PineEngineStatus.Error, result.Status);
        Assert.Contains("cancel", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(result.Plots);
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
