using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Scripting;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using Newtonsoft.Json.Linq;

namespace AccessibleTrader.Tests;

[Collection("ScriptWorker")]
public class CSharpIndicatorLibraryTests
{
    private const string EchoCloseSource = """
        public sealed class EchoCloseIndicator : ICustomIndicator
        {
            public string Id => "ECHO_CLOSE";
            public string DisplayName => "Echo Close";
            public string[] ComponentNames => new[] { "Close" };
            public ComponentDisplayType[] DisplayTypes => new[] { ComponentDisplayType.Line };
            public Dictionary<string, double> DefaultParameters => new();

            public double[][] Calculate(System.ReadOnlySpan<Ohlcv> data, Dictionary<string, double> parameters)
            {
                var closes = new double[data.Length];
                for (int i = 0; i < data.Length; i++) closes[i] = data[i].Close;
                return new[] { closes };
            }
        }
        """;

    private static string EchoSource(string id, string name) => $$"""
        public sealed class {{id}}Indicator : ICustomIndicator
        {
            public string Id => "{{id}}";
            public string DisplayName => "{{name}}";
            public string[] ComponentNames => new[] { "Close" };
            public ComponentDisplayType[] DisplayTypes => new[] { ComponentDisplayType.Line };
            public Dictionary<string, double> DefaultParameters => new();

            public double[][] Calculate(System.ReadOnlySpan<Ohlcv> data, Dictionary<string, double> parameters)
            {
                var closes = new double[data.Length];
                for (int i = 0; i < data.Length; i++) closes[i] = data[i].Close;
                return new[] { closes };
            }
        }
        """;

    private const string BrokenSource = """
        public sealed class BrokenIndicator : ICustomIndicator
        {
            public string Id => "BROKEN_ONE";
            public string DisplayName => "Broken One";
            // missing the rest of ICustomIndicator on purpose
        }
        """;

    private sealed class DictSettings : ISettingsManager
    {
        private readonly Dictionary<string, JToken> _values = new();
        public JToken? GetSetting(string keyPath, JToken? defaultValue = null)
            => _values.TryGetValue(keyPath, out var v) ? v : defaultValue;
        public void SetSetting(string keyPath, JToken value) => _values[keyPath] = value;
        public JObject GetEffectiveSettingsForSeries(string seriesId) => new();
        public void SaveSettings() { }
        public void ResetToDefaults() => _values.Clear();
        public void Reload() { }
    }

    private sealed class EmptyIndicatorService : IIndicatorService
    {
        public void LoadIndicatorPlugins(IPluginLoaderService pluginLoader) { }
        public List<IndicatorMetadata> GetAvailableIndicators() => new();
        public void CalculateIndicator(string code, ReadOnlySpan<Ohlcv> data,
            Dictionary<string, object> parameters, IIndicatorResultBuffer buffer) { }
        public void UpdateLast(string code, ReadOnlySpan<Ohlcv> data,
            Dictionary<string, object> parameters, IIndicatorResultBuffer buffer) { }
        public int GetStabilityWindow(string code, Dictionary<string, object> parameters) => 0;
        public string GetDetailFact(string code, ReadOnlySpan<Ohlcv> data,
            IReadOnlyDictionary<string, double[]> calculatedResults, int index,
            Dictionary<string, object> parameters) => "";
    }

    private static RoslynScriptingService Scripting(string workerPath) =>
        new(new DefaultProcessLauncher(), () => workerPath);

    private static Ohlcv[] Bars() => new[]
    {
        new Ohlcv(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), 100, 101, 99, 100.5, 1),
        new Ohlcv(new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Utc), 101, 103, 100, 102.0, 2),
        new Ohlcv(new DateTime(2026, 1, 1, 0, 2, 0, DateTimeKind.Utc), 102, 104, 101, 103.5, 3),
    };

    [Fact]
    public async Task SavedIndicator_SurvivesRestart_AndEngineComputesItsValues()
    {
        var workerPath = ScriptWorkerPath.ResolveIfBuilt();
        if (workerPath is null) return;

        var settings = new DictSettings();
        var scripting1 = Scripting(workerPath);
        var registry1 = new CustomIndicatorRegistry();
        var runtime1 = new RuntimeIndicatorRegistry();
        var lib1 = new CSharpIndicatorLibrary(settings, scripting1, registry1, runtime1);
        var save = await lib1.SaveAsync(null, EchoCloseSource);
        Assert.True(save.Ok, save.Error);

        var scripting2 = Scripting(workerPath);
        var registry2 = new CustomIndicatorRegistry();
        var runtime2 = new RuntimeIndicatorRegistry();
        var lib2 = new CSharpIndicatorLibrary(settings, scripting2, registry2, runtime2);
        await lib2.LoadAtStartupAsync();

        var engine = new IndicatorEngine(new EmptyIndicatorService(), registry2,
            Array.Empty<IIndicatorProvider>());
        var (results, _) = await engine.CalculateWithBandsAsync("ECHO_CLOSE", Bars(),
            new Dictionary<string, object>(), CancellationToken.None);
        try
        {
            Assert.True(results.ContainsKey("Close"), "Expected the Close component after a restart.");
            Assert.Equal(new[] { 100.5, 102.0, 103.5 }, results["Close"]);
        }
        finally
        {
            scripting1.UnloadScript("ECHO_CLOSE");
            scripting2.UnloadScript("ECHO_CLOSE");
        }
    }

    [Fact]
    public async Task FailedScript_IsKeptNotRunning_WithItsReason()
    {
        var workerPath = ScriptWorkerPath.ResolveIfBuilt();
        if (workerPath is null) return;

        var settings = new DictSettings();
        settings.SetSetting("scripts.custom", JToken.FromObject(new List<CustomScript>
        {
            new("BROKEN_ONE", "Broken One", BrokenSource, false),
            new("ECHO_CLOSE", "Echo Close", EchoCloseSource, false),
        }));
        var scripting = Scripting(workerPath);
        var lib = new CSharpIndicatorLibrary(settings, scripting, new CustomIndicatorRegistry(),
            new RuntimeIndicatorRegistry());
        try
        {
            var failed = await lib.LoadAtStartupAsync();
            Assert.Single(failed);
            Assert.False(lib.Find("BROKEN_ONE")!.IsRunning);
            Assert.NotNull(lib.Find("BROKEN_ONE")!.LoadError);
            Assert.True(lib.TryGetNotRunning("BROKEN_ONE", out var reason));
            Assert.NotEmpty(reason);
            Assert.True(lib.Find("ECHO_CLOSE")!.IsRunning);
            Assert.Equal(2, lib.Scripts.Count);
        }
        finally
        {
            scripting.UnloadScript("ECHO_CLOSE");
        }
    }

    [Fact]
    public async Task UpdatingASavedIndicator_ReRegistersUnderTheNewId()
    {
        var workerPath = ScriptWorkerPath.ResolveIfBuilt();
        if (workerPath is null) return;

        var settings = new DictSettings();
        var scripting = Scripting(workerPath);
        var custom = new CustomIndicatorRegistry();
        var runtime = new RuntimeIndicatorRegistry();
        var lib = new CSharpIndicatorLibrary(settings, scripting, custom, runtime);
        var first = await lib.SaveAsync(null, EchoSource("ECHO_ONE", "Echo One"));
        Assert.True(first.Ok, first.Error);
        var second = await lib.SaveAsync(first.Entry!.Id, EchoSource("ECHO_TWO", "Echo Two"));
        try
        {
            Assert.True(second.Ok, second.Error);
            Assert.False(custom.TryGet("ECHO_ONE", out _), "old registration should be gone");
            Assert.True(custom.TryGet("ECHO_TWO", out _));
            Assert.Single(lib.Scripts);
            Assert.False(runtime.TryGet("ECHO_ONE", out _), "old provider should be gone");
            Assert.True(runtime.TryGet("ECHO_TWO", out _));
        }
        finally
        {
            scripting.UnloadScript("ECHO_ONE");
            scripting.UnloadScript("ECHO_TWO");
        }
    }

    [Fact]
    public async Task SaveWithProblems_DoesNotChangeAnything()
    {
        var workerPath = ScriptWorkerPath.ResolveIfBuilt();
        if (workerPath is null) return;

        var settings = new DictSettings();
        var lib = new CSharpIndicatorLibrary(settings, Scripting(workerPath),
            new CustomIndicatorRegistry(), new RuntimeIndicatorRegistry());
        var result = await lib.SaveAsync(null, BrokenSource);
        Assert.False(result.Ok);
        Assert.NotEmpty(result.Problems);
        Assert.Empty(lib.Scripts);
    }
}
